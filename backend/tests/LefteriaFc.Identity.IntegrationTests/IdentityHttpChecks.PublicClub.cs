using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using LefteriaFc.Application.PublicContent;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static readonly string[] PrivateClubKeys =
    [
        "bank_name", "bank_account", "bank_iban", "vat_number",
        "membership_fee_yearly", "membership_fee_monthly", "academy_fee", "first_team_fee", "registration_fee",
        "press_contact_name", "press_contact_email", "press_contact_phone"
    ];

    private async Task PublicClubReadAsync()
    {
        using var client = Client();
        FixtureConfiguration.ValidateConnection(database.Fixture.AdminConnectionString, database.Fixture.AdminUsername);
        await using var admin = new NpgsqlConnection(database.Fixture.AdminConnectionString);
        await admin.OpenAsync();
        var databaseName = await ScalarClubAsync(admin, "SELECT current_database()");
        Check.Equal("lefteria_rewrite_identity_tests", databaseName as string, "The club fixture must stay on the disposable identity database.");
        Check.Equal(false, await ScalarClubAsync(admin, "SELECT EXISTS(SELECT 1 FROM public_content.import_state)"),
            "Refusing to seed the club fixture over an existing public import.");
        await ExpectClubUnavailableAsync(client, "/api/club");
        await ExpectClubUnavailableAsync(client, "/api/club?organization_id=lefteria_fc");
        await ExpectClubUnavailableAsync(client, "/api/club?organization_id=lefteria_fc_academy");
        Check.Equal(0L, Convert.ToInt64(await ScalarClubAsync(admin, "SELECT count(*) FROM public_content.documents WHERE kind='club'")),
            "An unavailable club read must not insert a profile.");
        foreach (var query in new[] { "organization_id=other", "organization_id=", "organization_id=%20",
            "organization_id=LEFTERIA_FC", "organization_id=lefteria_fc&organization_id=lefteria_fc",
            "organization_id=lefteria_fc&organization_id=lefteria_fc_academy", "ORGANIZATION_ID=lefteria_fc",
            "organization_id=lefteria_fc&scope=academy" })
            await ExpectClubRejectedAsync(client, "/api/club?" + query);

        var plan = PublicContentImportValidator.Validate(ClubReadFixture());
        try
        {
            var applied = await database.ApplyPublicContentAsync(plan);
            Check.True(applied.Applied, "The disposable club snapshot must apply.");
            await ExecuteClubAsync(admin, """
                UPDATE public_content.documents
                SET data_json = data_json || @extra::jsonb
                WHERE kind='club' AND organization_id IN ('lefteria_fc','lefteria_fc_academy');
                """);
            var planted = await ScalarClubAsync(admin, """
                SELECT count(*) FROM public_content.documents
                WHERE kind='club'
                  AND data_json ? 'bank_name' AND data_json ? 'bank_account' AND data_json ? 'bank_iban'
                  AND data_json ? 'vat_number' AND data_json ? 'membership_fee_yearly'
                  AND data_json ? 'membership_fee_monthly' AND data_json ? 'academy_fee'
                  AND data_json ? 'first_team_fee' AND data_json ? 'registration_fee'
                  AND data_json ? 'press_contact_name' AND data_json ? 'press_contact_email'
                  AND data_json ? 'press_contact_phone';
                """);
            Check.Equal(2L, Convert.ToInt64(planted), "Both stored club documents must contain the private keys before the read.");

            var expected = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["lefteria_fc"] = await SiteClubAsync(client, "/api/public/site?organization_id=lefteria_fc"),
                ["lefteria_fc_academy"] = await SiteClubAsync(client, "/api/public/site?organization_id=lefteria_fc_academy")
            };
            await ExpectClubEqualsAsync(client, "/api/club", expected["lefteria_fc"]);
            await ExpectClubEqualsAsync(client, "/api/club?organization_id=lefteria_fc", expected["lefteria_fc"]);
            await ExpectClubEqualsAsync(client, "/api/club?organization_id=lefteria_fc_academy", expected["lefteria_fc_academy"]);

            using var credentialed = Client();
            credentialed.DefaultRequestHeaders.Add("Cookie", "access_token=invalid; active_organization_id=lefteria_fc_academy");
            credentialed.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid-public-probe");
            await ExpectClubEqualsAsync(credentialed, "/api/club", expected["lefteria_fc"]);
            await ExpectClubEqualsAsync(credentialed, "/api/club?organization_id=lefteria_fc", expected["lefteria_fc"]);
            await ExpectClubEqualsAsync(credentialed, "/api/club?organization_id=lefteria_fc_academy", expected["lefteria_fc_academy"]);

            await ExecuteClubAsync(admin, """
                CREATE TEMP TABLE club_read_hold AS
                SELECT kind, organization_id, id, data_json, display_order
                FROM public_content.documents WHERE kind='club';
                DELETE FROM public_content.documents WHERE kind='club';
                UPDATE public_content.import_state
                SET documents_count = (SELECT count(*) FROM public_content.documents)
                WHERE id='initial';
                """);
            await ExpectClubMissingAsync(client, "/api/club");
            await ExpectClubMissingAsync(client, "/api/club?organization_id=lefteria_fc_academy");
            await ExpectClubMissingAsync(client, "/api/club");
            Check.Equal(0L, Convert.ToInt64(await ScalarClubAsync(admin, "SELECT count(*) FROM public_content.documents WHERE kind='club'")),
                "A missing club must stay absent.");
            await ExecuteClubAsync(admin, """
                INSERT INTO public_content.documents(kind, organization_id, id, data_json, display_order)
                SELECT kind, organization_id, id, data_json, display_order FROM club_read_hold;
                UPDATE public_content.import_state
                SET documents_count = (SELECT count(*) FROM public_content.documents)
                WHERE id='initial';
                DROP TABLE club_read_hold;
                """);

            using var post = await client.PostAsync("/api/club", new StringContent("{}"));
            Check.Equal(HttpStatusCode.MethodNotAllowed, post.StatusCode, "Public club writes must stay unregistered.");
        }
        finally
        {
            await ExecuteClubAsync(admin, "DROP TABLE IF EXISTS club_read_hold;");
            await database.CleanupPublicContentAsync(plan);
        }
    }

    private static byte[] ClubReadFixture() => JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema_version = 1,
        source_repository = "MikeCy-com/Lefteria-FC",
        source_commit = new string('a', 40),
        complete_collections = new[] { "club_profile", "news", "teams", "academy_groups", "fixtures" },
        club_profile = new object[]
        {
            new { id = "club-profile", organization_id = "lefteria_fc", name = "Fixture club", greek_name = "Φίλτρο", bank_iban = "sentinel-bank" },
            new { id = "club-profile:lefteria_fc_academy", organization_id = "lefteria_fc_academy", name = "Fixture academy club", greek_name = "Ακαδημία", bank_iban = "sentinel-bank" }
        },
        teams = new[] { new { id = "team", name = "Fixture first team" } },
        academy_groups = new[] { new { id = "group", name = "Fixture academy", age_range = "U12", training_schedule = "Monday", description = "Fixture group" } },
        news = new[]
        {
            new { id = "first", title = "Fixture first-team article", content = "Public text", excerpt = "Fixture excerpt", category = "Νέα", audience = "first_team", created_at = "2026-10-31T12:00:00Z" },
            new { id = "shared", title = "Fixture shared article", content = "Public text", excerpt = "Fixture excerpt", category = "Νέα", audience = "both", created_at = "2026-10-30T12:00:00Z" },
            new { id = "academy-only", title = "Fixture academy article", content = "Public academy text", excerpt = "Fixture academy excerpt", category = "Ακαδημία", audience = "academy", created_at = "2026-11-01T12:00:00Z" }
        },
        fixtures = new object[]
        {
            new { id = "match", home_team = "Fixture club", away_team = "Fixture opponent", match_date = "2026-11-07", match_time = "15:00", venue = "Fixture venue", competition = "Fixture competition", status = "Scheduled" },
            new { id = "academy-match", home_team = "Fixture academy", away_team = "Fixture academy opponent", match_date = "2026-11-08", match_time = "10:00", venue = "Fixture venue", competition = "Fixture competition", status = "Scheduled", academy_group_id = "group" }
        }
    });

    private async Task ExecuteClubAsync(NpgsqlConnection admin, string sql)
    {
        await using var command = new NpgsqlCommand(sql, admin) { CommandTimeout = 10 };
        command.Parameters.AddWithValue("extra", """
            {"bank_name":"Fixture Bank","bank_account":"fixture-account","bank_iban":"FIXTUREIBAN000","vat_number":"FIXTUREVAT","membership_fee_yearly":11,"membership_fee_monthly":12,"academy_fee":13,"first_team_fee":14,"registration_fee":15,"press_contact_name":"Fixture Press","press_contact_email":"press@fixture.invalid","press_contact_phone":"+35700000000"}
            """);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<object?> ScalarClubAsync(NpgsqlConnection admin, string sql)
    {
        await using var command = new NpgsqlCommand(sql, admin) { CommandTimeout = 10 };
        return await command.ExecuteScalarAsync();
    }

    private static async Task<string> SiteClubAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Check.Equal(HttpStatusCode.OK, response.StatusCode, "The public site club projection must be ready.");
        using var json = JsonDocument.Parse(body);
        var club = json.RootElement.GetProperty("club");
        Check.Equal(JsonValueKind.Object, club.ValueKind, "The public site must publish a club object for this organization.");
        return club.GetRawText();
    }

    private static async Task ExpectClubEqualsAsync(HttpClient client, string path, string expectedClub)
    {
        using var response = await client.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Check.Equal(HttpStatusCode.OK, response.StatusCode, "A published club must be readable at " + path);
        Check.True(response.Headers.CacheControl?.NoStore == true, "The club response must not be stored.");
        using var json = JsonDocument.Parse(body);
        Check.True(JsonNode.DeepEquals(JsonNode.Parse(expectedClub), JsonNode.Parse(json.RootElement.GetRawText())),
            "GET /api/club must equal the public site club object.");
        foreach (var key in PrivateClubKeys)
            Check.True(!json.RootElement.TryGetProperty(key, out _), "The public club response included " + key);
        foreach (var secret in new[] { "FIXTUREIBAN000", "FIXTUREVAT", "press@fixture.invalid", "sentinel-bank" })
            Check.True(!body.Contains(secret, StringComparison.Ordinal), "The public club response included a planted private value.");
    }

    private static async Task ExpectClubUnavailableAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Check.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode, "An unready club read must stay unavailable.");
        Check.True(response.Headers.CacheControl?.NoStore == true, "An unavailable club read must not be stored.");
        using var json = JsonDocument.Parse(body);
        Check.Equal("public_content_unavailable", json.RootElement.GetProperty("code").GetString(), "The unavailable club code changed.");
    }

    private static async Task ExpectClubMissingAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Check.Equal(HttpStatusCode.NotFound, response.StatusCode, "A ready snapshot without a club must return 404.");
        Check.True(response.Headers.CacheControl?.NoStore == true, "A missing club must not be stored.");
        using var json = JsonDocument.Parse(body);
        Check.Equal("not_found", json.RootElement.GetProperty("code").GetString(), "The missing club code changed.");
    }

    private static async Task ExpectClubRejectedAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Check.Equal(HttpStatusCode.BadRequest, response.StatusCode, "An unknown organization must be rejected.");
        Check.True(response.Headers.CacheControl?.NoStore == true, "A rejected club organization must not be stored.");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Check.Equal("invalid_organization", json.RootElement.GetProperty("code").GetString(), "The organization rejection code changed.");
    }
}
