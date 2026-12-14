using System.Text.Json;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.AspNetCore.Http.Features;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class AdminPlayerTrainingUnitTimingEndpoints
{
    private const string Owner="lefteria_fc_academy";
    private const int MaximumRevision=2147483646;

    public static IEndpointRouteBuilder MapAdminPlayerTrainingUnitTiming(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/admin/hub/players/{playerId}/training-unit-timing",async (string playerId,HttpContext context,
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
                context.Request.Query.Count!=0||context.Request.ContentLength is >0||
                context.Request.Headers.ContainsKey("Transfer-Encoding")||
                context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody==true)throw Invalid();
            if(configuration["TrainingHub:Player360ProgressEnabled"]!="true"||
                configuration["TrainingHub:EducationalAchievementsEnabled"]!="true"||
                configuration["TrainingHub:DeliveryEnabled"]!="true"||configuration["TrainingHub:EnrollmentEnabled"]!="true")
                throw new WebAdminException(503,"training_unit_timing_disabled","Recorded learning timing is not enabled.");
            return await ExecuteAsync(secrets.TokenDigest(cookie),playerId,connections,ct);
        }).RequireAuthorization(WebAdminServices.Policy).ExcludeFromDescription().WithName("ReadAdminPlayerTrainingUnitTiming");
        return endpoints;
    }

    private static WebAdminException Denied()=>new(403,"training_unit_timing_denied","Recorded learning timing is outside this account's authority.");
    private static WebAdminException Invalid()=>new(422,"training_unit_timing_invalid","Select a valid player without query parameters or a request body.");
    private static WebAdminException Unavailable()=>new(503,"training_unit_timing_unavailable","Recorded learning timing is temporarily unavailable.");
    private static bool Exact(JsonElement value,params string[] keys)=>
        value.ValueKind==JsonValueKind.Object&&value.EnumerateObject().Count()==keys.Length&&
        value.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(keys);
    private static int Integer(JsonElement value,int min,int max)
    {
        if(value.ValueKind!=JsonValueKind.Number||!value.TryGetInt32(out var result)||result<min||result>max)throw Unavailable();
        return result;
    }
    private static DateTimeOffset Instant(JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.String||!value.TryGetDateTimeOffset(out var instant))throw Unavailable();
        return instant.ToUniversalTime();
    }
    private static bool Flag(JsonElement value)
    {
        if(value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))throw Unavailable();
        return value.GetBoolean();
    }
    private static string? PinBand(JsonElement value,int allRevision,int bandRevision,bool baselineHours)
    {
        if(value.ValueKind==JsonValueKind.Null)
        {
            if(!baselineHours||allRevision!=0||bandRevision!=0)throw Unavailable();
            return null;
        }
        if(value.ValueKind!=JsonValueKind.String||value.GetString() is not ("U6" or "U8" or "U10" or "U12" or "U14" or "U16" or "U18")||
            allRevision==0&&bandRevision==0)throw Unavailable();
        return value.GetString();
    }

    private static object RecordedUnit(JsonElement value,DateTimeOffset evaluated)
    {
        if(!Exact(value,"unit_number","released_at","lesson_completed","assessment_completed","practice_at","quiz_at","next_at","cadence","assessment"))
            throw Unavailable();
        var number=Integer(value.GetProperty("unit_number"),1,520);
        var released=Instant(value.GetProperty("released_at"));
        var lesson=Flag(value.GetProperty("lesson_completed"));var assessed=Flag(value.GetProperty("assessment_completed"));
        var practice=Instant(value.GetProperty("practice_at"));var quiz=Instant(value.GetProperty("quiz_at"));var next=Instant(value.GetProperty("next_at"));
        var cadence=value.GetProperty("cadence");var assessment=value.GetProperty("assessment");
        if(!Exact(cadence,"next_hours","practice_hours","band","all_revision","band_revision")||
            !Exact(assessment,"quiz_hours","band","all_revision","band_revision"))throw Unavailable();
        var nextHours=Integer(cadence.GetProperty("next_hours"),168,672);
        var practiceHours=Integer(cadence.GetProperty("practice_hours"),48,168);
        var cadenceAll=Integer(cadence.GetProperty("all_revision"),0,MaximumRevision);
        var cadenceBandRevision=Integer(cadence.GetProperty("band_revision"),0,MaximumRevision);
        if(nextHours%24!=0)throw Unavailable();
        var cadenceBand=PinBand(cadence.GetProperty("band"),cadenceAll,cadenceBandRevision,nextHours==168&&practiceHours==48);
        var quizHours=Integer(assessment.GetProperty("quiz_hours"),96,672);
        var assessmentAll=Integer(assessment.GetProperty("all_revision"),0,MaximumRevision);
        var assessmentBandRevision=Integer(assessment.GetProperty("band_revision"),0,MaximumRevision);
        var assessmentBand=PinBand(assessment.GetProperty("band"),assessmentAll,assessmentBandRevision,quizHours==96);
        // These are independent recorded minimums, not an ordered schedule or
        // current availability. The DB clock validates completion evidence.
        if(released>evaluated||assessed&&(!lesson||quiz>evaluated)||
            practice!=released.AddHours(practiceHours)||quiz!=released.AddHours(quizHours)||next!=released.AddHours(nextHours))
            throw Unavailable();
        return new{unit_number=number,released_at=released,lesson_completed=lesson,assessment_completed=assessed,
            practice_at=practice,quiz_at=quiz,next_at=next,
            cadence=new{next_hours=nextHours,practice_hours=practiceHours,band=cadenceBand,all_revision=cadenceAll,band_revision=cadenceBandRevision},
            assessment=new{quiz_hours=quizHours,band=assessmentBand,all_revision=assessmentAll,band_revision=assessmentBandRevision}};
    }

    private static async Task<IResult> ExecuteAsync(string digest,string playerId,WebAdminConnections connections,CancellationToken ct)
    {
        try
        {
            await using var connection=await connections.OpenAsync(ct);
            await using var command=new NpgsqlCommand("SELECT hub.read_admin_player_training_unit_timing(@digest,@owner,@player)::text",connection)
                {CommandTimeout=10};
            command.Parameters.Add("digest",NpgsqlDbType.Text).Value=digest;
            command.Parameters.Add("owner",NpgsqlDbType.Text).Value=Owner;
            command.Parameters.Add("player",NpgsqlDbType.Text).Value=playerId;
            var raw=await command.ExecuteScalarAsync(ct) as string;
            if(string.IsNullOrEmpty(raw)||raw.Length>8192)throw Unavailable();
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=6});
            var value=doc.RootElement;
            if(!Exact(value,"organization_id","player_id","evaluated_at","status","unit")||
                value.GetProperty("organization_id").ValueKind!=JsonValueKind.String||value.GetProperty("organization_id").GetString()!=Owner||
                value.GetProperty("player_id").ValueKind!=JsonValueKind.String||value.GetProperty("player_id").GetString()!=playerId||
                value.GetProperty("status").ValueKind!=JsonValueKind.String||
                value.GetProperty("status").GetString() is not ("not_enrolled" or "not_assigned" or "recorded"))throw Unavailable();
            var evaluated=Instant(value.GetProperty("evaluated_at"));var status=value.GetProperty("status").GetString();
            object? unit=null;
            if(status=="recorded")unit=RecordedUnit(value.GetProperty("unit"),evaluated);
            else if(value.GetProperty("unit").ValueKind!=JsonValueKind.Null)throw Unavailable();
            return Results.Json(new{organization_id=Owner,player_id=playerId,evaluated_at=evaluated,status,unit});
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw Denied();}
        catch(PostgresException e)when(e.SqlState=="22023"){throw Invalid();}
        catch(NpgsqlException){throw Unavailable();}
        catch(JsonException){throw Unavailable();}
        catch(InvalidOperationException){throw Unavailable();}
        catch(ArgumentOutOfRangeException){throw Unavailable();}
    }
}
