using System.Text.Json;
using LefteriaFc.Application.PublicContent;

namespace LefteriaFc.PolicyChecks;

internal static class PublicClubSocialGroupChecks
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static IEnumerable<(string Name, Action Check)> Checks()
    {
        yield return ("Public social groups keep the original three prefixes for one organization", () =>
        {
            var projected = PublicClubSocialGroups.Project(Branding("lefteria_fc"), "lefteria_fc", null);
            Equal(["https://facebook.com/first"], projected.FirstTeam.Select(row => row.Url));
            Equal(["https://instagram.com/academy"], projected.Academy.Select(row => row.Url));
            Equal(["https://youtube.com/club"], projected.Legacy.Select(row => row.Url));
        });
        yield return ("Public social groups drop unsafe URLs and another organization", () =>
        {
            var projected = PublicClubSocialGroups.Project(Branding("lefteria_fc", unsafeUrls: true), "lefteria_fc", null);
            Equal(0, projected.FirstTeam.Count);
            Equal(0, projected.Academy.Count);
            Equal(0, PublicClubSocialGroups.Project(Branding("lefteria_fc_academy"), "lefteria_fc", null).Legacy.Count);
            Require(PublicClubSocialGroups.Project("{", "lefteria_fc", null).FirstTeam.Count == 0);
            Require(PublicClubSocialGroups.Project(null, "lefteria_fc", null).Legacy.Count == 0);
        });
        yield return ("A club edit replaces only the unprefixed social group", () =>
        {
            var edited = new Dictionary<string, string>
            {
                ["facebook"] = "https://facebook.com/edited",
                ["youtube"] = "javascript:alert(1)",
                ["tiktok"] = "http://tiktok.com/plain"
            };
            var projected = PublicClubSocialGroups.Project(Branding("lefteria_fc"), "lefteria_fc", edited);
            Equal(["https://facebook.com/first"], projected.FirstTeam.Select(row => row.Url));
            Equal(["https://facebook.com/edited"], projected.Legacy.Select(row => row.Url));
        });
    }

    private static string Branding(string organization, bool unsafeUrls = false) =>
        JsonSerializer.Serialize(new PublicSectionBranding("club", organization, "Lefteria", null, null, null, null, null, null, null, null, null, null, null,
            [new(unsafeUrls ? "facebook" : "facebook", unsafeUrls ? "javascript:alert(1)" : "https://facebook.com/first")],
            [new("instagram", unsafeUrls ? "http://instagram.com/academy" : "https://instagram.com/academy")],
            [new("not-a-network", "https://example.com/no"), new("youtube", unsafeUrls ? " https://youtube.com/club" : "https://youtube.com/club")]), Json);

    private static void Equal(IEnumerable<string> expected, IEnumerable<string> actual)
    {
        if (!expected.SequenceEqual(actual)) throw new InvalidOperationException("Public social projection mismatch.");
    }

    private static void Equal(int expected, int actual)
    {
        if (expected != actual) throw new InvalidOperationException($"Expected {expected}; observed {actual}.");
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Public social projection rejected a safe case.");
    }
}
