using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class MobileTrainingAcademyLessonStartEndpoints
{
    public static IEndpointRouteBuilder MapMobileTrainingAcademyLessonStart(this IEndpointRouteBuilder endpoints)
    {
        // The global mobile API policy applies private/no-store before routing errors or authentication.
        endpoints.MapPost("/api/mobile/hub/training-delivery/lesson-start", StartAsync)
            .RequireAuthorization(IdentityServices.Policy)
            .WithName("MobileTrainingAcademyLessonStart")
            .Produces(204).Produces(400).Produces(401).Produces(403).Produces(503)
            .ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<IResult> StartAsync(HttpContext context, LefteriaDbContext database,
        IConfiguration configuration, CancellationToken ct)
    {
        MobileSession actor;
        try { actor = MobilePrincipal.Read(context.User); }
        catch (MobileAuthException) { return TypedResults.Unauthorized(); }
        if (actor.Role != MobileRole.Player || actor.TrainingGeneration <= 0)
            return TypedResults.StatusCode(StatusCodes.Status403Forbidden);
        if (configuration["TrainingHub:AcademyLessonStartEnabled"] != "true" ||
            !TrainingHubAvailability.CanReadDelivery(configuration, actor.Role))
            return TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);

        var ids = await ReadAssignmentAsync(context.Request, ct);
        if (ids is not { } exact) return TypedResults.BadRequest();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command = new NpgsqlCommand(
                    "SELECT hub.mobile_training_academy_lesson_start(@sid,@generation,@identity,@phone,@role,@expires,@assignment,@version)",
                    (NpgsqlConnection)database.Database.GetDbConnection()) { CommandTimeout = 10 };
                command.Parameters.Add("sid", NpgsqlDbType.Uuid).Value = actor.DeviceSessionId;
                command.Parameters.Add("generation", NpgsqlDbType.Bigint).Value = actor.TrainingGeneration;
                command.Parameters.Add("identity", NpgsqlDbType.Uuid).Value = actor.IdentityId;
                command.Parameters.Add("phone", NpgsqlDbType.Text).Value = actor.NormalizedPhone;
                command.Parameters.Add("role", NpgsqlDbType.Text).Value = "player";
                command.Parameters.Add("expires", NpgsqlDbType.TimestampTz).Value = actor.ExpiresAt.ToUniversalTime();
                command.Parameters.Add("assignment", NpgsqlDbType.Uuid).Value = exact.Assignment;
                command.Parameters.Add("version", NpgsqlDbType.Uuid).Value = exact.Version;
                await command.ExecuteNonQueryAsync(ct);
                return TypedResults.NoContent();
            }
            finally { await database.Database.CloseConnectionAsync(); }
        }
        catch (PostgresException e) when (e.SqlState == "42501")
        {
            return TypedResults.StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (NpgsqlException) { return TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    }

    internal static async Task<(Guid Assignment, Guid Version)?> ReadAssignmentAsync(HttpRequest request, CancellationToken ct)
    {
        const int limit = 1024;
        if (request.QueryString.HasValue || !request.HasJsonContentType() || request.ContentLength is >limit)
            return null;
        var buffer = new byte[limit + 1];
        var total = 0;
        try
        {
            while (total < buffer.Length)
            {
                var size = await request.Body.ReadAsync(buffer.AsMemory(total), ct);
                if (size == 0) break;
                total += size;
            }
            if (total == 0 || total > limit) return null;
            using var doc = JsonDocument.Parse(buffer.AsMemory(0, total), new JsonDocumentOptions { MaxDepth = 2 });
            var value = doc.RootElement;
            if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != 2 ||
                !value.TryGetProperty("assignment_id", out var assignment) ||
                !value.TryGetProperty("unit_version_id", out var version) ||
                assignment.ValueKind != JsonValueKind.String || version.ValueKind != JsonValueKind.String ||
                !assignment.TryGetGuid(out var assignmentId) || !version.TryGetGuid(out var versionId) ||
                assignmentId == Guid.Empty || versionId == Guid.Empty)
                return null;
            return (assignmentId, versionId);
        }
        catch (JsonException) { return null; }
        catch (BadHttpRequestException e) when (e.StatusCode == StatusCodes.Status400BadRequest) { return null; }
    }
}
