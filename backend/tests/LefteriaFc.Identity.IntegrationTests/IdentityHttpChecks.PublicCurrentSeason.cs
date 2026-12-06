using System.Net;
using System.Text.Json;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private const int CurrentSeasonVersion = 99041;

    private async Task PublicCurrentSeasonReadAsync()
    {
        var source = CurrentSeasonReaderSource();
        Check.True(source.Contains("row.Version", StringComparison.Ordinal)
            && source.Contains("row.DocumentsCount", StringComparison.Ordinal)
            && source.Contains("row.BasePublicDigest", StringComparison.Ordinal)
            && source.Contains("row.ExportedAt", StringComparison.Ordinal)
            && source.Contains("== \"season\"", StringComparison.Ordinal),
            "The season reader must project only the granted snapshot columns and season rows.");
        Check.True(!source.Contains("IPublicSectionsRepository", StringComparison.Ordinal)
            && !source.Contains("read_native_match_fixtures", StringComparison.Ordinal)
            && !source.Contains("read_published_sponsorship", StringComparison.Ordinal)
            && !source.Contains("read_native_potm", StringComparison.Ordinal)
            && !source.Contains("SourcesCount", StringComparison.Ordinal)
            && !source.Contains("IssuesCount", StringComparison.Ordinal)
            && !source.Contains("SourceCommit", StringComparison.Ordinal)
            && !source.Contains("SELECT *", StringComparison.Ordinal),
            "The season reader must not load the full public snapshot.");

        using var client = Client();
        await ExpectUnavailableAsync(client, "/api/current-season");
        await ExpectRejectedOrganizationAsync(client, "/api/current-season?organization_id=other");
        await ExpectRejectedOrganizationAsync(client, "/api/current-season?organization_id=");

        FixtureConfiguration.ValidateConnection(database.Fixture.AdminConnectionString, database.Fixture.AdminUsername);
        await using var admin = new NpgsqlConnection(database.Fixture.AdminConnectionString);
        await admin.OpenAsync();
        try
        {
            await ExecuteSeasonAsync(admin, """
                DO $guard$ BEGIN
                  IF current_database()<>'lefteria_rewrite_identity_tests'
                    OR EXISTS(SELECT 1 FROM public_sections.snapshots)
                    OR EXISTS(SELECT 1 FROM public_sections.current)
                    OR EXISTS(SELECT 1 FROM public_sections.documents)
                    OR EXISTS(SELECT 1 FROM public_content.import_state)
                  THEN RAISE EXCEPTION 'Refusing nonempty current-season fixture'; END IF;
                END $guard$;
                INSERT INTO public_content.import_state(id,digest,source_repository,source_commit,
                  environment,documents_count,sources_count,applied_at)
                VALUES('initial',repeat('b',64),'MikeCy-com/Lefteria-FC',repeat('a',40),
                  'development',0,0,clock_timestamp());
                INSERT INTO public_sections.snapshots(version,digest,base_public_digest,source_repository,
                  source_commit,environment,exported_at,applied_at,documents_count,sources_count,issues_count)
                VALUES(@version,repeat('e',64),repeat('b',64),'MikeCy-com/Lefteria-FC',repeat('a',40),
                  'development',clock_timestamp(),clock_timestamp(),5,0,0);
                INSERT INTO public_sections.current(id,snapshot_version) VALUES('current',@version);
                INSERT INTO public_sections.documents(snapshot_version,kind,organization_id,id,data_json,display_order)
                VALUES
                  (@version,'season','lefteria_fc','season-fc',
                    '{"id":"season-fc","organization_id":"lefteria_fc","name":"2026/27","start_date":"2026-07-01","end_date":"2027-06-30","is_current":true,"is_archived":false,"competitions":["Cypriot First Division"]}'::jsonb,1),
                  (@version,'season','lefteria_fc','season-old',
                    '{"id":"season-old","organization_id":"lefteria_fc","name":"2024/25","start_date":"2020-01-01","end_date":"2099-12-31","is_current":false,"is_archived":false,"competitions":[]}'::jsonb,2),
                  (@version,'season','lefteria_fc','season-arch',
                    '{"id":"season-arch","organization_id":"lefteria_fc","name":"Archived current","start_date":null,"end_date":null,"is_current":true,"is_archived":true,"competitions":[]}'::jsonb,3),
                  (@version,'season','lefteria_fc','season-blank',
                    '{"id":"season-blank","organization_id":"lefteria_fc","name":"   ","start_date":null,"end_date":null,"is_current":true,"is_archived":false,"competitions":[]}'::jsonb,4),
                  (@version,'season','lefteria_fc_academy','season-ac',
                    '{"id":"season-ac","organization_id":"lefteria_fc_academy","name":"Academy 2026","start_date":null,"end_date":null,"is_current":true,"is_archived":false,"competitions":["U12"]}'::jsonb,5);
                """);

            client.DefaultRequestHeaders.Add("Cookie", "access_token=invalid; active_organization_id=lefteria_fc_academy");
            client.DefaultRequestHeaders.Authorization = new("Bearer", "invalid-public-probe");
            using (var club = await ReadSeasonAsync(client, "/api/current-season"))
            {
                var season = club.RootElement.GetProperty("season");
                Check.Equal("season-fc", season.GetProperty("id").GetString(), "The omitted organization must be the first-team club.");
                Check.Equal("lefteria_fc", season.GetProperty("organization_id").GetString(), "The first-team season crossed organizations.");
                Check.Equal("2026/27", season.GetProperty("name").GetString(), "The published current season name changed.");
                Check.Equal("2026-07-01", season.GetProperty("start_date").GetString(), "The season start was dropped.");
                Check.Equal("2027-06-30", season.GetProperty("end_date").GetString(), "The season end was dropped.");
                Check.True(season.GetProperty("is_current").GetBoolean() && !season.GetProperty("is_archived").GetBoolean(), "The current flag was not preserved.");
                Check.Equal("Cypriot First Division", season.GetProperty("competitions")[0].GetString(), "The published competition was dropped.");
            }
            using (var academy = await ReadSeasonAsync(client, "/api/current-season?organization_id=lefteria_fc_academy"))
                Check.Equal("season-ac", academy.RootElement.GetProperty("season").GetProperty("id").GetString(), "Academy received the first-team season.");

            await ExecuteSeasonAsync(admin, """
                INSERT INTO public_sections.documents(snapshot_version,kind,organization_id,id,data_json,display_order)
                VALUES(@version,'season','lefteria_fc','season-fc-b',
                  '{"id":"season-fc-b","organization_id":"lefteria_fc","name":"Second current","start_date":null,"end_date":null,"is_current":true,"is_archived":false,"competitions":[]}'::jsonb,6);
                UPDATE public_sections.snapshots SET documents_count=6 WHERE version=@version;
                """);
            using (var ambiguous = await ReadSeasonAsync(client, "/api/current-season"))
                Check.True(ambiguous.RootElement.GetProperty("season").ValueKind == JsonValueKind.Null, "Two current seasons must not choose a winner.");

            await ExecuteSeasonAsync(admin, """
                UPDATE public_sections.documents
                SET data_json = jsonb_set(data_json,'{is_current}','false'::jsonb)
                WHERE snapshot_version=@version AND id IN ('season-fc','season-fc-b');
                """);
            using (var none = await ReadSeasonAsync(client, "/api/current-season"))
            {
                Check.True(none.RootElement.GetProperty("season").ValueKind == JsonValueKind.Null, "A date-window season must not become current.");
                Check.True(!none.RootElement.ToString().Contains("2025/26", StringComparison.Ordinal), "The read invented a season name.");
            }

            await ExecuteSeasonAsync(admin, "UPDATE public_sections.snapshots SET documents_count=7 WHERE version=@version;");
            await ExpectUnavailableAsync(client, "/api/current-season");
            await ExecuteSeasonAsync(admin, "UPDATE public_sections.snapshots SET documents_count=6 WHERE version=@version;");

            await ExecuteSeasonAsync(admin, """
                UPDATE public_sections.documents
                SET data_json = data_json - 'name'
                WHERE snapshot_version=@version AND id='season-old';
                """);
            await ExpectUnavailableAsync(client, "/api/current-season");
            await ExecuteSeasonAsync(admin, """
                UPDATE public_sections.documents
                SET data_json = jsonb_set(data_json,'{name}','"2024/25"'::jsonb)
                WHERE snapshot_version=@version AND id='season-old';
                """);

            await ExecuteSeasonAsync(admin, """
                ALTER TABLE public_sections.snapshots DROP CONSTRAINT "FK_snapshots_import_state_base_public_digest";
                DELETE FROM public_content.import_state WHERE id='initial' AND digest=repeat('b',64);
                """);
            try { await ExpectUnavailableAsync(client, "/api/current-season"); }
            finally
            {
                await ExecuteSeasonAsync(admin, """
                    INSERT INTO public_content.import_state(id,digest,source_repository,source_commit,
                      environment,documents_count,sources_count,applied_at)
                    VALUES('initial',repeat('b',64),'MikeCy-com/Lefteria-FC',repeat('a',40),
                      'development',0,0,clock_timestamp());
                    ALTER TABLE public_sections.snapshots
                      ADD CONSTRAINT "FK_snapshots_import_state_base_public_digest"
                      FOREIGN KEY (base_public_digest) REFERENCES public_content.import_state(digest) ON DELETE RESTRICT;
                    """);
            }

            using (var restored = await ReadSeasonAsync(client, "/api/current-season"))
                Check.True(restored.RootElement.GetProperty("season").ValueKind == JsonValueKind.Null, "Restoring the digest must not invent a current season.");
            using var post = await client.PostAsync("/api/current-season", new StringContent("{}"));
            Check.Equal(HttpStatusCode.MethodNotAllowed, post.StatusCode, "Public current-season writes must stay unregistered.");
            var count = await ScalarSeasonAsync(admin, "SELECT count(*) FROM public_sections.documents WHERE snapshot_version=@version");
            Check.Equal(6L, Convert.ToInt64(count), "Reading the current season must not insert or delete rows.");
        }
        finally
        {
            await ExecuteSeasonAsync(admin, """
                ALTER TABLE public_sections.snapshots DROP CONSTRAINT IF EXISTS "FK_snapshots_import_state_base_public_digest";
                DELETE FROM public_sections.current WHERE id='current' AND snapshot_version=@version;
                DELETE FROM public_sections.documents WHERE snapshot_version=@version;
                DELETE FROM public_sections.snapshots WHERE version=@version AND digest=repeat('e',64);
                DELETE FROM public_content.import_state WHERE id='initial' AND digest=repeat('b',64);
                ALTER TABLE public_sections.snapshots
                  ADD CONSTRAINT "FK_snapshots_import_state_base_public_digest"
                  FOREIGN KEY (base_public_digest) REFERENCES public_content.import_state(digest) ON DELETE RESTRICT;
                """);
            var empty = await ScalarSeasonAsync(admin, """
                SELECT NOT EXISTS(SELECT 1 FROM public_sections.snapshots)
                  AND NOT EXISTS(SELECT 1 FROM public_sections.current)
                  AND NOT EXISTS(SELECT 1 FROM public_sections.documents)
                  AND NOT EXISTS(SELECT 1 FROM public_content.import_state)
                """);
            Check.True(empty is true, "Current-season cleanup did not restore the empty publication fixture.");
        }
    }

    private async Task ExecuteSeasonAsync(NpgsqlConnection admin, string sql)
    {
        await using var command = new NpgsqlCommand(sql, admin) { CommandTimeout = 10 };
        command.Parameters.AddWithValue("version", CurrentSeasonVersion);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<object?> ScalarSeasonAsync(NpgsqlConnection admin, string sql)
    {
        await using var command = new NpgsqlCommand(sql, admin) { CommandTimeout = 10 };
        command.Parameters.AddWithValue("version", CurrentSeasonVersion);
        return await command.ExecuteScalarAsync();
    }

    private async Task<JsonDocument> ReadSeasonAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Check.Equal(HttpStatusCode.OK, response.StatusCode, "A ready current-season snapshot must be readable.");
        Check.True(response.Headers.CacheControl?.NoStore == true, "The current-season response must not be stored.");
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private async Task ExpectUnavailableAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Check.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode, "An unready current season must stay unavailable.");
        Check.True(response.Headers.CacheControl?.NoStore == true, "An unavailable current season must not be stored.");
        using var json = JsonDocument.Parse(body);
        Check.Equal("public_current_season_unavailable", json.RootElement.GetProperty("code").GetString(), "The unavailable code changed.");
        Check.True(!json.RootElement.TryGetProperty("season", out _), "An unavailable response must not include a season.");
        Check.True(!body.Contains("2025/26", StringComparison.Ordinal), "An unavailable response invented a season.");
    }

    private async Task ExpectRejectedOrganizationAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Check.Equal(HttpStatusCode.BadRequest, response.StatusCode, "An unknown organization must be rejected.");
        Check.True(response.Headers.CacheControl?.NoStore == true, "A rejected organization must not be stored.");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Check.Equal("invalid_organization", json.RootElement.GetProperty("code").GetString(), "The organization rejection code changed.");
    }

    private static string CurrentSeasonReaderSource()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "backend/src/LefteriaFc.Infrastructure/PublicContent/PostgresPublicCurrentSeasonReader.cs");
            if (File.Exists(candidate)) return File.ReadAllText(candidate);
            directory = directory.Parent;
        }
        throw new InvalidOperationException("The current-season reader source is not in the test workspace.");
    }
}
