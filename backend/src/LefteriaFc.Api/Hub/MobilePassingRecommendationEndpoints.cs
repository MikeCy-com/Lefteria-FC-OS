using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public sealed class MobilePassingRecommendationStore(LefteriaDbContext database,IConfiguration configuration)
{
    public async Task<JsonElement> ExecuteAsync(MobileSession actor,CancellationToken ct)
    {
        MobilePassingGameStore.Authorize(actor,configuration);
        if(configuration["TrainingHub:PassingRecommendationEnabled"]!="true")throw MobilePassingGameStore.Unavailable();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command=new NpgsqlCommand(
                    "SELECT hub.mobile_training_passing_recommendation(@sid,@generation,@identity,@phone,@role,@expires)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                command.Parameters.Add("sid",NpgsqlDbType.Uuid).Value=actor.DeviceSessionId;
                command.Parameters.Add("generation",NpgsqlDbType.Bigint).Value=actor.TrainingGeneration;
                command.Parameters.Add("identity",NpgsqlDbType.Uuid).Value=actor.IdentityId;
                command.Parameters.Add("phone",NpgsqlDbType.Text).Value=actor.NormalizedPhone;
                command.Parameters.Add("role",NpgsqlDbType.Text).Value=actor.Role==MobileRole.Player?"player":"fan";
                command.Parameters.Add("expires",NpgsqlDbType.TimestampTz).Value=actor.ExpiresAt.ToUniversalTime();
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>2048)throw MobilePassingGameStore.Unavailable();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=3});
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

    internal static bool ValidProjection(JsonElement e)
    {
        if(e.ValueKind!=JsonValueKind.Object||!e.TryGetProperty("status",out var status)||status.ValueKind!=JsonValueKind.String||
            !e.TryGetProperty("policy_version",out var policy)||policy.ValueKind!=JsonValueKind.Number||
            !policy.TryGetInt32(out var version)||version!=1)return false;
        if(status.GetString() is "current_unit_first" or "no_approved_practice" or "no_repeated_difficulty")
            return e.EnumerateObject().Count()==2;
        return status.GetString()=="optional_practice"&&e.EnumerateObject().Count()==6&&
            e.TryGetProperty("focus",out var focus)&&focus.ValueKind==JsonValueKind.String&&
            (focus.GetString() is "passing_decisions" or "passing_execution")&&
            e.TryGetProperty("assignment_id",out var assignment)&&MobilePassingGameStore.Id(assignment,out _)&&
            e.TryGetProperty("unit_version_id",out var unit)&&MobilePassingGameStore.Id(unit,out _)&&
            e.TryGetProperty("scenario_version_id",out var scenario)&&MobilePassingGameStore.Id(scenario,out _);
    }
}

public static class MobilePassingRecommendationEndpoints
{
    public static IEndpointRouteBuilder MapMobilePassingRecommendation(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/mobile/hub/football-iq/passing/recommendation",
            (HttpContext context,MobilePassingRecommendationStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    if(context.Request.QueryString.HasValue||context.Request.ContentLength is >0||
                        context.Request.Headers.ContainsKey("Transfer-Encoding"))throw MobilePassingGameStore.Invalid();
                    return await store.ExecuteAsync(MobilePrincipal.Read(context.User),ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileFootballIqPassingRecommendation")
            .ExcludeFromDescription().WithMobileErrors();
        return endpoints;
    }
}
