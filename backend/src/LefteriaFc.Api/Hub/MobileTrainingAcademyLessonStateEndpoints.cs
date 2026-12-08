using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class MobileTrainingAcademyLessonStateEndpoints
{
    private const string Route = "/api/mobile/hub/training-delivery/lesson-state";

    public static IEndpointRouteBuilder MapMobileTrainingAcademyLessonState(this IEndpointRouteBuilder endpoints)
    {
        // The global mobile API policy applies private/no-store before routing errors or authentication.
        endpoints.MapGet(Route, ReadAsync)
            .RequireAuthorization(IdentityServices.Policy)
            .WithName("MobileTrainingAcademyLessonState")
            .Produces(200).Produces(400).Produces(401).Produces(403).Produces(404).Produces(503)
            .ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<IResult> ReadAsync(HttpContext context, LefteriaDbContext database,
        IConfiguration configuration, CancellationToken ct)
    {
        if (!string.Equals(context.Request.Path.Value, Route, StringComparison.Ordinal))
            return TypedResults.NotFound();

        MobileSession actor;
        try { actor = MobilePrincipal.Read(context.User); }
        catch (MobileAuthException) { return TypedResults.Unauthorized(); }
        if (actor.Role != MobileRole.Player || actor.TrainingGeneration <= 0)
            return TypedResults.StatusCode(StatusCodes.Status403Forbidden);
        if (configuration["TrainingHub:AcademyLessonStateEnabled"] != "true" ||
            !TrainingHubAvailability.CanReadDelivery(configuration, actor.Role))
            return Unavailable();

        if (context.Request.QueryString.HasValue || context.Request.ContentLength is > 0 ||
            context.Request.Headers.ContainsKey("Transfer-Encoding") ||
            context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
            return TypedResults.BadRequest();

        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command = new NpgsqlCommand(
                    "SELECT hub.mobile_training_academy_lesson_state(@sid,@generation,@identity,@phone,@role,@expires)",
                    (NpgsqlConnection)database.Database.GetDbConnection()) { CommandTimeout = 10 };
                command.Parameters.Add("sid", NpgsqlDbType.Uuid).Value = actor.DeviceSessionId;
                command.Parameters.Add("generation", NpgsqlDbType.Bigint).Value = actor.TrainingGeneration;
                command.Parameters.Add("identity", NpgsqlDbType.Uuid).Value = actor.IdentityId;
                command.Parameters.Add("phone", NpgsqlDbType.Text).Value = actor.NormalizedPhone;
                command.Parameters.Add("role", NpgsqlDbType.Text).Value = "player";
                command.Parameters.Add("expires", NpgsqlDbType.TimestampTz).Value = actor.ExpiresAt.ToUniversalTime();
                return await command.ExecuteScalarAsync(ct) is string json ? Project(json) : Unavailable();
            }
            finally { await database.Database.CloseConnectionAsync(); }
        }
        catch (PostgresException e) when (e.SqlState == "42501")
        {
            return TypedResults.StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (NpgsqlException) { return Unavailable(); }
        catch (JsonException) { return Unavailable(); }
    }

    private static IResult Project(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 2 });
        var value = doc.RootElement;
        if (value.ValueKind != JsonValueKind.Object ||
            !value.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String)
            return Unavailable();

        var count = value.EnumerateObject().Count();
        return status.GetString() switch
        {
            "no_current_unit" when count == 1 => TypedResults.Ok(new { status = "no_current_unit" }),
            "released" when count == 4 &&
                ReadId(value, "assignment_id", out var assignmentId) &&
                ReadId(value, "unit_version_id", out var versionId) &&
                value.TryGetProperty("started", out var started) &&
                started.ValueKind is JsonValueKind.True or JsonValueKind.False =>
                TypedResults.Ok(new
                {
                    status = "released", assignment_id = assignmentId,
                    unit_version_id = versionId, started = started.GetBoolean(),
                }),
            _ => Unavailable(),
        };
    }

    private static bool ReadId(JsonElement value, string name, out Guid id)
    {
        id = Guid.Empty;
        return value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.String &&
            item.TryGetGuid(out id) && id != Guid.Empty;
    }

    private static IResult Unavailable() => TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
}
