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

public static class AdminPlayerTrainingUnitHistoryEndpoints
{
    private const string Owner="lefteria_fc_academy";
    private readonly record struct Cursor(int UnitNumber,int Attempt);

    public static IEndpointRouteBuilder MapAdminPlayerTrainingUnitHistory(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/admin/hub/players/{playerId}/training-unit-history",async (string playerId,HttpContext context,
            WebAdminService auth,IWebAdminSecrets secrets,WebAdminConnections connections,IConfiguration configuration,CancellationToken ct)=>
        {
            context.Response.Headers.CacheControl="private, no-store";
            context.Response.Headers.Pragma="no-cache";
            var cookie=context.Request.Cookies[WebAdminServices.CookieName];
            if(cookie is null||!secrets.IsToken(cookie))throw new WebAdminException(401,"not_authenticated","Sign in again.");
            var session=await auth.CurrentAsync(cookie,ct);
            if(session is null)throw new WebAdminException(401,"not_authenticated","Sign in again.");
            if(session.User.Role!="super_admin"||!AdminPermissions.Has(session.User.Role,"academy:write")||
                !session.User.Organizations.Any(o=>o.Id==Owner))throw Denied();
            if(playerId.Length is <1 or >128||playerId!=playerId.Trim()||playerId.Any(char.IsControl)||
                context.Request.ContentLength is >0||context.Request.Headers.ContainsKey("Transfer-Encoding")||
                context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody==true)throw Invalid();
            var before=ReadCursor(context.Request.Query);
            if(configuration["TrainingHub:Player360ProgressEnabled"]!="true"||
                configuration["TrainingHub:EducationalAchievementsEnabled"]!="true"||
                configuration["TrainingHub:DeliveryEnabled"]!="true"||configuration["TrainingHub:EnrollmentEnabled"]!="true")
                throw new WebAdminException(503,"training_unit_history_disabled","Recorded learning history is not enabled.");
            return await ExecuteAsync(secrets.TokenDigest(cookie),playerId,before,connections,ct);
        }).RequireAuthorization(WebAdminServices.Policy).ExcludeFromDescription().WithName("ReadAdminPlayerTrainingUnitHistory");
        return endpoints;
    }

    private static WebAdminException Denied()=>new(403,"training_unit_history_denied","Recorded learning history is outside this account's authority.");
    private static WebAdminException Invalid()=>new(422,"training_unit_history_invalid","Select a valid player and history page without a request body.");
    private static WebAdminException Unavailable()=>new(503,"training_unit_history_unavailable","Recorded learning history is temporarily unavailable.");

    private static Cursor? ReadCursor(IQueryCollection query)
    {
        if(query.Count==0)return null;
        if(query.Count!=2||query.Keys.Any(k=>k is not ("before_unit_number" or "before_attempt"))||
            !query.TryGetValue("before_unit_number",out var units)||units.Count!=1||
            !query.TryGetValue("before_attempt",out var attempts)||attempts.Count!=1)throw Invalid();
        return new Cursor(CanonicalInteger(units[0],1,520),CanonicalInteger(attempts[0],0,int.MaxValue));
    }
    private static int CanonicalInteger(string? value,int min,int max)
    {
        if(string.IsNullOrEmpty(value)||value.Length>10||value.Length>1&&value[0]=='0'||
            value.Any(c=>c<'0'||c>'9')||!int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out var number)||
            number<min||number>max)throw Invalid();
        return number;
    }
    private static bool Exact(JsonElement value,params string[] keys)=>
        value.ValueKind==JsonValueKind.Object&&value.EnumerateObject().Count()==keys.Length&&
        value.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(keys);
    private static int Integer(JsonElement value,int min,int max)
    {
        if(value.ValueKind!=JsonValueKind.Number||!value.TryGetInt32(out var number)||number<min||number>max)throw Unavailable();
        return number;
    }
    private static DateTimeOffset Instant(JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.String||!value.TryGetDateTimeOffset(out var instant))throw Unavailable();
        return instant.ToUniversalTime();
    }
    private static bool Before(Cursor left,Cursor right)=>left.UnitNumber<right.UnitNumber||
        left.UnitNumber==right.UnitNumber&&left.Attempt<right.Attempt;
    private static Cursor Tuple(JsonElement value)=>new(Integer(value.GetProperty("unit_number"),1,520),
        Integer(value.GetProperty("attempt"),0,int.MaxValue));

    private static object Projection(JsonElement root,string playerId,Cursor? requested)
    {
        if(!Exact(root,"organization_id","player_id","evaluated_at","status","next_before","entries")||
            root.GetProperty("organization_id").ValueKind!=JsonValueKind.String||root.GetProperty("organization_id").GetString()!=Owner||
            root.GetProperty("player_id").ValueKind!=JsonValueKind.String||root.GetProperty("player_id").GetString()!=playerId||
            root.GetProperty("status").ValueKind!=JsonValueKind.String||
            root.GetProperty("status").GetString() is not ("not_enrolled" or "not_assigned" or "recorded")||
            root.GetProperty("entries").ValueKind!=JsonValueKind.Array||root.GetProperty("entries").GetArrayLength()>25)throw Unavailable();
        var evaluated=Instant(root.GetProperty("evaluated_at"));var status=root.GetProperty("status").GetString();
        var entries=new List<object>();Cursor? previous=requested,last=null;
        foreach(var entry in root.GetProperty("entries").EnumerateArray())
        {
            if(!Exact(entry,"unit_number","attempt","released_at","lesson_completed","assessment")||
                entry.GetProperty("lesson_completed").ValueKind is not (JsonValueKind.True or JsonValueKind.False))throw Unavailable();
            var tuple=Tuple(entry);var released=Instant(entry.GetProperty("released_at"));
            if(released>evaluated||previous is { } bound&&!Before(tuple,bound))throw Unavailable();
            var lesson=entry.GetProperty("lesson_completed").GetBoolean();
            var rawAssessment=entry.GetProperty("assessment");object? assessment=null;
            if(rawAssessment.ValueKind!=JsonValueKind.Null)
            {
                if(!lesson||!Exact(rawAssessment,"score","total"))throw Unavailable();
                var score=Integer(rawAssessment.GetProperty("score"),0,20);
                var total=Integer(rawAssessment.GetProperty("total"),3,20);
                if(score>total)throw Unavailable();
                assessment=new{score,total};
            }
            entries.Add(new{unit_number=tuple.UnitNumber,attempt=tuple.Attempt,released_at=released,lesson_completed=lesson,assessment});
            previous=tuple;last=tuple;
        }
        var rawNext=root.GetProperty("next_before");object? next=null;
        if(rawNext.ValueKind!=JsonValueKind.Null)
        {
            if(!Exact(rawNext,"unit_number","attempt")||entries.Count!=25||last is null||Tuple(rawNext)!=last.Value)throw Unavailable();
            next=new{unit_number=last.Value.UnitNumber,attempt=last.Value.Attempt};
        }
        if(status!="recorded"&&(entries.Count!=0||next is not null)||
            status=="recorded"&&requested is null&&entries.Count==0)throw Unavailable();
        return new{organization_id=Owner,player_id=playerId,evaluated_at=evaluated,status,next_before=next,entries};
    }

    private static async Task<IResult> ExecuteAsync(string digest,string playerId,Cursor? before,WebAdminConnections connections,CancellationToken ct)
    {
        try
        {
            await using var connection=await connections.OpenAsync(ct);
            await using var command=new NpgsqlCommand("SELECT hub.read_admin_player_training_unit_history(@digest,@owner,@player,@unit,@attempt)::text",connection)
                {CommandTimeout=10};
            command.Parameters.Add("digest",NpgsqlDbType.Text).Value=digest;
            command.Parameters.Add("owner",NpgsqlDbType.Text).Value=Owner;
            command.Parameters.Add("player",NpgsqlDbType.Text).Value=playerId;
            command.Parameters.Add("unit",NpgsqlDbType.Integer).Value=(object?)before?.UnitNumber??DBNull.Value;
            command.Parameters.Add("attempt",NpgsqlDbType.Integer).Value=(object?)before?.Attempt??DBNull.Value;
            var raw=await command.ExecuteScalarAsync(ct) as string;
            if(string.IsNullOrEmpty(raw)||raw.Length>65536)throw Unavailable();
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=6});
            return Results.Json(Projection(doc.RootElement,playerId,before));
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw Denied();}
        catch(PostgresException e)when(e.SqlState=="22023"){throw Invalid();}
        catch(NpgsqlException){throw Unavailable();}
        catch(JsonException){throw Unavailable();}
        catch(InvalidOperationException){throw Unavailable();}
        catch(ArgumentOutOfRangeException){throw Unavailable();}
    }
}
