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
        ZevSelfCheckReport Read(string? revision) => ZevSelfCheckEndpoints.Inspect(revision, new(config),
            new(new(config), config, clients), new(config), new(config, clients, TimeProvider.System));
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
            report.Checks.Length == 8 && report.Checks.Select(x => x.File).Distinct().Count() == 3 &&
            report.Checks.All(x => x.Passed && x.Line is > 0 and <= 3000 && x.Code.Length <= 48 &&
                x.File.Length <= 120 && x.File.StartsWith("backend/src/LefteriaFc.Api/Zev/", StringComparison.Ordinal)),
            "Incomplete or stale source evidence.");
        using var source = typeof(ZevSelfCheckEndpoints).Assembly.GetManifestResourceStream("ZevInspection.ZevPrivateVoiceEndpoints.cs");
        using var reader = new StreamReader(source!);
        var voiceSource = await reader.ReadToEndAsync();
        Check.True(report.Proposals.Any(x => x.Code == "voice_busy_retry_after") ==
            !voiceSource.Contains("Headers.RetryAfter", StringComparison.Ordinal) &&
            report.Proposals.Any(x => x.Code == "voice_named_limits") ==
            voiceSource.Contains("if(count>=45||total>=90||inFlight>=2)", StringComparison.Ordinal),
            "Repair proposals must reflect the embedded version.");
        Check.True(report.Proposals.Length <= 2 && report.Proposals.All(x => x.Line is > 0 and <= 3000 &&
            x.File.EndsWith("/ZevPrivateVoiceEndpoints.cs", StringComparison.Ordinal) &&
            x.Suggestion.Length is > 0 and <= 450 && x.Code.Length <= 48) &&
            report.Proposals.All(x => x.Code != "voice_busy_retry_after" ||
                x.Suggestion.Contains("Headers.RetryAfter", StringComparison.Ordinal)), "Expected concrete reviewed edits.");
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
        Console.WriteLine("PASS ZEV deployed source, capability flags, bounded proposals and fixed research relay");
    }

    private sealed class NoClients : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("Self-check tried to call a provider.");
    }
}
