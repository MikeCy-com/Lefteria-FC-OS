using System.Text.Json;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class AdminTrainingSchoolCadenceEndpoints
{
    private static readonly string[] Scopes=["all","U6","U8","U10","U12","U14","U16","U18"];
    private sealed record Decision(string Scope,int Revision,int NextDays,int PracticeHours,string Reason,Guid RequestId);

    public static IEndpointRouteBuilder MapAdminTrainingSchoolCadence(this IEndpointRouteBuilder endpoints)
    {
        const string route="/api/admin/hub/school-cadence";
        endpoints.MapGet(route,async (HttpContext context,WebAdminService auth,IWebAdminSecrets secrets,
            WebAdminConnections connections,CancellationToken ct)=>
        {
            var (digest,canEdit)=await VerifyAsync(context,auth,secrets,false,ct);
            return await ExecuteAsync(digest,canEdit,null,connections,ct);
        }).RequireAuthorization(WebAdminServices.Policy).WithMetadata(PlayerXAdminAction.Allowed)
          .ExcludeFromDescription().WithName("ReadAdminTrainingSchoolCadence");
        endpoints.MapPost(route,async (HttpContext context,WebAdminService auth,IWebAdminSecrets secrets,
            WebAdminConnections connections,CancellationToken ct)=>
        {
            var (digest,canEdit)=await VerifyAsync(context,auth,secrets,true,ct);
            var decision=await ReadDecisionAsync(context.Request,ct);
            return await ExecuteAsync(digest,canEdit,decision,connections,ct);
        }).RequireAuthorization(WebAdminServices.Policy).WithMetadata(PlayerXAdminAction.Allowed)
          .ExcludeFromDescription().WithName("SaveAdminTrainingSchoolCadence");
        return endpoints;
    }

    private static async Task<(string Digest,bool CanEdit)> VerifyAsync(HttpContext context,WebAdminService auth,
        IWebAdminSecrets secrets,bool write,CancellationToken ct)
    {
        context.Response.Headers.CacheControl="private, no-store";
        context.Response.Headers.Pragma="no-cache";
        if(context.Request.QueryString.HasValue)throw Invalid();
        var cookie=context.Request.Cookies[WebAdminServices.CookieName];
        if(cookie is null||!secrets.IsToken(cookie))throw new WebAdminException(401,"not_authenticated","Sign in again.");
        var session=await auth.CurrentAsync(cookie,ct);
        if(session is null)throw new WebAdminException(401,"not_authenticated","Sign in again.");
        var role=session.User.Role;
        if(!AdminPermissions.CanAccessSchoolSettings(role, write)||
            !session.User.Organizations.Any(o=>o.Id=="lefteria_fc_academy"))throw Denied();
        return (secrets.TokenDigest(cookie),AdminPermissions.CanAccessSchoolSettings(role, write: true));
    }

    private static WebAdminException Invalid()=>new(422,"training_school_cadence_invalid","Select a valid age band, interval, practice delay, and reason.");
    private static WebAdminException Denied()=>new(403,"training_school_cadence_denied","School cadence is outside this account's authority.");
    private static WebAdminException Unavailable()=>new(503,"training_school_cadence_unavailable","School cadence is temporarily unavailable.");
    private static bool Exact(JsonElement e,params string[] keys)=>
        e.ValueKind==JsonValueKind.Object&&e.EnumerateObject().Count()==keys.Length&&
        e.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(keys);
    private static bool Text(JsonElement value,int min,int max)=>
        value.ValueKind==JsonValueKind.String&&value.GetString() is {} s&&s.Length>=min&&s.Length<=max&&
        s==s.Trim()&&!s.Any(char.IsControl);

    private static async Task<Decision> ReadDecisionAsync(HttpRequest request,CancellationToken ct)
    {
        const int limit=2048;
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
            if(!Exact(e,"scope","expected_revision","next_days","practice_hours","reason","request_id","confirmed")||
                !Text(e.GetProperty("scope"),1,3)||!Scopes.Contains(e.GetProperty("scope").GetString())||
                e.GetProperty("expected_revision").ValueKind!=JsonValueKind.Number||
                !e.GetProperty("expected_revision").TryGetInt32(out var revision)||revision is <0 or >2147483645||
                e.GetProperty("next_days").ValueKind!=JsonValueKind.Number||
                !e.GetProperty("next_days").TryGetInt32(out var days)||days is <7 or >28||
                e.GetProperty("practice_hours").ValueKind!=JsonValueKind.Number||
                !e.GetProperty("practice_hours").TryGetInt32(out var practice)||practice is <48 or >168||
                !Text(e.GetProperty("reason"),8,250)||e.GetProperty("request_id").ValueKind!=JsonValueKind.String||
                !e.GetProperty("request_id").TryGetGuid(out var requestId)||requestId==Guid.Empty||
                e.GetProperty("confirmed").ValueKind!=JsonValueKind.True)throw Invalid();
            return new(e.GetProperty("scope").GetString()!,revision,days,practice,e.GetProperty("reason").GetString()!,requestId);
        }
        catch(JsonException){throw Invalid();}
    }

    private static async Task<IResult> ExecuteAsync(string digest,bool canEdit,Decision? decision,WebAdminConnections connections,CancellationToken ct)
    {
        try
        {
            await using var connection=await connections.OpenAsync(ct);
            await using var command=new NpgsqlCommand(
                "SELECT hub.admin_training_school_cadence(@digest,@operation,@scope,@revision,@days,@practice,@reason,@request)::text",connection)
                {CommandTimeout=10};
            void Param(string name,NpgsqlDbType type,object? value)=>command.Parameters.Add(name,type).Value=value??DBNull.Value;
            Param("digest",NpgsqlDbType.Text,digest);
            Param("operation",NpgsqlDbType.Text,decision is null?"read":"save");
            Param("scope",NpgsqlDbType.Text,decision?.Scope);
            Param("revision",NpgsqlDbType.Integer,decision?.Revision);
            Param("days",NpgsqlDbType.Integer,decision?.NextDays);
            Param("practice",NpgsqlDbType.Integer,decision?.PracticeHours);
            Param("reason",NpgsqlDbType.Text,decision?.Reason);
            Param("request",NpgsqlDbType.Uuid,decision?.RequestId);
            var raw=await command.ExecuteScalarAsync(ct) as string;
            if(string.IsNullOrEmpty(raw)||raw.Length>16384)throw Unavailable();
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=4});
            var e=doc.RootElement;
            if(!Exact(e,"organization_id","can_edit","rules")||
                e.GetProperty("organization_id").ValueKind!=JsonValueKind.String||
                e.GetProperty("organization_id").GetString()!="lefteria_fc_academy"||
                e.GetProperty("can_edit").ValueKind is not (JsonValueKind.True or JsonValueKind.False)||
                e.GetProperty("can_edit").GetBoolean()!=canEdit||
                e.GetProperty("rules").ValueKind!=JsonValueKind.Array||e.GetProperty("rules").GetArrayLength()!=Scopes.Length)
                throw Unavailable();
            var rules=new List<object>();var index=0;
            foreach(var r in e.GetProperty("rules").EnumerateArray())
            {
                if(!Exact(r,"scope","revision","next_days","practice_hours","reason","changed_at")||
                    r.GetProperty("scope").ValueKind!=JsonValueKind.String||
                    r.GetProperty("scope").GetString()!=Scopes[index++]||
                    r.GetProperty("revision").ValueKind!=JsonValueKind.Number||
                    !r.GetProperty("revision").TryGetInt32(out var revision)||revision is <0 or >2147483646||
                    r.GetProperty("next_days").ValueKind!=JsonValueKind.Number||
                    !r.GetProperty("next_days").TryGetInt32(out var days)||days is <7 or >28||
                    r.GetProperty("practice_hours").ValueKind!=JsonValueKind.Number||
                    !r.GetProperty("practice_hours").TryGetInt32(out var practice)||practice is <48 or >168)throw Unavailable();
                var reason=r.GetProperty("reason");
                if((revision==0||!canEdit)?reason.ValueKind!=JsonValueKind.Null:!Text(reason,8,250))throw Unavailable();
                DateTimeOffset? changed=null;var time=r.GetProperty("changed_at");
                if(revision>0)
                {
                    if(time.ValueKind!=JsonValueKind.String||!time.TryGetDateTimeOffset(out var value))throw Unavailable();
                    changed=value.ToUniversalTime();
                }
                else if(time.ValueKind!=JsonValueKind.Null||days!=7||practice!=48)throw Unavailable();
                if(decision is not null&&r.GetProperty("scope").GetString()==decision.Scope&&revision<=decision.Revision)
                    throw Unavailable();
                rules.Add(new {scope=r.GetProperty("scope").GetString(),revision,next_days=days,practice_hours=practice,
                    reason=reason.ValueKind==JsonValueKind.String?reason.GetString():null,changed_at=changed});
            }
            return Results.Json(new {organization_id="lefteria_fc_academy",can_edit=canEdit,rules});
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw Denied();}
        catch(PostgresException e)when(e.SqlState is "23505" or "40001"){
            throw new WebAdminException(409,"training_school_cadence_conflict","Cadence changed. Refresh before saving.");
        }
        catch(PostgresException e)when(e.SqlState=="22023"){throw Invalid();}
        catch(NpgsqlException){throw Unavailable();}
        catch(JsonException){throw Unavailable();}
        catch(InvalidOperationException){throw Unavailable();}
    }
}
