using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public sealed class MobileTrainingGuardianLearningSummaryStore(
    LefteriaDbContext database, IConfiguration configuration)
{
    internal static void RequireTrackedParent(MobileSession actor)
    {
        if (actor.Role != MobileRole.Parent || actor.TrainingGeneration <= 0 ||
            actor.DeviceSessionId == Guid.Empty || actor.IdentityId == Guid.Empty)
            throw Denied();
    }

    internal static async Task<string> ReadPlayerAsync(HttpRequest request, CancellationToken ct)
    {
        const int limit = 1024;
        if (request.QueryString.HasValue || !request.HasJsonContentType() || request.ContentLength is > limit)
            throw Invalid();

        var buffer = new byte[limit + 1];
        var total = 0;
        while (total < buffer.Length)
        {
            var n = await request.Body.ReadAsync(buffer.AsMemory(total), ct);
            if (n == 0) break;
            total += n;
        }
        if (total == 0 || total > limit) throw Invalid();

        try
        {
            using var doc = JsonDocument.Parse(buffer.AsMemory(0, total), new JsonDocumentOptions { MaxDepth = 2 });
            var value = doc.RootElement;
            if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != 1 ||
                !value.TryGetProperty("player_id", out var player) || player.ValueKind != JsonValueKind.String ||
                player.GetString() is not { Length: > 0 and <= 128 } id ||
                char.IsWhiteSpace(id[0]) || char.IsWhiteSpace(id[^1]) || id.Any(char.IsControl))
                throw Invalid();
            return id;
        }
        catch (JsonException) { throw Invalid(); }
        catch (InvalidOperationException) { throw Invalid(); }
    }

    internal async Task<JsonElement> ExecuteAsync(MobileSession actor, string player, CancellationToken ct)
    {
        RequireTrackedParent(actor);
        if (configuration["TrainingHub:GuardianLearningSummaryEnabled"] != "true" ||
            configuration["TrainingHub:DeliveryEnabled"] != "true" ||
            configuration["TrainingHub:EnrollmentEnabled"] != "true") throw Unavailable();

        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command = new NpgsqlCommand(
                    "SELECT hub.mobile_training_guardian_learning_summary(@sid,@generation,@identity,@phone,'parent',@expires,@player)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()) { CommandTimeout = 10 };
                command.Parameters.Add("sid", NpgsqlDbType.Uuid).Value = actor.DeviceSessionId;
                command.Parameters.Add("generation", NpgsqlDbType.Bigint).Value = actor.TrainingGeneration;
                command.Parameters.Add("identity", NpgsqlDbType.Uuid).Value = actor.IdentityId;
                command.Parameters.Add("phone", NpgsqlDbType.Text).Value = actor.NormalizedPhone;
                command.Parameters.Add("expires", NpgsqlDbType.TimestampTz).Value = actor.ExpiresAt.ToUniversalTime();
                command.Parameters.Add("player", NpgsqlDbType.Text).Value = player;
                var raw = await command.ExecuteScalarAsync(ct) as string;
                if (string.IsNullOrEmpty(raw) || raw.Length > 256) throw Unavailable();
                using var doc = JsonDocument.Parse(raw, new JsonDocumentOptions { MaxDepth = 2 });
                if (!ValidProjection(doc.RootElement)) throw Unavailable();
                return doc.RootElement.Clone();
            }
            finally { await database.Database.CloseConnectionAsync(); }
        }
        catch (PostgresException e) when (e.SqlState == "42501") { throw Denied(); }
        catch (PostgresException e) when (e.SqlState == "22023") { throw Invalid(); }
        catch (NpgsqlException) { throw Unavailable(); }
        catch (JsonException) { throw Unavailable(); }
        catch (InvalidOperationException) { throw Unavailable(); }
    }

    internal static bool ValidProjection(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object ||
            !value.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String)
            return false;
        var count = value.EnumerateObject().Count();
        return status.GetString() switch
        {
            "not_started" or "on_hold" => count == 1,
            "available" => count == 4 &&
                value.TryGetProperty("unit_number", out var unit) && unit.ValueKind == JsonValueKind.Number &&
                unit.TryGetInt32(out var number) && number is >= 1 and <= 520 &&
                value.TryGetProperty("lesson_completed", out var lesson) &&
                lesson.ValueKind is JsonValueKind.True or JsonValueKind.False &&
                value.TryGetProperty("assessment_completed", out var assessment) &&
                assessment.ValueKind is JsonValueKind.True or JsonValueKind.False,
            _ => false
        };
    }

    private static MobileAuthException Invalid() => new(MobileAuthFaultKind.Validation,
        MobileAuthErrorCode.InvalidInput, "Invalid guardian learning summary request.");
    private static MobileAuthException Denied() => new(MobileAuthFaultKind.Forbidden,
        MobileAuthErrorCode.RoleUnavailable, "Guardian learning summary access denied.");
    private static MobileAuthException Unavailable() => new(MobileAuthFaultKind.ServiceUnavailable,
        MobileAuthErrorCode.AccountUnavailable, "Guardian learning summary unavailable.");
}

public static class MobileTrainingGuardianLearningSummaryEndpoints
{
    public static IEndpointRouteBuilder MapMobileTrainingGuardianLearningSummary(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/mobile/hub/training-guardian-learning/summary",
            (HttpContext context, MobileTrainingGuardianLearningSummaryStore store, CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "private, no-store";
                context.Response.Headers.Pragma = "no-cache";
                return MobileIdentityEndpoints.Execute(async () =>
                {
                    var actor = MobilePrincipal.Read(context.User);
                    MobileTrainingGuardianLearningSummaryStore.RequireTrackedParent(actor);
                    var player = await MobileTrainingGuardianLearningSummaryStore.ReadPlayerAsync(context.Request, ct);
                    return await store.ExecuteAsync(actor, player, ct);
                }, context);
            }).RequireAuthorization(IdentityServices.Policy)
            .WithName("MobileTrainingGuardianLearningSummary").ExcludeFromDescription().WithMobileErrors();
        return endpoints;
    }
}
