using System.Net.Mail;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.Marketing;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.PublicContent;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Api.Marketing;

public sealed record WebsiteContactInput(string? OrganizationId,string? SenderName,string? SenderEmail,string? Subject,string? Message,bool? PrivacyAcknowledged,
    string? GroupSlug=null,string? GroupIntent=null);
public sealed record WebsiteContactArchive(Guid? Id,bool? ExpectedArchived,bool? Archived);

public static class WebsiteContactEndpoints
{
    private const string AdminPath="/api/admin/website/contact-inbox";
    private const int MaxBytes=16384;
    private static readonly JsonSerializerOptions Strict=new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive=false,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };
    public static IEndpointRouteBuilder MapWebsiteContact(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/public/contact",SubmitAsync).AllowAnonymous()
            .WithName("SubmitWebsiteContact").ExcludeFromDescription();
        app.MapGet(AdminPath,async(string? organization_id,int? offset,int? limit,HttpContext context,
            WebAdminService service,WebAdminConnections db,IWebAdminSecrets secrets,CancellationToken ct)=>
        {
            var digest=await Authorize(organization_id,context,service,secrets,ct);
            if(offset is <0 or >20000||limit is <1 or >50||context.Request.Query.Any(q=>q.Value.Count!=1||
                q.Key is not ("organization_id" or "offset" or "limit")))
                throw new WebAdminException(400,"invalid_filters","Invalid contact inbox filters.");
            await using var connection=await db.OpenAsync(ct);
            await using var cmd=new NpgsqlCommand("SELECT marketing.read_website_contact_inbox(@digest,@owner,@skip,@take)::text",connection);
            cmd.Parameters.AddWithValue("digest",digest);cmd.Parameters.AddWithValue("owner",organization_id!);
            cmd.Parameters.AddWithValue("skip",offset??0);cmd.Parameters.AddWithValue("take",limit??25);
            return await Execute(cmd,ct);
        }).RequireAuthorization(WebAdminServices.Policy).WithName("ReadWebsiteContactInbox").ExcludeFromDescription();
        app.MapPost(AdminPath,async(string? organization_id,WebsiteContactArchive body,HttpContext context,
            WebAdminService service,WebAdminConnections db,IWebAdminSecrets secrets,CancellationToken ct)=>
        {
            var digest=await Authorize(organization_id,context,service,secrets,ct);
            if(context.Request.Query.Count!=1||body.Id is null||body.Id==Guid.Empty||
               body.ExpectedArchived is null||body.Archived is null||body.ExpectedArchived==body.Archived)
                throw new WebAdminException(422,"invalid_transition","Invalid contact inbox transition.");
            await using var connection=await db.OpenAsync(ct);
            await using var cmd=new NpgsqlCommand("SELECT jsonb_build_object('updated',marketing.archive_website_contact(@digest,@owner,@id,@expected,@archive))::text",connection);
            cmd.Parameters.AddWithValue("digest",digest);cmd.Parameters.AddWithValue("owner",organization_id!);
            cmd.Parameters.AddWithValue("id",body.Id.Value);cmd.Parameters.AddWithValue("expected",body.ExpectedArchived.Value);
            cmd.Parameters.AddWithValue("archive",body.Archived.Value);
            return await Execute(cmd,ct);
        }).RequireAuthorization(WebAdminServices.Policy).WithName("ArchiveWebsiteContact").ExcludeFromDescription();
        return app;
    }

    private static IResult Error(int status,string code)=>Results.Json(new{code},statusCode:status);

    private static async Task<IResult> SubmitAsync(HttpContext context,IConfiguration config,LefteriaDbContext database,CancellationToken ct)
    {
        context.Response.Headers.CacheControl="private, no-store";
        context.Response.Headers.Pragma="no-cache";
        if(config["WebsiteContact:Enabled"]!="true")return Error(503,"contact_unavailable");
        if(context.Request.Headers.Origin.Count!=1||!AcademyEnquiryOriginPolicy.IsAllowed(
            context.Request.Headers.Origin[0],config["WebsiteContact:AllowedOrigin"]))return Error(403,"origin_denied");
        if(!AcademyEnquiryActivationGate.TryCreateFingerprint(config["WebsiteContact:Enabled"],
            config["WebsiteContact:FingerprintKey"],context.Connection.RemoteIpAddress,out var fingerprint)||fingerprint is null)
            return Error(503,"contact_unavailable");
        if(context.Request.Query.Count!=0)return Error(400,"invalid_query");
        if(!context.Request.HasJsonContentType())return Error(415,"json_required");
        if(context.Request.ContentLength is >MaxBytes)return Error(413,"payload_too_large");
        var buffer=new byte[MaxBytes+1];var used=0;
        while(used<buffer.Length)
        {
            var count=await context.Request.Body.ReadAsync(buffer.AsMemory(used,buffer.Length-used),ct);
            if(count==0)break;
            used+=count;
        }
        if(used>MaxBytes)return Error(413,"payload_too_large");
        WebsiteContactInput? body;
        try
        {
            using var json=JsonDocument.Parse(buffer.AsMemory(0,used));
            if(json.RootElement.ValueKind!=JsonValueKind.Object||
               json.RootElement.EnumerateObject().GroupBy(p=>p.Name,StringComparer.Ordinal).Any(g=>g.Count()!=1))
                return Error(400,"invalid_json");
            body=json.RootElement.Deserialize<WebsiteContactInput>(Strict);
        }
        catch(JsonException){return Error(400,"invalid_json");}
        var name=body?.SenderName?.Trim();var email=body?.SenderEmail?.Trim();var message=body?.Message?.Trim();
        if(body is null||body.OrganizationId is not ("lefteria_fc" or "lefteria_fc_academy")||
            body.PrivacyAcknowledged!=true||name is not {Length:>=2 and <=120}||name.Any(char.IsControl)||
            email is not {Length:>=3 and <=254}||email.Any(char.IsControl)||!MailAddress.TryCreate(email,out var parsed)||
            parsed.Address!=email||!email.Contains('.')||
            body.Subject is not ("general" or "academy" or "tickets" or "partnership" or "other")||
            message is not {Length:>=1 and <=2000}||message.Any(c=>char.IsControl(c)&&c is not ('\n' or '\r' or '\t')))
            return Error(422,"invalid_contact");
        var groupRequest=body.GroupSlug is not null || body.GroupIntent is not null;
        if(groupRequest && !AcademyGroupEnquiry.Valid(body.OrganizationId,body.Subject,body.GroupSlug,body.GroupIntent))
            return Error(422,"invalid_academy_group");
        try
        {
            var cs=database.Database.GetConnectionString();
            if(string.IsNullOrWhiteSpace(cs))return Error(503,"contact_unavailable");
            await using var connection=new NpgsqlConnection(cs);
            await connection.OpenAsync(ct);
            await using var cmd=new NpgsqlCommand(groupRequest ? AcademyGroupContact.Submit :
                "SELECT public_content.submit_website_contact(@id,@owner,@name,@email,@subject,@message,@fingerprint)",connection);
            if(groupRequest)
            {
                cmd.Parameters.AddWithValue("slug",body.GroupSlug!);
                cmd.Parameters.AddWithValue("intent",body.GroupIntent!);
            }
            cmd.CommandTimeout=10;
            cmd.Parameters.AddWithValue("id",Guid.NewGuid());cmd.Parameters.AddWithValue("owner",body.OrganizationId);
            cmd.Parameters.AddWithValue("name",name);cmd.Parameters.AddWithValue("email",email);
            cmd.Parameters.AddWithValue("subject",body.Subject);cmd.Parameters.AddWithValue("message",message);
            cmd.Parameters.AddWithValue("fingerprint",fingerprint);
            return await cmd.ExecuteScalarAsync(ct) switch
            {
                "stored"=>Error(202,"received"),"invalid"=>Error(422,"invalid_contact"),
                "group_unavailable"=>Error(409,"academy_group_unavailable"),
                "trial_closed"=>Error(409,"academy_trial_closed"),
                "rate_limited"=>Error(429,"rate_limited"),_=>Error(503,"contact_unavailable")
            };
        }
        catch(NpgsqlException){return Error(503,"contact_unavailable");}
        catch(TimeoutException){return Error(503,"contact_unavailable");}
    }

    private static async Task<string> Authorize(string? owner,HttpContext context,WebAdminService service,IWebAdminSecrets secrets,CancellationToken ct)
    {
        if(owner is not ("lefteria_fc" or "lefteria_fc_academy")||context.Request.Query["organization_id"].Count!=1)
            throw new WebAdminException(400,"invalid_organization","Choose one organization.");
        var cookie=context.Request.Cookies[WebAdminServices.CookieName];var session=await service.CurrentAsync(cookie,ct);
        if(session is null||cookie is null)throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(session.User.Role!="super_admin"||!session.User.Organizations.Any(o=>o.Id==owner))
            throw new WebAdminException(403,"not_authorized","Contact inbox is restricted.");
        return secrets.TokenDigest(cookie);
    }
    private static async Task<IResult> Execute(NpgsqlCommand cmd,CancellationToken ct)
    {
        try
        {
            var json=await cmd.ExecuteScalarAsync(ct) as string;
            return json is null?Results.Problem(statusCode:503):Results.Content(json,"application/json",Encoding.UTF8,200);
        }
        catch(PostgresException e) when(e.SqlState is "42501" or "22023" or "40001")
        {
            throw new WebAdminException(e.SqlState=="42501"?403:e.SqlState=="40001"?409:422,
                e.SqlState=="40001"?"contact_conflict":"contact_denied","Contact changed or access denied.");
        }
    }
}
