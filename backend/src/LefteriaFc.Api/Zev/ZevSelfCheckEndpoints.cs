using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

public sealed record ZevSourceCheck(string Code, string File, int Line, bool Passed);
public sealed record ZevSourceProposal(string Code, string File, int Line, string Suggestion);
public sealed record ZevSelfCheckReport(string Revision, int FileCount, int LineCount,
    ZevSourceCheck[] Checks, ZevSourceProposal[] Proposals, bool EngineeringEnabled, bool SourceEnabled,
    bool DiagnosticsEnabled, bool RepairEnabled, bool ResearchEnabled, bool PrivateVoiceEnabled, bool WebSearchEnabled);

public static class ZevSelfCheckEndpoints
{
    public static void MapZevSelfCheck(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/admin/zev/self-check", (HttpContext http, IConfiguration config,
            ZevEngineeringSettings engineering, ZevEngineeringRepairModel repair,
            ZevResearchSettings research, ZevPrivateVoice voice, ZevWebSearch web) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            if (http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session)
                throw new WebAdminException(401, "not_authenticated", "Sign in again.");
            if (!ZevMonitorPolicy.Allows(session.User))
                throw new WebAdminException(403, "zev_denied", "ZEV access is required.");
            if (http.Request.QueryString.HasValue)
                throw new WebAdminException(400, "zev_invalid", "Unexpected self-check query.");

            return TypedResults.Ok(Inspect(config["Zev:PreviewRevision"], engineering, repair, research, voice, web.Enabled));
        }).RequireAuthorization(WebAdminServices.Policy).WithTags("ZEV").WithName("ZevSelfCheck")
            .Produces<ZevSelfCheckReport>().Produces<WebAdminError>(400).Produces<WebAdminError>(401)
            .Produces<WebAdminError>(403).Produces<WebAdminError>(503);
    }

    // These are static indicators in the compiled release, not a proof of runtime safety.
    // No HTTP input selects code, patterns, filenames, URLs or proposed edits.
    public static ZevSelfCheckReport Inspect(string? revision, ZevEngineeringSettings engineering,
        ZevEngineeringRepairModel repair, ZevResearchSettings research, ZevPrivateVoice voice, bool webEnabled = false)
    {
        var source = Snapshot.Value;
        return new(revision is { Length: 40 } && revision.All(char.IsAsciiHexDigitLower) ? revision : "",
            source.FileCount, source.LineCount, source.Checks, source.Proposals,
            engineering.Enabled, engineering.SourceEnabled, engineering.DiagnosticsEnabled,
            engineering.SourceEnabled && engineering.DiagnosticsEnabled && repair.Available, research.Enabled, voice.Enabled, webEnabled);
    }

    private sealed record SourceSnapshot(int FileCount, int LineCount, ZevSourceCheck[] Checks, ZevSourceProposal[] Proposals);
    private static readonly Lazy<SourceSnapshot> Snapshot = new(Scan);

    private static SourceSnapshot Scan()
    {
        var checks = new List<ZevSourceCheck>();
        var proposals = new List<ZevSourceProposal>();
        var files = 0;
        var lines = 0;
        SourceFile Load(string name)
        {
            using var stream = typeof(ZevSelfCheckEndpoints).Assembly.GetManifestResourceStream("ZevInspection." + name);
            if (stream is null || stream.Length is 0 or > 256_000)
                throw new WebAdminException(503, "zev_source_unavailable", "Backend inspection unavailable.");
            using var reader = new StreamReader(stream);
            var contents = new List<string>();
            while (reader.ReadLine() is { } line)
            {
                if (contents.Count >= 3000)
                    throw new WebAdminException(503, "zev_source_unavailable", "Backend inspection unavailable.");
                contents.Add(line.Trim());
            }
            files++;
            lines += contents.Count;
            return new("backend/src/LefteriaFc.Api/Zev/" + name, contents);
        }

        var speech = Load("ZevPrivateVoiceEndpoints.cs");
        var github = Load("ZevEngineeringProvider.cs");
        var research = Load("ZevResearchProvider.cs");

        void Check(SourceFile file, string code, string prefix, string? before = null)
        {
            var line = file.Find(prefix);
            var end = before is null ? int.MaxValue : file.Find(before);
            checks.Add(new(code, file.Path, line, line > 0 && line < end));
        }

        const string send = "using var response=await client.SendAsync(";
        Check(speech, "voice_role_before_worker", "if(!ZevMonitorPolicy.Allows(user))", send);
        Check(speech, "voice_validation_before_worker", "if(!ZevPrivateVoicePolicy.Valid(operation,body))", send);
        Check(speech, "voice_rate_limit_before_worker", "Reserve(user.Id);", send);
        Check(speech, "voice_bounded_response", "await response.Content.LoadIntoBufferAsync(operation==",
            "var reply=await response.Content.ReadFromJsonAsync");
        Check(github, "github_get", "using var request=new HttpRequestMessage(HttpMethod.Get,Root+path);", send);
        Check(github, "github_response_limit", "await response.Content.LoadIntoBufferAsync(1024*1024,ct);");
        Check(research, "research_timeout", "timeout.CancelAfter(TimeSpan.FromSeconds(10));", send);
        Check(research, "research_response_limit", "await response.Content.LoadIntoBufferAsync(128*1024,timeout.Token);");

        var dispatch = speech.Find("return TypedResults.Ok(await voice.RunAsync(");
        if (dispatch > 0 && speech.Find("throw new WebAdminException(429,") > 0 &&
            !speech.Lines.Any(line => line.Contains("RetryAfter", StringComparison.Ordinal) ||
                                      line.Contains("Retry-After", StringComparison.Ordinal)))
        {
            proposals.Add(new("voice_busy_retry_after", speech.Path, dispatch,
                "Wrap this return statement in try { ... } and append " +
                "catch (WebAdminException ex) when (ex.Status == 429) { http.Response.Headers.RetryAfter = \"60\"; throw; } " +
                "Test the Retry-After header for a busy worker and verify successful calls have none."));
        }

        var requestLimit = speech.Find("if(count>=45||total>=90||inFlight>=2)");
        if (requestLimit > 0)
        {
            proposals.Add(new("voice_named_limits", speech.Path, requestLimit,
                "Replace the numeric condition with: const int actorLimit = 45, totalLimit = 90, concurrentLimit = 2; " +
                "if (count >= actorLimit || total >= totalLimit || inFlight >= concurrentLimit) " +
                "Keep the existing throw statement. Test all three boundaries with a fake worker."));
        }
        return new(files, lines, checks.ToArray(), proposals.ToArray());
    }

    private sealed record SourceFile(string Path, List<string> Lines)
    {
        // Zero explicitly denotes an absent pattern, never a fabricated location.
        public int Find(string prefix) => Lines.FindIndex(line => line.StartsWith(prefix, StringComparison.Ordinal)) + 1;
    }
}
