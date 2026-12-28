using LefteriaFc.Application.FootVersWorld;
using LefteriaFc.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.FootVersWorld;

public sealed partial class PostgresFootVersWorldStore : IFootVersScanStore
{
    public Task<FootVersScanView> ReadScansAsync(MobileSession session, string? site, bool reconstructionEnabled, CancellationToken ct) =>
        Scans<FootVersScanView>(session, "read", site, null, null, reconstructionEnabled, ct);

    public Task<FootVersWorldUpdate> PrepareScanAsync(MobileSession session, string site, CancellationToken ct) =>
        Scans<FootVersWorldUpdate>(session, "prepare", site, null, null, false, ct);

    public Task<FootVersWorldUpdate> SubmitScanAsync(MobileSession session, Guid id, string site, byte[][] frames,
        bool reconstruct, double[]? anchors, CancellationToken ct) =>
        Scans<FootVersWorldUpdate>(session, "submit", site, id, frames, reconstruct, ct, anchors);

    public Task<FootVersWorldUpdate> WithdrawScanAsync(MobileSession session, Guid id, CancellationToken ct) =>
        Scans<FootVersWorldUpdate>(session, "withdraw", null, id, null, false, ct);

    public Task<int> PurgeScansAsync(CancellationToken ct) => Read<int>(async () =>
        await db.Database.SqlQuery<string>($"""SELECT club.footvers_purge_scans()::text AS "Value" """).SingleAsync(ct));

    private Task<T> Scans<T>(MobileSession session, string operation, string? site, Guid? id, byte[][]? frames,
        bool reconstruct, CancellationToken ct, double[]? anchors = null) => Read<T>(async () =>
    {
        // Keep binary frame parameters out of the social JSON actions, projections and EF query logging.
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();
            await using var command = connection.CreateCommand();
            // Legacy reads and withdrawals must still work during a rolling upgrade.
            command.CommandText = anchors is null ? """
                SELECT club.footvers_world_scans(@sid,@generation,@identity,@phone,@expires,
                    @club,@operation,@site,@id,@consent,@frames,@reconstruct)::text
                """ : """
                SELECT club.footvers_world_scans(@sid,@generation,@identity,@phone,@expires,
                    @club,@operation,@site,@id,@consent,@frames,@reconstruct,@anchors)::text
                """;
            if (anchors is not null)
                command.Parameters.AddWithValue("anchors", NpgsqlDbType.Array | NpgsqlDbType.Double, anchors);
            command.Parameters.AddWithValue("sid", session.DeviceSessionId);
            command.Parameters.AddWithValue("generation", session.TrainingGeneration);
            command.Parameters.AddWithValue("identity", session.IdentityId);
            command.Parameters.AddWithValue("phone", session.NormalizedPhone);
            command.Parameters.AddWithValue("expires", session.ExpiresAt);
            command.Parameters.AddWithValue("club", FootVersWorldService.Club);
            command.Parameters.AddWithValue("operation", operation);
            command.Parameters.Add("site", NpgsqlDbType.Text).Value = (object?)site ?? DBNull.Value;
            command.Parameters.Add("id", NpgsqlDbType.Uuid).Value = (object?)id ?? DBNull.Value;
            command.Parameters.AddWithValue("consent", operation == "submit");
            command.Parameters.AddWithValue("reconstruct", reconstruct);
            command.Parameters.Add("frames", NpgsqlDbType.Array | NpgsqlDbType.Bytea).Value = (object?)frames ?? DBNull.Value;
            return (string?)await command.ExecuteScalarAsync(ct) ?? throw new FootVersWorldException(FootVersFailure.Unavailable);
        }
        finally { await db.Database.CloseConnectionAsync(); }
    });
}
