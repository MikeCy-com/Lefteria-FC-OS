using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;

namespace LefteriaFc.Api.Crm;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SocialPlanTarget(Guid? ConnectionId,int? ConnectionRevision,string? Caption);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SocialPlanCommand(Guid? Id,int? ExpectedRevision,string? Title,string? PlannedAt,
    SocialPlanTarget[]? Targets,bool? Archived);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SocialDeliveryCommand(Guid? PlanId,int? PlanRevision,string? Action);

public static class SocialContentPlanEndpoints
{
    private const string Path="/api/admin/marketing/social-plans";
    private static bool Instant(string? value,out DateTimeOffset instant)=>
        DateTimeOffset.TryParseExact(value,"yyyy-MM-dd'T'HH:mm:ss.fff'Z'",CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out instant)&&instant.Year is >=2000 and <=2100;

    public static IEndpointRouteBuilder MapSocialContentPlans(this IEndpointRouteBuilder app)
    {
        app.MapGet(Path,async(string? organization_id,string? from,string? to,HttpContext context,
            WebAdminService service,WebAdminConnections db,IWebAdminSecrets secrets,CancellationToken ct)=>
        {
            var digest=await Authorize(organization_id,false,context,service,secrets,ct);
            if(!Instant(from,out var begin)||!Instant(to,out var end)||end<=begin||end-begin>TimeSpan.FromDays(93)||
               context.Request.Query.Count!=3||context.Request.Query.Any(q=>q.Value.Count!=1||q.Key is not ("organization_id" or "from" or "to")))
                throw new WebAdminException(422,"social_invalid_range","Choose a valid calendar range.");
            await using var connection=await db.OpenAsync(ct);
            await using var cmd=new NpgsqlCommand("SELECT marketing.read_social_post_plans(@d,@o,@from,@to)::text",connection);
            cmd.Parameters.AddWithValue("d",digest);cmd.Parameters.AddWithValue("o",organization_id!);
            cmd.Parameters.AddWithValue("from",begin);cmd.Parameters.AddWithValue("to",end);
            return await Execute(cmd,ct);
        }).RequireAuthorization(WebAdminServices.Policy).WithName("ReadSocialContentPlans").ExcludeFromDescription();

        app.MapPost(Path,async(string? organization_id,SocialPlanCommand body,HttpContext context,
            WebAdminService service,WebAdminConnections db,IWebAdminSecrets secrets,CancellationToken ct)=>
        {
            var digest=await Authorize(organization_id,true,context,service,secrets,ct);
            if(context.Request.Query.Count!=1||body.Id is null||body.Id==Guid.Empty||
               body.ExpectedRevision is null or <0 or >2147483646||body.Title is not {Length:>0 and <=160}||
               body.Title!=body.Title.Trim()||body.Title.Any(char.IsControl)||!Instant(body.PlannedAt,out var at)||
               body.Targets is not {Length:>=1 and <=12}||body.Targets.Any(t=>t is null||t.ConnectionId is null||
                 t.ConnectionId==Guid.Empty||t.ConnectionRevision is null or <1||t.Caption is not {Length:>0 and <=5000}||
                 string.IsNullOrWhiteSpace(t.Caption)||t.Caption.Any(c=>char.IsControl(c)&&c is not ('\n' or '\r' or '\t')))||
               body.Targets.Select(t=>t.ConnectionId).Distinct().Count()!=body.Targets.Length||
               body.Archived is null||(body.ExpectedRevision==0&&body.Archived==true))
                throw new WebAdminException(422,"social_invalid_plan","Check content, date and account selections.");
            await using var connection=await db.OpenAsync(ct);
            await using var cmd=new NpgsqlCommand("SELECT marketing.save_social_post_plan(@d,@o,@id,@rev,@title,@at,@targets::jsonb,@archived)::text",connection);
            cmd.Parameters.AddWithValue("d",digest);cmd.Parameters.AddWithValue("o",organization_id!);
            cmd.Parameters.AddWithValue("id",body.Id.Value);cmd.Parameters.AddWithValue("rev",body.ExpectedRevision.Value);
            cmd.Parameters.AddWithValue("title",body.Title);cmd.Parameters.AddWithValue("at",at);
            cmd.Parameters.AddWithValue("targets",JsonSerializer.Serialize(body.Targets,new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower}));
            cmd.Parameters.AddWithValue("archived",body.Archived.Value);
            return await Execute(cmd,ct);
        }).RequireAuthorization(WebAdminServices.Policy).WithName("SaveSocialContentPlan")
          .Accepts<SocialPlanCommand>("application/json").ExcludeFromDescription();
        const string delivery="/api/admin/marketing/social-delivery";
        app.MapGet(delivery,async(string? organization_id,Guid? plan_id,int? plan_revision,HttpContext context,
            WebAdminService service,WebAdminConnections db,IWebAdminSecrets secrets,CancellationToken ct)=>
        {
            var digest=await Authorize(organization_id,false,context,service,secrets,ct);
            if(context.Request.Query.Count!=3||context.Request.Query.Any(q=>q.Value.Count!=1||
                q.Key is not ("organization_id" or "plan_id" or "plan_revision"))||
                plan_id is null||plan_id==Guid.Empty||plan_revision is null or <1)
                throw new WebAdminException(422,"social_invalid_delivery","Choose a valid plan revision.");
            return await Delivery(db,"SELECT marketing.read_social_delivery_jobs(@d,@o,@id,@rev)::text",
                digest,organization_id!,plan_id.Value,plan_revision.Value,ct);
        }).RequireAuthorization(WebAdminServices.Policy).WithName("ReadSocialDeliveryJobs").ExcludeFromDescription();
        app.MapPost(delivery,async(string? organization_id,SocialDeliveryCommand body,HttpContext context,
            WebAdminService service,WebAdminConnections db,IWebAdminSecrets secrets,CancellationToken ct)=>
        {
            var digest=await Authorize(organization_id,true,context,service,secrets,ct);
            if(context.Request.Query.Count!=1||body.PlanId is null||body.PlanId==Guid.Empty||
                body.PlanRevision is null or <1||body.Action is not ("prepare" or "cancel" or "approve"))
                throw new WebAdminException(422,"social_invalid_delivery","Choose a valid plan revision and action.");
            var sql=body.Action switch
            {
                "prepare"=>"SELECT marketing.prepare_social_delivery_jobs(@d,@o,@id,@rev)::text",
                "approve"=>"SELECT marketing.approve_social_delivery_jobs(@d,@o,@id,@rev)::text",
                _=>"SELECT marketing.cancel_held_social_delivery_jobs(@d,@o,@id,@rev)::text"
            };
            return await Delivery(db,sql,digest,organization_id!,body.PlanId.Value,body.PlanRevision.Value,ct);
        }).RequireAuthorization(WebAdminServices.Policy).WithName("UpdateHeldSocialDeliveryJobs")
          .Accepts<SocialDeliveryCommand>("application/json").ExcludeFromDescription();
        return app;
    }
    private static async Task<IResult> Delivery(WebAdminConnections db,string sql,string digest,string owner,
        Guid plan,int revision,CancellationToken ct)
    {
        await using var connection=await db.OpenAsync(ct);
        await using var cmd=new NpgsqlCommand(sql,connection);
        cmd.Parameters.AddWithValue("d",digest);cmd.Parameters.AddWithValue("o",owner);
        cmd.Parameters.AddWithValue("id",plan);cmd.Parameters.AddWithValue("rev",revision);
        return await Execute(cmd,ct);
    }
    private static async Task<string> Authorize(string? owner,bool write,HttpContext context,
        WebAdminService service,IWebAdminSecrets secrets,CancellationToken ct)
    {
        context.Response.Headers.CacheControl="private, no-store";
        if(owner is not ("lefteria_fc" or "lefteria_fc_academy")||context.Request.Query["organization_id"].Count!=1)
            throw new WebAdminException(400,"invalid_organization","Choose one organization.");
        var cookie=context.Request.Cookies[WebAdminServices.CookieName];var session=await service.CurrentAsync(cookie,ct);
        if(session is null||cookie is null)throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(!AdminPermissions.Has(session.User.Role,write?"marketing:write":"marketing:read")||
           !session.User.Organizations.Any(o=>o.Id==owner))
            throw new WebAdminException(403,"not_authorized","Social content planning is not authorized.");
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
                e.SqlState=="40001"?"social_plan_conflict":"social_plan_denied","Plan or account changed, or access is denied.");
        }
    }
}
