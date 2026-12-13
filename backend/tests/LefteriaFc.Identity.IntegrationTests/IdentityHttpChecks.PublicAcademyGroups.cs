using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using LefteriaFc.Application.PublicContent;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Domain.Organizations;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static readonly string[] PrivateAcademyGroupKeys = ["coach_id", "coach_name", "max_players", "created_at"];

    private async Task PublicAcademyGroupsReadAsync()
    {
        using var client = Client();
        FixtureConfiguration.ValidateConnection(database.Fixture.AdminConnectionString, database.Fixture.AdminUsername);
        await using var admin = new NpgsqlConnection(database.Fixture.AdminConnectionString);
        await admin.OpenAsync();
        var databaseName = await ScalarGroupsAsync(admin, "SELECT current_database()");
        Check.Equal("lefteria_rewrite_identity_tests", databaseName as string, "The academy groups fixture must stay on the disposable identity database.");
        Check.Equal(false, await ScalarGroupsAsync(admin, "SELECT EXISTS(SELECT 1 FROM public_content.import_state)"),
            "Refusing to seed the academy groups fixture over an existing public import.");
        var documentsBefore = Convert.ToInt64(await ScalarGroupsAsync(admin, "SELECT count(*) FROM public_content.documents"));
        await ExpectGroupsUnavailableAsync(client, "/api/academy-groups");
        await ExpectGroupsUnavailableAsync(client, "/api/public/academy/navigation");
        foreach (var query in GroupQueries())
            await ExpectGroupsRejectedAsync(client, "/api/academy-groups?" + query);
        Check.Equal(documentsBefore, Convert.ToInt64(await ScalarGroupsAsync(admin, "SELECT count(*) FROM public_content.documents")),
            "An unavailable academy groups read must not insert a document.");

        var plan = PublicContentImportValidator.Validate(ClubReadFixture());
        var actor = Guid.NewGuid().ToString("N");
        var first = "nav-a-" + actor;
        var second = "nav-b-" + actor;
        var hidden = "nav-hidden-" + actor;
        var planted = false;
        try
        {
            var applied = await database.ApplyPublicContentAsync(plan);
            Check.True(applied.Applied, "The disposable academy snapshot must apply.");
            await ExpectGroupsEqualAsync(client, await NavigationGroupsAsync(client));
            Check.True(!(await NavigationGroupsAsync(client)).Contains("\"id\":\"group\"", StringComparison.Ordinal),
                "An imported-only academy group appeared in the published directory.");

            await database.SeedAcademyNavigationAsync(actor, first, second, hidden);
            await ExecuteGroupsAsync(admin, """
                INSERT INTO public_content.documents(kind, organization_id, id, data_json, display_order)
                VALUES ('academy_group', 'lefteria_fc_academy', @id, jsonb_build_object(
                    'id', @id,
                    'organization_id', 'lefteria_fc_academy',
                    'coach_id', 'sentinel-coach',
                    'coach_name', 'Sentinel Coach',
                    'max_players', 99,
                    'created_at', '2020-01-01T00:00:00Z',
                    'age_range', 'U12'), 0);
                UPDATE public_content.import_state
                SET documents_count = (SELECT count(*) FROM public_content.documents)
                WHERE id='initial';
                """);
            planted = true;
            var expected = await NavigationGroupsAsync(client);
            await ExpectGroupsEqualAsync(client, expected);
            Check.True(expected.Contains(second, StringComparison.Ordinal) && expected.Contains(first, StringComparison.Ordinal),
                "The published directory lost a seeded public group.");
            Check.True(!expected.Contains(hidden, StringComparison.Ordinal), "A private academy group was published.");
            foreach (var query in GroupQueries())
                await ExpectGroupsRejectedAsync(client, "/api/academy-groups?" + query);

            await ExpectManagementSeesDirectoryAsync(OrganizationIds.Club, expected);
            await ExpectManagementSeesDirectoryAsync(OrganizationIds.Academy, expected);
            using var credentialed = Client();
            credentialed.DefaultRequestHeaders.Add("Cookie", "access_token=synthetic-admin-session; __Host-lefteria-admin=synthetic-admin-session");
            credentialed.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "synthetic-admin-session");
            await ExpectGroupsEqualAsync(credentialed, expected);

            await ExecuteGroupsAsync(admin, """
                UPDATE public_content.import_state
                SET documents_count = documents_count + 1
                WHERE id='initial';
                """);
            var duringFailure = Convert.ToInt64(await ScalarGroupsAsync(admin, "SELECT count(*) FROM public_content.documents"));
            await ExpectGroupsUnavailableAsync(client, "/api/academy-groups");
            await ExpectGroupsUnavailableAsync(client, "/api/public/academy/navigation");
            Check.Equal(duringFailure, Convert.ToInt64(await ScalarGroupsAsync(admin, "SELECT count(*) FROM public_content.documents")),
                "A failed academy groups read must not write.");
            await ExecuteGroupsAsync(admin, """
                UPDATE public_content.import_state
                SET documents_count = (SELECT count(*) FROM public_content.documents)
                WHERE id='initial';
                """);
            await ExpectGroupsEqualAsync(client, await NavigationGroupsAsync(client));

            using var post = await client.PostAsync("/api/academy-groups", new StringContent("{}"));
            Check.Equal(HttpStatusCode.MethodNotAllowed, post.StatusCode, "Public academy group writes must stay unregistered.");
            foreach (var path in new[] { "/api/academy-groups/" + first, "/api/academy-groups/" + first + "/players", "/api/academy-groups/" + first + "/fixtures" })
            {
                using var missing = await client.GetAsync(path);
                Check.Equal(HttpStatusCode.NotFound, missing.StatusCode, "A nested academy group route must stay unregistered.");
            }
        }
        finally
        {
            if (planted)
            {
                await ExecuteGroupsAsync(admin, """
                    DELETE FROM public_content.documents
                    WHERE kind='academy_group' AND organization_id='lefteria_fc_academy' AND id=@id;
                    UPDATE public_content.import_state
                    SET documents_count = (SELECT count(*) FROM public_content.documents)
                    WHERE id='initial';
                    """);
            }
            await database.CleanupAcademyNavigationAsync(actor, first, second, hidden);
            await database.CleanupPublicContentAsync(plan);
            await database.CleanupAsync();
            Check.Equal(0L, Convert.ToInt64(await ScalarGroupsAsync(admin, "SELECT count(*) FROM identity.mobile_identities")),
                "The academy groups session probe must not leave a mobile identity.");
            Check.Equal(0L, Convert.ToInt64(await ScalarGroupsAsync(admin, "SELECT count(*) FROM identity.admin_accounts")),
                "The academy groups session probe must not leave an admin account.");
        }

        async Task ExecuteGroupsAsync(NpgsqlConnection connection, string sql)
        {
            await using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = 10 };
            if (sql.Contains("@id", StringComparison.Ordinal)) command.Parameters.AddWithValue("id", first);
            await command.ExecuteNonQueryAsync();
        }
    }

    private async Task ExpectManagementSeesDirectoryAsync(string organization, string expected)
    {
        using var session = Client();
        var admin = await database.SeedAdminAsync(organization);
        var phone = database.NewPhone();
        await database.SeedIdentityAsync(phone, MobileRole.Management, adminId: admin);
        await LoginAsync(session, phone, "management");
        using var me = await session.GetAsync("/api/mobile/auth/me");
        Check.Equal(HttpStatusCode.OK, me.StatusCode, "The management session for " + organization + " must be real.");
        await ExpectGroupsEqualAsync(session, expected);
    }

    private static string[] GroupQueries() =>
    [
        "organization_id=lefteria_fc", "organization_id=lefteria_fc_academy", "organization_id=",
        "organization_id=lefteria_fc&organization_id=lefteria_fc_academy", "organization_id=other",
        "organization_id=lefteria_fc_academy&scope=academy"
    ];

    private async Task<string> NavigationGroupsAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/public/academy/navigation");
        var body = await response.Content.ReadAsStringAsync();
        Check.Equal(HttpStatusCode.OK, response.StatusCode, "The published academy directory must be ready.");
        using var json = JsonDocument.Parse(body);
        var groups = json.RootElement.GetProperty("academy_groups");
        Check.Equal(JsonValueKind.Array, groups.ValueKind, "Navigation must publish an academy group array.");
        return groups.GetRawText();
    }

    private static async Task ExpectGroupsEqualAsync(HttpClient client, string expectedGroups)
    {
        using var response = await client.GetAsync("/api/academy-groups");
        var body = await response.Content.ReadAsStringAsync();
        Check.Equal(HttpStatusCode.OK, response.StatusCode, "A published academy directory must be readable at GET /api/academy-groups.");
        Check.True(response.Headers.CacheControl?.NoStore == true, "The academy groups response must not be stored.");
        using var json = JsonDocument.Parse(body);
        Check.Equal(JsonValueKind.Array, json.RootElement.ValueKind, "GET /api/academy-groups must return a bare array.");
        Check.True(JsonNode.DeepEquals(JsonNode.Parse(expectedGroups), JsonNode.Parse(json.RootElement.GetRawText())),
            "GET /api/academy-groups must equal the published academy directory.");
        foreach (var key in PrivateAcademyGroupKeys)
            Check.True(!body.Contains("\"" + key + "\"", StringComparison.Ordinal), "The public academy groups response included " + key);
        foreach (var secret in new[] { "sentinel-coach", "Sentinel Coach" })
            Check.True(!body.Contains(secret, StringComparison.Ordinal), "The public academy groups response included a planted private value.");
    }

    private static async Task ExpectGroupsUnavailableAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Check.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode, "An unready academy directory must stay unavailable.");
        Check.True(response.Headers.CacheControl?.NoStore == true, "An unavailable academy directory must not be stored.");
        using var json = JsonDocument.Parse(body);
        Check.Equal("public_content_unavailable", json.RootElement.GetProperty("code").GetString(), "The unavailable academy directory code changed.");
    }

    private static async Task ExpectGroupsRejectedAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Check.Equal(HttpStatusCode.BadRequest, response.StatusCode, "An academy groups query must be rejected.");
        Check.True(response.Headers.CacheControl?.NoStore == true, "A rejected academy groups query must not be stored.");
        using var json = JsonDocument.Parse(body);
        Check.Equal(JsonValueKind.Object, json.RootElement.ValueKind, "A rejected academy groups query must not return the directory.");
        Check.Equal("invalid_filters", json.RootElement.GetProperty("code").GetString(), "The academy groups query rejection code changed.");
    }

    private static async Task<object?> ScalarGroupsAsync(NpgsqlConnection admin, string sql)
    {
        await using var command = new NpgsqlCommand(sql, admin) { CommandTimeout = 10 };
        return await command.ExecuteScalarAsync();
    }
}
