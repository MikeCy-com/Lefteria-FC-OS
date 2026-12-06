using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task CohortReleaseLifecycleAsync()
    {
        const string endpoint = "/api/admin/hub/training-cohort-release";
        using var enabledHost = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["TrainingHub:CohortReleaseAdminEnabled"] = "true" })));

        var enabledClientNumber = ++clientSequence;
        Require(enabledClientNumber <= 250, "The web-admin fixture client range is exhausted.");
        database.TrackClient(enabledClientNumber);
        using var enabledClient = enabledHost.CreateClient(new()
        {
            BaseAddress = new Uri(WebAdminApplicationFactory.Origin), AllowAutoRedirect = false, HandleCookies = false
        });
        enabledClient.Timeout = TimeSpan.FromSeconds(20);
        enabledClient.DefaultRequestHeaders.Add("X-WebAdmin-Test-Client",
            enabledClientNumber.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // This is a separate real login served by the original default-off
        // host, not a copied cookie or a test override of route authority.
        using var offClient = Client();
        var super = await database.SeedAsync(role: "super_admin", organizations: ["lefteria_fc_academy"]);
        var manager = await database.SeedAsync(role: "manager", organizations: ["lefteria_fc_academy"]);
        var firstTeam = await database.SeedAsync(role: "super_admin", organizations: ["lefteria_fc"]);
        var superLogin = await LoginAsync(enabledClient, super);
        var offLogin = await LoginAsync(offClient, super);
        var managerLogin = await LoginAsync(enabledClient, manager);
        var firstTeamLogin = await LoginAsync(enabledClient, firstTeam);
        var raise = Guid.NewGuid();
        var stop = Guid.NewGuid();
        var stale = Guid.NewGuid();
        var denied = Guid.NewGuid();

        static object Update(int expected, bool enabled, Guid approval, bool attested = true) => new
        {
            operation = "update", expected_revision = expected, enabled, approval_reference = approval, attested
        };

        var phase = "prepare disposable controls";
        async Task<JsonElement> SendAsync(HttpClient client, string cookie, object body, int expected,
            string? error = null, bool wrongOrigin = false)
        {
            using var request = Mutation(endpoint, JsonContent.Create(body));
            request.Headers.Add("Cookie", cookie);
            if (wrongOrigin)
            {
                request.Headers.Remove("Origin");
                request.Headers.Add("Origin", "https://foreign-fixture.invalid");
            }
            using var response = await client.SendAsync(request);
            if ((int)response.StatusCode != expected)
                Console.Error.WriteLine($"Cohort release fixture: {phase}; expected HTTP {expected}, got {(int)response.StatusCode}.");
            // The origin guard responds before the private endpoint is reached.
            var cache = response.Headers.CacheControl;
            Require(cache is { NoStore: true } && (wrongOrigin || cache.Private),
                "Cohort release decisions and errors must not be cached.");
            var value = await ExpectJsonAsync(response, expected, error);
            if (expected >= 400)
            {
                Require(!value.TryGetProperty("enabled", out _) && !value.TryGetProperty("revision", out _)
                    && !value.TryGetProperty("approval_reference", out _), "Denied action exposed a cohort release projection.");
                var raw = value.GetRawText();
                foreach (var reference in new[] { raise, stop, stale, denied })
                    Require(!raw.Contains(reference.ToString(), StringComparison.OrdinalIgnoreCase),
                        "Denied action echoed an approval reference.");
            }
            return value;
        }

        static void AssertRelease(JsonElement body, int revision, bool enabled)
        {
            Require(body.ValueKind == JsonValueKind.Object
                && body.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)
                    .SequenceEqual(new[] { "enabled", "revision", "status" }),
                "Cohort release returned fields beyond the minimal decision.");
            Require(body.GetProperty("status").GetString() == "available"
                && body.GetProperty("revision").GetInt32() == revision
                && body.GetProperty("enabled").GetBoolean() == enabled,
                "Cohort release did not return the exact expected state.");
        }

        var prepared = false;
        try
        {
            await database.PrepareTrainingCohortReleaseAsync(super);
            prepared = true;
            phase = "unavailable safeguards and initial read";
            var read = new { operation = "read" };
            AssertRelease(await SendAsync(enabledClient, superLogin.Cookie, read, 200), 0, false);
            await SendAsync(enabledClient, superLogin.Cookie, Update(0, true, raise), 503,
                "training_cohort_release_rejected");
            await database.AssertTrainingCohortReleaseAsync(super, 0, false, false);

            phase = "role, origin and attestation denial";
            await database.SetTrainingCohortSafeguardAsync(super, true);
            await SendAsync(offClient, offLogin.Cookie, Update(0, true, denied), 503,
                "training_cohort_release_disabled");
            await SendAsync(enabledClient, managerLogin.Cookie, Update(0, true, denied), 403,
                "training_cohort_release_denied");
            await SendAsync(enabledClient, firstTeamLogin.Cookie, Update(0, true, denied), 403,
                "training_cohort_release_denied");
            await SendAsync(enabledClient, superLogin.Cookie, Update(0, true, denied, attested: false), 422,
                "training_cohort_release_invalid");
            await SendAsync(enabledClient, superLogin.Cookie, Update(0, true, denied), 403,
                "request_origin_denied", wrongOrigin: true);
            await database.AssertTrainingCohortReleaseAsync(super, 0, false, false);

            phase = "enable and reject stale or repeated approval";
            AssertRelease(await SendAsync(enabledClient, superLogin.Cookie, Update(0, true, raise), 200), 1, true);
            AssertRelease(await SendAsync(enabledClient, superLogin.Cookie, read, 200), 1, true);
            await SendAsync(enabledClient, superLogin.Cookie, Update(0, false, stale), 409,
                "training_cohort_release_rejected");
            await SendAsync(enabledClient, superLogin.Cookie, Update(1, false, raise), 409,
                "training_cohort_release_rejected");
            await database.AssertTrainingCohortReleaseAsync(super, 1, true, true, raise);

            phase = "withdraw safeguards and stop on default-off host";
            await database.SetTrainingCohortSafeguardAsync(super, false);
            // The stored decision is still on, but fresh safeguards have
            // already made its effective gate false. The default-off host
            // can still record the independent emergency stop.
            await database.AssertTrainingCohortReleaseAsync(super, 1, true, false, raise);
            AssertRelease(await SendAsync(offClient, offLogin.Cookie, read, 200), 1, true);
            AssertRelease(await SendAsync(offClient, offLogin.Cookie, Update(1, false, stop), 200), 2, false);
            AssertRelease(await SendAsync(offClient, offLogin.Cookie, read, 200), 2, false);
            AssertRelease(await SendAsync(enabledClient, superLogin.Cookie, read, 200), 2, false);
            await database.AssertTrainingCohortReleaseAsync(super, 2, false, false, raise, stop);
        }
        catch
        {
            // Fixed test stage only: never print exception text, requests, or DB identifiers.
            Console.Error.WriteLine("Cohort release HTTP fixture failed at: " + phase);
            throw;
        }
        finally
        {
            if (prepared) await database.CleanupTrainingCohortReleaseAsync(super, raise, stop, stale, denied);
        }
    }
}
