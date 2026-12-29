using System.Data;
using System.Text.Json;
using LefteriaFc.Application.PublicContent;
using LefteriaFc.Domain.PublicContent;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Microsoft.Extensions.DependencyInjection;

namespace LefteriaFc.Infrastructure.PublicContent;

public sealed class PostgresPublicContentRepository(LefteriaDbContext database) : IPublicContentRepository
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private const string AcademyOrganization = "lefteria_fc_academy";

    public async Task<PublicAcademyNavigation?> ReadAcademyNavigationAsync(CancellationToken token)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        if (!await PublicImportReadyAsync(token)) return null;

        var clubJson = await database.Set<PublicContentDocumentRecord>().AsNoTracking()
            .Where(row => row.OrganizationId == AcademyOrganization && row.Kind == PublicContentKinds.Club)
            .Select(row => row.DataJson).SingleOrDefaultAsync(token);
        var original = clubJson is null ? null : DeserializeClub(clubJson);
        var (club, _) = await ReadEffectiveClubAsync(AcademyOrganization, original, token);
        if (club is not null && club.OrganizationId != AcademyOrganization) return null;

        var groups = await ReadAcademyGroupsAsync(token);
        if (groups is null) return null;
        await transaction.CommitAsync(token);
        return new PublicAcademyNavigation(AcademyOrganization, groups);
    }

    private async Task<bool> PublicImportReadyAsync(CancellationToken token)
    {
        var state = await database.Set<PublicContentImportStateRecord>().AsNoTracking().SingleOrDefaultAsync(token);
        return state is not null && state.DocumentsCount == await database.Set<PublicContentDocumentRecord>().CountAsync(token);
    }

    private static PublicClub DeserializeClub(string json) =>
        JsonSerializer.Deserialize<PublicClub>(json, Options) ?? throw new InvalidOperationException("Invalid club projection.");

    private async Task<(PublicClub? Club, string? EditJson)> ReadEffectiveClubAsync(string organizationId, PublicClub? club, CancellationToken token)
    {
        if (club is null) return (null, null);
        // The runtime sees safe payload columns, never editor version metadata.
        var edit = await database.Set<AdminClubEditRecord>().AsNoTracking()
            .Where(row => row.Kind == PublicContentKinds.Club && row.OrganizationId == organizationId && row.Id == club.Id)
            .Select(row => row.DataJson).SingleOrDefaultAsync(token);
        return (edit is null ? club : DeserializeClub(edit), edit);
    }

    private async Task<PublicAcademyGroup[]?> ReadAcademyGroupsAsync(CancellationToken token)
    {
        // Only the canonical directory confers visibility. Imported documents
        // supply presentation fields for matching native IDs, not extra groups.
        string? json;
        try
        {
            json = await database.Database.SqlQueryRaw<string>(
                "SELECT club.read_public_academy_group_directory()::text AS \"Value\"").SingleOrDefaultAsync(token);
        }
        catch (PostgresException ex) when (ex.SqlState is "42883" or "42501" or "3F000")
        {
            // Missing migration/explicit runtime grant is not an empty directory.
            return null;
        }
        if (json is null) return null;
        var groups = JsonSerializer.Deserialize<PublicAcademyGroup[]>(json, Options);
        return groups is not null && groups.All(group => group?.OrganizationId == AcademyOrganization) ? groups : null;
    }

    public async Task<PublicSiteResult?> ReadAsync(string organizationId, CancellationToken token, DateTimeOffset? matchRoutesAt = null)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        if (!await PublicImportReadyAsync(token)) return null;
        var rows = await database.Set<PublicContentDocumentRecord>().AsNoTracking().Where(row => row.OrganizationId == organizationId).ToArrayAsync(token);
        T[] Read<T>(string kind) where T : class => rows.Where(row => row.Kind == kind).OrderBy(row => row.DisplayOrder).ThenBy(row => row.Id, StringComparer.Ordinal)
            .Select(row => JsonSerializer.Deserialize<T>(row.DataJson, Options) ?? throw new InvalidOperationException("Invalid public projection.")).ToArray();
        var (club, clubEditJson) = await ReadEffectiveClubAsync(organizationId, Read<PublicClub>(PublicContentKinds.Club).SingleOrDefault(), token);
        // Overlay only safe, full public DTOs under the current organization's
        // immutable imported news IDs. The initial import/evidence count stays
        // unchanged and the public response never contains a version or source.
        var newsEdits = await database.Set<AdminClubEditRecord>().AsNoTracking()
            .Where(row => row.Kind == PublicContentKinds.News && row.OrganizationId == organizationId)
            // The public runtime has SELECT on safe projection columns only;
            // never materialize Version (or any editor metadata) under its role.
            .Select(row => new { row.Id, row.DataJson })
            .ToDictionaryAsync(row => row.Id, row => row.DataJson, token);
        var newsRoutes = await ReadNewsRoutesAsync(organizationId, null, token);
        var news = Read<PublicArticle>(PublicContentKinds.News)
            .Select(row => newsEdits.TryGetValue(row.Id, out var edited)
                ? JsonSerializer.Deserialize<PublicArticle>(edited, Options) ??
                    throw new InvalidOperationException("Invalid edited public article.") : row)
            .Select(row => row with { PublicSlug = newsRoutes.GetValueOrDefault((row.OrganizationId,row.Id)) })
            .OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray();

        PublicAcademyGroup[]? academyGroups = organizationId == AcademyOrganization ? await ReadAcademyGroupsAsync(token) : [];
        if (academyGroups is null) return null;
        var nativeFixtureJson = await database.Database.SqlQueryRaw<string>(
            "SELECT public_content.read_native_match_fixtures({0})::text AS \"Value\"", organizationId).SingleAsync(token);
        var nativeFixtures = JsonSerializer.Deserialize<PublicFixture[]>(nativeFixtureJson, Options)
            ?? throw new InvalidOperationException("Invalid native fixture projection.");
        var importedFixtures = Read<PublicFixture>(PublicContentKinds.Fixture);
        var importedFixtureIds = importedFixtures.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
        var allFixtures = importedFixtures.Concat(nativeFixtures.Where(row =>
            row.OrganizationId == organizationId && !importedFixtureIds.Contains(row.Id)))
            .OrderBy(row => row.MatchDate).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray();
        // Only the exact emitted site rows need route metadata for links.
        var fixtures = matchRoutesAt is { } at ? PublicFixtureClock.SelectSiteFixtures(allFixtures, at) : allFixtures;
        if (matchRoutesAt is not null)
        {
            var fixtureRoutes = await PublishedRoute.ReadMatchesAsync(database, organizationId, fixtures.Select(row=>row.Id), token);
            fixtures = fixtures.Select(row => fixtureRoutes.TryGetValue(row.Id, out var route) && route.Matches(row)
                ? row with { PublicSlug=route.Slug,PublicSlugAliases=route.Aliases } : row).ToArray();
        }
        if (matchRoutesAt is { } snapshot && organizationId == "lefteria_fc")
        {
            // Only today's finals can be featured on the home screen.
            var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(snapshot,TimeZoneInfo.FindSystemTimeZoneById("Asia/Nicosia")).DateTime);
            fixtures = await WithBallotWindows(fixtures.ToArray(), day, token);
        }
        var teamRoutes = await database.Database.SqlQueryRaw<TeamRoute>("""
            SELECT id AS "Id",slug AS "Slug",aliases AS "Aliases",legacy_available AS "LegacyAvailable"
            FROM public_content.published_team_routes WHERE organization_id={0}
            """, organizationId).ToDictionaryAsync(row=>row.Id,token);
        var descriptions = organizationId == "lefteria_fc" && teamRoutes.Count > 0
            ? await ReadApprovedDescriptionsAsync(token) : null;
        var teams = Read<PublicTeam>(PublicContentKinds.Team).Select(team =>
        {
            // Profile text cannot grant visibility, create a team, replace its
            // approved banner, or change the level used by match actions.
            if (descriptions is not null && team.OrganizationId == organizationId &&
                teamRoutes.ContainsKey(team.Id) && descriptions.TryGetValue(team.Id, out var description))
                team = team with { Description = description };
            return teamRoutes.TryGetValue(team.Id,out var route)
                ? team with { PublicSlug=route.Slug,PublicSlugAliases=route.Aliases,PublicLegacyIdAvailable=route.LegacyAvailable }
                : team;
        }).ToArray();
        var result = new PublicSiteResult(organizationId, club, teams, academyGroups, news, fixtures);
        // A missing sections schema must not abort the public-content transaction.
        await database.Database.ExecuteSqlRawAsync("SAVEPOINT public_club_socials");
        try
        {
            // Branding stays on the current organization's snapshot.
            var version = await database.Set<PublicSectionsCurrentRecord>().AsNoTracking()
                .Select(row => (int?)row.SnapshotVersion).SingleOrDefaultAsync(token);
            if (version is not null)
            {
                var brandingJson = await database.Set<PublicSectionsDocumentRecord>().AsNoTracking()
                    .Where(row => row.SnapshotVersion == version && row.Kind == "branding" && row.OrganizationId == organizationId)
                    .OrderBy(row => row.DisplayOrder).ThenBy(row => row.Id)
                    .Select(row => row.DataJson).FirstOrDefaultAsync(token);
                var projected = PublicClubSocialGroups.Project(brandingJson, organizationId,
                    clubEditJson is not null ? club?.SocialLinks : null);
                result = result with
                {
                    FirstTeamSocials = projected.FirstTeam,
                    AcademySocials = projected.Academy,
                    LegacySocials = projected.Legacy
                };
            }
            await database.Database.ExecuteSqlRawAsync("RELEASE SAVEPOINT public_club_socials");
        }
        catch (PostgresException ex) when (ex.SqlState is "42P01" or "42501" or "3F000")
        {
            await database.Database.ExecuteSqlRawAsync("ROLLBACK TO SAVEPOINT public_club_socials");
        }
        await transaction.CommitAsync(token);
        return result;
    }

    public async Task<IReadOnlyList<PublicFixture>?> ReadMatchAsync(string selector, CancellationToken token)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var state = await database.Set<PublicContentImportStateRecord>().AsNoTracking().SingleOrDefaultAsync(token);
        // Importers publish these markers and the verified rows in a single
        // transaction. Check the exact pointer and digest, not a whole-table
        // count on every detail request. The key lookup checks current sources.
        if (state is null) return null;

        var current = await database.Set<PublicSectionsCurrentRecord>().AsNoTracking()
            .Select(row => (int?)row.SnapshotVersion).SingleOrDefaultAsync(token);
        if (current is { } version)
        {
            var snapshot = await database.Set<PublicSectionsSnapshotRecord>().AsNoTracking().Where(row=>row.Version==version)
                .Select(row=>new {row.BasePublicDigest}).SingleOrDefaultAsync(token);
            if (snapshot is null || snapshot.BasePublicDigest != state.Digest)
                return null;
        }
        var separator = selector.IndexOf("--", StringComparison.Ordinal);
        var historicalId = separator > 0 ? selector[(separator + 2)..] : null;
        static bool ValidId(string? value) => value is { Length: > 0 and <= 128 } &&
            !value.Any(ch => char.IsControl(ch) || ch is '/' or '\\' or '?' or '#');
        var ids = new[] { selector, historicalId }.Where(ValidId).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        var rows = await database.Database.SqlQueryRaw<MatchRoute>("""
            SELECT organization_id AS "OrganizationId",id AS "Id",fixture AS "Json",slug AS "Slug",registered AS "Registered"
            FROM public_content.lookup_published_match_routes(@selector,@fallback_ids)
            """, new NpgsqlParameter<string>("selector", selector), new NpgsqlParameter<string[]>("fallback_ids", ids)).ToArrayAsync(token);
        var all = rows.Select(row =>
        {
            var fixture=JsonSerializer.Deserialize<PublicFixture>(row.Json,Options);
            if (fixture is null || fixture.Id != row.Id || fixture.OrganizationId != row.OrganizationId ||
                !PublicContentService.IsOrganization(fixture.OrganizationId))
                throw new InvalidOperationException("Invalid match projection.");
            return (row.Registered, Fixture:fixture with { PublicSlug=row.Slug });
        }).ToArray();
        var selected = all.Where(item=>item.Registered).ToArray();
        if (selected.Length==0) selected=all.Where(item=>item.Fixture.Id==selector).ToArray();
        if (selected.Length==0 && ValidId(historicalId))
            selected=all.Where(item=>item.Fixture.Id==historicalId &&
                selector[..separator]==LegacyMatchTitle(item.Fixture)).ToArray();
        var matches = selected.Select(item=>item.Fixture with { MvpClosesAt=null }).ToArray();
        if (matches.Length == 1) matches = await WithBallotWindows(matches, null, token);
        await transaction.CommitAsync(token);
        return matches;
    }

    private sealed record BallotWindow(string Id, DateTimeOffset? Closing);
    private async Task<PublicFixture[]> WithBallotWindows(PublicFixture[] rows, DateOnly? day, CancellationToken token)
    {
        var ids = rows.Where(row => row.OrganizationId=="lefteria_fc" && row.AcademyGroupId is null &&
                row.Status=="Completed" && row.PublicSlug is not null && (day is null || row.MatchDate==day))
            .Select(row=>row.Id).Distinct().ToArray();
        var windows = new Dictionary<string,DateTimeOffset?>();
        if (ids.Length > 0)
        {
            await database.Database.ExecuteSqlRawAsync("SAVEPOINT public_ballot_windows",token);
            try
            {
                windows = await database.Database.SqlQueryRaw<BallotWindow>("""
                    SELECT id AS "Id",public_content.published_mvp_deadline(id) AS "Closing" FROM unnest(@ids) AS f(id)
                    """,new NpgsqlParameter<string[]>("ids",ids)).ToDictionaryAsync(row=>row.Id,row=>row.Closing,token);
                await database.Database.ExecuteSqlRawAsync("RELEASE SAVEPOINT public_ballot_windows",token);
            }
            catch (PostgresException) when (!token.IsCancellationRequested)
            {
                // A missing grant during rollout must not hide a published result.
                await database.Database.ExecuteSqlRawAsync("ROLLBACK TO SAVEPOINT public_ballot_windows",token);
                windows.Clear();
            }
        }
        return rows.Select(row=>row with {MvpClosesAt=windows.GetValueOrDefault(row.Id)}).ToArray();
    }

    private static string LegacyMatchTitle(PublicFixture row)
    {
        const string greek="αβγδεζηικλμνξοπρσςτυφω";
        const string latin="avgdeziiklmnxoprsstyfo";
        var value=(row.HomeTeam+"-vs-"+row.AwayTeam).Normalize(System.Text.NormalizationForm.FormD);
        var output=new System.Text.StringBuilder();
        var separator=false;
        foreach (var original in value)
        {
            if (original is >= '\u0300' and <= '\u036f') continue;
            var ch=char.ToLowerInvariant(original);
            var index=greek.IndexOf(ch);
            var ascii=ch switch
            {
                'θ'=>"th",'χ'=>"ch",'ψ'=>"ps",
                _ when index>=0=>latin[index].ToString(),
                _ when ch is >= 'a' and <= 'z' or >= '0' and <= '9'=>ch.ToString(),
                _=>null
            };
            if (ascii is null) { separator=output.Length>0; continue; }
            if (separator) output.Append('-');
            output.Append(ascii);
            separator=false;
        }
        return output.ToString()[..Math.Min(output.Length,80)].TrimEnd('-');
    }

    private sealed class MatchRoute
    {
        public required string OrganizationId {get;init;}
        public required string Id {get;init;}
        public required string Json {get;init;}
        public required string Slug {get;init;}
        public required bool Registered {get;init;}
    }

    public async Task<IReadOnlyList<PublicArticle>?> ReadNewsAsync(string? organizationId, CancellationToken token, string? articleId = null)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var state = await database.Set<PublicContentImportStateRecord>().AsNoTracking().SingleOrDefaultAsync(token);
        if (state is null || state.DocumentsCount != await database.Set<PublicContentDocumentRecord>().CountAsync(token)) return null;
        // Keep readiness checks ahead of not-found responses. Invalid imported
        // identifiers cannot match any row, and PostgreSQL text rejects NUL.
        if (articleId is not null && (articleId.Length > 128 || articleId.Any(char.IsControl)))
        {
            await transaction.CommitAsync(token);
            return Array.Empty<PublicArticle>();
        }
        var routes = await ReadNewsRoutesAsync(organizationId, articleId, token);
        if (articleId is not null && routes.Count > 0)
        {
            // An unscoped legacy ID can identify the same imported story in
            // both editions. A registered URL identifies precisely one edition.
            if (routes.Count == 1) organizationId = routes.Keys.Single().Organization;
            articleId = routes.Keys.First().Id;
        }
        var query = database.Set<PublicContentDocumentRecord>().AsNoTracking().Where(row => row.Kind == PublicContentKinds.News);
        if (organizationId is not null) query = query.Where(row => row.OrganizationId == organizationId);
        // No registered route may still mean an exact published raw ID. Never
        // resolve a title or a date, or look at another edition for a scoped read.
        // Detail reads materialize only the requested ID across permitted
        // organizations. Preserve the existing .NET ordinal owner precedence.
        if (articleId is not null) query = query.Where(row => row.Id == articleId);
        var rows = await query.ToArrayAsync(token);
        var editQuery = database.Set<AdminClubEditRecord>().AsNoTracking()
            .Where(row => row.Kind == PublicContentKinds.News);
        if (organizationId is not null) editQuery = editQuery.Where(row => row.OrganizationId == organizationId);
        if (articleId is not null) editQuery = editQuery.Where(row => row.Id == articleId);
        var newsEdits = (await editQuery
            .Select(row => new { row.OrganizationId, row.Id, row.DataJson })
            .ToArrayAsync(token))
            .ToDictionary(row => (row.OrganizationId, row.Id), row => row.DataJson);
        // No selector means the original public all-news feed. The same story
        // may have distinct owner-specific edits; deduplicate *after* applying
        // each owner's safe published projection, preserving original behavior.
        var articles = rows.OrderBy(row => row.OrganizationId, StringComparer.Ordinal)
            .Select(row => JsonSerializer.Deserialize<PublicArticle>(
                newsEdits.TryGetValue((row.OrganizationId, row.Id), out var edited)
                    ? edited : row.DataJson, Options) ??
                throw new InvalidOperationException("Invalid public projection."))
            .Select(row => row with { PublicSlug = routes.GetValueOrDefault((row.OrganizationId,row.Id)) })
            .GroupBy(row => row.Id, StringComparer.Ordinal).Select(group => group.First())
            .OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray();
        await transaction.CommitAsync(token);
        return articles;
    }

    private sealed class NewsRoute
    {
        public string OrganizationId { get; init; } = "";
        public string ArticleId { get; init; } = "";
        public string CanonicalSlug { get; init; } = "";
    }

    private sealed record ApprovedTeamDescription(string Id, string Description);

    private async Task<Dictionary<string,string>?> ReadApprovedDescriptionsAsync(CancellationToken token)
    {
        // During a rolling upgrade the optional reader or its role grant can
        // still be absent. Keep the existing public import in that case.
        var transaction = database.Database.CurrentTransaction!;
        const string point = "approved_team_descriptions";
        await transaction.CreateSavepointAsync(point, token);
        try
        {
            var rows = await database.Database.SqlQueryRaw<ApprovedTeamDescription>("""
                SELECT team_id AS "Id",description AS "Description" FROM club.read_public_first_team_descriptions()
                """).ToDictionaryAsync(row=>row.Id,row=>row.Description,StringComparer.Ordinal,token);
            await transaction.ReleaseSavepointAsync(point, token);
            return rows;
        }
        catch (PostgresException ex) when (ex.SqlState is "42883" or "42501" or "3F000")
        {
            await transaction.RollbackToSavepointAsync(point, token);
            await transaction.ReleaseSavepointAsync(point, token);
            return null;
        }
    }

    private sealed class TeamRoute
    {
        public required string Id { get; init; }
        public required string Slug { get; init; }
        public required string[] Aliases { get; init; }
        public required bool LegacyAvailable { get; init; }
    }

    private async Task<Dictionary<(string Organization, string Id),string>> ReadNewsRoutesAsync(
        string? organization, string? selector, CancellationToken token)
    {
        var rows = await database.Database.SqlQueryRaw<string>("""
            SELECT COALESCE(jsonb_agg(jsonb_build_object('organization_id',organization_id,
              'article_id',article_id,'canonical_slug',canonical_slug)),'[]'::jsonb)::text AS "Value"
            FROM public_content.published_news_routes
            WHERE (@owner IS NULL OR organization_id=@owner)
              AND ((alias=canonical_slug AND (@selector IS NULL OR article_id=@selector)) OR alias=@selector)
            """,
            new NpgsqlParameter("owner",NpgsqlTypes.NpgsqlDbType.Text) { Value=(object?)organization ?? DBNull.Value },
            new NpgsqlParameter("selector",NpgsqlTypes.NpgsqlDbType.Text) { Value=(object?)selector ?? DBNull.Value })
            .SingleAsync(token);
        return (JsonSerializer.Deserialize<NewsRoute[]>(rows,Options) ?? [])
            .ToDictionary(row => (row.OrganizationId,row.ArticleId), row => row.CanonicalSlug);
    }
}

public static class PublicContentRegistration
{
    public static IServiceCollection AddPublicContent(this IServiceCollection services) => services
        .AddScoped<IPublicContentRepository, PostgresPublicContentRepository>().AddScoped<PublicContentService>();
}
