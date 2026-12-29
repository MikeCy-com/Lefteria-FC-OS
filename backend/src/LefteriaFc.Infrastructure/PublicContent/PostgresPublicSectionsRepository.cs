using System.Data;
using Npgsql;
using System.Text.Json;
using LefteriaFc.Application.PublicContent;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LefteriaFc.Infrastructure.PublicContent;

public sealed class PostgresPublicSectionsRepository(LefteriaDbContext database, TimeProvider clock) : IPublicSectionsRepository
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private sealed record FixtureRecordFacts(string Id, string GroupId, string? RecordedSeason, bool? ClubIsHome, string? RecordedMatchCategory);

    public Task<PublicSectionsResult?> ReadAsync(string organizationId, CancellationToken token) =>
        ReadAsync(organizationId, PublicSectionsProjection.Full, token);

    public async Task<PublicSectionsResult?> ReadAsync(string organizationId, PublicSectionsProjection projection, CancellationToken token)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var version = await database.Set<PublicSectionsCurrentRecord>().AsNoTracking().Select(row => (int?)row.SnapshotVersion).SingleOrDefaultAsync(token);
        if (version is null) return null;
        // Source counts, issues and provenance are owner-only columns. Read only
        // the exact readiness projection granted to the application role.
        var snapshot = await database.Set<PublicSectionsSnapshotRecord>().AsNoTracking().Where(row => row.Version == version)
            .Select(row => new { row.Version, row.DocumentsCount, row.BasePublicDigest, row.ExportedAt }).SingleOrDefaultAsync(token);
        if (snapshot is null || !await database.Set<PublicContentImportStateRecord>().AnyAsync(row => row.Digest == snapshot.BasePublicDigest, token) ||
            snapshot.DocumentsCount != await database.Set<PublicSectionsDocumentRecord>().CountAsync(row => row.SnapshotVersion == version, token)) return null;

        // Check the whole snapshot above, then restrict materialization before reading any document bodies.
        var query = database.Set<PublicSectionsDocumentRecord>().AsNoTracking()
            .Where(row => row.SnapshotVersion == version && row.OrganizationId == organizationId);
        if (projection == PublicSectionsProjection.Home)
        {
            string[] kinds = organizationId == "lefteria_fc"
                ? ["review", "sponsor", "standing", "season", "product", "player", "potm"]
                : ["review", "sponsor"];
            query = query.Where(row => kinds.Contains(row.Kind) ||
                (organizationId == "lefteria_fc" && row.Kind == "module" && row.Id == "potm"));
        }
        else if (projection == PublicSectionsProjection.Fixtures)
            query = query.Where(row => row.Kind == "fixture" || (row.Kind == "module" && row.Id == "fixture"));
        var rows = await query.ToArrayAsync(token);
        T[] Read<T>(string kind) where T : class => rows.Where(row => row.Kind == kind).OrderBy(row => row.DisplayOrder).ThenBy(row => row.Id, StringComparer.Ordinal)
            .Select(row => JsonSerializer.Deserialize<T>(row.DataJson, Json) ?? throw new InvalidOperationException("Invalid public section projection.")).ToArray();
        PublicSectionFixtureView[] fixtures = projection == PublicSectionsProjection.Home
            ? [] : await ReadFixturesAsync(organizationId, version.Value, Read<PublicSectionFixture>("fixture"), token);
        var now = clock.GetUtcNow();
        var month = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(PublicFixtureClock.TimeZone))
            .ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        if (projection == PublicSectionsProjection.Fixtures)
        {
            var directory = new PublicSectionsResult(organizationId, Players: [], Staff: [], AcademyGroups: [],
                Standings: [], Venues: [], Seasons: [], Gallery: [], Sponsors: [], Partners: [], Events: [],
                Products: [], TrialSettings: null, Fixtures: fixtures, Tickets: [], ArchivedSeasons: [], Reviews: [],
                AcademyStats: null, Potm: new PublicSectionPotm(month, organizationId, month, 0, []), Branding: null,
                Modules: Read<PublicSectionModule>("module"), SnapshotAt: snapshot.ExportedAt, GeneratedAt: now,
                TimeZone: PublicFixtureClock.TimeZone);
            await transaction.CommitAsync(token);
            return directory;
        }
        var branding = Read<PublicSectionBranding>("branding").SingleOrDefault();
        if (branding is not null)
        {
            // Keep the overlapping public site/section fields consistent after a
            // club edit. Stadium and scope-specific social fields remain imported
            // because the safe club editor does not expose those capabilities.
            var edited = await database.Set<AdminClubEditRecord>().AsNoTracking()
                .Where(row => row.Kind == "club" && row.OrganizationId == organizationId && row.Id == branding.Id)
                .Select(row => row.DataJson).SingleOrDefaultAsync(token);
            if (edited is not null)
            {
                var club = JsonSerializer.Deserialize<PublicClub>(edited, Json) ?? throw new InvalidOperationException("Invalid club edit.");
                branding = branding with { Name = club.Name, GreekName = club.GreekName, LogoUrl = club.LogoUrl,
                    City = club.City, Country = club.Country, History = club.History, StadiumImageUrl = club.StadiumImageUrl,
                    LegacySocials = club.SocialLinks.Select(pair => new PublicSectionSocial(pair.Key, pair.Value)).ToArray() };
            }
        }
        // Only the security-definer projection is granted to the public role.
        // Never load unpublished drafts into the public DbContext.
        var approvedJson = await database.Database.SqlQueryRaw<string>(
            "SELECT public_content.read_published_sponsorship({0})::text AS \"Value\"",
            organizationId).SingleAsync(token);
        var approved = JsonSerializer.Deserialize<PublishedSponsorshipEditorial[]>(approvedJson, Json)
            ?? Array.Empty<PublishedSponsorshipEditorial>();
        // Imported rows are overlays only. Native records are never allowed to
        // override a signed imported identity, even if a future import collides.
        var approvedImported = approved.Where(e => !e.IsNative && e.Content is not null && e.Content.Valid()).ToArray();
        var sponsorCopies = approvedImported.Where(e => e.Kind == "sponsor")
            .GroupBy(e => e.ItemId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Content, StringComparer.Ordinal);
        var partnerCopies = approvedImported.Where(e => e.Kind == "partner")
            .GroupBy(e => e.ItemId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Content, StringComparer.Ordinal);
        var importedSponsors = Read<PublicSectionSponsor>("sponsor");
        var importedPartners = Read<PublicSectionPartner>("partner");
        // No new partner/sponsor appears without a manager-approved snapshot.
        // The public projection carries neither private drafts nor unpublished names.
        var approvedNative = approved.Where(e => e.IsNative && e.Content is not null && e.Content.Valid() &&
            System.Text.RegularExpressions.Regex.IsMatch(e.ItemId, @"\Acms-[a-f0-9]{32}\z")).ToArray();
        var sponsorIds = importedSponsors.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        var partnerIds = importedPartners.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        var nativeSponsors = approvedNative.Where(e => e.Kind == "sponsor" && sponsorIds.Add(e.ItemId))
            .Select(e => new PublicSectionSponsor(
                e.ItemId, organizationId, e.Content.Name, e.Content.Description, e.Content.ImageUrl,
                null, e.Content.WebsiteUrl, null, null, null, null, null,
                "ΧΟΡΗΓΟΣ", "general", e.Content.DisplayOrder, []));
        var nativePartners = approvedNative.Where(e => projection == PublicSectionsProjection.Full && e.Kind == "partner" && partnerIds.Add(e.ItemId))
            .Select(e => new PublicSectionPartner(
                e.ItemId, organizationId, e.ItemId, e.Content.Name, "Συνεργάτης",
                e.Content.Description, e.Content.ImageUrl, null, null, null, null,
                [], [], [], e.Content.WebsiteUrl, [], null, null, null, null, null, null,
                e.Content.DisplayOrder));
        var sponsors = importedSponsors.Select(item =>
            sponsorCopies.TryGetValue(item.Id, out var copy) ? item with {
                Name = copy.Name, Description = copy.Description, LogoUrl = copy.ImageUrl,
                Website = copy.WebsiteUrl, DisplayOrder = copy.DisplayOrder
            } : item).Concat(nativeSponsors)
            .OrderBy(item => item.DisplayOrder).ThenBy(item => item.Name, StringComparer.Ordinal).ToArray();
        var partners = importedPartners.Select(item =>
            partnerCopies.TryGetValue(item.Id, out var copy) ? item with {
                Name = copy.Name, Tagline = copy.Description, HeroImageUrl = copy.ImageUrl,
                WebsiteUrl = copy.WebsiteUrl, DisplayOrder = copy.DisplayOrder
            } : item).Concat(nativePartners)
            .OrderBy(item => item.DisplayOrder).ThenBy(item => item.Name, StringComparer.Ordinal).ToArray();

        var includeStaff = projection == PublicSectionsProjection.Full;
        RosterRoute[] rosterRoutes = !includeStaff && organizationId != "lefteria_fc" ? [] :
            await database.Database.SqlQueryRaw<RosterRoute>("""
            SELECT kind AS "Kind",id AS "Id",slug AS "Slug",aliases AS "Aliases",legacy_available AS "LegacyAvailable"
            FROM public_sections.published_roster_routes WHERE organization_id={0} AND ({1} OR kind='player')
            """, organizationId, includeStaff).ToArrayAsync(token);
        var routes = rosterRoutes.ToDictionary(row => (row.Kind,row.Id));
        var players = Read<PublicSectionPlayer>("player")
            .Where(player => projection == PublicSectionsProjection.Full ||
                (player.OrganizationId == organizationId && player.TeamType == "First Team")).Select(player =>
        {
            return routes.TryGetValue(("player",player.Id),out var route) && route.Slug is not null
                ? player with { PublicSlug=route.Slug,PublicSlugAliases=route.Aliases,PublicLegacyIdAvailable=route.LegacyAvailable }
                : player;
        }).ToArray();
        var staff = Read<PublicSectionStaff>("staff").Select(person =>
        {
            return routes.TryGetValue(("staff",person.Id),out var route) && route.Slug is not null
                ? person with { PublicSlug=route.Slug,PublicSlugAliases=route.Aliases,PublicLegacyIdAvailable=route.LegacyAvailable }
                : person;
        }).ToArray();
        var potm = Read<PublicSectionPotm>("potm").SingleOrDefault(row => row.MonthKey == month)
            ?? new PublicSectionPotm(month, organizationId, month, 0, []);
        if (organizationId == "lefteria_fc")
        {
            // The aggregate is read inside the same repeatable-read snapshot
            // as the public roster. Native and imported counts never combine.
            var nativeJson = await database.Database.SqlQueryRaw<string>(
                "SELECT public_sections.read_native_potm({0})::text AS \"Value\"", month).SingleAsync(token);
            potm = SelectNativePotm(nativeJson, month, players, potm) with { VotingOpen = false };
            if (potm.Id == "native-pending:" + month)
            {
                await transaction.CreateSavepointAsync("optional_potm_window", token);
                try
                {
                    var open = await database.Database.SqlQueryRaw<bool>(
                        "SELECT public_sections.potm_open_for_month({0}) AS \"Value\"", month).SingleAsync(token);
                    potm = potm with { VotingOpen = open };
                }
                catch (PostgresException ex) when (ex.SqlState is "42883" or "42501" or "3F000")
                {
                    // During a rolling upgrade the original pending state remains neutral.
                    await transaction.RollbackToSavepointAsync("optional_potm_window", token);
                }
                await transaction.ReleaseSavepointAsync("optional_potm_window", token);
            }
        }

        var catalogJson = await database.Database.SqlQueryRaw<string>(
            "SELECT public_content.read_published_catalog_routes({0})::text AS \"Value\"", organizationId).SingleAsync(token);
        var catalog = (JsonSerializer.Deserialize<CatalogRoute[]>(catalogJson, Json) ?? [])
            .ToDictionary(item => (item.Kind, item.Id));
        T[] WithCatalogRoutes<T>(IEnumerable<T> items, string kind, Func<T, string> id) where T : PublicCatalogIdentity =>
            items.Select(item => catalog.TryGetValue((kind, id(item)), out var route)
                ? item with { PublicSlug = route.Slug, PublicSlugAliases = route.Aliases } : item).ToArray();

        // Only image overrides for current signed public merchandise. Never
        // read private POS products or replace imported money or stock fields.
        var shopImages = await database.Database.SqlQueryRaw<ShopProductImage>("""
            SELECT product_id AS "ProductId",image_url AS "ImageUrl"
            FROM media.read_published_shop_product_images({0})
            """, organizationId).ToDictionaryAsync(row=>row.ProductId,StringComparer.Ordinal,token);
        var products = Read<PublicSectionProduct>("product").Select(row =>
            shopImages.TryGetValue(row.Id,out var image) ? row with { ImageUrl = image.ImageUrl } : row)
            .OrderBy(row => row.Name,StringComparer.Ordinal).ToArray();
        var response = new PublicSectionsResult(organizationId, players, staff, Read<PublicSectionGroup>("academy_group"),
            Read<PublicSectionStanding>("standing").OrderByDescending(row => row.Points).ThenByDescending(row => row.GoalDifference).ThenBy(row => row.TeamName, StringComparer.Ordinal).ToArray(),
            Read<PublicSectionVenue>("venue"), Read<PublicSectionSeason>("season").OrderByDescending(row => row.StartDate, StringComparer.Ordinal).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray(),
            Read<PublicSectionGallery>("gallery").OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray(), WithCatalogRoutes(sponsors, "sponsor", row => row.Id),
            WithCatalogRoutes(partners, "partner", row => row.Id), WithCatalogRoutes(Read<PublicSectionEvent>("event"), "event", row => row.Id).OrderBy(row => row.StartAt).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray(),
            products, Read<PublicSectionTrials>("trials").SingleOrDefault(), fixtures,
            Read<PublicSectionTicket>("ticket"), WithCatalogRoutes(Read<PublicSectionArchive>("archive"), "season", row => row.Id).OrderByDescending(row => row.ArchivedAt).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray(),
            Read<PublicSectionReview>("review").OrderByDescending(row => row.PublishedAt).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray(),
            Read<PublicSectionAcademyStats>("academy_stats").SingleOrDefault(), potm,
            branding, Read<PublicSectionModule>("module"), snapshot.ExportedAt, now, PublicFixtureClock.TimeZone);
        if (projection == PublicSectionsProjection.Home)
        {
            // Keep identity, current-season evidence and campaign eligibility
            // intact. The homepage never needs player or sponsor detail pages.
            response = response with
            {
                Players = response.Players.Select(row => row with
                {
                    Bio = null, Age = null, Nationality = null, Height = null, Weight = null, PreferredFoot = null,
                    AcademyGroupName = null, AcademyGroupIds = [], Statistics = null, PreviousClubs = []
                }).ToArray(),
                Sponsors = response.Sponsors.Select(row => row with
                {
                    Description = null, BannerUrl = null, Website = null, Facebook = null, Instagram = null,
                    Twitter = null, Youtube = null, Linkedin = null, ContentBlocks = []
                }).ToArray(),
                Products = response.Products.Select(row => row with
                {
                    Description = null, Sizes = [], DeliveryOptions = []
                }).ToArray()
            };
        }
        await transaction.CommitAsync(token);
        return response;
    }

    private async Task<PublicSectionFixtureView[]> ReadFixturesAsync(string organizationId, int version,
        PublicSectionFixture[] importedFixtures, CancellationToken token)
    {
        var nativeFixtureJson = await database.Database.SqlQueryRaw<string>(
            "SELECT public_content.read_native_match_fixtures({0})::text AS \"Value\"", organizationId).SingleAsync(token);
        var nativeFixtures = JsonSerializer.Deserialize<PublicSectionFixture[]>(nativeFixtureJson, Json)
            ?? throw new InvalidOperationException("Invalid native fixture projection.");
        if (organizationId == "lefteria_fc_academy" && importedFixtures.Length > 0)
        {
            var facts = await database.Database.SqlQueryRaw<FixtureRecordFacts>(
                """
                SELECT id AS "Id", group_id AS "GroupId", recorded_season AS "RecordedSeason",
                       club_is_home AS "ClubIsHome", recorded_match_category AS "RecordedMatchCategory"
                FROM public_sections.academy_fixture_record_facts WHERE snapshot_version={0}
                """, version).ToDictionaryAsync(row => row.Id, StringComparer.Ordinal, token);
            importedFixtures = importedFixtures.Select(row =>
                facts.TryGetValue(row.Id, out var fact) && fact.GroupId == row.AcademyGroupId
                    ? row with { RecordedSeason = fact.RecordedSeason, ClubIsHome = fact.ClubIsHome, RecordedMatchCategory = fact.RecordedMatchCategory }
                    : row).ToArray();
        }
        var importedFixtureIds = importedFixtures.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
        var listedFixtures = importedFixtures.Concat(nativeFixtures.Where(row => row.OrganizationId == organizationId && !importedFixtureIds.Contains(row.Id))).OrderBy(row => row.MatchDate).ThenBy(row => row.MatchTime, StringComparer.Ordinal).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray();
        var fixtureRoutes = await PublishedRoute.ReadMatchesAsync(database, organizationId, listedFixtures.Select(row=>row.Id), token);
        return listedFixtures.Select(row =>
            {
                var view=new PublicSectionFixtureView(row, PublicFixtureClock.KickoffAt(row.MatchDate, row.MatchTime));
                var match=new PublicFixture(row.Id,row.OrganizationId,row.HomeTeam,row.AwayTeam,row.HomeTeamLogo,row.AwayTeamLogo,
                    row.HomeScore,row.AwayScore,row.MatchDate,row.MatchTime,row.Venue,row.Competition,row.Status,row.TeamId,row.AcademyGroupId);
                return fixtureRoutes.TryGetValue(row.Id,out var route) && route.Matches(match)
                    ? view with { PublicSlug=route.Slug,PublicSlugAliases=route.Aliases } : view;
            }).ToArray();
    }

    private sealed record CatalogRoute(string Kind, string Id, string Slug, string[] Aliases);
    private sealed record ShopProductImage(string ProductId, string ImageUrl);
    private sealed class RosterRoute
    {
        public required string Kind { get; init; }
        public required string Id { get; init; }
        public required string? Slug { get; init; }
        public required string[] Aliases { get; init; }
        public required bool LegacyAvailable { get; init; }
    }

    private sealed record NativePotmCount(string PlayerId, int Votes);
    private sealed record NativePotmTally(string State, NativePotmCount[] Counts);

    private static PublicSectionPotm SelectNativePotm(string raw, string month,
        PublicSectionPlayer[] players, PublicSectionPotm imported)
    {
        const string club = "lefteria_fc";
        // Import IDs are canonical YYYY-MM. Reserved native IDs convey source
        // without changing the historical serialized import contract/digest.
        PublicSectionPotm Empty(string state) => new($"native-{state}:{month}", club, month, 0, []);
        var unavailable = Empty("unavailable");
        try
        {
            var native = JsonSerializer.Deserialize<NativePotmTally>(raw, Json);
            if (native?.Counts is null) return unavailable;
            if (native.State == "absent") return native.Counts.Length == 0 ? imported : unavailable;
            if (native.State == "pending") return native.Counts.Length == 0 ? Empty("pending") : unavailable;
            if (native.State != "closed") return unavailable;

            var roster = players.Where(p => p.OrganizationId == club && p.TeamType == "First Team")
                .ToDictionary(p => p.Id, StringComparer.Ordinal);
            var results = new List<PublicSectionPotmCandidate>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var total = 0;
            foreach (var count in native.Counts)
            {
                if (count is null || string.IsNullOrWhiteSpace(count.PlayerId) || count.Votes <= 0 ||
                    !seen.Add(count.PlayerId) || !roster.TryGetValue(count.PlayerId, out var player))
                    return unavailable;
                total = checked(total + count.Votes);
                results.Add(new(player.Id, player.Name, player.Number, player.Position, player.ImageUrl, count.Votes));
            }
            return new($"native-closed:{month}", club, month, total,
                results.OrderByDescending(row => row.Votes).ThenBy(row => row.PlayerId, StringComparer.Ordinal).ToArray());
        }
        catch (Exception error) when (error is JsonException or OverflowException or ArgumentException)
        {
            return unavailable;
        }
    }
}

public static class PublicSectionsRegistration
{
    public static IServiceCollection AddPublicSections(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        return services.AddScoped<IPublicSectionsRepository, PostgresPublicSectionsRepository>();
    }
}
