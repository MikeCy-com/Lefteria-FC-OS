using LefteriaFc.Application.WebAdmin;
using Npgsql;

namespace LefteriaFc.Infrastructure.WebAdmin;

public static class PlayerXProgressStore
{
    public static async Task<(long Learners, long AssignedUnits, long CompletedLessons, long Assessments)> ReadAsync(
        WebAdminConnections db, string digest, string owner, CancellationToken ct)
    {
        try
        {
            await using var connection = await db.OpenAsync(ct);
            await using var command = new NpgsqlCommand(
                "SELECT learners,assigned_units,completed_lessons,assessments FROM hub.read_playerx_progress(@digest,@owner)", connection);
            command.Parameters.AddWithValue("digest", digest);
            command.Parameters.AddWithValue("owner", owner);
            await using var rows = await command.ExecuteReaderAsync(ct);
            if (!await rows.ReadAsync(ct)) throw new InvalidOperationException();
            var totals = (rows.GetInt64(0), rows.GetInt64(1), rows.GetInt64(2), rows.GetInt64(3));
            if (await rows.ReadAsync(ct)) throw new InvalidOperationException();
            return totals;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (PostgresException ex) when (ex.SqlState == "42501")
        {
            throw new WebAdminException(403, "not_authorized", "School access is required.");
        }
        catch (Exception)
        {
            throw new WebAdminException(503, "playerx_progress_unavailable", "School progress is unavailable.");
        }
    }
}
