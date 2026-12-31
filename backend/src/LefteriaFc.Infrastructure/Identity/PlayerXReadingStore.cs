using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.Identity;

public static class PlayerXReadingStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public static async Task<PlayerXReadingState[]> StudyAsync(LefteriaDbContext db, string audience,
        byte[] digest, bool adultEnabled, PlayerXReadingAnswer? input, CancellationToken ct)
    {
        try
        {
            await db.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command = new NpgsqlCommand("""
                    SELECT hub.playerx_reading(@audience,@digest,@adult,@topic,@version,@revision,@attempts,@choice)::text
                    """, (NpgsqlConnection)db.Database.GetDbConnection()) { CommandTimeout = 10 };
                command.Parameters.AddWithValue("audience", audience);
                command.Parameters.AddWithValue("digest", digest);
                command.Parameters.AddWithValue("adult", adultEnabled);
                command.Parameters.Add("topic", NpgsqlDbType.Text).Value = (object?)input?.Topic ?? DBNull.Value;
                command.Parameters.AddWithValue("version", input?.Version ?? PlayerXReading.Version);
                command.Parameters.Add("revision", NpgsqlDbType.Bigint).Value = (object?)input?.Revision ?? DBNull.Value;
                command.Parameters.Add("attempts", NpgsqlDbType.Integer).Value = (object?)input?.ExpectedAttempts ?? DBNull.Value;
                command.Parameters.Add("choice", NpgsqlDbType.Text).Value = (object?)input?.ChoiceId ?? DBNull.Value;
                return await RowsAsync<PlayerXReadingState>(command, ct);
            }
            finally { await db.Database.CloseConnectionAsync(); }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (PostgresException ex) when (ex.SqlState == "42501") { throw PlayerXRegistration.Denied(); }
        catch (PostgresException ex) when (ex.SqlState == "22023") { throw PlayerXReading.Invalid(); }
        catch (PostgresException ex) when (ex.SqlState == "40001") { throw PlayerXReading.Stale(); }
        catch (Exception) { throw PlayerXRegistration.Unavailable(); }
    }

    public static async Task<PlayerXReadingBoard> BoardAsync(WebAdminConnections db, string digest,
        string owner, PlayerXReadingChange? input, CancellationToken ct)
    {
        try
        {
            await using var connection = await db.OpenAsync(ct);
            await using var command = new NpgsqlCommand(input is null
                ? "SELECT hub.read_admin_playerx_reading(@digest,@owner)::text"
                : "SELECT hub.configure_playerx_reading(@digest,@owner,@topic,@version,@revision,@enabled)::text",
                connection) { CommandTimeout = 10 };
            command.Parameters.AddWithValue("digest", digest);
            command.Parameters.AddWithValue("owner", owner);
            if (input is not null)
            {
                command.Parameters.AddWithValue("topic", input.Topic);
                command.Parameters.AddWithValue("version", input.Version!.Value);
                command.Parameters.AddWithValue("revision", input.ExpectedRevision!.Value);
                command.Parameters.AddWithValue("enabled", input.Enabled!.Value);
            }
            return PlayerXReading.Board(owner, await RowsAsync<PlayerXReadingSetting>(command, ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (PostgresException ex) when (ex.SqlState == "42501")
        { throw new WebAdminException(403, "not_authorized", "School access is required."); }
        catch (PostgresException ex) when (ex.SqlState == "22023")
        { throw new WebAdminException(400, "invalid_reading", "Check the school and exercise."); }
        catch (PostgresException ex) when (ex.SqlState == "40001")
        { throw new WebAdminException(409, "stale_reading", "Review the updated exercise before saving."); }
        catch (Exception)
        { throw new WebAdminException(503, "reading_unavailable", "School exercises are unavailable."); }
    }

    public static async Task<PlayerXReadingWeek> WeekAsync(WebAdminConnections db, string digest,
        PlayerXReadingWeekAction input, CancellationToken ct)
    {
        try
        {
            await using var connection = await db.OpenAsync(ct);
            await using var command = new NpgsqlCommand("""
                SELECT hub.admin_playerx_reading_week(@digest,@owner,@action,@week,@topic,@version,@material)::text
                """, connection) { CommandTimeout = 10 };
            command.Parameters.AddWithValue("digest", digest);
            command.Parameters.AddWithValue("owner", input.OrganizationId);
            command.Parameters.AddWithValue("action", input.Action);
            command.Parameters.Add("week", NpgsqlDbType.Date).Value = (object?)input.WeekStart ?? DBNull.Value;
            command.Parameters.Add("topic", NpgsqlDbType.Text).Value = (object?)input.Topic ?? DBNull.Value;
            command.Parameters.Add("version", NpgsqlDbType.Integer).Value = (object?)input.Version ?? DBNull.Value;
            command.Parameters.Add("material", NpgsqlDbType.Jsonb).Value = input.Material is null
                ? DBNull.Value : JsonSerializer.Serialize(input.Material, Json);
            var result = await command.ExecuteScalarAsync(ct) as string ?? throw new JsonException();
            return JsonSerializer.Deserialize<PlayerXReadingWeek>(result, Json) ?? throw new JsonException();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (PostgresException ex) when (ex.SqlState == "42501")
        { throw new WebAdminException(403, "not_authorized", "School access is required."); }
        catch (PostgresException ex) when (ex.SqlState == "22023")
        { throw new WebAdminException(400, "invalid_reading", "Check the week and exercise."); }
        catch (PostgresException ex) when (ex.SqlState == "PX001")
        { throw new WebAdminException(409, "repeat_reading", "Change the exercise for this week."); }
        catch (PostgresException ex) when (ex.SqlState is "40001" or "23505")
        { throw new WebAdminException(409, "stale_reading", "Reload the week before saving."); }
        catch (Exception)
        { throw new WebAdminException(503, "reading_unavailable", "School exercises are unavailable."); }
    }

    private static async Task<T[]> RowsAsync<T>(NpgsqlCommand command, CancellationToken ct)
    {
        var result = await command.ExecuteScalarAsync(ct) as string;
        return result is null ? throw new JsonException() :
            JsonSerializer.Deserialize<T[]>(result, Json) ?? throw new JsonException();
    }
}
