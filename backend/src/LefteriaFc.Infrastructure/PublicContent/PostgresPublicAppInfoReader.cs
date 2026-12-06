using LefteriaFc.Application.PublicContent;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Infrastructure.PublicContent;

/// <summary>
/// Executes only public_content.read_public_app_info(). The runtime role has
/// no direct privilege on public_content.android_app_packages.
/// </summary>
public sealed class PostgresPublicAppInfoReader(LefteriaDbContext database) : IPublicAppInfoReader
{
    public async Task<PublicAppInfoDocument> ReadAsync(CancellationToken ct)
    {
        var connectionString = database.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("App package storage is not configured.");

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            """
            SELECT version, version_code, size_bytes, updated_at
            FROM public_content.read_public_app_info()
            """,
            connection)
        { CommandTimeout = 5 };
        await using var reader = await command.ExecuteReaderAsync(ct);
        PublicAppInfoDocument? published = null;
        while (await reader.ReadAsync(ct))
        {
            if (published is not null)
                throw new InvalidOperationException("App info read returned more than one published package.");
            var version = reader.GetString(0);
            var versionCode = reader.GetInt32(1);
            var sizeBytes = reader.GetInt64(2);
            if (version.Length is < 1 or > 40 || version != version.Trim()
                || versionCode < 1 || sizeBytes is < 1 or > 209715200)
                throw new InvalidOperationException("App info read returned an invalid package.");
            published = new PublicAppInfoDocument(
                true,
                version,
                versionCode,
                sizeBytes,
                reader.GetFieldValue<DateTimeOffset>(3),
                false,
                null);
        }

        return published ?? new PublicAppInfoDocument(false, null, null, 0, null, false, null);
    }
}
