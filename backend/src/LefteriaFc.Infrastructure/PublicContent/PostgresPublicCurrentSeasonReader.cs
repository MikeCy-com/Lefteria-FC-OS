using System.Data;
using System.Text.Json;
using LefteriaFc.Application.PublicContent;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Infrastructure.PublicContent;

/// <summary>
/// Reads only published season rows from the current public-sections snapshot.
/// The snapshot projection is limited to the four columns granted to the
/// application role. A missing snapshot, a digest that is not in import state,
/// or a document-count mismatch is unavailable. This reader does not load the
/// rest of the public document.
/// </summary>
public sealed class PostgresPublicCurrentSeasonReader(LefteriaDbContext database) : IPublicCurrentSeasonReader
{
    // Do not let an omitted is_archived or is_current become a default false.
    // The importer serializes every projected field, including nullable dates.
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        RespectRequiredConstructorParameters = true
    };

    public async Task<string> ReadAsync(string organizationId, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var version = await database.Set<PublicSectionsCurrentRecord>().AsNoTracking()
            .Select(row => (int?)row.SnapshotVersion).SingleOrDefaultAsync(cancellationToken);
        if (version is null)
            throw new PublicCurrentSeasonUnavailableException();
        var snapshot = await database.Set<PublicSectionsSnapshotRecord>().AsNoTracking()
            .Where(row => row.Version == version)
            .Select(row => new { row.Version, row.DocumentsCount, row.BasePublicDigest, row.ExportedAt })
            .SingleOrDefaultAsync(cancellationToken);
        if (snapshot is null || snapshot.Version != version)
            throw new PublicCurrentSeasonUnavailableException();
        if (!await database.Set<PublicContentImportStateRecord>().AnyAsync(row => row.Digest == snapshot.BasePublicDigest, cancellationToken)
            || snapshot.DocumentsCount != await database.Set<PublicSectionsDocumentRecord>().CountAsync(row => row.SnapshotVersion == version, cancellationToken))
            throw new PublicCurrentSeasonUnavailableException();

        var rows = await database.Set<PublicSectionsDocumentRecord>().AsNoTracking()
            .Where(row => row.SnapshotVersion == version && row.OrganizationId == organizationId && row.Kind == "season")
            .Select(row => new { row.Id, row.OrganizationId, row.DataJson })
            .ToArrayAsync(cancellationToken);
        string? publishedName = null;
        foreach (var row in rows)
        {
            PublicSectionSeason? season;
            try { season = JsonSerializer.Deserialize<PublicSectionSeason>(row.DataJson, Json); }
            catch (JsonException) { throw new PublicCurrentSeasonUnavailableException(); }
            if (season is null || season.Id != row.Id || season.OrganizationId != row.OrganizationId
                || string.IsNullOrWhiteSpace(season.Name) || season.Name.Length > 100 || season.Name.Contains('\0')
                || season.Competitions is null)
                throw new PublicCurrentSeasonUnavailableException();
            if (season.IsCurrent && !season.IsArchived)
            {
                if (publishedName is not null)
                    throw new PublicCurrentSeasonUnavailableException();
                publishedName = season.Name;
            }
        }

        if (publishedName is null)
            throw new PublicCurrentSeasonUnavailableException();
        await transaction.CommitAsync(cancellationToken);
        return publishedName;
    }
}
