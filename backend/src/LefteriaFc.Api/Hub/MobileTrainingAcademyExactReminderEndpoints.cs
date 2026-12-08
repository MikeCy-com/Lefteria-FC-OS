using System.Data;
using System.Net.Http.Headers;
using System.Text;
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

public static class MobileTrainingAcademyExactReminderEndpoints
{
    private const string Exact = "/api/mobile/hub/training-delivery/lesson-reminders";
    private const string Preference = "/api/mobile/hub/training-delivery/reminder-preference";
    private const string Disable = Preference + "/disable";
    private const int RequestLimit = 2048;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static IEndpointRouteBuilder MapMobileTrainingAcademyExactReminders(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Exact, (HttpContext context, LefteriaDbContext db, IConfiguration config, CancellationToken ct) =>
                ExecuteAsync(context, db, config, Exact, "POST", null, ct))
            .RequireAuthorization(IdentityServices.Policy).WithName("MobileTrainingAcademyExactReminders")
            .ExcludeFromDescription();
        endpoints.MapGet(Preference, (HttpContext context, LefteriaDbContext db, IConfiguration config, CancellationToken ct) =>
                ExecuteAsync(context, db, config, Preference, "GET", "read", ct))
            .RequireAuthorization(IdentityServices.Policy).WithName("MobileTrainingAcademyReminderPreference")
            .ExcludeFromDescription();
        endpoints.MapPost(Disable, (HttpContext context, LefteriaDbContext db, IConfiguration config, CancellationToken ct) =>
                ExecuteAsync(context, db, config, Disable, "POST", "disable", ct))
            .RequireAuthorization(IdentityServices.Policy).WithName("MobileTrainingAcademyDisableReminderPreference")
            .ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<IResult> ExecuteAsync(HttpContext context, LefteriaDbContext db, IConfiguration config,
        string route, string method, string? preferenceOperation, CancellationToken ct)
    {
        // The global private/no-store policy covers all responses, including
        // routing errors, authentication challenges and disabled host flags.
        if (!string.Equals(context.Request.Method, method, StringComparison.Ordinal) ||
            !string.Equals(context.Request.Path.Value, route, StringComparison.Ordinal))
            return TypedResults.NotFound();
        MobileSession actor;
        try { actor = MobilePrincipal.Read(context.User); }
        catch (MobileAuthException) { return TypedResults.Unauthorized(); }
        if (actor.Role != MobileRole.Player || actor.TrainingGeneration <= 0) return Denied();
        if (config["TrainingHub:AcademyLessonRemindersExactEnabled"] != "true" ||
            (preferenceOperation is null && !TrainingHubAvailability.CanReadDelivery(config, actor.Role)))
            return Unavailable();
        if (context.Request.QueryString.HasValue) return TypedResults.BadRequest();

        ExactRequest? exact = null;
        if (preferenceOperation is null)
        {
            exact = await ReadExactAsync(context.Request, ct);
            if (exact is null) return TypedResults.BadRequest();
        }
        else if (context.Request.ContentLength is > 0 || context.Request.Headers.ContainsKey("Transfer-Encoding") ||
            context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
            return TypedResults.BadRequest();

        try
        {
            await db.Database.OpenConnectionAsync(ct);
            try
            {
                var connection = (NpgsqlConnection)db.Database.GetDbConnection();
                await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                var sql = exact is null
                    ? "SELECT hub.mobile_training_academy_reminder_preference(@sid,@generation,@identity,@phone,'player',@expires,@operation)::text"
                    : "SELECT hub.mobile_training_academy_lesson_reminders_exact(@sid,@generation,@identity,@phone,'player',@expires,@operation,@assignment,@version,@enabled)::text";
                await using var command = new NpgsqlCommand(sql, connection, transaction) {CommandTimeout = 10};
                command.Parameters.Add("sid", NpgsqlDbType.Uuid).Value = actor.DeviceSessionId;
                command.Parameters.Add("generation", NpgsqlDbType.Bigint).Value = actor.TrainingGeneration;
                command.Parameters.Add("identity", NpgsqlDbType.Uuid).Value = actor.IdentityId;
                command.Parameters.Add("phone", NpgsqlDbType.Text).Value = actor.NormalizedPhone;
                command.Parameters.Add("expires", NpgsqlDbType.TimestampTz).Value = actor.ExpiresAt.ToUniversalTime();
                command.Parameters.Add("operation", NpgsqlDbType.Text).Value = exact?.Operation ?? preferenceOperation!;
                if (exact is not null)
                {
                    command.Parameters.Add("assignment", NpgsqlDbType.Uuid).Value = exact.Assignment;
                    command.Parameters.Add("version", NpgsqlDbType.Uuid).Value = exact.Version;
                    command.Parameters.Add("enabled", NpgsqlDbType.Boolean).Value = (object?)exact.Enabled ?? DBNull.Value;
                }
                if (await command.ExecuteScalarAsync(ct) is not string raw || raw.Length > (exact is null ? 64 : 150_000))
                    return Unavailable();
                using var json = JsonDocument.Parse(raw);
                var value = json.RootElement;
                if (value.ValueKind != JsonValueKind.Object) return Unavailable();
                IResult response;
                if (exact is null)
                {
                    if (value.EnumerateObject().Count() != 1 || !value.TryGetProperty("enabled", out var enabled) ||
                        enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                        (preferenceOperation == "disable" && enabled.GetBoolean()))
                        return Unavailable();
                    response = TypedResults.Ok(new {enabled = enabled.GetBoolean()});
                }
                else
                {
                    if (!value.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String ||
                        !status.ValueEquals("released"u8) || !ReadId(value, "assignment_id", out var assignment) ||
                        !ReadId(value, "unit_version_id", out var version) || assignment != exact.Assignment ||
                        version != exact.Version || !MobileTrainingDeliveryStore.ValidProjection(value,
                            new TrainingDeliveryRequest(exact.Operation, RemindersEnabled: exact.Enabled), 3, false))
                        return Unavailable();
                    response = TypedResults.Ok(value.Clone());
                }
                // Validate before commit so even a malformed projection cannot
                // leave a claimed notice or changed preference behind.
                await transaction.CommitAsync(ct);
                return response;
            }
            finally { await db.Database.CloseConnectionAsync(); }
        }
        catch (PostgresException e) when (e.SqlState == "42501") { return Denied(); }
        catch (PostgresException e) when (e.SqlState == "22023") { return TypedResults.BadRequest(); }
        catch (PostgresException e) when (e.SqlState == "40001") { return TypedResults.Conflict(); }
        catch (Exception e) when (e is NpgsqlException or JsonException or InvalidOperationException or
                                  KeyNotFoundException or TimeoutException) { return Unavailable(); }
    }

    private static async Task<ExactRequest?> ReadExactAsync(HttpRequest request, CancellationToken ct)
    {
        if (!request.HasJsonContentType() || !MediaTypeHeaderValue.TryParse(request.ContentType, out var media) ||
            (media.CharSet is { } charset &&
                !string.Equals(charset.Trim('"'), "utf-8", StringComparison.OrdinalIgnoreCase)) ||
            request.ContentLength is > RequestLimit)
            return null;

        var buffer = new byte[RequestLimit + 1];
        var total = 0;
        try
        {
            while (total < buffer.Length)
            {
                var size = await request.Body.ReadAsync(buffer.AsMemory(total), ct);
                if (size == 0) break;
                total += size;
            }
            if (total == 0 || total > RequestLimit) return null;
            using var json = JsonDocument.Parse(StrictUtf8.GetString(buffer, 0, total), new JsonDocumentOptions {MaxDepth = 2});
            var value = json.RootElement;
            if (value.ValueKind != JsonValueKind.Object ||
                !value.TryGetProperty("operation", out var operation) || operation.ValueKind != JsonValueKind.String ||
                !ReadId(value, "assignment_id", out var assignment) || !ReadId(value, "unit_version_id", out var version))
                return null;
            var count = value.EnumerateObject().Count();
            return operation.GetString() switch
            {
                "read" when count == 3 => new("read", assignment, version),
                "set_reminders" when count == 4 && value.TryGetProperty("reminders_enabled", out var enabled) &&
                    enabled.ValueKind is JsonValueKind.True or JsonValueKind.False =>
                        new("set_reminders", assignment, version, enabled.GetBoolean()),
                _ => null
            };
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or DecoderFallbackException ||
                                  e is BadHttpRequestException {StatusCode: 400 or 413}) { return null; }
    }

    private static bool ReadId(JsonElement value, string name, out Guid id)
    {
        id = Guid.Empty;
        return value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.String &&
            item.TryGetGuid(out id) && id != Guid.Empty;
    }

    private static IResult Denied() => TypedResults.StatusCode(StatusCodes.Status403Forbidden);
    private static IResult Unavailable() => TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
    private sealed record ExactRequest(string Operation, Guid Assignment, Guid Version, bool? Enabled = null);
}
