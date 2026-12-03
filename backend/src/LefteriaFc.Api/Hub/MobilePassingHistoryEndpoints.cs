using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public sealed class MobilePassingHistoryStore(LefteriaDbContext database,IConfiguration configuration)
{
    public async Task<JsonElement> ExecuteAsync(MobileSession actor,CancellationToken ct)
    {
        MobilePassingGameStore.Authorize(actor,configuration);
        if(configuration["TrainingHub:PassingHistoryEnabled"]!="true")throw MobilePassingGameStore.Unavailable();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command=new NpgsqlCommand(
                    "SELECT hub.mobile_training_passing_history(@sid,@generation,@identity,@phone,@role,@expires)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                command.Parameters.Add("sid",NpgsqlDbType.Uuid).Value=actor.DeviceSessionId;
                command.Parameters.Add("generation",NpgsqlDbType.Bigint).Value=actor.TrainingGeneration;
                command.Parameters.Add("identity",NpgsqlDbType.Uuid).Value=actor.IdentityId;
                command.Parameters.Add("phone",NpgsqlDbType.Text).Value=actor.NormalizedPhone;
                command.Parameters.Add("role",NpgsqlDbType.Text).Value=actor.Role==MobileRole.Player?"player":"fan";
                command.Parameters.Add("expires",NpgsqlDbType.TimestampTz).Value=actor.ExpiresAt.ToUniversalTime();
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>64000)throw MobilePassingGameStore.Unavailable();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=5});
                if(!ValidProjection(doc.RootElement))throw MobilePassingGameStore.Unavailable();
                return doc.RootElement.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw MobilePassingGameStore.Denied();}
        catch(NpgsqlException){throw MobilePassingGameStore.Unavailable();}
        catch(JsonException){throw MobilePassingGameStore.Unavailable();}
        catch(InvalidOperationException){throw MobilePassingGameStore.Unavailable();}
    }

    private static bool Shape(JsonElement e,string[] fields)=>e.ValueKind==JsonValueKind.Object&&
        e.EnumerateObject().Count()==fields.Length&&fields.All(k=>e.TryGetProperty(k,out _));
    private static bool Number(JsonElement e,int min,int max,out int n)
    {n=0;return e.ValueKind==JsonValueKind.Number&&e.TryGetInt32(out n)&&n>=min&&n<=max;}
    private static bool Label(JsonElement e,string value)=>e.ValueKind==JsonValueKind.String&&e.GetString()==value;
    private static bool Percent(JsonElement e,bool sufficient,int points,int opportunities)=>
        sufficient?Number(e,0,100,out var n)&&n==(int)Math.Round(100m*points/(2*opportunities),MidpointRounding.AwayFromZero):
        e.ValueKind==JsonValueKind.Null;

    internal static bool ValidProjection(JsonElement e)
    {
        if(!Shape(e,["status","window_days","sample_limit","samples"])||!Label(e.GetProperty("status"),"available")||
            !Number(e.GetProperty("window_days"),30,30,out _)||!Number(e.GetProperty("sample_limit"),100,100,out _))return false;
        var samples=e.GetProperty("samples");
        if(samples.ValueKind!=JsonValueKind.Array||samples.GetArrayLength()>100)return false;
        var seen=new HashSet<Guid>();var total=0;
        foreach(var s in samples.EnumerateArray())
        {
            if(!Shape(s,["scenario_version_id","rule_version","completed_runs","substantial_runs","opportunities",
                "received","intercepted","decision_points","execution_points","evidence_status","decision_percent","execution_percent"])||
                !MobilePassingGameStore.Id(s.GetProperty("scenario_version_id"),out var version)||!seen.Add(version)||
                !Number(s.GetProperty("rule_version"),1,1,out _)||
                !Number(s.GetProperty("completed_runs"),1,100,out var runs)||
                !Number(s.GetProperty("substantial_runs"),0,runs,out var substantial)||
                !Number(s.GetProperty("opportunities"),5*substantial,1200*runs,out var opportunities)||
                !Number(s.GetProperty("received"),0,opportunities,out var received)||
                !Number(s.GetProperty("intercepted"),0,runs,out var intercepted)||received+intercepted!=opportunities||
                !Number(s.GetProperty("decision_points"),0,2*opportunities,out var decisions)||
                !Number(s.GetProperty("execution_points"),2*received,2*received,out var execution))return false;
            total+=runs;if(total>100)return false;
            var sufficient=opportunities>=5&&runs>=2;
            if(!Label(s.GetProperty("evidence_status"),sufficient?"sufficient":"insufficient")||
                !Percent(s.GetProperty("decision_percent"),sufficient,decisions,opportunities)||
                !Percent(s.GetProperty("execution_percent"),sufficient,execution,opportunities))return false;
        }
        return true;
    }
}

public static class MobilePassingHistoryEndpoints
{
    public static IEndpointRouteBuilder MapMobilePassingHistory(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/mobile/hub/football-iq/passing/history",
            (HttpContext context,MobilePassingHistoryStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    if(context.Request.QueryString.HasValue||context.Request.ContentLength is >0||
                        context.Request.Headers.ContainsKey("Transfer-Encoding"))throw MobilePassingGameStore.Invalid();
                    return await store.ExecuteAsync(MobilePrincipal.Read(context.User),ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileFootballIqPassingHistory")
            .ExcludeFromDescription().WithMobileErrors();
        return endpoints;
    }
}
