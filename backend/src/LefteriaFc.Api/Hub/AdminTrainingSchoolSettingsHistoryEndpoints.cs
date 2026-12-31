using System.Globalization;
using System.Text.Json;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class AdminTrainingSchoolSettingsHistoryEndpoints
{
    private const int MaximumRevision=2147483646;
    private const int PageSize=25;
    private static readonly string[] Kinds=["calendar","cadence","assessment"];
    private static readonly string[] Scopes=["all","U6","U8","U10","U12","U14","U16","U18"];
    private sealed record Selection(string Kind,string Scope,int? BeforeRevision);

    public static IEndpointRouteBuilder MapAdminTrainingSchoolSettingsHistory(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/admin/hub/school-settings-history",async (HttpContext context,WebAdminService auth,
            IWebAdminSecrets secrets,WebAdminConnections connections,CancellationToken ct)=>
        {
            context.Response.Headers.CacheControl="private, no-store";
            context.Response.Headers.Pragma="no-cache";
            var cookie=context.Request.Cookies[WebAdminServices.CookieName];
            if(cookie is null||!secrets.IsToken(cookie))throw new WebAdminException(401,"not_authenticated","Sign in again.");
            var session=await auth.CurrentAsync(cookie,ct);
            if(session is null)throw new WebAdminException(401,"not_authenticated","Sign in again.");
            var role=session.User.Role;
            if(!AdminPermissions.CanAccessSchoolSettings(role)||
                !session.User.Organizations.Any(o=>o.Id=="lefteria_fc_academy"))throw Denied();
            return await ExecuteAsync(secrets.TokenDigest(cookie),AdminPermissions.CanAccessSchoolSettings(role, write: true),ReadSelection(context.Request),connections,ct);
        }).RequireAuthorization(WebAdminServices.Policy).WithMetadata(PlayerXAdminAction.Allowed)
          .ExcludeFromDescription().WithName("ReadAdminTrainingSchoolSettingsHistory");
        return endpoints;
    }

    private static WebAdminException Invalid()=>new(422,"training_school_history_invalid","Select a valid settings family, scope, and history page.");
    private static WebAdminException Denied()=>new(403,"training_school_history_denied","School settings history is outside this account's authority.");
    private static WebAdminException Unavailable()=>new(503,"training_school_history_unavailable","School settings history is temporarily unavailable.");
    private static bool Exact(JsonElement e,params string[] keys)=>
        e.ValueKind==JsonValueKind.Object&&e.EnumerateObject().Count()==keys.Length&&
        e.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(keys);
    private static bool Text(JsonElement value,int min,int max)=>
        value.ValueKind==JsonValueKind.String&&value.GetString() is {} s&&s.Length>=min&&s.Length<=max&&
        s==s.Trim()&&!s.Any(char.IsControl);
    private static int Integer(JsonElement value,int min,int max)
    {
        if(value.ValueKind!=JsonValueKind.Number||!value.TryGetInt32(out var result)||result<min||result>max)throw Unavailable();
        return result;
    }

    private static Selection ReadSelection(HttpRequest request)
    {
        var query=request.Query;
        if(query.Count is <2 or >3||query.Keys.Any(k=>k is not ("kind" or "scope" or "before_revision"))||
            !query.TryGetValue("kind",out var kind)||kind.Count!=1||!Kinds.Contains(kind[0])||
            !query.TryGetValue("scope",out var scope)||scope.Count!=1||!Scopes.Contains(scope[0]))throw Invalid();
        int? before=null;
        if(query.TryGetValue("before_revision",out var cursor))
        {
            if(cursor.Count!=1||cursor[0] is not {} text||text.Length is <1 or >10||text[0]=='0'||
                text.Any(c=>c<'0'||c>'9')||!int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out var number)||
                number is <1 or >MaximumRevision)throw Invalid();
            before=number;
        }
        return new(kind[0]!,scope[0]!,before);
    }

    private static JsonElement InitialValues(string kind)=>kind switch
    {
        "calendar"=>JsonSerializer.SerializeToElement(new{mode="normal",not_before=(DateTimeOffset?)null}),
        "cadence"=>JsonSerializer.SerializeToElement(new{next_days=7,practice_hours=48}),
        _=>JsonSerializer.SerializeToElement(new{quiz_hours=96})
    };

    private static JsonElement Values(string kind,JsonElement value)
    {
        if(kind=="calendar")
        {
            if(!Exact(value,"mode","not_before")||value.GetProperty("mode").ValueKind!=JsonValueKind.String||
                value.GetProperty("mode").GetString() is not ("normal" or "paused" or "not_before"))throw Unavailable();
            var mode=value.GetProperty("mode").GetString();
            var raw=value.GetProperty("not_before");DateTimeOffset? instant=null;
            if(mode=="not_before")
            {
                // This is historical evidence; a previously saved date may be in the past.
                if(raw.ValueKind!=JsonValueKind.String||!raw.TryGetDateTimeOffset(out var parsed))throw Unavailable();
                instant=parsed.ToUniversalTime();
            }
            else if(raw.ValueKind!=JsonValueKind.Null)throw Unavailable();
            return JsonSerializer.SerializeToElement(new{mode,not_before=instant});
        }
        if(kind=="cadence")
        {
            if(!Exact(value,"next_days","practice_hours"))throw Unavailable();
            return JsonSerializer.SerializeToElement(new{next_days=Integer(value.GetProperty("next_days"),7,28),
                practice_hours=Integer(value.GetProperty("practice_hours"),48,168)});
        }
        if(!Exact(value,"quiz_hours"))throw Unavailable();
        return JsonSerializer.SerializeToElement(new{quiz_hours=Integer(value.GetProperty("quiz_hours"),96,672)});
    }

    private static async Task<IResult> ExecuteAsync(string digest,bool canViewReasons,Selection selection,
        WebAdminConnections connections,CancellationToken ct)
    {
        try
        {
            await using var connection=await connections.OpenAsync(ct);
            await using var command=new NpgsqlCommand(
                "SELECT hub.admin_training_school_settings_history(@digest,@kind,@scope,@before)::text",connection)
                {CommandTimeout=10};
            command.Parameters.Add("digest",NpgsqlDbType.Text).Value=digest;
            command.Parameters.Add("kind",NpgsqlDbType.Text).Value=selection.Kind;
            command.Parameters.Add("scope",NpgsqlDbType.Text).Value=selection.Scope;
            command.Parameters.Add("before",NpgsqlDbType.Integer).Value=(object?)selection.BeforeRevision??DBNull.Value;
            var raw=await command.ExecuteScalarAsync(ct) as string;
            if(string.IsNullOrEmpty(raw)||raw.Length>65536)throw Unavailable();
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=6});
            var e=doc.RootElement;
            if(!Exact(e,"organization_id","can_view_reasons","kind","scope","latest_revision","initial_values","next_before_revision","entries")||
                e.GetProperty("organization_id").ValueKind!=JsonValueKind.String||
                e.GetProperty("organization_id").GetString()!="lefteria_fc_academy"||
                e.GetProperty("can_view_reasons").ValueKind is not (JsonValueKind.True or JsonValueKind.False)||
                e.GetProperty("can_view_reasons").GetBoolean()!=canViewReasons||
                e.GetProperty("kind").ValueKind!=JsonValueKind.String||e.GetProperty("kind").GetString()!=selection.Kind||
                e.GetProperty("scope").ValueKind!=JsonValueKind.String||e.GetProperty("scope").GetString()!=selection.Scope||
                e.GetProperty("entries").ValueKind!=JsonValueKind.Array)throw Unavailable();
            var latest=Integer(e.GetProperty("latest_revision"),0,MaximumRevision);
            var initial=Values(selection.Kind,e.GetProperty("initial_values"));
            if(!JsonElement.DeepEquals(initial,InitialValues(selection.Kind)))throw Unavailable();
            var first=Math.Min(latest,selection.BeforeRevision is {} before?before-1:latest);
            var expectedCount=Math.Min(PageSize,first);
            if(e.GetProperty("entries").GetArrayLength()!=expectedCount)throw Unavailable();
            var entries=new List<object>();var expected=first;JsonElement? newerBefore=null;
            foreach(var row in e.GetProperty("entries").EnumerateArray())
            {
                if(!Exact(row,"revision","recorded_at","reason","before","after")||
                    Integer(row.GetProperty("revision"),1,MaximumRevision)!=expected||
                    row.GetProperty("recorded_at").ValueKind!=JsonValueKind.String||
                    !row.GetProperty("recorded_at").TryGetDateTimeOffset(out var recorded))throw Unavailable();
                var reason=row.GetProperty("reason");
                if(canViewReasons?!Text(reason,8,250):reason.ValueKind!=JsonValueKind.Null)throw Unavailable();
                var prior=Values(selection.Kind,row.GetProperty("before"));
                var after=Values(selection.Kind,row.GetProperty("after"));
                if(expected==1&&!JsonElement.DeepEquals(prior,initial)||
                    newerBefore is {} newer&&!JsonElement.DeepEquals(newer,after))throw Unavailable();
                entries.Add(new{revision=expected,recorded_at=recorded.ToUniversalTime(),
                    reason=canViewReasons?reason.GetString():null,before=prior,after});
                newerBefore=prior;expected--;
            }
            var next=expectedCount>0&&expected>0?expected+1:(int?)null;
            var cursor=e.GetProperty("next_before_revision");
            if(next is {} nextRevision?Integer(cursor,2,MaximumRevision)!=nextRevision:cursor.ValueKind!=JsonValueKind.Null)
                throw Unavailable();
            return Results.Json(new{organization_id="lefteria_fc_academy",can_view_reasons=canViewReasons,
                kind=selection.Kind,scope=selection.Scope,latest_revision=latest,initial_values=initial,
                next_before_revision=next,entries});
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw Denied();}
        catch(PostgresException e)when(e.SqlState=="22023"){throw Invalid();}
        catch(NpgsqlException){throw Unavailable();}
        catch(JsonException){throw Unavailable();}
        catch(InvalidOperationException){throw Unavailable();}
    }
}
