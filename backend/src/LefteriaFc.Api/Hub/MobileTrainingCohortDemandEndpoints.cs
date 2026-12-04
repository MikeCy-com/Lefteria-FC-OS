using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public sealed class MobileTrainingCohortDemandStore(LefteriaDbContext database,IConfiguration configuration)
{
    public async Task<JsonElement> ExecuteAsync(MobileSession actor,CancellationToken ct)
    {
        MobilePassingGameStore.Authorize(actor,configuration);
        if(actor.Role!=MobileRole.Player)throw MobilePassingGameStore.Denied();
        if(configuration["TrainingHub:CohortDemandEnabled"]!="true"||configuration["TrainingHub:PassingRecommendationEnabled"]!="true"||configuration["TrainingHub:PassingMaterialEnabled"]!="true")throw MobilePassingGameStore.Unavailable();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command=new NpgsqlCommand(
                    "SELECT hub.mobile_training_cohort_demand(@sid,@generation,@identity,@phone,@role,@expires)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                command.Parameters.Add("sid",NpgsqlDbType.Uuid).Value=actor.DeviceSessionId;
                command.Parameters.Add("generation",NpgsqlDbType.Bigint).Value=actor.TrainingGeneration;
                command.Parameters.Add("identity",NpgsqlDbType.Uuid).Value=actor.IdentityId;
                command.Parameters.Add("phone",NpgsqlDbType.Text).Value=actor.NormalizedPhone;
                command.Parameters.Add("role",NpgsqlDbType.Text).Value="player";
                command.Parameters.Add("expires",NpgsqlDbType.TimestampTz).Value=actor.ExpiresAt.ToUniversalTime();
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>128)throw MobilePassingGameStore.Unavailable();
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

    internal static bool ValidProjection(JsonElement e)=>e.ValueKind==JsonValueKind.Object&&
        e.EnumerateObject().Count()==1&&e.TryGetProperty("status",out var status)&&
        status.ValueKind==JsonValueKind.String&&status.GetString()=="accepted";
}

public static class MobileTrainingCohortDemandEndpoints
{
    public static IEndpointRouteBuilder MapMobileTrainingCohortDemand(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/mobile/hub/football-iq/passing/cohort-demand",
            (HttpContext context,MobileTrainingCohortDemandStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    if(context.Request.QueryString.HasValue||context.Request.ContentLength is >0||
                        context.Request.Headers.ContainsKey("Transfer-Encoding"))throw MobilePassingGameStore.Invalid();
                    return await store.ExecuteAsync(MobilePrincipal.Read(context.User),ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileFootballIqCohortDemand")
            .ExcludeFromDescription().WithMobileErrors();
        return endpoints;
    }
}
