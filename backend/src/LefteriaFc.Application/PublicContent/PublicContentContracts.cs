namespace LefteriaFc.Application.PublicContent;

// These DTOs are deliberate public allowlists. Source credentials, bank details,
// contacts for players/guardians, medical records and RSVP data are never members.
public sealed record PublicClub(string Id, string OrganizationId, string Name, string? GreekName,
    int? Founded, string? Description, string? Motto, string? History, string? LogoUrl,
    string? StadiumImageUrl, string? City, string? Country, string? Address, string? Email,
    string? Phone, string? Website, IReadOnlyDictionary<string, string> SocialLinks);
public sealed record PublicTeam(string Id, string OrganizationId, string Name, string? Level,
    string? Description, string? BannerUrl)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? PublicSlug { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? PublicSlugAliases { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? PublicLegacyIdAvailable { get; init; }
}
public sealed record PublicAcademyGroup(string Id, string OrganizationId, string Name, string? AgeRange,
    string? City, string? LocationName, string? TrainingSchedule, string? Description,
    string? BannerUrl, string? Season, int DisplayOrder,
    string? CityId = null, string? LocationId = null, string? CitySlug = null, string? LocationSlug = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? PublicSlug { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? PublicSlugAliases { get; init; }
}
public sealed record PublicArticle(string Id, string OrganizationId, string Title, string Content,
    string Excerpt, string? ImageUrl, string Category, string Audience, bool IsFeatured, DateTimeOffset? CreatedAt)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? PublicSlug { get; init; }
}
public sealed record PublicFixture(string Id, string OrganizationId, string HomeTeam, string AwayTeam,
    string? HomeTeamLogo, string? AwayTeamLogo, int? HomeScore, int? AwayScore,
    DateOnly MatchDate, string? MatchTime, string? Venue, string? Competition, string Status,
    string? TeamId, string? AcademyGroupId)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? MvpClosesAt { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? PublicSlug { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? PublicSlugAliases { get; init; }
}
public sealed record PublicSiteResult(string OrganizationId, PublicClub? Club,
    IReadOnlyList<PublicTeam> Teams, IReadOnlyList<PublicAcademyGroup> AcademyGroups,
    IReadOnlyList<PublicArticle> News, IReadOnlyList<PublicFixture> Fixtures)
{
    // Read-time metadata is separate from immutable imported fixture JSON.
    public DateTimeOffset? GeneratedAt { get; init; }
    public string? TimeZone { get; init; }
    public IReadOnlyList<PublicFixtureInstant>? FixtureClock { get; init; }
    // Imported club-profile prefixes. Empty when that organization's branding
    // snapshot is absent; the public footer then uses club.social_links only.
    public IReadOnlyList<PublicSectionSocial> FirstTeamSocials { get; init; } = [];
    public IReadOnlyList<PublicSectionSocial> AcademySocials { get; init; } = [];
    public IReadOnlyList<PublicSectionSocial> LegacySocials { get; init; } = [];
}
public sealed record PublicAcademyNavigation(string OrganizationId, IReadOnlyList<PublicAcademyGroup> AcademyGroups);
public sealed record PublicMatchLookup(PublicFixture Fixture, DateTimeOffset? KickoffAt);
public sealed record PublicFixtureInstant(string Id, DateTimeOffset? KickoffAt);
public sealed record PublicNewsCategory(string Name, int Count);
public sealed record PublicNewsResult(IReadOnlyList<PublicArticle> Items, int Total, int Offset, int Limit)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<PublicNewsCategory>? Categories { get; init; }
}
public sealed record PublicContentError(string Detail, string Code);

public interface IPublicContentRepository
{
    Task<PublicAcademyNavigation?> ReadAcademyNavigationAsync(CancellationToken token);
    Task<IReadOnlyList<PublicFixture>?> ReadMatchAsync(string selector, CancellationToken token);
    Task<PublicSiteResult?> ReadAsync(string organizationId, CancellationToken token, DateTimeOffset? matchRoutesAt = null);
    Task<IReadOnlyList<PublicArticle>?> ReadNewsAsync(string? organizationId, CancellationToken token, string? articleId = null);
}

public sealed class PublicContentService(IPublicContentRepository repository)
{
    public Task<IReadOnlyList<PublicFixture>?> GetMatchAsync(string selector, CancellationToken token) =>
        repository.ReadMatchAsync(selector, token);

    public Task<PublicAcademyNavigation?> GetAcademyNavigationAsync(CancellationToken token) =>
        repository.ReadAcademyNavigationAsync(token);

    public static bool IsOrganization(string value) => value is "lefteria_fc" or "lefteria_fc_academy";

    public async Task<PublicSiteResult?> GetSiteAsync(string organizationId, CancellationToken token, DateTimeOffset? matchRoutesAt = null)
    {
        if (!IsOrganization(organizationId)) throw new ArgumentException("Unknown public organization.");
        return await repository.ReadAsync(organizationId, token, matchRoutesAt);
    }

    public Task<IReadOnlyList<PublicArticle>?> GetNewsAsync(string? organizationId, CancellationToken token, string? articleId = null)
    {
        if (organizationId is not null && !IsOrganization(organizationId)) throw new ArgumentException("Unknown public organization.");
        return repository.ReadNewsAsync(organizationId, token, articleId);
    }
}
