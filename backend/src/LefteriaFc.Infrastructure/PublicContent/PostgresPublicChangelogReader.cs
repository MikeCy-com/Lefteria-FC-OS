using LefteriaFc.Application.PublicContent;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Infrastructure.PublicContent;

/// <summary>
/// Executes only public_content.read_public_changelog(). The runtime role has
/// no direct privilege on public_content.changelog_entries.
/// </summary>
public sealed class PostgresPublicChangelogReader(LefteriaDbContext database) : IPublicChangelogReader
{
    public async Task<IReadOnlyList<PublicChangelogEntry>> ReadAsync(CancellationToken ct)
    {
        var connectionString = database.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Changelog storage is not configured.");

        var items = new List<PublicChangelogEntry>(100);
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            """
            SELECT id, version, title, summary, items, entry_type, status, released_at, created_at, updated_at
            FROM public_content.read_public_changelog()
            """,
            connection)
        { CommandTimeout = 5 };
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            if (items.Count == 100)
                throw new InvalidOperationException("Changelog read exceeded its public cap.");
            var status = reader.GetString(6);
            if (status is not ("released" or "wip"))
                throw new InvalidOperationException("Changelog read returned a non-public status.");
            var notes = reader.GetFieldValue<string[]>(4);
            items.Add(new PublicChangelogEntry(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                notes,
                reader.GetString(5),
                status,
                reader.IsDBNull(7) ? null : DateOnly.FromDateTime(reader.GetDateTime(7)),
                reader.GetFieldValue<DateTimeOffset>(8),
                reader.GetFieldValue<DateTimeOffset>(9)));
        }

        return items;
    }
}
