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

public static class AdminTrainingSchoolGroupCalendarHistoryEndpoints
{
    private const int MaximumRevision=2147483646;
    private const int PageSize=25;
    private sealed record Selection(string GroupId,int? BeforeRevision);

    public static IEndpointRouteBuilder MapAdminTrainingSchoolGroupCalendarHistory(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/admin/hub/school-group-calendar-history",async (HttpContext context,WebAdminService auth,
            IWebAdminSecrets secrets,WebAdminConnections connections,CancellationToken ct)=>
        {
            context.Response.Headers.CacheControl="private, no-store";
            context.Response.Headers.Pragma="no-cache";
            var cookie=context.Request.Cookies[WebAdminServices.CookieName];
            if(cookie is null||!secrets.IsToken(cookie))throw new WebAdminException(401,"not_authenticated","Sign in again.");
            var session=await auth.CurrentAsync(cookie,ct);
            if(session is null)throw new WebAdminException(401,"not_authenticated","Sign in again.");
            if(session.User.Role!="super_admin"||!AdminPermissions.Has(session.User.Role,"academy:read")||
                !session.User.Organizations.Any(o=>o.Id=="lefteria_fc_academy"))throw Denied();
            if(context.Request.ContentLength is >0||context.Request.Headers.ContainsKey("Transfer-Encoding")||
                context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody==true)throw Invalid();
            return await ExecuteAsync(secrets.TokenDigest(cookie),ReadSelection(context.Request),connections,ct);
        }).RequireAuthorization(WebAdminServices.Policy).ExcludeFromDescription().WithName("ReadAdminTrainingSchoolGroupCalendarHistory");
        return endpoints;
    }

    private static WebAdminException Invalid()=>new(422,"training_school_group_history_invalid","Select a valid group and history page without a request body.");
    private static WebAdminException Denied()=>new(403,"training_school_group_history_denied","Group calendar history is outside this account's authority.");
    private static WebAdminException Unavailable()=>new(503,"training_school_group_history_unavailable","Group calendar history is temporarily unavailable.");
    private static bool Exact(JsonElement value,params string[] keys)=>
        value.ValueKind==JsonValueKind.Object&&value.EnumerateObject().Count()==keys.Length&&
        value.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(keys);
    private static bool Text(JsonElement value,int min,int max)=>
        value.ValueKind==JsonValueKind.String&&value.GetString() is {} s&&s.Length>=min&&s.Length<=max&&
        s==s.Trim()&&!s.Any(char.IsControl);
    private static bool GroupId(string? value)=>value is {Length:>0 and <=128}&&value==value.Trim()&&!value.Any(char.IsControl);
    private static int Integer(JsonElement value,int min,int max)
    {
        if(value.ValueKind!=JsonValueKind.Number||!value.TryGetInt32(out var result)||result<min||result>max)throw Unavailable();
        return result;
    }

    private static Selection ReadSelection(HttpRequest request)
    {
        var query=request.Query;
        if(query.Count is <1 or >2||query.Keys.Any(k=>k is not ("group_id" or "before_revision"))||
            !query.TryGetValue("group_id",out var group)||group.Count!=1||!GroupId(group[0]))throw Invalid();
        int? before=null;
        if(query.TryGetValue("before_revision",out var cursor))
        {
            if(cursor.Count!=1||cursor[0] is not {} text||text.Length is <1 or >10||text[0]=='0'||
                text.Any(c=>c<'0'||c>'9')||!int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out var number)||
                number is <1 or >MaximumRevision)throw Invalid();
            before=number;
        }
        return new(group[0]!,before);
    }

    private static JsonElement InitialValues()=>JsonSerializer.SerializeToElement(new{mode="normal",not_before=(DateTimeOffset?)null});

    private static JsonElement Values(JsonElement value)
    {
        if(!Exact(value,"mode","not_before")||value.GetProperty("mode").ValueKind!=JsonValueKind.String||
            value.GetProperty("mode").GetString() is not ("normal" or "paused" or "not_before"))throw Unavailable();
        var mode=value.GetProperty("mode").GetString();var raw=value.GetProperty("not_before");DateTimeOffset? instant=null;
        if(mode=="not_before")
        {
            // These are recorded decisions; an elapsed date remains valid evidence.
            if(raw.ValueKind!=JsonValueKind.String||!raw.TryGetDateTimeOffset(out var parsed))throw Unavailable();
            instant=parsed.ToUniversalTime();
        }
        else if(raw.ValueKind!=JsonValueKind.Null)throw Unavailable();
        return JsonSerializer.SerializeToElement(new{mode,not_before=instant});
    }

    private static async Task<IResult> ExecuteAsync(string digest,Selection selection,WebAdminConnections connections,CancellationToken ct)
    {
        try
        {
            await using var connection=await connections.OpenAsync(ct);
            await using var command=new NpgsqlCommand(
                "SELECT hub.admin_training_school_group_calendar_history(@digest,@group,@before)::text",connection)
                {CommandTimeout=10};
            command.Parameters.Add("digest",NpgsqlDbType.Text).Value=digest;
            command.Parameters.Add("group",NpgsqlDbType.Text).Value=selection.GroupId;
            command.Parameters.Add("before",NpgsqlDbType.Integer).Value=(object?)selection.BeforeRevision??DBNull.Value;
            var raw=await command.ExecuteScalarAsync(ct) as string;
            if(string.IsNullOrEmpty(raw)||raw.Length>65536)throw Unavailable();
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=6});
            var value=doc.RootElement;
            if(!Exact(value,"organization_id","can_view_reasons","group_id","latest_revision","initial_values","next_before_revision","entries")||
                value.GetProperty("organization_id").ValueKind!=JsonValueKind.String||
                value.GetProperty("organization_id").GetString()!="lefteria_fc_academy"||
                value.GetProperty("can_view_reasons").ValueKind!=JsonValueKind.True||
                value.GetProperty("group_id").ValueKind!=JsonValueKind.String||value.GetProperty("group_id").GetString()!=selection.GroupId||
                value.GetProperty("entries").ValueKind!=JsonValueKind.Array)throw Unavailable();
            var latest=Integer(value.GetProperty("latest_revision"),0,MaximumRevision);
            var initial=Values(value.GetProperty("initial_values"));
            if(!JsonElement.DeepEquals(initial,InitialValues()))throw Unavailable();
            var first=Math.Min(latest,selection.BeforeRevision is {} before?before-1:latest);
            var count=Math.Min(PageSize,first);
            if(value.GetProperty("entries").GetArrayLength()!=count)throw Unavailable();
            var entries=new List<object>();var expected=first;JsonElement? newerBefore=null;
            foreach(var row in value.GetProperty("entries").EnumerateArray())
            {
                if(!Exact(row,"revision","recorded_at","reason","before","after")||
                    Integer(row.GetProperty("revision"),1,MaximumRevision)!=expected||
                    row.GetProperty("recorded_at").ValueKind!=JsonValueKind.String||
                    !row.GetProperty("recorded_at").TryGetDateTimeOffset(out var recorded)||
                    !Text(row.GetProperty("reason"),8,250))throw Unavailable();
                var prior=Values(row.GetProperty("before"));var after=Values(row.GetProperty("after"));
                if(expected==1&&!JsonElement.DeepEquals(prior,initial)||
                    newerBefore is {} newer&&!JsonElement.DeepEquals(newer,after))throw Unavailable();
                entries.Add(new{revision=expected,recorded_at=recorded.ToUniversalTime(),
                    reason=row.GetProperty("reason").GetString(),before=prior,after});
                newerBefore=prior;expected--;
            }
            var next=count>0&&expected>0?expected+1:(int?)null;
            var cursor=value.GetProperty("next_before_revision");
            if(next is {} nextRevision?Integer(cursor,2,MaximumRevision)!=nextRevision:cursor.ValueKind!=JsonValueKind.Null)throw Unavailable();
            return Results.Json(new{organization_id="lefteria_fc_academy",can_view_reasons=true,group_id=selection.GroupId,
                latest_revision=latest,initial_values=initial,next_before_revision=next,entries});
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw Denied();}
        catch(PostgresException e)when(e.SqlState=="22023"){throw Invalid();}
        catch(NpgsqlException){throw Unavailable();}
        catch(JsonException){throw Unavailable();}
        catch(InvalidOperationException){throw Unavailable();}
    }
}
