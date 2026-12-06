using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LefteriaFc.Application.PublicContent;

public sealed record PublicLiveStatusCard(
    string Id,
    string HomeTeam,
    string AwayTeam,
    int? HomeScore,
    int? AwayScore,
    string TeamType);

public sealed record PublicLiveStatusDocument
{
    [JsonPropertyName("live")]
    public required bool Live { get; init; }

    [JsonPropertyName("fixture"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PublicLiveStatusCard? Fixture { get; init; }
}

public interface IPublicLiveStatusReader
{
    Task<IReadOnlyList<PublicSectionFixture>> ReadAsync(CancellationToken ct);
}

public static class PublicLiveStatusSelector
{
    public static PublicLiveStatusDocument Select(IReadOnlyList<PublicSectionFixture> rows)
    {
        var match = rows.Where(IsLiveFirstTeam)
            .OrderBy(row => row.MatchDate)
            .ThenBy(row => row.MatchTime ?? "", StringComparer.Ordinal)
            .ThenBy(row => row.Id, StringComparer.Ordinal)
            .FirstOrDefault();
        return match is null
            ? new PublicLiveStatusDocument { Live = false }
            : new PublicLiveStatusDocument
            {
                Live = true,
                Fixture = new PublicLiveStatusCard(
                    match.Id, match.HomeTeam, match.AwayTeam, match.HomeScore, match.AwayScore, match.TeamType)
            };
    }

    private static bool IsLiveFirstTeam(PublicSectionFixture row) =>
        row.OrganizationId == "lefteria_fc"
        && row.Status == "Live"
        && row.TeamType == "First Team"
        && string.IsNullOrWhiteSpace(row.AcademyGroupId)
        && !Regex.IsMatch(
            row.TeamType + " " + (row.Competition ?? ""),
            "academy|ακαδημ",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
