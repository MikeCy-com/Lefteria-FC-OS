using System.Text.Json;
using LefteriaFc.Api.Zev;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevSelfCheckTests
{
    internal static async Task RunAsync()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var clients = new NoClients();
        ZevSelfCheckReport Read(string? revision) => ZevSelfCheckEndpoints.Inspect(revision, config, new(config),
            new(new(config), config, clients), new(config), new(config, clients, TimeProvider.System),
            new ZevWebSearch(config, clients, TimeProvider.System).Enabled);
        var disabled = Read(null);
        Check.True(disabled.Revision == "" && !disabled.EngineeringEnabled && !disabled.SourceEnabled &&
            !disabled.DiagnosticsEnabled && !disabled.RepairEnabled && !disabled.ResearchEnabled &&
            !disabled.PrivateVoiceEnabled, "Self-check must not advertise unconfigured services.");
        config["Zev:Research:Enabled"] = "true";
        config["Zev:PrivateVoice:Enabled"] = "true";
        var revision = new string('a', 40);
        var report = Read(revision);
        Check.True(report.Revision == revision && report.ResearchEnabled && report.PrivateVoiceEnabled &&
            !report.RepairEnabled && Read("untrusted-value").Revision == "", "Unverified revision or feature state.");
        Check.True(report.FileCount == 3 && report.LineCount is > 100 and <= 9000 &&
            report.Checks.Length == 9 && report.Checks.Select(x => x.File).Distinct().Count() == 3 &&
            report.Checks.All(x => x.Passed && x.Line is > 0 and <= 3000 && x.Code.Length <= 48 &&
                x.File.Length <= 120 && x.File.StartsWith("backend/src/LefteriaFc.Api/Zev/", StringComparison.Ordinal)),
            "Incomplete or stale source evidence.");
        using var source = typeof(ZevSelfCheckEndpoints).Assembly.GetManifestResourceStream("ZevInspection.ZevPrivateVoiceEndpoints.cs");
        using var reader = new StreamReader(source!);
        var voiceSource = await reader.ReadToEndAsync();
        Check.True(report.Checks.Any(x => x.Code == "voice_retry_after_header" && x.Passed) &&
            voiceSource.Contains("Headers.RetryAfter", StringComparison.Ordinal) &&
            !report.Proposals.Any(x => x.Code is "voice_busy_retry_after" or "voice_named_limits"),
            "The deployed voice fixes must retire the old patch suggestions.");
        Check.True(report.Proposals.Length <= 2 && report.Proposals.All(x => x.Line is > 0 and <= 3000 &&
            x.File.EndsWith("/ZevPrivateVoiceEndpoints.cs", StringComparison.Ordinal) &&
            x.Suggestion.Length is > 0 and <= 450 && x.Code.Length <= 48), "Expected concrete reviewed edits.");
        var payload = JsonSerializer.Serialize(report);
        Check.True(payload.Length < 8192 && !payload.Contains("using System", StringComparison.Ordinal) &&
            !payload.Contains("api.github.com", StringComparison.Ordinal), "Raw source leaked.");
        using var direct = ZevResearchEndpoints.ResearchHandler(new(config));
        Check.True(direct.ConnectCallback is null, "Relay must be opt-in.");
        config["Zev:Research:Relay"] = "true";
        using var handler = ZevResearchEndpoints.ResearchHandler(new(config));
        Check.True(handler.ConnectCallback is not null && !handler.UseProxy && !handler.AllowAutoRedirect &&
            !handler.UseCookies && handler.SslOptions.RemoteCertificateValidationCallback is null,
            "Relay must keep original TLS and privacy boundaries.");
        using var client = new HttpClient(handler, disposeHandler:false);
        foreach (var url in new[]{"https://example.invalid/", "https://www.ebi.ac.uk:8443/", "http://www.ebi.ac.uk:443/"})
        {
            try
            {
                using var result = await client.GetAsync(url);
                throw new InvalidOperationException("Relay accepted an unexpected destination.");
            }
            catch (HttpRequestException error) when (error.Message.Contains("Unexpected Europe PMC destination", StringComparison.Ordinal)) { }
        }
        CapabilityProjection();
        Console.WriteLine("PASS ZEV deployed source, capability flags, bounded proposals and fixed research relay");
    }

    private static void CapabilityProjection()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var clients = new NoClients();
        ZevSelfCheckReport Read() => ZevSelfCheckEndpoints.Inspect(new string('a', 40), config, new(config),
            new(new(config), config, clients), new(config), new(config, clients, TimeProvider.System),
            new ZevWebSearch(config, clients, TimeProvider.System).Enabled);
        ZevCapabilityStatus Row(string id) => Read().Capabilities.Single(item => item.Id == id);
        string[] ids = ["private_voice", "web_research", "public_cycle", "engineering", "source_inspection",
            "diagnostics", "local_repair", "engineering_cycles", "pmc_research", "scheduled_research",
            "schema_monitor", "hosted_models"];
        var initial = Read();
        Check.True(initial.DeploymentProfile == "manual" && initial.Capabilities.Select(item => item.Id).SequenceEqual(ids) &&
            initial.Capabilities.All(item => !item.Requested && item.RuntimeState == "unknown" && item.Verification == "unverified"),
            "Default passive capability catalog selected work or invented runtime readiness.");

        config["Zev:DeploymentProfile"] = "full-local";
        var requested = Read();
        Check.True(requested.Capabilities.Where(item => item.Id is not ("public_cycle" or "hosted_models"))
            .All(item => item.Requested && item.Configured == false && item.RuntimeState == "blocked" && item.ReasonCode == "feature_disabled") &&
            Row("public_cycle") is { Requested: true, Configured: null, RuntimeState: "unknown", ReasonCode: "worker_configuration_unverified" } &&
            Row("hosted_models") is { Requested: false, Configured: false, ReasonCode: "hosted_not_selected" },
            "Selecting full-local must report missing flags, not enable services or select hosted inference.");

        foreach (var key in new[] { "Zev:PrivateVoice:Enabled", "Zev:Web:Enabled", "Zev:Engineering:Enabled",
            "Zev:Engineering:GitHubRelay", "Zev:Engineering:SourceEnabled", "Zev:Engineering:DiagnosticsEnabled",
            "Zev:Engineering:RepairEnabled", "Zev:Engineering:CyclesEnabled", "Zev:Research:Enabled",
            "Zev:Research:Relay", "Zev:Research:WorkerEnabled", "Zev:MonitorEnabled" }) config[key] = "true";
        config["Zev:Engineering:RepairProvider"] = "local";
        Check.True(Row("engineering").ReasonCode == "configuration_missing" &&
            Row("local_repair").Configured == false && Row("schema_monitor").Configured == false &&
            Row("scheduled_research").Configured == false && Row("web_research").Configured == false,
            "Flags alone hid missing tokens or dedicated worker connections.");

        const string githubToken = "github_pat_synthetic_capability_fixture_only";
        const string connection = "Host=127.0.0.1;Port=1;Database=capability_fixture;Username=fixture_worker;Password=synthetic_connection_secret";
        config["Zev:Engineering:Token"] = githubToken;
        config["Zev:Engineering:RepairBridgeToken"] = new string('r', 32);
        config["Zev:Web:BridgeToken"] = new string('w', 32);
        config["Zev:Background:ActivitySource"] = "api";
        config["Zev:MonitorConnection"] = connection;
        config["Zev:Research:WorkerConnection"] = connection;
        var configured = Read();
        Check.True(configured.Capabilities.Where(item => item.Id is not ("public_cycle" or "hosted_models"))
            .All(item => item.Requested && item.Configured == true && item.RuntimeState == "unknown" && item.ReasonCode == "runtime_unverified") &&
            configured.RepairEnabled && Row("hosted_models").Configured == false,
            "Local repair required hosted credentials or configuration was promoted to runtime readiness.");
        Check.True(configured.Capabilities.All(item => item.Verification == "unverified" &&
            item.EvidenceScope == "configuration_only" && item.EvidenceRevision is null &&
            item.ObservedAt is null && item.ExpiresAt is null), "Configuration forged a runtime evidence binding or timestamp.");

        var before = config.AsEnumerable().OrderBy(item => item.Key, StringComparer.Ordinal).ToArray();
        var wireOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        var json = JsonSerializer.Serialize(Read(), wireOptions);
        Check.True(json == JsonSerializer.Serialize(Read(), wireOptions) &&
            before.SequenceEqual(config.AsEnumerable().OrderBy(item => item.Key, StringComparer.Ordinal)),
            "Reading capability status changed configuration, timestamps or work state.");
        Check.True(json.Length < 8192 && !json.Contains(githubToken, StringComparison.Ordinal) &&
            !json.Contains("synthetic_connection_secret", StringComparison.Ordinal) &&
            !json.Contains(new string('r', 32), StringComparison.Ordinal) &&
            !json.Contains(new string('w', 32), StringComparison.Ordinal), "Capability projection leaked settings or exceeded its response bound.");

        foreach (var key in new[] { "Zev:MonitorConnection", "Zev:Research:WorkerConnection" })
        {
            foreach (var invalid in new[] { "", "unexpected=value", "Host=127.0.0.1;Database=postgres;Username=fixture;Password=synthetic" })
            {
                config[key] = invalid;
                Check.True(Row(key == "Zev:MonitorConnection" ? "schema_monitor" : "scheduled_research")
                    is { Configured: false, RuntimeState: "blocked", ReasonCode: "configuration_missing" },
                    "Invalid worker connection was accepted as configured.");
            }
            config[key] = connection;
        }
        config["Zev:Research:Relay"] = "false";
        Check.True(Row("pmc_research").Configured == false, "Full-local omitted the required PMC relay.");
        config["Zev:Research:Relay"] = "true";
        config["Zev:Engineering:GitHubRelay"] = "false";
        Check.True(Row("engineering").Configured == false, "Full-local omitted the reviewed GitHub relay.");
        config["Zev:Engineering:GitHubRelay"] = "true";

        foreach (var (key, invalid) in new[] {
            ("Zev:Web:Enabled", "false"), ("Zev:Web:BridgeToken", "bad"),
            ("Zev:Background:ActivitySource", ""), ("Zev:Background:ActivitySource", "invalid source") })
        {
            var previous = config[key];
            config[key] = invalid;
            Check.True(Row("scheduled_research") is { Requested: true, Configured: false,
                RuntimeState: "blocked", ReasonCode: "configuration_missing" },
                "Scheduled research was configured without the API's idle-signal prerequisites.");
            config[key] = previous;
        }

        config["Zev:Brain:Enabled"] = "true";
        config["Zev:Brain:ApiKey"] = "synthetic_hosted_capability_key";
        config["Zev:Brain:EconomyModel"] = "synthetic-economy";
        config["Zev:Engineering:AiReviewEnabled"] = "true";
        foreach (var profile in new[] { "manual", "full-local" })
        {
            config["Zev:DeploymentProfile"] = profile;
            Check.True(Row("hosted_models") is { Requested: false, Configured: true, RuntimeState: "unknown", ReasonCode: "hosted_not_selected" },
                "A pre-existing hosted adapter was hidden or selected by the local capability report.");
        }
        config["Zev:Engineering:RepairProvider"] = "openai";
        Check.True(Read().RepairEnabled && Row("local_repair")
            is { Requested: true, Configured: false, RuntimeState: "blocked", ReasonCode: "local_provider_required" },
            "Legacy repair status changed or hosted repair masqueraded as a configured local bridge.");
        config["Zev:Engineering:RepairProvider"] = "local";
        config["Zev:Engineering:RepairBridgeToken"] = "bad";
        Check.True(Row("local_repair") is { Configured: false, ReasonCode: "configuration_missing" },
            "An invalid local bridge silently acquired hosted fallback.");

        foreach (var profile in new[] { "full-local ", "FULL-LOCAL", "hosted", "untrusted-profile-value" })
        {
            config["Zev:DeploymentProfile"] = profile;
            var invalid = Read();
            Check.True(invalid.DeploymentProfile == "invalid" && invalid.Capabilities.All(item =>
                !item.Requested && item.ReasonCode == "invalid_profile" && item.Verification == "unverified") &&
                !JsonSerializer.Serialize(invalid).Contains("untrusted-profile-value", StringComparison.Ordinal),
                "Unknown profile silently selected work or escaped into the response.");
        }
        config["Zev:DeploymentProfile"] = "full-local";
        config["Zev:Capabilities:RuntimeState"] = "ready";
        config["Zev:Capabilities:ObservedAt"] = "2027-01-02T00:00:00Z";
        Check.True(Read().Capabilities.All(item => (item.RuntimeState is "unknown" or "blocked") && item.ObservedAt is null),
            "Arbitrary configuration was consumed as runtime evidence.");
        Console.WriteLine("PASS ZEV passive local capability selection, blocked configuration, privacy and no provider dispatch");
    }

    private sealed class NoClients : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("Self-check tried to call a provider.");
    }
}
