namespace LefteriaFc.Application.PublicContent;

/// <summary>
/// Anonymous changelog document. Planned rows are never included. The version
/// comes from configuration, not from a compiled product number.
/// </summary>
public sealed record PublicChangelogDocument(string Version, IReadOnlyList<PublicChangelogEntry> Items);

public sealed record PublicChangelogEntry(
    Guid Id,
    string Version,
    string Title,
    string Summary,
    IReadOnlyList<string> Items,
    string Type,
    string Status,
    DateOnly? ReleasedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>
/// Reads at most 100 released or in-progress changelog rows. The call must not insert.
/// </summary>
public interface IPublicChangelogReader
{
    Task<IReadOnlyList<PublicChangelogEntry>> ReadAsync(CancellationToken ct);
}
