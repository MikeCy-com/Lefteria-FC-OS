using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Api.Release;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public sealed class MobileTrainingAchievementStore(LefteriaDbContext database,IConfiguration configuration)
{
    public async Task<JsonElement> ExecuteAsync(MobileSession actor,CancellationToken ct)
    {
        if(actor.TrainingGeneration<=0||actor.Role is not (MobileRole.Player or MobileRole.Fan))throw MobilePassingGameStore.Denied();
        if(configuration["TrainingHub:EducationalAchievementsEnabled"]!="true"||configuration["TrainingHub:DeliveryEnabled"]!="true"||
           configuration["TrainingHub:EnrollmentEnabled"]!="true"||
           (actor.Role==MobileRole.Fan&&(configuration["TrainingHub:FanEnrollmentEnabled"]!="true"||
            AcademyMvpBoundary.Disabled(configuration["LEFTERIA_ACADEMY_MVP_ONLY"]))))throw MobilePassingGameStore.Unavailable();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command=new NpgsqlCommand(
                    "SELECT hub.mobile_training_educational_achievements(@sid,@generation,@identity,@phone,@role,@expires)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                command.Parameters.Add("sid",NpgsqlDbType.Uuid).Value=actor.DeviceSessionId;
                command.Parameters.Add("generation",NpgsqlDbType.Bigint).Value=actor.TrainingGeneration;
                command.Parameters.Add("identity",NpgsqlDbType.Uuid).Value=actor.IdentityId;
                command.Parameters.Add("phone",NpgsqlDbType.Text).Value=actor.NormalizedPhone;
                command.Parameters.Add("role",NpgsqlDbType.Text).Value=actor.Role==MobileRole.Player?"player":"fan";
                command.Parameters.Add("expires",NpgsqlDbType.TimestampTz).Value=actor.ExpiresAt.ToUniversalTime();
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>4096)throw MobilePassingGameStore.Unavailable();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=4});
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

    private static readonly (string Code,int Target)[] Catalog=[
        ("first_lesson",1),("first_assessment",1),("learning_consistency",4),("football_scholar",10),
        ("first_football_iq",1),("football_iq_explorer",5),("football_iq_scholar",10)];
    internal static bool ValidProjection(JsonElement e)
    {
        if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=3||
            !e.TryGetProperty("status",out var status)||status.ValueKind!=JsonValueKind.String||status.GetString()!="available"||
            !e.TryGetProperty("catalog_version",out var version)||version.ValueKind!=JsonValueKind.Number||
            !version.TryGetInt32(out var v)||v!=1||
            !e.TryGetProperty("items",out var items)||items.ValueKind!=JsonValueKind.Array||items.GetArrayLength()!=Catalog.Length)return false;
        int i=0;
        foreach(var item in items.EnumerateArray())
        {
            var (code,target)=Catalog[i++];
            if(item.ValueKind!=JsonValueKind.Object||item.EnumerateObject().Count()!=4||
                !item.TryGetProperty("code",out var c)||c.ValueKind!=JsonValueKind.String||c.GetString()!=code||
                !item.TryGetProperty("target",out var t)||t.ValueKind!=JsonValueKind.Number||!t.TryGetInt32(out var tv)||tv!=target||
                !item.TryGetProperty("progress",out var p)||p.ValueKind!=JsonValueKind.Number||!p.TryGetInt32(out var pv)||pv<0||pv>target||
                !item.TryGetProperty("earned",out var earned)||earned.ValueKind is not (JsonValueKind.True or JsonValueKind.False)||
                earned.GetBoolean()!=(pv==target))return false;
        }
        return true;
    }
}

public static class MobileTrainingAchievementEndpoints
{
    public static IEndpointRouteBuilder MapMobileTrainingAchievement(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/mobile/hub/training-achievements",
            (HttpContext context,MobileTrainingAchievementStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    if(context.Request.QueryString.HasValue||context.Request.ContentLength is >0||
                        context.Request.Headers.ContainsKey("Transfer-Encoding"))throw MobilePassingGameStore.Invalid();
                    return await store.ExecuteAsync(MobilePrincipal.Read(context.User),ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileTrainingEducationalAchievements")
            .ExcludeFromDescription().WithMobileErrors();
        return endpoints;
    }
}
