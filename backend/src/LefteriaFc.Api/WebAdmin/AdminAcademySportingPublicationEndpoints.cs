using System.Text.Json;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.WebAdmin;

public static class AdminAcademySportingPublicationEndpoints
{
    private sealed record Decision(string Operation,int? Revision,Guid? ConsentRevision,Guid? RequestId);

    public static IEndpointRouteBuilder MapAdminAcademySportingPublication(this IEndpointRouteBuilder endpoints)
    {
        const string route="/api/admin/football/players/{playerId}/sporting-publication";
        endpoints.MapGet(route,async (string playerId,string? organization_id,HttpContext context,
            WebAdminService auth,IWebAdminSecrets secrets,WebAdminConnections connections,IConfiguration configuration,CancellationToken ct)=>
        {
            var digest=await VerifyAsync(playerId,organization_id,context,auth,secrets,ct);
            return await ExecuteAsync(digest,playerId,new("read",null,null,null),connections,configuration,ct);
        }).RequireAuthorization(WebAdminServices.Policy).ExcludeFromDescription().WithName("ReadAdminAcademySportingPublication");
        endpoints.MapPost(route,async (string playerId,string? organization_id,HttpContext context,
            WebAdminService auth,IWebAdminSecrets secrets,WebAdminConnections connections,IConfiguration configuration,CancellationToken ct)=>
        {
            var digest=await VerifyAsync(playerId,organization_id,context,auth,secrets,ct);
            var decision=await ReadDecisionAsync(context.Request,ct);
            return await ExecuteAsync(digest,playerId,decision,connections,configuration,ct);
        }).RequireAuthorization(WebAdminServices.Policy).ExcludeFromDescription().WithName("ReviewAdminAcademySportingPublication");
        return endpoints;
    }

    private static async Task<string> VerifyAsync(string player,string? owner,HttpContext context,
        WebAdminService auth,IWebAdminSecrets secrets,CancellationToken ct)
    {
        context.Response.Headers.CacheControl="private, no-store";
        context.Response.Headers.Pragma="no-cache";
        if(owner!="lefteria_fc_academy"||context.Request.Query.Count!=1||
            context.Request.Query.Keys.Single()!="organization_id"||
            context.Request.Query["organization_id"].Count!=1||
            string.IsNullOrWhiteSpace(player)||player.Length>128||player!=player.Trim()||player.Any(char.IsControl))
            throw new WebAdminException(400,"sporting_staff_scope_invalid","Select an exact Academy player.");
        var cookie=context.Request.Cookies[WebAdminServices.CookieName];
        if(cookie is null||!secrets.IsToken(cookie))throw new WebAdminException(401,"not_authenticated","Sign in again.");
        var session=await auth.CurrentAsync(cookie,ct);
        if(session is null)throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(session.User.Role!="super_admin"||!AdminPermissions.Has(session.User.Role,"academy:write")||
            !session.User.Organizations.Any(o=>o.Id=="lefteria_fc_academy"))throw Denied();
        return secrets.TokenDigest(cookie);
    }

    private static WebAdminException Invalid()=>new(422,"sporting_staff_invalid","Select a current guardian permission and review decision.");
    private static WebAdminException Denied()=>new(403,"sporting_staff_denied","Sporting publication review is not available for this account or player.");
    private static WebAdminException Unavailable()=>new(503,"sporting_staff_unavailable","Sporting publication review is temporarily unavailable.");

    private static bool Exact(JsonElement e,params string[] fields)=>
        e.ValueKind==JsonValueKind.Object&&e.EnumerateObject().Count()==fields.Length&&
        e.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(fields);

    private static async Task<Decision> ReadDecisionAsync(HttpRequest request,CancellationToken ct)
    {
        const int limit=1024;
        if(!request.HasJsonContentType()||request.ContentLength is >limit)throw Invalid();
        var buffer=new byte[limit+1];var total=0;
        while(total<buffer.Length)
        {
            var n=await request.Body.ReadAsync(buffer.AsMemory(total),ct);
            if(n==0)break;
            total+=n;
        }
        if(total==0||total>limit)throw Invalid();
        try
        {
            using var doc=JsonDocument.Parse(buffer.AsMemory(0,total),new JsonDocumentOptions{MaxDepth=3});
            var e=doc.RootElement;
            if(!Exact(e,"operation","revision","consent_revision","request_id","policy_version","confirmed")||
                e.GetProperty("operation").ValueKind!=JsonValueKind.String||
                e.GetProperty("operation").GetString() is not ("approve" or "withdraw")||
                e.GetProperty("revision").ValueKind!=JsonValueKind.Number||
                !e.GetProperty("revision").TryGetInt32(out var revision)||revision is <0 or >2147483645||
                e.GetProperty("request_id").ValueKind!=JsonValueKind.String||
                !e.GetProperty("request_id").TryGetGuid(out var requestId)||requestId==Guid.Empty||
                e.GetProperty("policy_version").ValueKind!=JsonValueKind.Number||
                !e.GetProperty("policy_version").TryGetInt32(out var policy)||policy!=1||
                e.GetProperty("confirmed").ValueKind!=JsonValueKind.True)throw Invalid();
            var operation=e.GetProperty("operation").GetString()!;
            var field=e.GetProperty("consent_revision");
            Guid? consent=null;
            if(operation=="approve")
            {
                if(field.ValueKind!=JsonValueKind.String||!field.TryGetGuid(out var id)||id==Guid.Empty)throw Invalid();
                consent=id;
            }
            else if(field.ValueKind!=JsonValueKind.Null)throw Invalid();
            return new(operation,revision,consent,requestId);
        }
        catch(JsonException){throw Invalid();}
    }

    private static async Task<IResult> ExecuteAsync(string digest,string player,Decision decision,
        WebAdminConnections connections,IConfiguration configuration,CancellationToken ct)
    {
        var enabled=configuration["AcademySporting:StaffApprovalEnabled"]=="true";
        if(decision.Operation=="approve"&&!enabled)throw Unavailable();
        try
        {
            await using var connection=await connections.OpenAsync(ct);
            await using var command=new NpgsqlCommand(
                "SELECT club.webadmin_academy_sporting_publication(@digest,@player,@operation,@revision,@consent,@request)::text",connection)
                {CommandTimeout=10};
            void Param(string name,NpgsqlDbType type,object? value)=>command.Parameters.Add(name,type).Value=value??DBNull.Value;
            Param("digest",NpgsqlDbType.Text,digest);
            Param("player",NpgsqlDbType.Text,player);
            Param("operation",NpgsqlDbType.Text,decision.Operation);
            Param("revision",NpgsqlDbType.Integer,decision.Revision);
            Param("consent",NpgsqlDbType.Uuid,decision.ConsentRevision);
            Param("request",NpgsqlDbType.Uuid,decision.RequestId);
            var raw=await command.ExecuteScalarAsync(ct) as string;
            if(raw is null||raw.Length>2048)throw Unavailable();
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=3});
            var e=doc.RootElement;
            if(!Exact(e,"player_id","organization_id","policy_version","revision","consent_revision",
                "approved","has_recorded_approval","can_approve","publication_eligible")||
                e.GetProperty("player_id").ValueKind!=JsonValueKind.String||e.GetProperty("player_id").GetString()!=player||
                e.GetProperty("organization_id").ValueKind!=JsonValueKind.String||e.GetProperty("organization_id").GetString()!="lefteria_fc_academy"||
                e.GetProperty("policy_version").ValueKind!=JsonValueKind.Number||
                !e.GetProperty("policy_version").TryGetInt32(out var version)||version!=1||
                e.GetProperty("revision").ValueKind!=JsonValueKind.Number||
                !e.GetProperty("revision").TryGetInt32(out var revision)||revision is <0 or >2147483646||
                !new[]{"approved","has_recorded_approval","can_approve","publication_eligible"}.All(k=>
                    e.GetProperty(k).ValueKind is JsonValueKind.True or JsonValueKind.False))throw Unavailable();
            var field=e.GetProperty("consent_revision");Guid? consent=null;
            if(field.ValueKind!=JsonValueKind.Null)
            {
                if(field.ValueKind!=JsonValueKind.String||!field.TryGetGuid(out var id)||id==Guid.Empty)throw Unavailable();
                consent=id;
            }
            var approved=e.GetProperty("approved").GetBoolean();
            var recorded=e.GetProperty("has_recorded_approval").GetBoolean();
            var eligible=e.GetProperty("publication_eligible").GetBoolean();
            var canApprove=e.GetProperty("can_approve").GetBoolean();
            if((approved&&(consent is null||!recorded))||(recorded&&revision==0)||
                (eligible&&!approved)||(canApprove&&(approved||consent is null||revision>=2147483646))||
                (decision.Revision is int previous&&revision<=previous))throw Unavailable();
            return Results.Json(new
            {
                player_id=player,organization_id="lefteria_fc_academy",policy_version=1,
                revision,consent_revision=consent,approved,has_recorded_approval=recorded,
                can_approve=enabled&&canApprove,publication_eligible=eligible
            });
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw Denied();}
        catch(PostgresException e)when(e.SqlState is "23505" or "40001"){
            throw new WebAdminException(409,"sporting_staff_conflict","The publication decision changed. Refresh before reviewing.");
        }
        catch(PostgresException e)when(e.SqlState=="22023"){throw Invalid();}
        catch(NpgsqlException){throw Unavailable();}
        catch(JsonException){throw Unavailable();}
        catch(InvalidOperationException){throw Unavailable();}
    }
}
