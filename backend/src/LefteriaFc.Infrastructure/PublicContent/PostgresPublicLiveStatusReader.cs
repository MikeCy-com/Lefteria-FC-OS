using System.Data;
using System.Text.Json;
using LefteriaFc.Application.PublicContent;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Infrastructure.PublicContent;

/// <summary>
/// Reads ready imported public_sections fixture rows for lefteria_fc. It does
/// not call IPublicSectionsRepository.ReadAsync or read_native_match_fixtures.
/// </summary>
public sealed class PostgresPublicLiveStatusReader(LefteriaDbContext database) : IPublicLiveStatusReader
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public async Task<IReadOnlyList<PublicSectionFixture>> ReadAsync(CancellationToken ct)
    {
        var connectionString = database.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Live status storage is not configured.");

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var version = await IntegerAsync(connection, transaction, """
            SELECT snapshot_version FROM public_sections.current WHERE id = 'current'
            """, ct);
        if (version is null)
            throw new InvalidOperationException("Public sections snapshot is not ready.");

        int documentsCount;
        string digest;
        await using (var snapshot = Command(connection, transaction, """
            SELECT documents_count, base_public_digest, exported_at
            FROM public_sections.snapshots
            WHERE version = @version
            """))
        {
            snapshot.Parameters.AddWithValue("version", version.Value);
            await using var reader = await snapshot.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                throw new InvalidOperationException("Public sections snapshot is not ready.");
            documentsCount = reader.GetInt32(0);
            digest = reader.GetString(1);
            _ = reader.GetFieldValue<DateTimeOffset>(2);
        }

        if (await ScalarAsync(connection, transaction, """
            SELECT EXISTS(SELECT 1 FROM public_content.import_state WHERE digest = @digest)
            """, ct, ("digest", digest)) is not true)
            throw new InvalidOperationException("Public sections snapshot is not ready.");

        var stored = await IntegerAsync(connection, transaction, """
            SELECT count(*)::int FROM public_sections.documents WHERE snapshot_version = @version
            """, ct, ("version", version.Value));
        if (stored != documentsCount)
            throw new InvalidOperationException("Public sections snapshot is not ready.");

        var fixtures = new List<PublicSectionFixture>();
        await using (var rows = Command(connection, transaction, """
            SELECT data_json::text
            FROM public_sections.documents
            WHERE snapshot_version = @version AND organization_id = 'lefteria_fc' AND kind = 'fixture'
            """))
        {
            rows.Parameters.AddWithValue("version", version.Value);
            await using var reader = await rows.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var fixture = JsonSerializer.Deserialize<PublicSectionFixture>(reader.GetString(0), Json)
                    ?? throw new InvalidOperationException("Invalid live fixture projection.");
                if (fixture.OrganizationId != "lefteria_fc"
                    || string.IsNullOrWhiteSpace(fixture.Id)
                    || string.IsNullOrWhiteSpace(fixture.HomeTeam)
                    || string.IsNullOrWhiteSpace(fixture.AwayTeam)
                    || string.IsNullOrWhiteSpace(fixture.Status)
                    || string.IsNullOrWhiteSpace(fixture.TeamType)
                    || fixture.MatchDate == default)
                    throw new InvalidOperationException("Invalid live fixture projection.");
                fixtures.Add(fixture);
            }
        }

        await transaction.CommitAsync(ct);
        return fixtures;
    }

    private static async Task<int?> IntegerAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        CancellationToken ct,
        params (string Name, object Value)[] parameters)
    {
        var value = await ScalarAsync(connection, transaction, sql, ct, parameters);
        return value switch
        {
            null => null,
            int number => number,
            long number => checked((int)number),
            _ => throw new InvalidOperationException("Public sections snapshot is not ready.")
        };
    }

    private static async Task<object?> ScalarAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        CancellationToken ct,
        params (string Name, object Value)[] parameters)
    {
        await using var command = Command(connection, transaction, sql);
        foreach (var (name, parameter) in parameters)
            command.Parameters.AddWithValue(name, parameter);
        var value = await command.ExecuteScalarAsync(ct);
        return value is null || value is DBNull ? null : value;
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql) =>
        new(sql, connection, transaction) { CommandTimeout = 5 };
}
