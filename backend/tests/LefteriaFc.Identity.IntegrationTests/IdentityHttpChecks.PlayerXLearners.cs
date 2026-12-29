using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed record PlayerXStaff(HttpClient Manager, HttpClient Admin, HttpClient WrongScope, HttpClient ClubManager);

internal sealed partial class WebAdminHttpChecks
{
    internal static async Task WithPlayerXStaffAsync(string path, FixtureConfiguration fixture, Func<PlayerXStaff, Task> run)
    {
        var metadata = JsonSerializer.Deserialize<AuthFixtureDocument>(await File.ReadAllTextAsync(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        await VerifyAuthServerAsync(metadata.AdminAuthConnectionString!, metadata.AdminAuthUsername!);
        await using var host = new WebAdminApplicationFactory(fixture, metadata.AdminAuthConnectionString!, metadata.AdminAuthUsername!);
        var seed = new WebAdminDatabaseFixture(fixture, host);
        var tests = new WebAdminHttpChecks(host, seed);
        async Task<HttpClient> SignIn(string role, string scope = "lefteria_fc_academy")
        {
            var account = await seed.SeedAsync(role, organizations: [scope]);
            var client = tests.Client();
            var cookie = (await tests.LoginAsync(client, account)).Cookie;
            client.DefaultRequestHeaders.Add("Cookie", cookie);
            client.DefaultRequestHeaders.Add("Origin", WebAdminApplicationFactory.Origin);
            client.DefaultRequestHeaders.Add("X-Lefteria-Admin", "1");
            return client;
        }
        try
        {
            using var manager = await SignIn("school_manager");
            using var admin = await SignIn("super_admin");
            using var wrong = await SignIn("school_manager", "lefteria_fc");
            using var club = await SignIn("manager");
            await run(new(manager, admin, wrong, club));
            Check.Equal(0, host.Sms.Calls, "School administration invoked SMS.");
        }
        finally { await seed.CleanupAsync(); }
    }
}

internal sealed partial class IdentityHttpChecks
{
    internal string PlayerXFixturePath { get; init; } = "";
    private PlayerXStaff? schoolStaff;
    private const string DirectoryPath = "/api/admin/playerx/learners";
    private const string AcademyOwner = "lefteria_fc_academy";
    private readonly Dictionary<string, Guid> schoolIds = new();

    private async Task CheckSchoolMemberAsync(string code, string role, Guid identity, string digits)
    {
        var staff = schoolStaff!;
        const string search = DirectoryPath + "/search";
        var body = new { organization_id = AcademyOwner, kind = "all", status = "all", q = code, offset = 0, limit = 10 };
        var users = await PostAsync(staff.Manager, search, body, 200);
        Check.Equal(1, users.GetProperty("total").GetInt32(), "The code must identify one member.");
        var row = users.GetProperty("items").EnumerateArray().Single();
        var id = row.GetProperty("learner_id").GetGuid();
        Check.True(row.GetProperty("display_name").GetString() == code && id != identity
            && row.GetProperty("organization_id").GetString() == AcademyOwner
            && row.GetProperty("kind").GetString() == (role == "fan" ? "fan_player" : "academy_player")
            && !users.GetRawText().Contains(identity.ToString(), StringComparison.OrdinalIgnoreCase)
            && !users.GetRawText().Contains(digits, StringComparison.Ordinal)
            && !users.GetRawText().Contains("CI Training Player", StringComparison.Ordinal),
            "School record leaked identity data or left the assigned school.");
        if (schoolIds.TryGetValue(role, out var existing))
        {
            Check.Equal(existing, id, "An enrollment created a second school identity.");
            Check.True(row.GetProperty("started_at").ValueKind == JsonValueKind.String,
                "The enrollment was not linked to the verified student.");
        }
        else
        {
            schoolIds.Add(role, id);
            Check.True(row.GetProperty("started_at").ValueKind == JsonValueKind.Null,
                "A verified sign-in was misreported as enrollment.");
        }
        var detail = DirectoryPath + "/" + id;
        await PostAsync(staff.WrongScope, search, body, 403);
        await PostAsync(staff.ClubManager, search, body, 403);
        await PostAsync(staff.Manager, search, body with { limit = 51 }, 400);
        await GetAsync(staff.WrongScope, detail + "?organization_id=lefteria_fc", 404);
        await GetAsync(staff.Manager, detail + "?organization_id=lefteria_fc", 403);
        await GetAsync(staff.Admin, detail + "?organization_id=" + AcademyOwner, 200);
        if (role == "fan")
        {
            const string catalog = "/api/admin/playerx/catalog/search";
            var query = new { organization_id = AcademyOwner, q = "", kind = "all", status = "all", audience = "all", offset = 0 };
            var library = await PostAsync(staff.Manager, catalog, query, 200);
            Check.True(library.GetProperty("organization_id").GetString() == AcademyOwner &&
                library.GetProperty("items").EnumerateArray().All(item =>
                    item.GetProperty("organization_id").GetString() == AcademyOwner), "Catalog crossed organizations.");
            await PostAsync(staff.WrongScope, catalog, query, 403);
            await PostAsync(staff.Manager, catalog, query with { status = "invalid" }, 400);
        }
    }

    private async Task CheckSchoolHoldAsync(string role, Func<Task> checkBlocked)
    {
        var staff = schoolStaff!;
        var path = DirectoryPath + "/" + schoolIds[role] + "/access";
        var body = new { organization_id = AcademyOwner, action = "pause", reason = "school_review", expected_revision = 0 };
        await PostAsync(staff.WrongScope, path, body, 403);
        await PostAsync(staff.ClubManager, path, body, 403);
        await PostAsync(staff.Manager, path, body with { reason = "other" }, 400);
        var responses = await Task.WhenAll(staff.Manager.PostAsJsonAsync(path, body), staff.Admin.PostAsJsonAsync(path, body));
        using var success = responses.Single(r => r.StatusCode == HttpStatusCode.OK);
        using var conflict = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        var paused = await ExpectAsync(success, 200);
        Check.True(paused.GetProperty("learner").GetProperty("access").GetString() == "paused"
            && paused.GetProperty("history").GetArrayLength() == 1, "School hold did not have exactly one audit event.");
        await checkBlocked();
        var resumed = await PostAsync(staff.Admin, path,
            body with { action = "resume", reason = "resolved", expected_revision = 1 }, 200);
        Check.True(resumed.GetProperty("learner").GetProperty("access").GetString() == "active"
            && resumed.GetProperty("history").GetArrayLength() == 2, "School access resume is missing history.");
        await PostAsync(staff.Manager, path, body, 409);
    }
}
