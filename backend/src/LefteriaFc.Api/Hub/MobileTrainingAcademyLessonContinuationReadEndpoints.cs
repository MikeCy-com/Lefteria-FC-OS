using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class MobileTrainingAcademyLessonContinuationReadEndpoints
{
    private const string VersionHeader = "X-Lefteria-Lesson-Continuation";
    private const string Route = "/api/mobile/hub/training-delivery/lesson-continue";

    public static IEndpointRouteBuilder MapMobileTrainingAcademyLessonContinuationRead(this IEndpointRouteBuilder endpoints)
    {
        // The global mobile API policy applies private/no-store before routing errors or authentication.
        endpoints.MapPost(Route, ReadAsync)
            .RequireAuthorization(IdentityServices.Policy)
            .WithName("MobileTrainingAcademyLessonContinuationRead")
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
        if (configuration["TrainingHub:AcademyLessonContinuationReadEnabled"] != "true" ||
            !TrainingHubAvailability.CanReadDelivery(configuration, actor.Role))
            return Unavailable();

        var withLocale = context.Request.Headers.TryGetValue(VersionHeader, out var versionValues);
        if (withLocale && (versionValues.Count != 1 || !string.Equals(versionValues[0], "2", StringComparison.Ordinal)))
            return TypedResults.BadRequest();
        var ids = await MobileTrainingAcademyLessonStartEndpoints.ReadAssignmentAsync(context.Request, ct);
        if (ids is not { } exact) return TypedResults.BadRequest();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command = new NpgsqlCommand(
                    withLocale
                        ? "SELECT hub.mobile_training_academy_lesson_continue_read_v2(@sid,@generation,@identity,@phone,@role,@expires,@assignment,@version)"
                        : "SELECT hub.mobile_training_academy_lesson_continue_read(@sid,@generation,@identity,@phone,@role,@expires,@assignment,@version)",
                    (NpgsqlConnection)database.Database.GetDbConnection()) { CommandTimeout = 10 };
                command.Parameters.Add("sid", NpgsqlDbType.Uuid).Value = actor.DeviceSessionId;
                command.Parameters.Add("generation", NpgsqlDbType.Bigint).Value = actor.TrainingGeneration;
                command.Parameters.Add("identity", NpgsqlDbType.Uuid).Value = actor.IdentityId;
                command.Parameters.Add("phone", NpgsqlDbType.Text).Value = actor.NormalizedPhone;
                command.Parameters.Add("role", NpgsqlDbType.Text).Value = "player";
                command.Parameters.Add("expires", NpgsqlDbType.TimestampTz).Value = actor.ExpiresAt.ToUniversalTime();
                command.Parameters.Add("assignment", NpgsqlDbType.Uuid).Value = exact.Assignment;
                command.Parameters.Add("version", NpgsqlDbType.Uuid).Value = exact.Version;
                return await command.ExecuteScalarAsync(ct) is string json
                    ? Project(json, exact.Assignment, exact.Version, withLocale) : Unavailable();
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

    private static IResult Project(string json, Guid assignment, Guid version, bool withLocale)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 2 });
        var value = doc.RootElement;
        if (!HasProperties(value, 3) ||
            !ReadId(value, "assignment_id", out var returnedAssignment) || returnedAssignment != assignment ||
            !ReadId(value, "unit_version_id", out var returnedVersion) || returnedVersion != version ||
            !value.TryGetProperty("lesson", out var lesson) || !HasProperties(lesson, withLocale ? 4 : 3) ||
            !ReadId(lesson, "revision_id", out var lessonRevision) ||
            ReadText(lesson, "title") is not { } title || ReadText(lesson, "body") is not { } body)
            return Unavailable();

        if (withLocale)
        {
            var locale = ReadText(lesson, "locale");
            if (locale is not ("el" or "en")) return Unavailable();
            return TypedResults.Ok(new
            {
                assignment_id = assignment,
                unit_version_id = version,
                lesson = new { title, body, revision_id = lessonRevision, locale },
            });
        }

        return TypedResults.Ok(new
        {
            assignment_id = assignment,
            unit_version_id = version,
            lesson = new { title, body, revision_id = lessonRevision },
        });
    }

    private static bool HasProperties(JsonElement value, int expected) =>
        value.ValueKind == JsonValueKind.Object && value.EnumerateObject().Count() == expected;

    private static bool ReadId(JsonElement value, string name, out Guid id)
    {
        id = Guid.Empty;
        return value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.String &&
            item.TryGetGuid(out id) && id != Guid.Empty;
    }

    private static string? ReadText(JsonElement value, string name)
    {
        var text = value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.String
            ? item.GetString() : null;
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private static IResult Unavailable() => TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
}
