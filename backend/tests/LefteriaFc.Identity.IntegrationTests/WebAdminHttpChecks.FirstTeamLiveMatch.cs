using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task FirstTeamLiveMatchAdminAsync()
    {
        var stage = "initialize";
        try { await RunFirstTeamLiveMatchAdminAsync(value => stage = value); }
        catch (Exception error)
        {
            var sql = error as PostgresException ?? error.InnerException as PostgresException;
            var sqlState = sql?.SqlState is { Length: 5 } state && state.All(char.IsAsciiLetterOrDigit) ? state : "none";
            Console.Error.WriteLine($"First Team live fixture failed at {stage}; SQLSTATE {sqlState}.");
            throw;
        }
    }

    private async Task RunFirstTeamLiveMatchAdminAsync(Action<string> setStage)
    {
        using var enabledHost = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["FootballLive:WebAdminEnabled"] = "true", ["FootballLive:PublicReadEnabled"] = "true" })));
        var number = ++clientSequence;
        Require(number <= 250, "The web-admin fixture client range is exhausted.");
        database.TrackClient(number);
        using var enabled = enabledHost.CreateClient(new()
        {
            BaseAddress = new Uri(WebAdminApplicationFactory.Origin), AllowAutoRedirect = false, HandleCookies = false
        });
        enabled.Timeout = TimeSpan.FromSeconds(20);
        enabled.DefaultRequestHeaders.Add("X-WebAdmin-Test-Client", number.ToString(CultureInfo.InvariantCulture));

        using var disabled = Client();
        setStage("seed accounts");
        var manager = await database.SeedAsync(organizations: ["lefteria_fc"]);
        var unrelated = await database.SeedAsync(organizations: ["lefteria_fc"]);
        var academy = await database.SeedAsync(role: "super_admin", organizations: ["lefteria_fc_academy"]);
        var editor = await database.SeedAsync(role: "matchday_editor", organizations: ["lefteria_fc"]);
        var super = await database.SeedAsync(role: "super_admin", organizations: ["lefteria_fc"]);
        setStage("sign in manager");
        var managerCookie = (await LoginAsync(enabled, manager)).Cookie;
        setStage("sign in unrelated manager");
        var unrelatedCookie = (await LoginAsync(enabled, unrelated)).Cookie;
        setStage("sign in Academy Super Admin");
        var academyCookie = (await LoginAsync(enabled, academy)).Cookie;
        setStage("sign in matchday editor");
        var editorCookie = (await LoginAsync(enabled, editor)).Cookie;
        setStage("sign in FC Super Admin");
        var superCookie = (await LoginAsync(enabled, super)).Cookie;
        setStage("sign in disabled host");
        var disabledCookie = (await LoginAsync(disabled, manager)).Cookie;

        var fixture = new FirstTeamLiveFixture(database, manager);
        string FixturePath(Guid id) => $"/api/admin/football/first-team/{id:D}/live";
        var path = FixturePath(fixture.Draft);
        var other = FixturePath(fixture.Other);
        setStage("seed native fixtures");
        var deadline = await fixture.SeedAsync();
        try
        {
            object Command(string action, string expected, bool confirm = true, int publication = 1) => new
            {
                publication_version = publication, expected_revision = expected, action,
                home_score = action is "start" or "update" ? (int?)2 : null,
                away_score = action is "start" or "update" ? (int?)1 : null,
                valid_until = action == "finish" ? (DateTimeOffset?)null : deadline, confirm
            };
            async Task<JsonElement> Check(HttpResponseMessage response, int status, string? code = null)
            {
                using (response)
                {
                    Require(response.Headers.CacheControl?.NoStore == true, "Live match responses must not be cached.");
                    if ((int)response.StatusCode != status)
                        Console.Error.WriteLine($"First Team live fixture HTTP status: expected {status}; actual {(int)response.StatusCode}.");
                    var result = await ExpectJsonAsync(response, status, code);
                    if (status >= 400)
                        Require(result.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal)
                            .SequenceEqual(new[] { "code", "detail" }), "Denied live match response disclosed state.");
                    return result;
                }
            }

            Task<JsonElement> Read(string cookie, int status, string? code = null, string? route = null) =>
                ReadFrom(enabled, cookie, status, code, route ?? path);
            async Task<JsonElement> ReadFrom(HttpClient client, string cookie, int status, string? code, string route) =>
                await Check(await GetAsync(client, route, cookie), status, code);

            async Task<JsonElement> Send(string cookie, object command, int status, string? code = null, bool foreignOrigin = false)
            {
                using var request = Mutation(path, JsonContent.Create(command));
                request.Headers.Add("Cookie", cookie);
                if (foreignOrigin)
                {
                    request.Headers.Remove("Origin");
                    request.Headers.Add("Origin", "https://foreign-fixture.invalid");
                }
                return await Check(await enabled.SendAsync(request), status, code);
            }
            static void AssertState(JsonElement state, string expected, string revision, params string[] otherFields)
            {
                var fields = new[] { "publication_version", "revision", "status" }.Concat(otherFields);
                Require(state.EnumerateObject().Select(x => x.Name).ToHashSet(StringComparer.Ordinal).SetEquals(fields)
                    && state.GetProperty("status").GetString() == expected
                    && state.GetProperty("revision").GetString() == revision
                    && state.GetProperty("publication_version").GetInt32() == 1, "Wrong private live match state.");
            }
            static void AssertReceipt(JsonElement receipt, string revision)
            {
                Require(receipt.EnumerateObject().Count() == 1 && receipt.GetProperty("revision").GetString() == revision,
                    "Live mutation receipt leaked workflow data or returned the wrong revision.");
            }

            async Task PublicRead(HttpClient client, int status, bool? isLive = null)
            {
                using var response = await client.GetAsync("/api/live-status");
                Require(response.Headers.Pragma.Any(value => value.Name == "no-cache"), "Public live status must not be cached.");
                var result = await Check(response, status, status == 503 ? "public_live_status_unavailable" : null);
                if (isLive is null) return;
                Require(result.GetProperty("live").GetBoolean() == isLive
                    && result.EnumerateObject().Count() == (isLive.Value ? 2 : 1), "Public live status did not preserve the legacy envelope.");
                if (!isLive.Value) return;
                var card = result.GetProperty("fixture");
                Require(card.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal).SequenceEqual(
                    new[] { "away_score", "away_team", "home_score", "home_team", "id", "team_type" })
                    && card.GetProperty("id").GetString() == $"os-match-{fixture.Draft:D}"
                    && card.GetProperty("team_type").GetString() == "First Team"
                    && card.GetProperty("home_team").GetString() == "Synthetic Home"
                    && card.GetProperty("away_team").GetString() == "Synthetic Away"
                    && card.GetProperty("home_score").GetInt32() == 2 && card.GetProperty("away_score").GetInt32() == 1,
                    "Public live status returned the wrong scoped fixture or fields.");
            }

            setStage("import is not authority");
            await PublicRead(enabled, 503);
            await PublicRead(disabled, 503);
            using (var unrelatedRoute = await enabled.GetAsync("/api/live-match"))
                Require((int)unrelatedRoute.StatusCode == 404, "This slice must not activate another live route.");
            using (var publicWrite = await enabled.PostAsJsonAsync("/api/live-status", new { live = true }))
                Require((int)publicWrite.StatusCode == 405, "Public live status must be read only.");

            setStage("anonymous request");
            await Check(await enabled.GetAsync(path), 401, "not_authenticated");
            setStage("disabled request");
            await ReadFrom(disabled, disabledCookie, 503, "live_match_unavailable", path);
            setStage("wrong scopes and roles");
            foreach (var cookie in new[] { unrelatedCookie, academyCookie, editorCookie })
            {
                await Read(cookie, 403, "live_match_denied");
                await Send(cookie, Command("start", "0"), 403, "live_match_denied");
            }
            setStage("unknown fixture");
            await Read(superCookie, 403, "live_match_denied", FixturePath(Guid.NewGuid()));
            setStage("foreign origin");
            await Send(managerCookie, Command("start", "0"), 403, "request_origin_denied", foreignOrigin: true);
            setStage("invalid revision");
            await Send(managerCookie, Command("start", "00"), 422, "live_match_invalid");
            setStage("unconfirmed mutation");
            await Send(managerCookie, Command("start", "0", confirm: false), 422, "live_match_invalid");
            setStage("stale publication");
            await Send(managerCookie, Command("start", "0", publication: 2), 409, "live_match_conflict");
            setStage("unstarted state");
            AssertState(await Read(managerCookie, 200), "unknown", "0");
            setStage("start coverage");
            AssertReceipt(await Send(managerCookie, Command("start", "0"), 200), "1");
            setStage("read live score");
            var live = await Read(superCookie, 200);
            AssertState(live, "live", "1", "home_score", "away_score", "valid_until");
            Require(live.GetProperty("home_score").GetInt32() == 2 && live.GetProperty("away_score").GetInt32() == 1,
                "Exact scoped live score was not returned.");
            setStage("public native start and disabled release");
            await PublicRead(enabled, 200, true);
            setStage("public migration rollback and reapply");
            using (var scope = enabledHost.Services.CreateScope())
            {
                const string before = "20261206163000_FirstTeamLiveWebAdminFacade";
                const string current = "20261206165000_PublicFirstTeamLiveStatus";
                var migrator = scope.ServiceProvider.GetRequiredService<LefteriaDbContext>().GetService<IMigrator>();
                await database.AssertPublicLiveMigrationRoundTripAsync(manager, fixture.Draft,
                    migrator.GenerateScript(current, before, MigrationsSqlGenerationOptions.NoTransactions),
                    migrator.GenerateScript(before, current, MigrationsSqlGenerationOptions.NoTransactions));
            }
            await PublicRead(enabled, 200, true);
            await PublicRead(disabled, 503);
            setStage("public scope and shape");
            await fixture.ChangeAsync("duplicate_first_team");
            await PublicRead(enabled, 503);
            await fixture.ChangeAsync("clear_duplicate");
            await fixture.ChangeAsync("foreign_projection");
            await PublicRead(enabled, 503);
            await fixture.ChangeAsync("malformed_projection");
            await PublicRead(enabled, 503);
            await fixture.ChangeAsync("non_string_projection");
            await PublicRead(enabled, 503);
            await fixture.ChangeAsync("drift_publication");
            await PublicRead(enabled, 503);
            await fixture.ChangeAsync("restore_projection");
            await PublicRead(enabled, 200, true);
            setStage("other fixture conflict");
            await Read(managerCookie, 409, "live_match_conflict", other);
            setStage("stale live revision");
            await Send(managerCookie, Command("update", "0"), 409, "live_match_conflict");
            setStage("half time and resume");
            AssertReceipt(await Send(managerCookie, Command("half_time", "1"), 200), "2");
            await PublicRead(enabled, 200, false);
            AssertReceipt(await Send(managerCookie, Command("resume", "2"), 200), "3");
            await PublicRead(enabled, 200, true);
            setStage("expire and read");
            await fixture.ChangeAsync("expire");
            AssertState(await Read(managerCookie, 200), "expired", "3");
            await PublicRead(enabled, 503);
            setStage("expired update");
            await Send(managerCookie, Command("update", "3"), 409, "live_match_conflict");
            setStage("finish coverage");
            AssertReceipt(await Send(managerCookie, Command("finish", "3"), 200), "4");
            AssertState(await Read(managerCookie, 200), "finished", "4");
            await PublicRead(enabled, 200, false);
            setStage("official score unchanged");
            Require(await fixture.OfficialScoreIsUntouchedAsync(), "Finishing live coverage changed the official publication or score.");
            setStage("finished no longer visible");
            await fixture.ChangeAsync("remove_first_team");
            await PublicRead(enabled, 503);
            await fixture.ChangeAsync("restore_first_team");
            setStage("official cancellation confirms idle");
            using (var cancellation = Mutation("/api/admin/football/territories?organization_id=lefteria_fc", JsonContent.Create(new
            {
                kind = "match_publication",
                data = new { draft_id = fixture.Draft, expected_version = 1, action = "cancel",
                    home_score = (int?)null, away_score = (int?)null, confirm = true }
            })))
            {
                cancellation.Headers.Add("Cookie", managerCookie);
                using var response = await enabled.SendAsync(cancellation);
                await ExpectJsonAsync(response, 200);
            }
            await PublicRead(enabled, 200, false);
            setStage("revoke grant");
            await fixture.ChangeAsync("revoke");
            await Read(managerCookie, 403, "live_match_denied");
            await Send(managerCookie, Command("start", "4"), 403, "live_match_denied");
        }
        finally { await fixture.ChangeAsync("cleanup"); }
    }

    private sealed class FirstTeamLiveFixture(WebAdminDatabaseFixture database, WebAdminDatabaseFixture.Account manager)
    {
        public Guid Draft { get; } = Guid.NewGuid();
        public Guid Other { get; } = Guid.NewGuid();
        private Guid Scope { get; } = Guid.NewGuid();
        private Guid Opponent { get; } = Guid.NewGuid();
        private Guid Field { get; } = Guid.NewGuid();
        private string Team { get; } = "ci_web_live_" + Guid.NewGuid().ToString("N");

        public async Task<DateTimeOffset> SeedAsync()
        {
            var deadline = await database.RunFirstTeamLiveFixtureAsync(manager, Parameters, """
                DO $empty$ BEGIN
                  IF EXISTS(SELECT 1 FROM club.first_team_live_match_current)
                    OR EXISTS(SELECT 1 FROM public_sections.current)
                    OR EXISTS(SELECT 1 FROM public_content.import_state)
                  THEN RAISE EXCEPTION 'expected disposable empty live authority'; END IF;
                END $empty$;
                INSERT INTO club.teams(id,organization_id,name) VALUES(@team,'lefteria_fc','Synthetic First Team');
                INSERT INTO club.football_operational_scopes(id,organization_id,team_id) VALUES(@scope,'lefteria_fc',@team);
                INSERT INTO club.football_team_admin_grants(admin_account_id,scope_id,role) VALUES(@manager,@scope,'team_manager');
                INSERT INTO club.football_opponents(id,organization_id,scope_id,name)
                  VALUES(@opponent,'lefteria_fc',@scope,'Synthetic Opponent');
                INSERT INTO club.football_playing_fields(id,organization_id,scope_id,name,google_maps_url)
                  VALUES(@field,'lefteria_fc',@scope,'Synthetic Ground','https://www.google.com/maps/place/synthetic');
                INSERT INTO public_content.documents(kind,organization_id,id,data_json,display_order)
                  VALUES('team','lefteria_fc',@team,jsonb_build_object('id',@team,'organization_id','lefteria_fc','level','First Team'),0);
                INSERT INTO club.football_match_drafts(id,organization_id,scope_id,club_team_id,opponent_id,playing_field_id,match_date,kickoff_local)
                  SELECT f.id,'lefteria_fc',@scope,@team,@opponent,@field,
                    (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date,f.kickoff
                  FROM (VALUES (@draft,time '00:00'),(@other,time '00:00:00.001')) AS f(id,kickoff);
                INSERT INTO club.football_match_publications(draft_id,version,status,fixture,updated_by)
                  SELECT f.id,1,'Scheduled',jsonb_build_object('id','os-match-'||f.id::text,
                    'organization_id','lefteria_fc','home_team','Synthetic Home','away_team','Synthetic Away'),@manager
                  FROM (VALUES (@draft),(@other)) AS f(id);
                INSERT INTO public_content.import_state(id,digest,source_repository,source_commit,
                   environment,documents_count,sources_count,applied_at)
                VALUES('initial',repeat('e',64),'MikeCy-com/Lefteria-FC',repeat('a',40),
                   'development',0,0,clock_timestamp());
                INSERT INTO public_sections.snapshots(version,digest,base_public_digest,source_repository,
                   source_commit,environment,exported_at,applied_at,documents_count,sources_count,issues_count)
                VALUES(99042,repeat('f',64),repeat('e',64),'MikeCy-com/Lefteria-FC',repeat('a',40),
                   'development',clock_timestamp()-interval '30 days',clock_timestamp(),2,0,0);
                INSERT INTO public_sections.current(id,snapshot_version) VALUES('current',99042);
                INSERT INTO public_sections.documents(snapshot_version,kind,organization_id,id,data_json,display_order)
                  SELECT 99042,'fixture',organization_id,id,jsonb_build_object('id',id,'organization_id',organization_id,
                    'status','Live','match_date','2000-01-01','match_time','12:00','home_team','Stale Home',
                    'away_team','Stale Away','home_score',5,'away_score',3,'team_type',team_type),0
                  FROM (VALUES ('lefteria_fc','ci_stale_first','First Team'),
                    ('lefteria_fc_academy','ci_stale_academy','Academy')) AS imports(organization_id,id,team_type);
                SELECT least(clock_timestamp()+interval '10 minutes',
                  (((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date+1)::timestamp AT TIME ZONE 'Asia/Nicosia'));
                """);
            return new DateTimeOffset((DateTime)deadline!);
        }
        public Task<object?> ChangeAsync(string action) => database.RunFirstTeamLiveFixtureAsync(manager, Parameters, action switch
        {
            "expire" => """
                UPDATE club.first_team_live_match_revisions SET recorded_at=clock_timestamp()-interval '2 hours',
                  valid_until=clock_timestamp()-interval '1 hour' WHERE draft_id=@draft AND action='resume';
                """,
            "duplicate_first_team" => """
                INSERT INTO public_content.documents(kind,organization_id,id,data_json,display_order)
                  VALUES('team','lefteria_fc',@team||'-unmapped',jsonb_build_object('id',@team||'-unmapped',
                    'organization_id','lefteria_fc','level','First Team'),0);
                """,
            "clear_duplicate" => "DELETE FROM public_content.documents WHERE kind='team' AND organization_id='lefteria_fc' AND id=@team||'-unmapped';",
            "foreign_projection" => """
                UPDATE club.football_match_publications SET fixture=jsonb_set(fixture,'{organization_id}','"lefteria_fc_academy"')
                  WHERE draft_id=@draft;
                """,
            "malformed_projection" => """
                UPDATE club.football_match_publications SET fixture=fixture||'{"organization_id":"lefteria_fc","home_team":" "}'::jsonb
                  WHERE draft_id=@draft;
                """,
            "non_string_projection" => """
                UPDATE club.football_match_publications SET fixture=fixture||'{"home_team":27}'::jsonb
                  WHERE draft_id=@draft;
                """,
            "drift_publication" => """
                UPDATE club.football_match_publications SET version=2,fixture=fixture||'{"home_team":"Synthetic Home"}'::jsonb
                  WHERE draft_id=@draft;
                """,
            "restore_projection" => "UPDATE club.football_match_publications SET version=1 WHERE draft_id=@draft;",
            "remove_first_team" => "DELETE FROM public_content.documents WHERE kind='team' AND organization_id='lefteria_fc' AND id=@team;",
            "restore_first_team" => """
                INSERT INTO public_content.documents(kind,organization_id,id,data_json,display_order)
                  VALUES('team','lefteria_fc',@team,jsonb_build_object('id',@team,'organization_id','lefteria_fc','level','First Team'),0);
                """,
            "revoke" => "DELETE FROM club.football_team_admin_grants WHERE admin_account_id=@manager AND scope_id=@scope;",
            "cleanup" => """
                DELETE FROM club.first_team_live_match_current c USING club.first_team_live_match_revisions r
                  WHERE c.revision=r.revision AND r.draft_id=@draft;
                DELETE FROM club.first_team_live_match_revisions WHERE draft_id=@draft;
                DELETE FROM club.calendar_item_scopes WHERE kind='match' AND event_id IN ('os-match-'||@draft::text,'os-match-'||@other::text);
                DELETE FROM club.calendar_items WHERE kind='match' AND id IN ('os-match-'||@draft::text,'os-match-'||@other::text);
                DELETE FROM migration.calendar_source_documents WHERE collection='os_match'
                  AND target_id IN ('os-match-'||@draft::text,'os-match-'||@other::text);
                DELETE FROM public_sections.current WHERE id='current' AND snapshot_version=99042;
                DELETE FROM public_sections.documents WHERE snapshot_version=99042 AND id IN ('ci_stale_first','ci_stale_academy');
                DELETE FROM public_sections.snapshots WHERE version=99042 AND digest=repeat('f',64);
                DELETE FROM public_content.import_state WHERE id='initial' AND digest=repeat('e',64);
                DELETE FROM club.football_match_publication_revisions WHERE draft_id IN (@draft,@other);
                DELETE FROM club.football_match_publications WHERE draft_id IN (@draft,@other);
                DELETE FROM club.football_match_drafts WHERE id IN (@draft,@other);
                DELETE FROM public_content.documents WHERE kind='team' AND organization_id='lefteria_fc' AND id IN (@team,@team||'-unmapped');
                DELETE FROM club.football_team_admin_grants WHERE admin_account_id=@manager AND scope_id=@scope;
                DELETE FROM club.football_opponents WHERE id=@opponent;
                DELETE FROM club.football_playing_fields WHERE id=@field;
                DELETE FROM club.football_operational_scopes WHERE id=@scope;
                DELETE FROM club.teams WHERE organization_id='lefteria_fc' AND id=@team;
                """,
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        });

        public async Task<bool> OfficialScoreIsUntouchedAsync() =>
            (bool)(await database.RunFirstTeamLiveFixtureAsync(manager, Parameters, """
                SELECT EXISTS(SELECT 1 FROM club.football_match_publications WHERE draft_id=@draft
                  AND status='Scheduled' AND version=1 AND home_score IS NULL AND away_score IS NULL);
                """))!;

        private void Parameters(NpgsqlParameterCollection parameters)
        {
            parameters.AddWithValue("draft", Draft);
            parameters.AddWithValue("other", Other);
            parameters.AddWithValue("team", Team);
            parameters.AddWithValue("scope", Scope);
            parameters.AddWithValue("opponent", Opponent);
            parameters.AddWithValue("field", Field);
        }
    }
}

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task AssertPublicLiveMigrationRoundTripAsync(Account manager, Guid draft, string downSql, string upSql)
    {
        RequireOwned(manager);
        await using var connection = await OwnerAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var down = new NpgsqlCommand(downSql, connection, transaction))
            await down.ExecuteNonQueryAsync();
        await using (var verify = new NpgsqlCommand("""
            SELECT to_regprocedure('club.read_public_first_team_live_match()') IS NULL
              AND to_regprocedure('club.read_first_team_live_match()') IS NOT NULL
              AND EXISTS(SELECT 1 FROM club.first_team_live_match_current c
                JOIN club.first_team_live_match_revisions r USING(revision)
                WHERE c.singleton AND r.draft_id=@draft AND r.revision=1 AND r.phase='live')
              AND NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory"
                WHERE "MigrationId"='20261206165000_PublicFirstTeamLiveStatus');
            """, connection, transaction))
        {
            verify.Parameters.AddWithValue("draft", draft);
            if (await verify.ExecuteScalarAsync() is not true)
                throw new InvalidOperationException("Public live Down changed the native confirmation or left the public wrapper installed.");
        }
        await using (var up = new NpgsqlCommand(upSql, connection, transaction))
            await up.ExecuteNonQueryAsync();
        await using (var verify = new NpgsqlCommand("""
            SELECT (club.read_public_first_team_live_match()->>'status')='live'
              AND (club.read_public_first_team_live_match()->'fixture'->>'id')='os-match-'||@draft::text
              AND EXISTS(SELECT 1 FROM "__EFMigrationsHistory"
                WHERE "MigrationId"='20261206165000_PublicFirstTeamLiveStatus');
            """, connection, transaction))
        {
            verify.Parameters.AddWithValue("draft", draft);
            if (await verify.ExecuteScalarAsync() is not true)
                throw new InvalidOperationException("Public live reapply did not recover the exact current confirmation.");
        }
        // Keep the installed version and provisioned role ACLs intact for HTTP checks.
        await transaction.RollbackAsync();
    }

    public async Task<object?> RunFirstTeamLiveFixtureAsync(Account manager, Action<NpgsqlParameterCollection> parameters, string sql)
    {
        RequireOwned(manager);
        await using var connection = await OwnerAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("manager", manager.Id);
        parameters(command.Parameters);
        var result = await command.ExecuteScalarAsync();
        await transaction.CommitAsync();
        return result;
    }
}
