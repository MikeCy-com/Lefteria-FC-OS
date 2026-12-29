using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class AdminTrainingSchoolCalendarEndpoints
{
    private static readonly string[] Scopes=["all","U6","U8","U10","U12","U14","U16","U18"];
    private static readonly TimeZoneInfo Cyprus=TimeZoneInfo.FindSystemTimeZoneById("Asia/Nicosia");

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record CalendarDecision(string? Scope,int? ExpectedRevision,string? Mode,
        string? NotBeforeLocal,string? Reason,Guid? RequestId,bool? Confirmed);

    public static IEndpointRouteBuilder MapAdminTrainingSchoolCalendar(this IEndpointRouteBuilder endpoints)
    {
        const string route="/api/admin/hub/school-calendar";
        endpoints.MapGet(route,async (HttpContext context,WebAdminService auth,IWebAdminSecrets secrets,
            WebAdminConnections connections,CancellationToken ct)=>
        {
            var (digest,canEdit)=await VerifyAsync(context,auth,secrets,false,ct);
            return await ExecuteAsync(digest,canEdit,null,null,connections,ct);
        }).RequireAuthorization(WebAdminServices.Policy).WithMetadata(PlayerXAdminAction.Allowed)
          .ExcludeFromDescription().WithName("ReadAdminTrainingSchoolCalendar");
        endpoints.MapPost(route,async (HttpContext context,WebAdminService auth,IWebAdminSecrets secrets,
            WebAdminConnections connections,CancellationToken ct)=>
        {
            var (digest,canEdit)=await VerifyAsync(context,auth,secrets,true,ct);
            var (decision,notBefore)=await ReadDecisionAsync(context.Request,ct);
            return await ExecuteAsync(digest,canEdit,decision,notBefore,connections,ct);
        }).RequireAuthorization(WebAdminServices.Policy).WithMetadata(PlayerXAdminAction.Allowed)
          .ExcludeFromDescription().WithName("SaveAdminTrainingSchoolCalendar");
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

    private static WebAdminException Invalid()=>new(422,"training_school_calendar_invalid","Select a valid age band, date, and reason.");
    private static WebAdminException Denied()=>new(403,"training_school_calendar_denied","The school calendar is outside this account's authority.");
    private static WebAdminException Unavailable()=>new(503,"training_school_calendar_unavailable","The school calendar is temporarily unavailable.");

    private static bool Exact(JsonElement value,params string[] keys)=>
        value.ValueKind==JsonValueKind.Object&&value.EnumerateObject().Count()==keys.Length&&
        value.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(keys);
    private static bool Text(JsonElement value,int min,int max)=>
        value.ValueKind==JsonValueKind.String&&value.GetString() is {} s&&s.Length>=min&&s.Length<=max&&
        s==s.Trim()&&!s.Any(char.IsControl);

    private static async Task<(CalendarDecision Decision,DateTimeOffset? NotBefore)> ReadDecisionAsync(HttpRequest request,CancellationToken ct)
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
            if(!Exact(e,"scope","expected_revision","mode","not_before_local","reason","request_id","confirmed")||
                !Text(e.GetProperty("scope"),1,3)||!Scopes.Contains(e.GetProperty("scope").GetString())||
                !Text(e.GetProperty("mode"),1,12)||e.GetProperty("mode").GetString() is not ("normal" or "paused" or "not_before")||
                e.GetProperty("expected_revision").ValueKind!=JsonValueKind.Number||
                !e.GetProperty("expected_revision").TryGetInt32(out var revision)||revision is <0 or >2147483645||
                !Text(e.GetProperty("reason"),8,250)||e.GetProperty("request_id").ValueKind!=JsonValueKind.String||
                !e.GetProperty("request_id").TryGetGuid(out var requestId)||requestId==Guid.Empty||
                e.GetProperty("confirmed").ValueKind!=JsonValueKind.True)throw Invalid();
            var mode=e.GetProperty("mode").GetString();
            var field=e.GetProperty("not_before_local");
            DateTimeOffset? notBefore=null;string? local=null;
            if(mode=="not_before")
            {
                if(!Text(field,16,16)||!DateTime.TryParseExact(field.GetString(),"yyyy-MM-dd'T'HH:mm",
                    CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))throw Invalid();
                date=DateTime.SpecifyKind(date,DateTimeKind.Unspecified);
                if(Cyprus.IsInvalidTime(date)||Cyprus.IsAmbiguousTime(date))throw Invalid();
                notBefore=new DateTimeOffset(date,Cyprus.GetUtcOffset(date)).ToUniversalTime();
                local=field.GetString();
            }
            else if(field.ValueKind!=JsonValueKind.Null)throw Invalid();
            return (new(e.GetProperty("scope").GetString(),revision,mode,local,e.GetProperty("reason").GetString(),requestId,true),notBefore);
        }
        catch(JsonException){throw Invalid();}
        catch(ArgumentException){throw Invalid();}
    }

    private static async Task<IResult> ExecuteAsync(string digest,bool canEdit,CalendarDecision? decision,DateTimeOffset? notBefore,
        WebAdminConnections connections,CancellationToken ct)
    {
        try
        {
            await using var connection=await connections.OpenAsync(ct);
            await using var command=new NpgsqlCommand(
                "SELECT hub.admin_training_school_calendar(@digest,@operation,@scope,@revision,@mode,@not_before,@reason,@request)::text",connection)
                {CommandTimeout=10};
            void Param(string name,NpgsqlDbType type,object? value)=>command.Parameters.Add(name,type).Value=value??DBNull.Value;
            Param("digest",NpgsqlDbType.Text,digest);
            Param("operation",NpgsqlDbType.Text,decision is null?"read":"save");
            Param("scope",NpgsqlDbType.Text,decision?.Scope);
            Param("revision",NpgsqlDbType.Integer,decision?.ExpectedRevision);
            Param("mode",NpgsqlDbType.Text,decision?.Mode);
            Param("not_before",NpgsqlDbType.TimestampTz,notBefore);
            Param("reason",NpgsqlDbType.Text,decision?.Reason);
            Param("request",NpgsqlDbType.Uuid,decision?.RequestId);
            var raw=await command.ExecuteScalarAsync(ct) as string;
            if(string.IsNullOrEmpty(raw)||raw.Length>16384)throw Unavailable();
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=4});
            var e=doc.RootElement;
            if(!Exact(e,"organization_id","can_edit","evaluated_at","rules")||
                e.GetProperty("organization_id").ValueKind!=JsonValueKind.String||
                e.GetProperty("organization_id").GetString()!="lefteria_fc_academy"||
                e.GetProperty("can_edit").ValueKind is not (JsonValueKind.True or JsonValueKind.False)||
                e.GetProperty("can_edit").GetBoolean()!=canEdit||
                e.GetProperty("evaluated_at").ValueKind!=JsonValueKind.String||
                !e.GetProperty("evaluated_at").TryGetDateTimeOffset(out var evaluatedAt)||
                e.GetProperty("rules").ValueKind!=JsonValueKind.Array||e.GetProperty("rules").GetArrayLength()!=Scopes.Length)
                throw Unavailable();
            var rules=new List<object>();var index=0;
            foreach(var r in e.GetProperty("rules").EnumerateArray())
            {
                if(!Exact(r,"scope","revision","mode","not_before","reason","changed_at")||
                    r.GetProperty("scope").ValueKind!=JsonValueKind.String||
                    r.GetProperty("scope").GetString()!=Scopes[index++]||
                    r.GetProperty("revision").ValueKind!=JsonValueKind.Number||
                    !r.GetProperty("revision").TryGetInt32(out var revision)||revision is <0 or >2147483646||
                    r.GetProperty("mode").ValueKind!=JsonValueKind.String||
                    r.GetProperty("mode").GetString() is not ("normal" or "paused" or "not_before"))throw Unavailable();
                var mode=r.GetProperty("mode").GetString();
                var reason=r.GetProperty("reason");
                if((revision==0||!canEdit)?reason.ValueKind!=JsonValueKind.Null:!Text(reason,8,250))throw Unavailable();
                DateTimeOffset? release=null,changed=null;
                var time=r.GetProperty("not_before");
                if(mode=="not_before")
                {
                    if(time.ValueKind!=JsonValueKind.String||!time.TryGetDateTimeOffset(out var value))throw Unavailable();
                    release=value.ToUniversalTime();
                }
                else if(time.ValueKind!=JsonValueKind.Null)throw Unavailable();
                time=r.GetProperty("changed_at");
                if(revision>0)
                {
                    if(time.ValueKind!=JsonValueKind.String||!time.TryGetDateTimeOffset(out var value))throw Unavailable();
                    changed=value.ToUniversalTime();
                }
                else if(time.ValueKind!=JsonValueKind.Null||mode!="normal")throw Unavailable();
                if(decision is not null&&r.GetProperty("scope").GetString()==decision.Scope&&revision<=decision.ExpectedRevision)
                    throw Unavailable();
                rules.Add(new {scope=r.GetProperty("scope").GetString(),revision,mode,not_before=release,
                    not_before_local=release is {} instant?TimeZoneInfo.ConvertTime(instant,Cyprus).ToString("yyyy-MM-dd'T'HH:mm",CultureInfo.InvariantCulture):null,
                    reason=reason.ValueKind==JsonValueKind.String?reason.GetString():null,changed_at=changed});
            }
            return Results.Json(new {organization_id="lefteria_fc_academy",can_edit=canEdit,evaluated_at=evaluatedAt.ToUniversalTime(),rules});
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw Denied();}
        catch(PostgresException e)when(e.SqlState is "23505" or "40001"){
            throw new WebAdminException(409,"training_school_calendar_conflict","The calendar changed. Refresh before saving.");
        }
        catch(PostgresException e)when(e.SqlState=="22023"){throw Invalid();}
        catch(NpgsqlException){throw Unavailable();}
        catch(JsonException){throw Unavailable();}
        catch(InvalidOperationException){throw Unavailable();}
    }
}
