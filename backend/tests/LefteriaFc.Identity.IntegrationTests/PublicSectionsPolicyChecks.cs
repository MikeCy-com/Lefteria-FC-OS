using System.Text.Json;
using System.Text.Json.Nodes;
using LefteriaFc.Api.PublicContent;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Application.PublicContent;
using LefteriaFc.Application.Roster;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class PublicSectionsPolicyChecks
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private static void VerifyStadiumBoards()
    {
        const string academy = "lefteria_fc_academy";
        var sponsor = new { key = new string('b', 64), audience = "all_ages", theme = "gold", start = "2026-12-01", end = "2026-12-31" };
        string json = JsonSerializer.Serialize(new { version = 1, active = true, seconds = 8, effect = "fade", slots = new[] { sponsor } });
        static WebsitePageContent Page(string value) =>
            new("PlayerX", "", "", "", "hidden", 0, [new WebsiteBlock("paragraph", value, null)]);
        static void Denied(string owner, WebsitePageContent page)
        {
            try { StadiumBoards.Validate(owner, StadiumBoards.Slug, page); }
            catch (WebAdminException error) when (error.Status == 422) { return; }
            throw new InvalidOperationException("Unexpected stadium configuration accepted");
        }
        var approved = Page(json);
        approved.Validate();
        StadiumBoards.Validate(academy, StadiumBoards.Slug, approved);
        StadiumBoards.Validate("lefteria_fc", "another-page", Page("ordinary content"));
        Denied("lefteria_fc", approved);
        Denied(academy, approved with { MenuParent = "root" });
        Denied(academy, Page("{"));
        Denied(academy, Page(json.Replace("all_ages", "adults")));
        Denied(academy, Page(json.Replace("2026-12-01", "2027-01-01")));
        Denied(academy, Page(json.Replace("2026-12-31", "2026-02-31")));
        Denied(academy, Page(json.Replace("fade", "flash")));
        Denied(academy, Page(json.Replace("seconds\":8", "seconds\":3")));
        Denied(academy, Page(json.Replace(sponsor.key, "https://invalid.example")));
        Denied(academy, Page(json.Replace("]}", "," + JsonSerializer.Serialize(sponsor) + "]}")));
    }

    private static void VerifyPublishedRouteLayouts()
    {
        const string academy = "lefteria_fc_academy";
        const string club = "lefteria_fc";
        const string academySlug = "canonical-academy-sections";
        static WebsitePageContent Page(params string[] ids) =>
            new("Route", "", "", "", "hidden", 0, [], NativeSections: new WebsiteNativeSectionLayout(
                1, ids.Select(id => new WebsiteNativeSectionPlacement(id.TrimStart('-'), !id.StartsWith('-'))).ToArray()));
        static void Denied(string owner, string slug, WebsitePageContent page)
        {
            try { WebsitePageEndpoints.ValidateNativeSectionLayout(owner, slug, page); }
            catch (WebAdminException error) when (error.Status == 422) { return; }
            throw new InvalidOperationException($"Unexpected layout accepted for {owner} {slug}");
        }
        foreach (var route in new[] { "news", "events", "contact", "shop" })
        {
            var slug = $"canonical-{route}-sections";
            var placements = Page("editorial", route + "-content");
            WebsitePageEndpoints.ValidateNativeSectionLayout(club, slug, placements);
            if (route == "shop") Denied(academy, slug, placements);
            else WebsitePageEndpoints.ValidateNativeSectionLayout(academy, slug, placements);
            Denied("unknown", slug, placements);
            Denied(club, slug, Page("editorial", "-" + route + "-content"));
            Denied(club, slug, Page("editorial", "editorial"));
        }
        string[] academyIds = ["editorial", "-academy-stats", "academy-enquiry", "academy-sponsors",
            "academy-reviews", "academy-program", "academy-groups", "academy-story", "academy-fixtures"];
        WebsitePageEndpoints.ValidateNativeSectionLayout(academy, academySlug, Page(academyIds));
        Denied(club, academySlug, Page(academyIds));
        const string homeSlug = "canonical-home-sections";
        var home = Page("hero","news","match-center","standings","destinations","editorial","birthdays",
            "player-of-the-month","academy-spotlight","sideline-promo","reviews","sponsors");
        var start = new DateOnly(2026, 12, 27);
        var creative = new WebsitePublicCreative("all_ages",new string('b',64));
        var sponsor = new WebsiteSponsorWindow(start,start,creative);
        var product = new WebsiteShopWindow(start,start,"product",creative);
        var layout = home.NativeSections! with { SponsorWindow = sponsor, ShopWindow = product,
            MatchReport = new("club-final","club-story") };
        WebsitePageEndpoints.ValidateNativeSectionLayout(club, homeSlug, home with { NativeSections = layout });
        var academyPage = Page(academyIds);
        var academyLayout = academyPage.NativeSections! with { SponsorWindow = sponsor };
        WebsitePageEndpoints.ValidateNativeSectionLayout(academy, academySlug, academyPage with { NativeSections = academyLayout });
        Denied(academy, academySlug, academyPage with { NativeSections = academyLayout with { ShopWindow = product } });
        Denied(academy, academySlug, academyPage with { NativeSections = academyLayout with { MatchReport = layout.MatchReport } });
        Denied(club, homeSlug, home with { NativeSections = layout with { MatchReport = new("club-final","../story") } });
        Denied(club, homeSlug, home with { NativeSections = layout with { ShopWindow = product with { Product = null } } });
        Denied(club, homeSlug, home with { NativeSections = layout with { SponsorWindow = sponsor with { EndsOn = start.AddDays(-1) } } });
        foreach (var invalid in new[]{creative with { Audience = "adult" }, creative with { Key = "free-text" }})
        {
            Denied(club, homeSlug, home with { NativeSections = layout with { ShopWindow = product with { Product = invalid } } });
            Denied(club, homeSlug, home with { NativeSections = layout with { SponsorWindow = sponsor with { Sponsor = invalid } } });
        }
        foreach (var required in new[] { "academy-enquiry", "academy-groups", "academy-fixtures" })
            Denied(academy, academySlug, Page(academyIds.Select(id => id == required ? "-" + id : id).ToArray()));
    }

    public static void Run()
    {
        HomepageBirthdayChecks.Run();
        VerifyPublishedRouteLayouts();
        VerifyStadiumBoards();
        var bytes = Fixture();
        var plan = PublicSectionsImportValidator.Validate(bytes);
        Check(plan.ManifestBytes.AsSpan().SequenceEqual(bytes), "Original source bytes must remain recoverable.");
        var players = plan.Documents.Where(row => row.Kind == "player")
            .Select(row => JsonSerializer.Deserialize<PublicSectionPlayer>(row.Json, Json)!).ToArray();
        Check(players.Length == 3, "Only the eligible source roster must be public.");
        var first = players.Single(row => row.Id == "first");
        Check(first.Name == "First Public Player" && first.Statistics?.Goals == 0 && first.Statistics.Assists is null,
            "Recorded zero and unknown statistics must remain distinct.");
        var child = players.Single(row => row.Id == "child");
        Check(child.Name == "Ανδρέας Πα." && child.OrganizationId == "lefteria_fc_academy" && child.Statistics is null,
            "Academy names must be abbreviated before the public DTO, and missing statistics must stay unavailable.");
        Check(child.Bio is null && child.Nationality is null && child.PreviousClubs.Count == 0 && child.Height is null,
            "Private Academy profile fields must not reach the public projection.");
        Check(players.Single(row => row.Id == "no-dob").Age is null,
            "A missing DOB cannot silently remove an otherwise published player.");
        Check(plan.Documents.Any(row => row.Kind == "staff" && row.Id == "coach"),
            "A missing DOB cannot remove an otherwise public coach.");
        var safe = string.Join('\n', plan.Documents.Select(row => row.Json));
        foreach (var value in new[] { "Παπαδόπουλος", "sentinel-private", "date_of_birth", "parent_phone", "registration_number", "medical_notes" })
            Check(!safe.Contains(value, StringComparison.Ordinal), "A private source field leaked to the public JSON.");
        Check(plan.Source.Any(row => row.Json.Contains("sentinel-private", StringComparison.Ordinal)), "Private source evidence must not be discarded.");
        Check(plan.Issues.Any(row => row.Code == "academy_group_reference") && plan.Issues.Any(row => row.Code == "integer_value"),
            "Malformed statistics and orphan memberships require explicit reconciliation issues.");
        CheckArchivePrivacy();
        CheckStandingCompetition();
        try { PublicSectionsImportValidator.Validate(Fixture(duplicate: true)); }
        catch (RosterImportValidationException) { Console.WriteLine("PASS public sections: eligible roster, Academy profile/archive privacy, recorded statistics, raw evidence and invalid-source refusal."); return; }
        throw new InvalidOperationException("Duplicate source identities must refuse the snapshot.");
    }

    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

    private static void CheckStandingCompetition()
    {
        foreach (var blank in new[] { "", " \t " })
        {
            var plan = PublicSectionsImportValidator.Validate(StandingFixture(blank));
            var live = JsonSerializer.Deserialize<PublicSectionStanding>(plan.Documents.Single(row => row.Kind == "standing").Json, Json)!;
            var archive = JsonSerializer.Deserialize<PublicSectionArchive>(plan.Documents.Single(row => row.Kind == "archive").Json, Json)!;
            foreach (var standing in new[] { live, archive.Standings.Single() })
                Check(standing.Competition == "" && standing.TeamName == "Recorded standing" && standing.Played == 12 && standing.Won == 5 &&
                    standing.Drawn == 4 && standing.Lost == 3 && standing.GoalsFor == 18 && standing.GoalsAgainst == 20 &&
                    standing.GoalDifference == -2 && standing.Points == 19 && standing.Season == "2025/26" && standing.Form == "WDLDW",
                    "An explicit unknown competition label must preserve every recorded live/archive standing statistic.");
            Check(!plan.Issues.Any(row => row.Collection is "standings" or "archived_seasons"), "A valid blank competition must not quarantine standings or its whole archive.");
            Check(plan.Source.Any(row => row.Collection == "standings" && row.Json.Contains("sentinel-standing-private", StringComparison.Ordinal)),
                "Blank-label source evidence must remain whole.");
            Check(!string.Join('\n', plan.Documents.Select(row => row.Json)).Contains("sentinel-standing-private", StringComparison.Ordinal),
                "Accepting a blank label must not publish private standing metadata.");
        }
        foreach (var (include, value, code) in new (bool, object?, string)[]
        {
            (false, null, "required_value"), (true, null, "required_value"), (true, 123, "string_type"),
            (true, new string('x', 201), "string_length"), (true, "invalid\0label", "string_length")
        })
        {
            var plan = PublicSectionsImportValidator.Validate(StandingFixture(value, include));
            Check(!plan.Documents.Any(row => row.Kind is "standing" or "archive"), "A malformed competition must not publish a misleading standing or partial archive.");
            Check(plan.Issues.Any(row => row.Collection == "standings" && row.Code == code) &&
                plan.Issues.Any(row => row.Collection == "archived_seasons" && row.Code == code),
                "Malformed live and archived standings require explicit reconciliation issues.");
            Check(plan.Source.Any(row => row.Collection == "archived_seasons" && row.Json.Contains("sentinel-standing-private", StringComparison.Ordinal)),
                "Quarantined archive evidence must remain recoverable.");
            var safe = string.Join('\n', plan.Documents.Select(row => row.Json));
            Check(!safe.Contains("sentinel-standing-private", StringComparison.Ordinal) && !safe.Contains("Παπαδόπουλος", StringComparison.Ordinal),
                "A malformed standing must not weaken archive or Academy privacy.");
        }
    }

    private static byte[] StandingFixture(object? competition, bool include = true)
    {
        var standing = new Dictionary<string, object?>
        {
            ["id"] = "standing", ["team_name"] = "Recorded standing", ["played"] = 12, ["won"] = 5, ["drawn"] = 4, ["lost"] = 3,
            ["goals_for"] = 18, ["goals_against"] = 20, ["goal_difference"] = -2, ["points"] = 19,
            ["season"] = "2025/26", ["form"] = "WDLDW", ["private_notes"] = "sentinel-standing-private"
        };
        if (include) standing["competition"] = competition;
        var archivedStanding = new Dictionary<string, object?>(standing) { ["id"] = "archive-standing" };
        var root = JsonNode.Parse(Fixture())!.AsObject();
        root["standings"] = JsonSerializer.SerializeToNode(new[] { standing });
        root["archived_seasons"] = JsonSerializer.SerializeToNode(new[]
        { new { id = "standing-archive", season_id = "season", season_name = "2025-2026", standings = new[] { archivedStanding } } });
        return JsonSerializer.SerializeToUtf8Bytes(root);
    }

    private static void CheckArchivePrivacy()
    {
        foreach (var (marker, code) in new[] { ("First Team", "archive_player_scope_conflict"), ("Academi", "archive_player_team_type") })
        {
            var refused = PublicSectionsImportValidator.Validate(Fixture(archiveTeamType: marker));
            Check(!refused.Documents.Any(row => row.Kind == "archive"), "An ambiguous archive must not publish a partial season or player name.");
            Check(refused.Issues.Any(row => row.Collection == "archived_seasons" && row.Code == code), "Unsafe archive scope must retain an explicit reconciliation issue.");
            using var evidence = JsonDocument.Parse(refused.Source.Single(row => row.Collection == "archived_seasons").Json);
            Check(evidence.RootElement.GetProperty("player_stats")[0].GetProperty("name").GetString() == "Ανδρέας Παπαδόπουλος",
                "Quarantined archive evidence must remain recoverable.");
        }
        foreach (var marker in new string?[] { "Academy", null })
        {
            var valid = PublicSectionsImportValidator.Validate(Fixture(archiveTeamType: marker, includeArchive: true));
            var archive = valid.Documents.Where(row => row.Kind == "archive")
                .Select(row => JsonSerializer.Deserialize<PublicSectionArchive>(row.Json, Json)!).Single();
            Check(archive.OrganizationId == "lefteria_fc_academy" && archive.PlayerStats.Single().Name == "Ανδρέας Πα." && archive.TopScorerName == "Ανδρέας Πα.",
                "A valid or identity-resolved Academy archive must abbreviate both the player and top scorer names.");
            Check(!valid.Issues.Any(row => row.Collection == "archived_seasons"), "A valid Academy archive must remain available.");
        }
    }

    private static byte[] Fixture(bool duplicate = false, string? archiveTeamType = null, bool includeArchive = false)
    {
        var first = new { id = "first", name = "First Public Player", number = 9, is_active = true, team_type = "First Team",
            statistics = new { appearances = 4, goals = 0 }, medical_notes = "sentinel-private", registration_number = "sentinel-private" };
        var players = new List<object>
        {
            first,
            new { id = "child", name = "Ανδρέας Παπαδόπουλος", number = 7, is_active = true, team_type = "Academy", academy_group_ids = new[] { "u12" },
                date_of_birth = "2016-01-02", parent_phone = "sentinel-private", bio = "sentinel-private", nationality = "sentinel-private", height = "sentinel-private" },
            new { id = "no-dob", name = "Published Without Birthday", number = 8, is_active = true, team_type = "First Team" },
            new { id = "inactive", name = "Excluded", number = 1, is_active = false },
            new { id = "archived", name = "Excluded", number = 1, is_active = true, is_archived = true },
            new { id = "transferred", name = "Excluded", number = 1, is_active = true, is_transferred = true },
            new { id = "orphan", name = "Unresolved Group", number = 1, is_active = true, team_type = "Academy", academy_group_ids = new[] { "missing" } },
            new { id = "invalid-stats", name = "Invalid Statistics", number = 1, is_active = true, statistics = new { goals = "unknown" } }
        };
        if (duplicate) players.Add(first);
        var root = new Dictionary<string, object?>
        {
            ["schema_version"] = 1, ["snapshot_version"] = 1, ["source_repository"] = ValidatedPublicContentImport.Repository,
            ["source_commit"] = new string('a', 40), ["base_public_sha256"] = new string('b', 64),
            ["exported_at"] = "2026-10-31T00:00:00Z", ["complete_collections"] = PublicSectionsImportValidator.Collections
        };
        foreach (var collection in PublicSectionsImportValidator.Collections) root[collection] = Array.Empty<object>();
        root["players"] = players;
        root["academy_groups"] = new[] { new { id = "u12", name = "U12", coach_id = "coach" } };
        root["staff"] = new[] { new { id = "coach", name = "Public Coach", role = "Head Coach", team_type = "Academy", is_active = true, academy_group_ids = new[] { "u12" }, phone = "sentinel-private" } };
        if (includeArchive || archiveTeamType is not null)
            root["archived_seasons"] = new[] { new { id = "season-archive", season_id = "season", season_name = "2025-2026",
                player_stats = new[] { new { player_id = "child", name = "Ανδρέας Παπαδόπουλος", number = 7, team_type = archiveTeamType, statistics = new { goals = 3 } } } } };
        return JsonSerializer.SerializeToUtf8Bytes(root);
    }
}
