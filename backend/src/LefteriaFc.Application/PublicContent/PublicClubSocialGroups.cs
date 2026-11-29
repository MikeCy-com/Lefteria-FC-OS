using System.Text.Json;

namespace LefteriaFc.Application.PublicContent;

public sealed record PublicClubSocialProjection(
    IReadOnlyList<PublicSectionSocial> FirstTeam,
    IReadOnlyList<PublicSectionSocial> Academy,
    IReadOnlyList<PublicSectionSocial> Legacy);

/// <summary>
/// Projects the original three public social groups from one organization's
/// imported branding. Another organization's document is ignored. An admin
/// club edit replaces only the unprefixed club group.
/// </summary>
public static class PublicClubSocialGroups
{
    private static readonly string[] Platforms = ["facebook", "instagram", "youtube", "twitter", "tiktok"];
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static PublicClubSocialProjection Project(string? brandingJson, string organizationId,
        IReadOnlyDictionary<string, string>? editedLegacyLinks)
    {
        if (string.IsNullOrWhiteSpace(brandingJson) || organizationId is not ("lefteria_fc" or "lefteria_fc_academy"))
            return new([], [], []);
        PublicSectionBranding? branding;
        try { branding = JsonSerializer.Deserialize<PublicSectionBranding>(brandingJson, Json); }
        catch (JsonException) { return new([], [], []); }
        if (branding is null || branding.OrganizationId != organizationId) return new([], [], []);
        var legacy = editedLegacyLinks is null ? branding.LegacySocials : FromDictionary(editedLegacyLinks);
        return new(Clean(branding.FirstTeamSocials), Clean(branding.AcademySocials), Clean(legacy));
    }

    private static IReadOnlyList<PublicSectionSocial> FromDictionary(IReadOnlyDictionary<string, string> links) =>
        Platforms.Where(platform => links.TryGetValue(platform, out var url) && url is not null)
            .Select(platform => new PublicSectionSocial(platform, links[platform])).ToArray();

    public static bool IsPublicHttps(string? value) => value is not null && value.Length <= 2048 && value == value.Trim() &&
        !value.Any(char.IsControl) && Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https" &&
        uri.UserInfo.Length == 0 && !string.IsNullOrEmpty(uri.Host);

    private static IReadOnlyList<PublicSectionSocial> Clean(IEnumerable<PublicSectionSocial>? rows)
    {
        if (rows is null) return [];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<PublicSectionSocial>();
        foreach (var row in rows)
        {
            if (row.Platform is null || !Platforms.Contains(row.Platform, StringComparer.Ordinal) || !seen.Add(row.Platform)) continue;
            if (!IsPublicHttps(row.Url)) continue;
            list.Add(new PublicSectionSocial(row.Platform, row.Url));
        }
        return list.OrderBy(row => Array.IndexOf(Platforms, row.Platform)).ToArray();
    }
}
