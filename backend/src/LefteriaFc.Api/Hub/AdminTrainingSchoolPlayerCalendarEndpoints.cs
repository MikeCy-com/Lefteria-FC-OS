using System.Globalization;
using System.Text.Json;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.AspNetCore.Http.Features;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class AdminTrainingSchoolPlayerCalendarEndpoints
{
    private static readonly TimeZoneInfo Cyprus=TimeZoneInfo.FindSystemTimeZoneById("Asia/Nicosia");
    private sealed record Decision(string PlayerId,int ExpectedRevision,string Mode,
        DateTimeOffset? NotBefore,string Reason,Guid RequestId);

    public static IEndpointRouteBuilder MapAdminTrainingSchoolPlayerCalendar(this IEndpointRouteBuilder endpoints)
    {
        const string route="/api/admin/hub/players/{playerId}/school-calendar";
        endpoints.MapGet(route,async (string playerId,HttpContext context,WebAdminService auth,IWebAdminSecrets secrets,
            WebAdminConnections connections,CancellationToken ct)=>
        {
            var digest=await VerifyAsync(context,auth,secrets,false,ct);
            if(!PlayerId(playerId)||context.Request.QueryString.HasValue||context.Request.ContentLength is >0||
                context.Request.Headers.ContainsKey("Transfer-Encoding")||
                context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody==true)throw Invalid();
            return await ExecuteAsync(digest,playerId,null,connections,ct);
        }).RequireAuthorization(WebAdminServices.Policy).ExcludeFromDescription().WithName("ReadAdminTrainingSchoolPlayerCalendar");
        endpoints.MapPost(route,async (string playerId,HttpContext context,WebAdminService auth,IWebAdminSecrets secrets,
            WebAdminConnections connections,CancellationToken ct)=>
        {
            var digest=await VerifyAsync(context,auth,secrets,true,ct);
            if(!PlayerId(playerId)||context.Request.QueryString.HasValue)throw Invalid();
            var decision=await ReadDecisionAsync(context.Request,playerId,ct);
            return await ExecuteAsync(digest,decision.PlayerId,decision,connections,ct);
        }).RequireAuthorization(WebAdminServices.Policy).ExcludeFromDescription().WithName("SaveAdminTrainingSchoolPlayerCalendar");
        return endpoints;
    }

    private static async Task<string> VerifyAsync(HttpContext context,WebAdminService auth,
        IWebAdminSecrets secrets,bool write,CancellationToken ct)
    {
        context.Response.Headers.CacheControl="private, no-store";
        context.Response.Headers.Pragma="no-cache";
        var cookie=context.Request.Cookies[WebAdminServices.CookieName];
        if(cookie is null||!secrets.IsToken(cookie))throw new WebAdminException(401,"not_authenticated","Sign in again.");
        var session=await auth.CurrentAsync(cookie,ct);
        if(session is null)throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(session.User.Role!="super_admin"||!AdminPermissions.Has(session.User.Role,write?"academy:write":"academy:read")||
            !session.User.Organizations.Any(o=>o.Id=="lefteria_fc_academy"))throw Denied();
        return secrets.TokenDigest(cookie);
    }

    private static WebAdminException Invalid()=>new(422,"training_school_player_calendar_invalid","Select a valid player, date, and confirmed reason.");
    private static WebAdminException Denied()=>new(403,"training_school_player_calendar_denied","The player school calendar is outside this account's authority.");
    private static WebAdminException Unavailable()=>new(503,"training_school_player_calendar_unavailable","The player school calendar is temporarily unavailable.");
    private static bool PlayerId(string? value)=>value is {Length:>0 and <=128}&&value==value.Trim()&&!value.Any(char.IsControl);
    private static bool Exact(JsonElement value,params string[] keys)=>
        value.ValueKind==JsonValueKind.Object&&value.EnumerateObject().Count()==keys.Length&&
        value.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(keys);
    private static bool Text(JsonElement value,int min,int max)=>
        value.ValueKind==JsonValueKind.String&&value.GetString() is {} s&&s.Length>=min&&s.Length<=max&&
        s==s.Trim()&&!s.Any(char.IsControl);

    private static async Task<Decision> ReadDecisionAsync(HttpRequest request,string playerId,CancellationToken ct)
    {
        const int limit=2048;
        if(!request.HasJsonContentType()||request.ContentLength is >limit)throw Invalid();
        var buffer=new byte[limit+1];var total=0;
        while(total<buffer.Length)
        {
            var read=await request.Body.ReadAsync(buffer.AsMemory(total),ct);
            if(read==0)break;
            total+=read;
        }
        if(total==0||total>limit)throw Invalid();
        try
        {
            using var doc=JsonDocument.Parse(buffer.AsMemory(0,total),new JsonDocumentOptions{MaxDepth=3});
            var value=doc.RootElement;
            if(!Exact(value,"expected_revision","mode","not_before_local","reason","request_id","confirmed")||
                value.GetProperty("expected_revision").ValueKind!=JsonValueKind.Number||
                !value.GetProperty("expected_revision").TryGetInt32(out var revision)||revision is <0 or >2147483645||
                value.GetProperty("mode").ValueKind!=JsonValueKind.String||
                value.GetProperty("mode").GetString() is not ("normal" or "paused" or "not_before")||
                !Text(value.GetProperty("reason"),8,250)||value.GetProperty("request_id").ValueKind!=JsonValueKind.String||
                !value.GetProperty("request_id").TryGetGuid(out var requestId)||requestId==Guid.Empty||
                value.GetProperty("confirmed").ValueKind!=JsonValueKind.True)throw Invalid();
            var mode=value.GetProperty("mode").GetString()!;
            var field=value.GetProperty("not_before_local");DateTimeOffset? notBefore=null;
            if(mode=="not_before")
            {
                if(!Text(field,16,16)||!DateTime.TryParseExact(field.GetString(),"yyyy-MM-dd'T'HH:mm",
                    CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))throw Invalid();
                date=DateTime.SpecifyKind(date,DateTimeKind.Unspecified);
                if(Cyprus.IsInvalidTime(date)||Cyprus.IsAmbiguousTime(date))throw Invalid();
                notBefore=new DateTimeOffset(date,Cyprus.GetUtcOffset(date)).ToUniversalTime();
            }
            else if(field.ValueKind!=JsonValueKind.Null)throw Invalid();
            return new(playerId,revision,mode,notBefore,
                value.GetProperty("reason").GetString()!,requestId);
        }
        catch(JsonException){throw Invalid();}
        catch(ArgumentException){throw Invalid();}
    }

    private static async Task<IResult> ExecuteAsync(string digest,string playerId,Decision? decision,
        WebAdminConnections connections,CancellationToken ct)
    {
        try
        {
            await using var connection=await connections.OpenAsync(ct);
            await using var command=new NpgsqlCommand(
                "SELECT hub.admin_training_school_player_calendar(@digest,@operation,@player,@expected,@mode,@not_before,@reason,@request)::text",connection)
                {CommandTimeout=10};
            void Param(string name,NpgsqlDbType type,object? value)=>command.Parameters.Add(name,type).Value=value??DBNull.Value;
            Param("digest",NpgsqlDbType.Text,digest);Param("operation",NpgsqlDbType.Text,decision is null?"read":"save");
            Param("player",NpgsqlDbType.Text,playerId);Param("expected",NpgsqlDbType.Integer,decision?.ExpectedRevision);
            Param("mode",NpgsqlDbType.Text,decision?.Mode);Param("not_before",NpgsqlDbType.TimestampTz,decision?.NotBefore);
            Param("reason",NpgsqlDbType.Text,decision?.Reason);Param("request",NpgsqlDbType.Uuid,decision?.RequestId);
            var raw=await command.ExecuteScalarAsync(ct) as string;
            if(string.IsNullOrEmpty(raw)||raw.Length>8192)throw Unavailable();
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=4});
            var value=doc.RootElement;
            if(!Exact(value,"organization_id","can_edit","evaluated_at","rule")||
                value.GetProperty("organization_id").ValueKind!=JsonValueKind.String||
                value.GetProperty("organization_id").GetString()!="lefteria_fc_academy"||
                value.GetProperty("can_edit").ValueKind!=JsonValueKind.True||
                value.GetProperty("evaluated_at").ValueKind!=JsonValueKind.String||
                !value.GetProperty("evaluated_at").TryGetDateTimeOffset(out var evaluatedAt))throw Unavailable();
            var rule=value.GetProperty("rule");
            if(!Exact(rule,"player_id","revision","mode","not_before","reason","changed_at")||
                rule.GetProperty("player_id").ValueKind!=JsonValueKind.String||rule.GetProperty("player_id").GetString()!=playerId||
                rule.GetProperty("revision").ValueKind!=JsonValueKind.Number||
                !rule.GetProperty("revision").TryGetInt32(out var revision)||revision is <0 or >2147483646||
                rule.GetProperty("mode").ValueKind!=JsonValueKind.String||
                rule.GetProperty("mode").GetString() is not ("normal" or "paused" or "not_before"))throw Unavailable();
            var mode=rule.GetProperty("mode").GetString();var reason=rule.GetProperty("reason");
            DateTimeOffset? release=null,changed=null;
            var date=rule.GetProperty("not_before");
            if(mode=="not_before")
            {
                // A saved rule remains valid after its restriction has elapsed.
                if(date.ValueKind!=JsonValueKind.String||!date.TryGetDateTimeOffset(out var releaseInstant))throw Unavailable();
                release=releaseInstant.ToUniversalTime();
            }
            else if(date.ValueKind!=JsonValueKind.Null)throw Unavailable();
            date=rule.GetProperty("changed_at");
            if(revision==0)
            {
                if(mode!="normal"||reason.ValueKind!=JsonValueKind.Null||date.ValueKind!=JsonValueKind.Null)throw Unavailable();
            }
            else
            {
                if(!Text(reason,8,250)||date.ValueKind!=JsonValueKind.String||
                    !date.TryGetDateTimeOffset(out var changedInstant)||changedInstant>evaluatedAt)throw Unavailable();
                changed=changedInstant.ToUniversalTime();
            }
            if(decision is not null&&revision<=decision.ExpectedRevision)throw Unavailable();
            return Results.Json(new{organization_id="lefteria_fc_academy",can_edit=true,evaluated_at=evaluatedAt.ToUniversalTime(),
                rule=new{player_id=playerId,revision,mode,not_before=release,
                    not_before_local=release is {} savedInstant?TimeZoneInfo.ConvertTime(savedInstant,Cyprus).ToString("yyyy-MM-dd'T'HH:mm",CultureInfo.InvariantCulture):null,
                    reason=reason.ValueKind==JsonValueKind.String?reason.GetString():null,changed_at=changed}});
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw Denied();}
        catch(PostgresException e)when(e.SqlState is "23505" or "40001"){
            throw new WebAdminException(409,"training_school_player_calendar_conflict","The player calendar changed. Refresh before saving.");
        }
        catch(PostgresException e)when(e.SqlState=="22023"){throw Invalid();}
        catch(NpgsqlException){throw Unavailable();}
        catch(JsonException){throw Unavailable();}
        catch(InvalidOperationException){throw Unavailable();}
    }
}
