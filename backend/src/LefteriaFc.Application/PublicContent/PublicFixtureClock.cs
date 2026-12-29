using System.Globalization;

namespace LefteriaFc.Application.PublicContent;

public static class PublicFixtureClock
{
    public const string TimeZone = "Asia/Nicosia";
    private static readonly TimeZoneInfo ClubTimeZone = TimeZoneInfo.FindSystemTimeZoneById(TimeZone);

    public static PublicFixture[] SelectSiteFixtures(IReadOnlyCollection<PublicFixture> candidates, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, ClubTimeZone).DateTime);
        return candidates.Select(row => new
            {
                Row = row,
                // Never let fifty future games displace an official live game or today's final.
                Priority = row.Status is "Live" or "Half Time" ? 0 :
                    row.MatchDate == today && row.Status == "Completed" && row.HomeScore >= 0 && row.AwayScore >= 0 ? 1 : 2,
                Future = KickoffAt(row.MatchDate,row.MatchTime) is { } kickoff
                    ? kickoff > now : row.MatchTime is null && row.MatchDate >= today
            }).OrderBy(item => item.Priority)
            .ThenBy(item => item.Future ? 0 : 1)
            .ThenBy(item => item.Future ? item.Row.MatchDate.DayNumber : -item.Row.MatchDate.DayNumber)
            .ThenBy(item => item.Row.MatchTime,StringComparer.Ordinal).ThenBy(item => item.Row.Id,StringComparer.Ordinal)
            .Take(50).Select(item=>item.Row).ToArray();
    }

    // This is a read view only. The imported wall date/time and original bytes
    // remain unchanged; a missing, invalid or ambiguous kickoff has no offset.
    public static DateTimeOffset? KickoffAt(DateOnly date, string? time)
    {
        if (time is null || !TimeOnly.TryParseExact(time, ["HH:mm", "HH:mm:ss"], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var clock)) return null;
        var wall = date.ToDateTime(clock, DateTimeKind.Unspecified);
        if (ClubTimeZone.IsInvalidTime(wall) || ClubTimeZone.IsAmbiguousTime(wall)) return null;
        return new DateTimeOffset(wall, ClubTimeZone.GetUtcOffset(wall)).ToUniversalTime();
    }
}
