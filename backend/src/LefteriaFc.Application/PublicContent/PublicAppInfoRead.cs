namespace LefteriaFc.Application.PublicContent;

/// <summary>
/// Anonymous Android package availability. A published row has no bytes.
/// iOS stays unavailable, and rebuild preview fields are never returned.
/// </summary>
public sealed record PublicAppInfoDocument(
    bool AndroidAvailable,
    string? Version,
    int? VersionCode,
    long SizeBytes,
    DateTimeOffset? UpdatedAt,
    bool IosAvailable,
    string? IosAppStoreUrl);

/// <summary>
/// Reads the single published package row. The call must not insert.
/// </summary>
public interface IPublicAppInfoReader
{
    Task<PublicAppInfoDocument> ReadAsync(CancellationToken ct);
}
