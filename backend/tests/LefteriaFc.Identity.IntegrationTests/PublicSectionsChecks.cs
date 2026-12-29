using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LefteriaFc.Application.PublicContent;
using LefteriaFc.Application.Roster;
using LefteriaFc.Infrastructure.PublicContent;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task PublicSectionsEndToEndAsync()
    {
        PublicSectionsPolicyChecks.Run();
        using var client = Client();
        Check.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/api/public/sections")).StatusCode, "Uninitialized sections must be unavailable.");
        Check.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/public/sections?organization_id=other")).StatusCode, "Unknown organization must fail.");
        var basis = PublicContentImportValidator.Validate(SectionsBasisWithFixtureFacts());
        var first = PublicSectionsImportValidator.Validate(SectionsFixture(basis, 1));
        var second = PublicSectionsImportValidator.Validate(SectionsFixture(basis, 2));
        await database.AssertEmptySectionsMigrationAsync();
        try
        {
            await database.SeedHistoricalTeamAliasAsync();
            await database.ApplyPublicContentAsync(basis);
            var changedBase = PublicSectionsImportValidator.Validate(SectionsFixture(basis, 1, changeBase: true));
            await Refuses(() => database.ApplyPublicSectionsAsync(changedBase), "base_source_reconciliation_failed");
            await database.SeedHistoricalPlayerAliasAsync();
            var outcomes = await Task.WhenAll(database.ApplyPublicSectionsAsync(first), database.ApplyPublicSectionsAsync(first));
            Check.True(outcomes.Count(row => row.Applied) == 1 && outcomes.Count(row => row.Noop) == 1, "Concurrent same-version import must apply exactly once.");
            client.DefaultRequestHeaders.Add("Cookie", "access_token=invalid; active_organization_id=lefteria_fc_academy");
            client.DefaultRequestHeaders.Authorization = new("Bearer", "invalid-public-probe");
            async Task<JsonDocument> Read(string org)
            {
                var response = await client.GetAsync("/api/public/sections?organization_id=" + org);
                var text = await response.Content.ReadAsStringAsync();
                Check.Equal(HttpStatusCode.OK, response.StatusCode, "Public sections must be independent of credentials.");
                Check.True(response.Headers.CacheControl?.NoStore == true && !text.Contains("sentinel-private", StringComparison.Ordinal) && !text.Contains("Παπαδόπουλος", StringComparison.Ordinal), "Private source data must never leave the projection.");
                return JsonDocument.Parse(text);
            }
            using (var response = await client.GetAsync("/api/public/site?organization_id=lefteria_fc"))
            using (var site = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
            {
                Check.Equal(HttpStatusCode.OK,response.StatusCode,"Team site projection is unavailable.");
                var team = site.RootElement.GetProperty("teams").EnumerateArray().Single(row=>row.GetProperty("id").GetString()=="team");
                Check.Equal("fixture-first-team",team.GetProperty("public_slug").GetString(),"Import did not publish the exact team slug.");
                Check.True(team.GetProperty("public_slug_aliases").EnumerateArray().Any(alias=>alias.GetString()=="legacy-match-team"),"Historical team link lost its registered owner.");
            }
            using (var club = await Read("lefteria_fc"))
            {
                var clubFixture = club.RootElement.GetProperty("fixtures").EnumerateArray().Single(row => row.GetProperty("id").GetString() == "match");
                Check.True(!clubFixture.TryGetProperty("club_is_home", out _) && !clubFixture.TryGetProperty("recorded_season", out _),
                    "Academy record facts were found on a first-team match.");
                var players = club.RootElement.GetProperty("players");
                Check.True(players.GetArrayLength() == 1 && players[0].GetProperty("name").GetString() == "Public Player v1", "First-team scope lost its roster.");
                Check.Equal("paiktis",players[0].GetProperty("public_slug").GetString(),"Historical age must not authorize an identifying URL.");
                Check.Equal(0,players[0].GetProperty("public_slug_aliases").GetArrayLength(),"Historical player alias leaked.");
                Check.True(players[0].GetProperty("public_legacy_id_available").GetBoolean(),"Exact opaque legacy identifier should remain available.");
                var staff = club.RootElement.GetProperty("staff").EnumerateArray().ToArray();
                var renamedCoach = staff.Single(row=>row.GetProperty("id").GetString()=="fixture-roster-coach");
                var newCoach = staff.Single(row=>row.GetProperty("id").GetString()=="old-roster-coach");
                Check.Equal("fixture-roster-coach-new",renamedCoach.GetProperty("public_slug").GetString(),"Assigned coach's current URL is not persisted.");
                Check.True(renamedCoach.GetProperty("public_slug_aliases").EnumerateArray().Any(alias=>alias.GetString()=="old-roster-coach"),"Earlier coach alias did not retain its scope.");
                Check.True(!newCoach.GetProperty("public_legacy_id_available").GetBoolean(),"New staff ID can shadow an earlier registered alias.");
                Check.Equal("fixture-assistant",newCoach.GetProperty("public_slug").GetString(),"Colliding raw ID lost its own registered address.");
                Check.True(players[0].GetProperty("statistics").GetProperty("goals").GetInt32() == 0 && players[0].GetProperty("statistics").GetProperty("assists").ValueKind == JsonValueKind.Null, "Known zero and unknown statistics must remain distinct through PostgreSQL and HTTP.");
            }
            using (var academy = await Read("lefteria_fc_academy"))
            {
                Check.True(academy.RootElement.GetProperty("players").GetArrayLength() == 1 && academy.RootElement.GetProperty("players")[0].GetProperty("name").GetString() == "Ανδρέας Πα.", "Academy scope or surname privacy failed.");
                var fixtures = academy.RootElement.GetProperty("fixtures").EnumerateArray().ToDictionary(row => row.GetProperty("id").GetString()!);
                var away = fixtures["academy-match"];
                Check.Equal("2026/27", away.GetProperty("recorded_season").GetString(), "Explicit fixture season missing.");
                Check.True(!away.GetProperty("club_is_home").GetBoolean(), "Explicit away side was lost.");
                Check.Equal("competitive", away.GetProperty("recorded_match_category").GetString(), "Cup classification missing.");
                var missing = fixtures["academy-no-season"];
                Check.True(!missing.TryGetProperty("recorded_season", out _) && !missing.TryGetProperty("club_is_home", out _),
                    "Missing season or non-boolean club side was guessed.");
                Check.Equal("friendly", missing.GetProperty("recorded_match_category").GetString(), "The published friendly competition takes precedence.");
                var conflicting = fixtures["academy-group-conflict"];
                Check.True(!conflicting.TryGetProperty("recorded_season", out _) && !conflicting.TryGetProperty("club_is_home", out _),
                    "Conflicting group references supplied public evidence.");
                var youth = academy.RootElement.GetProperty("players")[0];
                Check.Equal("akadimia-paiktis",youth.GetProperty("public_slug").GetString(),"Youth player had a personal identity in the route.");
                Check.Equal(0,youth.GetProperty("public_slug_aliases").GetArrayLength(),"Historical youth route names were exposed.");
                Check.True(!youth.GetProperty("public_legacy_id_available").GetBoolean(),"Name-shaped legacy identifier must not be used for a player.");
            }
            await database.AssertSectionsRuntimeBoundaryAsync();
            await database.AssertFixtureRecordFactsUpgradeAsync(first.Version);
            await database.ApplyPublicSectionsAsync(second);
            Check.True((await database.ApplyPublicSectionsAsync(first)).Noop, "Historical replay must remain safe.");
            await database.AssertActiveFixtureRecordFactsAsync(second.Version);
            using (var latest = await Read("lefteria_fc"))
            {
                Check.True(latest.RootElement.GetProperty("players")[0].GetProperty("name").GetString() == "Public Player v2", "Historical replay rolled current publication backwards.");
                var player = latest.RootElement.GetProperty("players")[0];
                Check.Equal("paiktis",player.GetProperty("public_slug").GetString(),"Rename or age change moved the neutral player address.");
                Check.Equal(0,player.GetProperty("public_slug_aliases").GetArrayLength(),"A renamed player exposed the old identifying alias.");
            }
            await database.AssertHistoricalPlayerAliasReservedAsync();
            await database.AssertSectionsTamperRefusedAsync(second);
            await database.AssertPopulatedSectionsMigrationAsync();
            await database.AssertPopulatedRosterUpgradeAsync();
            using var afterUpgrade = await Read("lefteria_fc");
            Check.Equal("paiktis",afterUpgrade.RootElement.GetProperty("players")[0].GetProperty("public_slug").GetString(),
                "Restricted role lost the exact neutral address after migration rehearsal.");
        }
        finally
        {
            await database.CleanupSectionsAsync(first, second);
            await database.CleanupPublicContentAsync(basis);
            await database.CleanupHistoricalTeamAliasAsync();
        }
        await database.AssertEmptySectionsMigrationAsync();
        await AssertCappedMatchLookupAsync(client);
    }

    private static async Task Refuses(Func<Task<PublicSectionsImportResult>> action, string code)
    {
        try { await action(); }
        catch (RosterImportApplyException error) when (error.Code == code) { return; }
        throw new InvalidOperationException("Expected public sections refusal: " + code);
    }

    private static byte[] SectionsBasisWithFixtureFacts()
    {
        var manifest = JsonNode.Parse(PublicContentFixture())!.AsObject();
        var fixtures = manifest["fixtures"]!.AsArray();
        fixtures[0]!["is_home"] = true;
        fixtures[0]!["season"] = "2026/27";
        var academy = fixtures[1]!;
        academy["season"] = "2026/27";
        academy["is_home"] = false;
        academy["match_type"] = "cup";
        var missing = academy.DeepClone().AsObject();
        missing["id"] = "academy-no-season";
        missing.Remove("season");
        missing["is_home"] = "false";
        missing["competition"] = "Φιλικό";
        fixtures.Add(missing);
        var conflict = academy.DeepClone().AsObject();
        conflict["id"] = "academy-group-conflict";
        conflict["group_id"] = "different-group";
        fixtures.Add(conflict);
        return Encoding.UTF8.GetBytes(manifest.ToJsonString());
    }

    private static byte[] SectionsFixture(ValidatedPublicContentImport basis, int version, bool changeBase = false)
    {
        var root = new JsonObject
        {
            ["schema_version"] = 1, ["snapshot_version"] = version,
            ["source_repository"] = ValidatedPublicContentImport.Repository, ["source_commit"] = new string('a', 40),
            ["base_public_sha256"] = basis.Digest, ["exported_at"] = "2026-10-31T00:00:00Z",
            ["complete_collections"] = JsonSerializer.SerializeToNode(PublicSectionsImportValidator.Collections)
        };
        foreach (var collection in PublicSectionsImportValidator.Collections) root[collection] = new JsonArray();
        using var baseJson = JsonDocument.Parse(basis.ManifestBytes);
        foreach (var family in new[] { "teams", "academy_groups", "fixtures", "club_profile" })
            root[family] = JsonNode.Parse(baseJson.RootElement.GetProperty(family).GetRawText());
        if (changeBase) root["teams"]![0]!["name"] = "Conflicting source";
        root["players"] = JsonSerializer.SerializeToNode(new object[]
        {
            new { id="130d36bf-d0ae-4b6a-98f0-b29cbba629c5",name="Public Player v"+version,age=version==1?25:16,number=9,is_active=true,team_type="First Team",statistics=new { goals=0 },medical_notes="sentinel-private" },
            new { id="academy-player",name="Ανδρέας Παπαδόπουλος",number=7,is_active=true,team_type="Academy",academy_group_id="group",parent_phone="sentinel-private" }
        });
        root["staff"] = JsonSerializer.SerializeToNode(new[]
        {
            new { id="fixture-roster-coach", name=version==1?"Fixture Roster Coach New":"Fixture Roster Coach Later", role="Coach", team_ids=new[] {"team"} },
            new { id="old-roster-coach", name="Fixture Assistant", role="Coach", team_ids=new[] {"team"} }
        });
        return Encoding.UTF8.GetBytes(root.ToJsonString());
    }
}

internal sealed partial class TestDatabase
{
    public Task<PublicSectionsImportResult> ApplyPublicSectionsAsync(ValidatedPublicSectionsImport plan) =>
        PostgresPublicSectionsImport.ApplyAsync(plan, fixture.AdminConnectionString, plan.Digest, FixtureConfiguration.ExpectedDatabase, "development");

    public async Task AssertActiveFixtureRecordFactsAsync(int version)
    {
        await using var context = CreateContext();
        var versions = await context.Database.SqlQueryRaw<int>(
            """SELECT DISTINCT snapshot_version AS "Value" FROM public_sections.academy_fixture_record_facts""").ToArrayAsync();
        Check.True(versions.SequenceEqual(new[] { version }), "Fixture facts were stale after a new pointer or historical replay.");
    }

    public async Task AssertFixtureRecordFactsUpgradeAsync(int version)
    {
        await using var context = CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();
        await ExecuteMigrationOperationsAsync(context, "PublicAcademyFixtureRecordFacts", true);
        await ExecuteMigrationOperationsAsync(context, "PublicAcademyFixtureRecordFacts", false);
        var recovered = await context.Database.SqlQueryRaw<int>(
            """
            SELECT count(*)::int AS "Value" FROM public_sections.academy_fixture_record_facts
            WHERE snapshot_version={0} AND id='academy-match' AND group_id='group'
              AND recorded_season='2026/27' AND club_is_home IS FALSE AND recorded_match_category='competitive'
            """, version).SingleAsync();
        Check.Equal(1, recovered, "Installing the migration over a published version did not recover the recorded evidence.");
        await transaction.RollbackAsync();
    }

    public async Task AssertEmptySectionsMigrationAsync()
    {
        await using var context = CreateContext();
        Check.True(!await context.Set<PublicSectionsSnapshotRecord>().AnyAsync(), "Empty rollback test requires no section snapshots.");
        await using var transaction = await context.Database.BeginTransactionAsync();
        // Native match seasons and ballots refer to public section snapshots. Rehearse the empty
        // down/up operations in dependency order, inside the existing rollback
        // transaction. Never drop populated history or use CASCADE.
        await ExecuteMigrationOperationsAsync(context, "NativeAcademyMatchSeason", true);
        await ExecuteMigrationOperationsAsync(context, "PublicAcademyFixtureRecordFacts", true);
        // Only in this rollback-only fixture, detach the newer match projection
        // before replaying the old permalink migration. Keep the World ledger intact.
        await context.Database.ExecuteSqlRawAsync("DROP VIEW footvers.matches");
        await ExecuteMigrationOperationsAsync(context, "PublicMatchPermalinks", true);
        await ExecuteMigrationOperationsAsync(context, "PublicRosterPermalinks", true);
        await ExecuteMigrationOperationsAsync(context, "PrivatePotmBallotLedger", true);
        await ExecuteMigrationOperationsAsync(context, "PublicSections", true);
        await AssertBaseForeignKeyAsync(context);
        await ExecuteMigrationOperationsAsync(context, "PublicSections", false);
        await ExecuteMigrationOperationsAsync(context, "PrivatePotmBallotLedger", false);
        await ExecuteMigrationOperationsAsync(context, "PublicRosterPermalinks", false);
        await ExecuteMigrationOperationsAsync(context, "PublicMatchPermalinks", false);
        await ExecuteMigrationOperationsAsync(context, "PublicAcademyFixtureRecordFacts", false);
        await ExecuteMigrationOperationsAsync(context, "NativeAcademyMatchSeason", false);
        await AssertBaseForeignKeyAsync(context);
        await transaction.RollbackAsync(); // Preserve grants and unrelated migration history.
        Check.True(await context.Database.SqlQueryRaw<bool>("SELECT to_regclass('footvers.matches') IS NOT NULL AS \"Value\"").SingleAsync(),
            "Rollback did not restore the World match view.");
    }

    private static async Task AssertBaseForeignKeyAsync(LefteriaFc.Infrastructure.Persistence.LefteriaDbContext context)
    {
        var count = await context.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM pg_constraint WHERE conrelid='public_content.documents'::regclass AND confrelid='club.organizations'::regclass AND contype='f'").SingleAsync();
        Check.True(count == 1, "Public sections rollback removed an older module's organization constraint.");
    }

    public async Task AssertPopulatedSectionsMigrationAsync()
    {
        await using var context = CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();
        try { await ExecuteMigrationOperationsAsync(context, "PublicSections", true); }
        catch (PostgresException error) when (error.SqlState == "P0001" && error.MessageText == "public_sections_data_requires_forward_recovery")
        { await transaction.RollbackAsync(); return; }
        throw new InvalidOperationException("Populated sections rollback must require forward recovery.");
    }

    public async Task AssertPopulatedRosterUpgradeAsync()
    {
        await using var context = CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();
        const string history = """
            SELECT count(*)::int AS "Value" FROM public_content.route_slug_aliases
             WHERE route_kind='player' AND locale='el' AND organization_id='lefteria_fc'
               AND slug='historically-named-public-player' AND NOT is_current
               AND entity_id='130d36bf-d0ae-4b6a-98f0-b29cbba629c5'
            """;
        const string news = """
            SELECT count(*)::int AS "Value" FROM public_content.news_slug_current
            """;
        const string sibling = """
            SELECT count(*)::int AS "Value" FROM public_content.route_slug_aliases
             WHERE route_kind='event' AND locale='el' AND organization_id='lefteria_fc'
               AND entity_id='fixture-roster-upgrade-catalog' AND slug='retained-catalog-address' AND is_current
            """;
        await context.Database.ExecuteSqlRawAsync("""
            SELECT public_content.claim_route_slug('event','lefteria_fc','el','fixture-roster-upgrade-catalog','Retained Catalog Address');
            """);
        var newsBefore = await context.Database.SqlQueryRaw<int>(news).SingleAsync();
        Check.True(newsBefore > 0,"Upgrade fixture must have published news before reapplying roster migration.");
        var versionBefore = await context.Set<PublicSectionsCurrentRecord>().Select(row=>row.SnapshotVersion).SingleAsync();
        await ExecuteMigrationOperationsAsync(context, "PublicRosterPermalinks", true);
        await context.Database.ExecuteSqlRawAsync("""
            DELETE FROM public_content.route_slug_aliases
             WHERE route_kind='player' AND locale='el' AND organization_id='lefteria_fc'
               AND slug='paiktis' AND entity_id='130d36bf-d0ae-4b6a-98f0-b29cbba629c5';
            SELECT public_content.claim_route_slug('player','lefteria_fc','el',
              '130d36bf-d0ae-4b6a-98f0-b29cbba629c5','Historically Named Public Player');
            """);
        await ExecuteMigrationOperationsAsync(context, "PublicRosterPermalinks", false);
        var versionAfter = await context.Set<PublicSectionsCurrentRecord>().Select(row=>row.SnapshotVersion).SingleAsync();
        Check.Equal(versionBefore,versionAfter,"Roster migration changed the published snapshot pointer.");
        var neutral = await context.Database.SqlQueryRaw<string>("""
            SELECT slug AS "Value" FROM public_sections.published_roster_routes
             WHERE kind='player' AND organization_id='lefteria_fc' AND id='130d36bf-d0ae-4b6a-98f0-b29cbba629c5'
            """).SingleAsync();
        Check.Equal("paiktis",neutral,"Populated legacy snapshot was not safely backfilled.");
        Check.Equal(1,await context.Database.SqlQueryRaw<int>(history).SingleAsync(),"Upgrade lost the reserved historical player identity.");
        Check.Equal(newsBefore,await context.Database.SqlQueryRaw<int>(news).SingleAsync(),"Upgrade disturbed the news registry.");
        Check.Equal(1,await context.Database.SqlQueryRaw<int>(sibling).SingleAsync(),"Upgrade disturbed catalog address history.");
        await transaction.RollbackAsync(); // Test-only replay; restores current role grants.
    }

    public async Task SeedHistoricalTeamAliasAsync()
    {
        await using var context = CreateContext();
        await context.Database.ExecuteSqlRawAsync("""
            SELECT public_content.claim_route_slug('team','lefteria_fc','el','team','Legacy Match Team');
            """);
    }

    public async Task CleanupHistoricalTeamAliasAsync()
    {
        await using var context = CreateContext();
        await context.Database.ExecuteSqlRawAsync("""
            DELETE FROM public_content.route_slug_aliases
             WHERE route_kind='team' AND locale='el' AND organization_id='lefteria_fc'
               AND entity_id='team' AND slug='legacy-match-team';
            """);
    }

    public async Task SeedHistoricalPlayerAliasAsync()
    {
        await using var context = CreateContext();
        await context.Database.ExecuteSqlRawAsync("""
            SELECT public_content.claim_route_slug('player','lefteria_fc','el',
              '130d36bf-d0ae-4b6a-98f0-b29cbba629c5','Historically Named Public Player');
            SELECT public_content.claim_route_slug('staff','lefteria_fc','el','fixture-roster-coach','Old Roster Coach');
            """);
    }

    public async Task AssertHistoricalPlayerAliasReservedAsync()
    {
        await using var context = CreateContext();
        var count = await context.Database.SqlQueryRaw<int>("""
            SELECT count(*)::int AS "Value" FROM public_content.route_slug_aliases
             WHERE route_kind='player' AND locale='el' AND organization_id='lefteria_fc'
               AND slug='historically-named-public-player' AND NOT is_current
               AND entity_id='130d36bf-d0ae-4b6a-98f0-b29cbba629c5'
            """).SingleAsync();
        Check.Equal(1,count,"An identifying historical alias must stay reserved but no longer current.");
    }

    public async Task AssertSectionsRuntimeBoundaryAsync()
    {
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var routeRights = new NpgsqlCommand("""
            SELECT has_table_privilege(current_user,'public_sections.published_roster_routes','SELECT')
               AND NOT has_table_privilege(current_user,'public_sections.published_roster_routes','INSERT, UPDATE, DELETE, TRUNCATE')
               AND has_table_privilege(current_user,'public_content.published_team_routes','SELECT')
               AND NOT has_table_privilege(current_user,'public_content.published_team_routes','INSERT, UPDATE, DELETE, TRUNCATE')
            """,connection);
        Check.True(await routeRights.ExecuteScalarAsync() is true,"Runtime must have only read grants on roster route projections.");

        foreach (var sql in new[]
        {
            "SELECT source_json FROM migration.public_sections_source LIMIT 1",
            "SELECT manifest_bytes FROM migration.public_sections_evidence LIMIT 1",
            "SELECT * FROM migration.public_sections_issues LIMIT 1",
            "SELECT source_commit FROM public_sections.snapshots LIMIT 1",
            "SELECT * FROM public_content.route_slug_aliases LIMIT 1",
            "SELECT * FROM public_content.route_legacy_names LIMIT 1",
            "UPDATE public_sections.documents SET display_order=0 WHERE false",
            "DELETE FROM public_sections.current WHERE false",
            "UPDATE public_sections.academy_fixture_record_facts SET recorded_season=NULL WHERE false",
            "SELECT public_sections.rebuild_academy_fixture_record_facts()",
            "TRUNCATE public_sections.documents"
        })
        {
            try { await using var command = new NpgsqlCommand(sql, connection); await command.ExecuteNonQueryAsync(); }
            catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.InsufficientPrivilege) { continue; }
            throw new InvalidOperationException("Application role exceeded its public sections read boundary.");
        }
    }

    public async Task AssertSectionsTamperRefusedAsync(ValidatedPublicSectionsImport plan)
    {
        await using var context = CreateContext();
        var row = await context.Set<PublicSectionsDocumentRecord>().SingleAsync(item => item.SnapshotVersion == plan.Version && item.Kind == "player" && item.OrganizationId == "lefteria_fc");
        var original = row.DisplayOrder;
        row.DisplayOrder = 99; await context.SaveChangesAsync();
        try
        {
            try { await ApplyPublicSectionsAsync(plan); }
            catch (RosterImportApplyException error) when (error.Code == "public_sections_projection_changed") { return; }
            throw new InvalidOperationException("Modified projection replay was accepted.");
        }
        finally { row.DisplayOrder = original; await context.SaveChangesAsync(); }
    }

    public async Task CleanupSectionsAsync(params ValidatedPublicSectionsImport[] plans)
    {
        await using var context = CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();
        await context.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(5495884701258)");
        var digests = plans.Select(row => row.Digest).ToArray();
        var snapshots = await context.Set<PublicSectionsSnapshotRecord>().AsNoTracking().ToArrayAsync();
        Check.True(snapshots.All(row => digests.Contains(row.Digest)), "Refusing cleanup of an unowned sections snapshot.");
        var versions = snapshots.Select(row => row.Version).ToArray();
        await context.Set<PublicSectionsCurrentRecord>().Where(row => versions.Contains(row.SnapshotVersion)).ExecuteDeleteAsync();
        await context.Set<PublicSectionsIssueRecord>().Where(row => versions.Contains(row.SnapshotVersion)).ExecuteDeleteAsync();
        await context.Set<PublicSectionsDocumentRecord>().Where(row => versions.Contains(row.SnapshotVersion)).ExecuteDeleteAsync();
        await context.Set<PublicSectionsSourceRecord>().Where(row => versions.Contains(row.SnapshotVersion)).ExecuteDeleteAsync();
        await context.Set<PublicSectionsEvidenceRecord>().Where(row => digests.Contains(row.Digest)).ExecuteDeleteAsync();
        await context.Set<PublicSectionsSnapshotRecord>().Where(row => digests.Contains(row.Digest)).ExecuteDeleteAsync();
        await context.SecurityAuditEvents.Where(row => row.Action == "public_sections.import" && row.SubjectDigest != null && digests.Contains(row.SubjectDigest)).ExecuteDeleteAsync();
        await context.Database.ExecuteSqlRawAsync("""
            DELETE FROM public_content.route_slug_aliases WHERE route_kind='player' AND locale='el'
             AND ((organization_id='lefteria_fc' AND entity_id='130d36bf-d0ae-4b6a-98f0-b29cbba629c5')
               OR (organization_id='lefteria_fc_academy' AND entity_id='academy-player'));
            DELETE FROM public_content.route_slug_aliases WHERE route_kind='staff' AND locale='el'
             AND organization_id='lefteria_fc' AND entity_id IN ('fixture-roster-coach','old-roster-coach');
            DELETE FROM public_content.route_legacy_names WHERE route_kind='staff' AND locale='el'
             AND slug IN ('fixture-roster-coach','old-roster-coach');
            DELETE FROM public_content.route_legacy_names WHERE route_kind='player' AND locale='el'
             AND slug IN ('130d36bf-d0ae-4b6a-98f0-b29cbba629c5','academy-player');
            """);
        await transaction.CommitAsync();
    }
}
