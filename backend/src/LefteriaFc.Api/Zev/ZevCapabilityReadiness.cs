namespace LefteriaFc.Api.Zev;

/// <summary>Passive configuration projection. No item is proof of runtime readiness.</summary>
public sealed record ZevCapabilityStatus(
    string Id, bool Requested, bool? Configured, string RuntimeState, string Verification,
    string ReasonCode, string EvidenceScope, string? EvidenceRevision,
    DateTimeOffset? ObservedAt, DateTimeOffset? ExpiresAt);

public static class ZevCapabilityReadiness
{
    public static string Profile(IConfiguration configuration) => configuration["Zev:DeploymentProfile"] switch
    {
        null or "" or "manual" => "manual",
        "full-local" => "full-local",
        _ => "invalid"
    };

    public static ZevCapabilityStatus[] Inspect(IConfiguration configuration,
        ZevEngineeringSettings engineering, ZevEngineeringRepairModel repair,
        ZevResearchSettings research, bool voiceEnabled, bool webEnabled)
    {
        var profile = Profile(configuration);
        bool Flag(string key) => string.Equals(configuration[key], "true", StringComparison.OrdinalIgnoreCase);
        var fullLocal = profile == "full-local";
        var engineeringConfigured = Flag("Zev:Engineering:Enabled") && engineering.Enabled &&
            (!fullLocal || Flag("Zev:Engineering:GitHubRelay"));
        var sourceConfigured = engineeringConfigured && Flag("Zev:Engineering:SourceEnabled") && engineering.SourceEnabled;
        var diagnosticsConfigured = engineeringConfigured && Flag("Zev:Engineering:DiagnosticsEnabled") && engineering.DiagnosticsEnabled;
        var localProvider = configuration["Zev:Engineering:RepairProvider"] == "local";
        var localRepairConfigured = sourceConfigured && diagnosticsConfigured && localProvider && repair.Provider == "local";
        var pmcConfigured = Flag("Zev:Research:Enabled") && research.Enabled && (!fullLocal || research.Relay);
        var backgroundConfigured = new ZevBackgroundActivitySettings(configuration).Enabled;
        var brain = new ZevBrainSettings(configuration);
        var hostedConfigured = brain.EconomyAvailable || brain.AdvancedAvailable;

        ZevCapabilityStatus Row(string id, string? flag, bool? configured, string? missingReason = null)
        {
            var requested = fullLocal || (profile == "manual" && flag is not null && Flag(flag));
            var reason = profile == "invalid" ? "invalid_profile" :
                !requested ? "not_requested" :
                configured is null ? "worker_configuration_unverified" :
                flag is not null && !Flag(flag) ? "feature_disabled" :
                configured == false ? missingReason ?? "configuration_missing" : "runtime_unverified";
            return Status(id, requested, configured, reason);
        }

        return
        [
            Row("private_voice", "Zev:PrivateVoice:Enabled", Flag("Zev:PrivateVoice:Enabled") && voiceEnabled),
            Row("web_research", "Zev:Web:Enabled", Flag("Zev:Web:Enabled") && webEnabled),
            // The API cannot observe the reader's separate public-cycle flag,
            // resource reserve or installed runtime from its own configuration.
            Row("public_cycle", null, null),
            Row("engineering", "Zev:Engineering:Enabled", engineeringConfigured),
            Row("source_inspection", "Zev:Engineering:SourceEnabled", sourceConfigured),
            Row("diagnostics", "Zev:Engineering:DiagnosticsEnabled", diagnosticsConfigured),
            Row("local_repair", "Zev:Engineering:RepairEnabled", localRepairConfigured,
                localProvider ? null : "local_provider_required"),
            Row("engineering_cycles", "Zev:Engineering:CyclesEnabled",
                Flag("Zev:Engineering:CyclesEnabled") && localRepairConfigured,
                localProvider ? null : "local_provider_required"),
            Row("pmc_research", "Zev:Research:Enabled", pmcConfigured),
            Row("scheduled_research", "Zev:Research:WorkerEnabled",
                pmcConfigured && backgroundConfigured && ResearchWorkerConfigured(configuration, research)),
            Row("schema_monitor", "Zev:MonitorEnabled", MonitorConfigured(configuration)),
            // A local selection does not authorize or erase a pre-existing
            // hosted adapter. Report its configuration, never select it here.
            Status("hosted_models", false, hostedConfigured,
                profile == "invalid" ? "invalid_profile" : "hosted_not_selected")
        ];
    }

    private static ZevCapabilityStatus Status(string id, bool requested, bool? configured, string reason) =>
        new(id, requested, configured, requested && configured == false ? "blocked" : "unknown",
            "unverified", reason, "configuration_only", null, null, null);

    private static bool MonitorConfigured(IConfiguration configuration)
    {
        try { return new ZevMonitorSettings(configuration).Enabled; }
        catch (InvalidOperationException) { return false; }
    }

    private static bool ResearchWorkerConfigured(IConfiguration configuration, ZevResearchSettings research)
    {
        try { return new ZevResearchWorkerSettings(configuration, research).Enabled; }
        catch (InvalidOperationException) { return false; }
    }
}
