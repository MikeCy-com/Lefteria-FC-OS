using System.Data;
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

public static class MobileTrainingAcademyLessonContinuationStateEndpoints
{
    private const string Route = "/api/mobile/hub/training-delivery/lesson-continue/state";

    public static IEndpointRouteBuilder MapMobileTrainingAcademyLessonContinuationState(this IEndpointRouteBuilder endpoints)
    {
        // The global mobile API policy applies private/no-store before routing errors or authentication.
        endpoints.MapGet(Route, ReadAsync)
            .RequireAuthorization(IdentityServices.Policy)
            .WithName("MobileTrainingAcademyLessonContinuationState")
            .Produces(200).Produces(400).Produces(401).Produces(403).Produces(404).Produces(503)
            .ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<IResult> ReadAsync(HttpContext context, LefteriaDbContext database,
        IConfiguration configuration, CancellationToken ct)
    {
        if (!HttpMethods.IsGet(context.Request.Method) ||
            !string.Equals(context.Request.Path.Value, Route, StringComparison.Ordinal))
            return TypedResults.NotFound();

        MobileSession actor;
        try { actor = MobilePrincipal.Read(context.User); }
        catch (MobileAuthException) { return TypedResults.Unauthorized(); }
        if (actor.Role != MobileRole.Player || actor.TrainingGeneration <= 0)
            return TypedResults.StatusCode(StatusCodes.Status403Forbidden);
        if (configuration["TrainingHub:AcademyLessonContinuationStateEnabled"] != "true" ||
            configuration["TrainingHub:AcademyLessonContinuationReadEnabled"] != "true" ||
            configuration["TrainingHub:AcademyLessonContinuationFinishEnabled"] != "true" ||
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
                var connection = (NpgsqlConnection)database.Database.GetDbConnection();
                await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                await using var command = new NpgsqlCommand(
                    "SELECT hub.mobile_training_academy_lesson_continue_state(@sid,@generation,@identity,@phone,@role,@expires)::text",
                    connection, transaction) { CommandTimeout = 10 };
                command.Parameters.Add("sid", NpgsqlDbType.Uuid).Value = actor.DeviceSessionId;
                command.Parameters.Add("generation", NpgsqlDbType.Bigint).Value = actor.TrainingGeneration;
                command.Parameters.Add("identity", NpgsqlDbType.Uuid).Value = actor.IdentityId;
                command.Parameters.Add("phone", NpgsqlDbType.Text).Value = actor.NormalizedPhone;
                command.Parameters.Add("role", NpgsqlDbType.Text).Value = "player";
                command.Parameters.Add("expires", NpgsqlDbType.TimestampTz).Value = actor.ExpiresAt.ToUniversalTime();
                if (await command.ExecuteScalarAsync(ct) is not string json || Project(json) is not { } projection)
                    return Unavailable();
                await transaction.CommitAsync(ct);
                return projection;
            }
            finally { await database.Database.CloseConnectionAsync(); }
        }
        catch (PostgresException e) when (e.SqlState is "42501" or "55000" or "40001")
        {
            return TypedResults.StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (NpgsqlException) { return Unavailable(); }
        catch (JsonException) { return Unavailable(); }
        catch (TimeoutException) { return Unavailable(); }
    }

    private static IResult? Project(string json)
    {
        if (json.Length > 256) return null;
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 2 });
        var value = doc.RootElement;
        if (value.ValueKind != JsonValueKind.Object ||
            !value.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String)
            return null;

        string? statusName;
        try { statusName = status.GetString(); }
        catch (InvalidOperationException) { return null; }
        var count = value.EnumerateObject().Count();
        if (statusName == "no_continuation" && count == 1)
            return TypedResults.Ok(new { status = "no_continuation" });
        if (statusName == "can_continue" && count == 3 &&
            ReadId(value, "assignment_id", out var assignmentId) &&
            ReadId(value, "unit_version_id", out var versionId))
            return TypedResults.Ok(new { status = "can_continue", assignment_id = assignmentId, unit_version_id = versionId });
        return null;
    }

    private static bool ReadId(JsonElement value, string name, out Guid id)
    {
        id = Guid.Empty;
        return value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.String &&
            item.TryGetGuid(out id) && id != Guid.Empty;
    }

    private static IResult Unavailable() => TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
}
