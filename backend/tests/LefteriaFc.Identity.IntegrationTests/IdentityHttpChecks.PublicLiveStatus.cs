using System.Net;
using System.Text.Json;
using LefteriaFc.Application.PublicContent;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private const int LiveStatusVersion = 99051;

    private async Task PublicLiveStatusReadAsync()
    {
        await using var admin = new NpgsqlConnection(database.Fixture.AdminConnectionString);
        await admin.OpenAsync();
        await ClearLiveStatusSnapshotAsync(admin);
        var previous = await LiveStatusCurrentAsync(admin);
        var createdImport = await EnsureLiveStatusImportAsync(admin);
        using var client = Client();
        try
        {
            if (previous is not null)
                await ExecuteLiveStatusAsync(admin, "DELETE FROM public_sections.current WHERE id = 'current'");
            await AssertLiveStatusUnavailableAsync(await client.GetAsync("/api/live-status"));

            await ExecuteLiveStatusAsync(admin, """
                INSERT INTO public_sections.snapshots(version,digest,base_public_digest,source_repository,
                  source_commit,environment,exported_at,applied_at,documents_count,sources_count,issues_count)
                SELECT @version,repeat('d',64),digest,'MikeCy-com/Lefteria-FC',repeat('a',40),
                  'development',clock_timestamp(),clock_timestamp(),0,0,0
                FROM public_content.import_state WHERE id = 'initial'
                """);
            await ExecuteLiveStatusAsync(admin, """
                INSERT INTO public_sections.current(id,snapshot_version) VALUES('current',@version)
                """);
            await AssertLiveStatusDarkAsync(await client.GetAsync("/api/live-status"));

            foreach (var row in LiveStatusRows())
                await InsertLiveStatusFixtureAsync(admin, row);
            await ExecuteLiveStatusAsync(admin, """
                UPDATE public_sections.snapshots SET documents_count = 8 WHERE version = @version
                """);
            var before = await LiveStatusCountAsync(admin, "SELECT count(*) FROM public_sections.documents WHERE snapshot_version = @version");
            await AssertLiveStatusCardAsync(await client.GetAsync("/api/live-status"), "ci-live-early", null, null);
            await SetLiveStatusAsync(admin, "ci-live-early", "Scheduled");
            await AssertLiveStatusCardAsync(await client.GetAsync("/api/live-status"), "ci-live-a", 1, 0);
            await SetLiveStatusAsync(admin, "ci-live-a", "Scheduled");
            await SetLiveStatusAsync(admin, "ci-live-b", "Scheduled");
            await SetLiveStatusAsync(admin, "ci-live-late", "Scheduled");
            await AssertLiveStatusDarkAsync(await client.GetAsync("/api/live-status"));
            Check.Equal(before, await LiveStatusCountAsync(admin, "SELECT count(*) FROM public_sections.documents WHERE snapshot_version = @version"),
                "Reading live status must not write fixture rows.");

            foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete })
            {
                using var request = new HttpRequestMessage(method, "/api/live-status");
                using var response = await client.SendAsync(request);
                Check.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode, "Live status writes must stay unregistered.");
            }
            using var liveMatch = await client.GetAsync("/api/live-match");
            Check.Equal(HttpStatusCode.NotFound, liveMatch.StatusCode, "The live match route stays unregistered.");

            await ExecuteLiveStatusAsync(admin, """
                UPDATE public_sections.snapshots SET documents_count = 0 WHERE version = @version
                """);
            await AssertLiveStatusUnavailableAsync(await client.GetAsync("/api/live-status"));
            await ExecuteLiveStatusAsync(admin, """
                UPDATE public_sections.snapshots SET documents_count = 8 WHERE version = @version
                """);
            await ExecuteLiveStatusAsync(admin, """
                UPDATE public_sections.documents
                SET data_json = jsonb_set(data_json, '{home_score}', '"bad"'::jsonb)
                WHERE snapshot_version = @version AND id = 'ci-live-half'
                """);
            await AssertLiveStatusUnavailableAsync(await client.GetAsync("/api/live-status"));
        }
        finally
        {
            await RestoreLiveStatusAsync(admin, previous, createdImport);
        }
    }

    private static IEnumerable<PublicSectionFixture> LiveStatusRows()
    {
        PublicSectionFixture Row(string id, string org, DateOnly date, string? time, string status, string team, string? competition, string? group, int? home, int? away) =>
            new(id, org, "Lefteria", "Away", null, null, home, away, date, time, null, competition, status, null, group, null, team);
        yield return Row("ci-live-half", "lefteria_fc", new DateOnly(2024, 1, 1), "00:01", "Half Time", "First Team", "League", null, 0, 0);
        yield return Row("ci-live-academy-org", "lefteria_fc_academy", new DateOnly(2024, 1, 2), "00:01", "Live", "Academy", "Academy", null, 0, 0);
        yield return Row("ci-live-group", "lefteria_fc", new DateOnly(2024, 1, 3), "00:01", "Live", "First Team", "League", "u10", 0, 0);
        yield return Row("ci-live-cup", "lefteria_fc", new DateOnly(2024, 1, 4), "00:01", "Live", "First Team", "Academy Cup", null, 0, 0);
        yield return Row("ci-live-early", "lefteria_fc", new DateOnly(2026, 3, 1), null, "Live", "First Team", "League", null, null, null);
        yield return Row("ci-live-b", "lefteria_fc", new DateOnly(2026, 3, 1), "18:00", "Live", "First Team", "League", null, 2, 2);
        yield return Row("ci-live-a", "lefteria_fc", new DateOnly(2026, 3, 1), "18:00", "Live", "First Team", "League", null, 1, 0);
        yield return Row("ci-live-late", "lefteria_fc", new DateOnly(2026, 4, 1), "15:00", "Live", "First Team", "League", null, 3, 1);
    }

    private static async Task AssertLiveStatusCardAsync(HttpResponseMessage response, string id, int? home, int? away)
    {
        using (response)
        {
            Check.Equal(HttpStatusCode.OK, response.StatusCode, "A ready live fixture must be readable.");
            AssertLiveStatusCaching(response);
            using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            Check.True(body.RootElement.GetProperty("live").GetBoolean(), "The earliest first-team Live row must be live.");
            var card = body.RootElement.GetProperty("fixture");
            var names = card.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray();
            Check.Equal("away_score,away_team,home_score,home_team,id,team_type", string.Join(',', names), "The live card must stay minimal.");
            Check.Equal(id, card.GetProperty("id").GetString(), "The earliest match must lead.");
            Check.Equal("Lefteria", card.GetProperty("home_team").GetString(), "The home team must be returned.");
            Check.Equal("Away", card.GetProperty("away_team").GetString(), "The away team must be returned.");
            Check.Equal(home is null ? JsonValueKind.Null : JsonValueKind.Number, card.GetProperty("home_score").ValueKind, "The home score must stay present.");
            Check.Equal(away is null ? JsonValueKind.Null : JsonValueKind.Number, card.GetProperty("away_score").ValueKind, "The away score must stay present.");
            if (home is not null) Check.Equal(home.Value, card.GetProperty("home_score").GetInt32(), "The home score must match.");
            if (away is not null) Check.Equal(away.Value, card.GetProperty("away_score").GetInt32(), "The away score must match.");
            Check.Equal("First Team", card.GetProperty("team_type").GetString(), "The card must name the first team.");
        }
    }

    private static async Task AssertLiveStatusDarkAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Check.Equal(HttpStatusCode.OK, response.StatusCode, "A ready snapshot without a live first-team fixture must stay readable.");
            AssertLiveStatusCaching(response);
            using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            Check.Equal(1, body.RootElement.EnumerateObject().Count(), "A dark poll must return only live.");
            Check.True(!body.RootElement.GetProperty("live").GetBoolean(), "Academy and Half Time rows must stay dark.");
            Check.True(!body.RootElement.TryGetProperty("fixture", out _), "A dark poll must not include a card.");
        }
    }

    private static async Task AssertLiveStatusUnavailableAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Check.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode, "An unready snapshot must fail closed.");
            AssertLiveStatusCaching(response);
            using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            Check.Equal("public_live_status_unavailable", body.RootElement.GetProperty("code").GetString(), "The unavailable code must be public.");
            Check.True(!body.RootElement.TryGetProperty("live", out _), "An unavailable poll must not invent a live flag.");
            Check.True(!body.RootElement.TryGetProperty("fixture", out _), "An unavailable poll must not invent a card.");
            Check.True(!body.RootElement.TryGetProperty("id", out _), "An unavailable poll must not invent a fixture id.");
        }
    }

    private static void AssertLiveStatusCaching(HttpResponseMessage response)
    {
        Check.True(response.Headers.CacheControl?.NoStore == true, "Live status must not be stored.");
        Check.True(response.Headers.TryGetValues("Pragma", out var pragma) && pragma.Contains("no-cache"), "Live status must not be cached.");
    }

    private static async Task InsertLiveStatusFixtureAsync(NpgsqlConnection admin, PublicSectionFixture row)
    {
        var json = JsonSerializer.Serialize(row, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower });
        await using var command = new NpgsqlCommand("""
            INSERT INTO public_sections.documents(snapshot_version,kind,organization_id,id,data_json,display_order)
            VALUES(@version,'fixture',@org,@id,@json::jsonb,0)
            """, admin);
        command.Parameters.AddWithValue("version", LiveStatusVersion);
        command.Parameters.AddWithValue("org", row.OrganizationId);
        command.Parameters.AddWithValue("id", row.Id);
        command.Parameters.AddWithValue("json", json);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task SetLiveStatusAsync(NpgsqlConnection admin, string id, string status)
    {
        await using var command = new NpgsqlCommand("""
            UPDATE public_sections.documents
            SET data_json = jsonb_set(data_json, '{status}', to_jsonb(@status::text))
            WHERE snapshot_version = @version AND id = @id
            """, admin);
        command.Parameters.AddWithValue("version", LiveStatusVersion);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("status", status);
        Check.Equal(1, await command.ExecuteNonQueryAsync(), "The live status fixture row was not updated.");
    }

    private static async Task<int?> LiveStatusCurrentAsync(NpgsqlConnection admin)
    {
        await using var command = new NpgsqlCommand(
            "SELECT snapshot_version FROM public_sections.current WHERE id = 'current'", admin);
        var value = await command.ExecuteScalarAsync();
        return value is int version ? version : null;
    }

    private static async Task<bool> EnsureLiveStatusImportAsync(NpgsqlConnection admin)
    {
        await using var existing = new NpgsqlCommand(
            "SELECT digest FROM public_content.import_state WHERE id = 'initial'", admin);
        if (await existing.ExecuteScalarAsync() is string)
            return false;
        await using var insert = new NpgsqlCommand("""
            INSERT INTO public_content.import_state(id,digest,source_repository,source_commit,
              environment,documents_count,sources_count,applied_at)
            VALUES('initial',repeat('e',64),'MikeCy-com/Lefteria-FC',repeat('a',40),
              'development',0,0,clock_timestamp())
            """, admin);
        await insert.ExecuteNonQueryAsync();
        return true;
    }

    private static async Task<long> LiveStatusCountAsync(NpgsqlConnection admin, string sql)
    {
        await using var command = new NpgsqlCommand(sql, admin);
        command.Parameters.AddWithValue("version", LiveStatusVersion);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private static async Task ExecuteLiveStatusAsync(NpgsqlConnection admin, string sql)
    {
        await using var command = new NpgsqlCommand(sql, admin);
        command.Parameters.AddWithValue("version", LiveStatusVersion);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task ClearLiveStatusSnapshotAsync(NpgsqlConnection admin)
    {
        await ExecuteLiveStatusAsync(admin, "DELETE FROM public_sections.current WHERE snapshot_version = @version");
        await ExecuteLiveStatusAsync(admin, "DELETE FROM public_sections.documents WHERE snapshot_version = @version");
        await ExecuteLiveStatusAsync(admin, "DELETE FROM public_sections.snapshots WHERE version = @version");
    }

    private static async Task RestoreLiveStatusAsync(NpgsqlConnection admin, int? previous, bool createdImport)
    {
        await ClearLiveStatusSnapshotAsync(admin);
        if (previous is not null)
        {
            await using var restore = new NpgsqlCommand("""
                INSERT INTO public_sections.current(id,snapshot_version) VALUES('current',@previous)
                ON CONFLICT (id) DO UPDATE SET snapshot_version = EXCLUDED.snapshot_version
                """, admin);
            restore.Parameters.AddWithValue("previous", previous.Value);
            await restore.ExecuteNonQueryAsync();
        }
        if (createdImport)
        {
            await using var remove = new NpgsqlCommand(
                "DELETE FROM public_content.import_state WHERE id = 'initial' AND digest = repeat('e',64)", admin);
            await remove.ExecuteNonQueryAsync();
        }
        var current = await LiveStatusCurrentAsync(admin);
        Check.Equal(previous, current, "Live status cleanup must restore the previous snapshot pointer.");
        Check.Equal(0L, await LiveStatusCountAsync(admin, "SELECT count(*) FROM public_sections.snapshots WHERE version = @version"),
            "Live status cleanup must remove its snapshot.");
    }
}
