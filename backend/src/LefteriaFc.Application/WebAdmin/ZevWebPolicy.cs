using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevWebQuestion(Guid RequestId, string Question, string Language, bool ConfirmPublic,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? Format = null)
{
    public override string ToString() => "ZEV public question (redacted)";
}

public sealed record ZevWebCitation(int Start, int End, string Url);
public sealed record ZevWebAnswer(Guid RequestId, DateTimeOffset SearchedAt, string Text, ZevWebCitation[] Citations)
{
    public override string ToString() => "ZEV web answer (redacted)";
}

public sealed record ZevCreation(Guid Id, string Kind, string Title, string Body, string[] Sources,
    DateTimeOffset CreatedAt, string? Patch, string? SourceSha256)
{
    public override string ToString() => "ZEV creation (redacted)";
}

[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record ZevWriting(int Corrected, int Withdrawn, string[] Active);

[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record ZevLab(
    int Modules, int Pages, int Operations, int Tables, int Relationships, int Findings,
    string Focus, int Attempts, int Verified, int AverageMs, int Slow, string Issue, string IssueStage,
    int Examples, int Evaluations, int Baseline, int Candidate, int Trials, int Activations, int Withdrawals, bool Active);

[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record ZevActivity(string Stage, string Phase, string Profile,
    int Deployments, int Rollbacks, int Archived, int Reused, int Rounds,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] ZevWriting? Writing = null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] ZevLab? Lab = null);

public sealed record ZevCreations(string Status, DateTimeOffset? NextRun, ZevCreation[] Items, string[] Failed,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] ZevActivity? Activity = null);

public static class ZevWebPolicy
{
    // Defense in depth. A free-text filter cannot certify that a question is public.
    private static readonly Regex Private = new(
        @"@|://|www\.|[\p{L}\d-]+\.[\p{L}]{2,}\b|(?:\d[ ().+-]*){7}|[a-z0-9_-]{32}|sk-[a-z0-9_-]{8}|" +
        @"\b(?:password|passcode|secret|bearer|api[ _-]?key|token|otp|iban|cookie|κωδικός πρόσβασης|συνθηματικό)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static bool Valid(ZevWebQuestion input) =>
        input.ConfirmPublic && input.RequestId != Guid.Empty && input.Language is "en-US" or "el-GR" &&
        (input.Format is null || Deliverable(input.Format)) &&
        input.Question is { Length: >= 3 and <= 240 } q && q.Trim() == q && q.Any(char.IsLetter) &&
        !q.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) &&
        !Private.IsMatch(q.Normalize(System.Text.NormalizationForm.FormKC));

    private static bool Deliverable(string? kind) =>
        kind is "lesson" or "quiz" or "game" or "session" or "drill" or "improvement" or "custom";

    public static bool Valid(ZevCreations feed) =>
        feed.Status is "off" or "running" or "ready" or "partial" or "failed" &&
        (feed.Activity is null || ValidActivity(feed.Activity)) &&
        (feed.NextRun is null || Utc(feed.NextRun.Value)) &&
        feed.Items is { Length: <= 20 } && feed.Items.All(ValidCreation) &&
        feed.Items.Select(item => item.Id).Distinct().Count() == feed.Items.Length &&
        feed.Failed is { Length: <= 8 } && feed.Failed.All(kind => kind == "code" || Deliverable(kind)) &&
        feed.Failed.Distinct().Count() == feed.Failed.Length;

    private static bool ValidActivity(ZevActivity activity) =>
        activity.Stage is "code" or "improvement" or "lesson" or "quiz" or "game" or "session" or "drill" &&
        activity.Phase is "testing" or "researching" or "verifying" or "retrying" or "waiting" or "backoff" &&
        activity.Profile is "opening" or "focused" &&
        (activity.Writing is null || ValidWriting(activity.Writing)) &&
        (activity.Lab is null || ValidLab(activity.Lab)) &&
        activity is { Deployments: >= 0, Rollbacks: >= 0, Archived: >= 0, Reused: >= 0, Rounds: >= 0 };

    private static bool ValidLab(ZevLab lab) =>
        lab is { Modules: > 0, Pages: > 0, Operations: > 0, Tables: > 0, Relationships: >= 0, Findings: >= 0,
            Focus.Length: > 0 and <= 72, Attempts: >= 0 and <= 32, Verified: >= 0, AverageMs: >= 0,
            Slow: >= 0, Examples: >= 0, Evaluations: >= 0, Baseline: >= 0, Candidate: >= 0,
            Trials: >= 0, Activations: >= 0, Withdrawals: >= 0 } &&
        lab.Focus.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') &&
        lab.Issue is "none" or "research" or "conflict" or "unavailable" or "interrupted" or "slow" &&
        lab.IssueStage is "code" or "improvement" or "lesson" or "quiz" or "game" or "session" or "drill" &&
        lab.Verified <= lab.Attempts && lab.Slow <= lab.Attempts &&
        lab.Baseline <= lab.Trials && lab.Candidate <= lab.Trials &&
        (!lab.Active || lab.Activations > 0);

    private static bool ValidWriting(ZevWriting writing) =>
        writing is { Corrected: >= 0, Withdrawn: >= 0, Active.Length: <= 6 } &&
        writing.Active.All(k => Deliverable(k) && k != "custom") &&
        writing.Active.Distinct().Count() == writing.Active.Length &&
        writing.Corrected >= 2L * (writing.Withdrawn + (long)writing.Active.Length);

    private static bool Utc(DateTimeOffset value) => value != default && value.Offset == TimeSpan.Zero;

    private static bool ValidCreation(ZevCreation? item)
    {
        if (item is null || item.Id == Guid.Empty || !Utc(item.CreatedAt) ||
            string.IsNullOrWhiteSpace(item.Title) || item.Title.Length > 100 || item.Title.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(item.Body) || item.Body.Length > 1000 ||
            item.Body.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))) return false;
        if (item.Kind == "code")
            return item.Sources is { Length: 0 } && item.SourceSha256 is { Length: 64 } digest &&
                digest.All(char.IsAsciiHexDigit) && ReviewPatch(item.Patch);
        return Deliverable(item.Kind) && item.Patch is null && item.SourceSha256 is null &&
            item.Sources is { Length: >= 1 and <= 3 } && item.Sources.Distinct().Count() == item.Sources.Length &&
            item.Sources.All(url => url is { Length: <= 500 } && PublicSource(url));
    }

    // Validate the two-file envelope only. A matching patch is still untrusted download data.
    private static bool ReviewPatch(string? patch)
    {
        const string brain = "--- a/ops/zev/local-agent/agent/brain.py\n+++ b/ops/zev/local-agent/agent/brain.py\n";
        const string test = "\n--- /dev/null\n+++ b/ops/zev/local-agent/tests/test_web_excerpt.py\n";
        if (patch is not { Length: <= 12000 } || !patch.StartsWith(brain + "@@ ", StringComparison.Ordinal) ||
            patch.Any(c => char.IsControl(c) && c is not ('\n' or '\t'))) return false;
        const string review = "\n--- /dev/null\n+++ b/ops/zev/local-agent/tests/test_verified_answer.py\n";
        if ((!patch.Contains(test + "@@ ", StringComparison.Ordinal) &&
             !patch.Contains(review + "@@ ", StringComparison.Ordinal)) ||
            patch.Contains("\ndiff ", StringComparison.Ordinal)) return false;
        return patch.Split('\n').Count(line => line.StartsWith("--- ", StringComparison.Ordinal) ||
            line.StartsWith("+++ ", StringComparison.Ordinal)) == 4;
    }

    // Links are rendered only on explicit click. Never fetch a citation on the server.
    public static bool PublicSource(string? value)
    {
        if (value is not { Length: >= 12 and <= 1000 } || !value.StartsWith("https://", StringComparison.Ordinal) ||
            value.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c is '@' or '\\') ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) || !uri.IsDefaultPort ||
            !string.IsNullOrEmpty(uri.UserInfo) || uri.IsLoopback || uri.HostNameType != UriHostNameType.Dns)
            return false;
        var host = uri.IdnHost.ToLowerInvariant();
        return host.Contains('.') && !host.EndsWith('.') && host.Split('.')[^1] is not
            ("localhost" or "internal" or "local" or "test" or "invalid" or "home" or "lan" or "arpa");
    }

    public static bool Valid(ZevWebAnswer answer)
    {
        if (answer.Text is not { Length: >= 2 and <= 3000 } text || string.IsNullOrWhiteSpace(text) ||
            text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')) ||
            answer.Citations.Length is < 1 or > 12) return false;
        var previous = 0;
        foreach (var link in answer.Citations)
        {
            if (link.Start < previous || link.End <= link.Start || link.End > text.Length ||
                char.IsLowSurrogate(text[link.Start]) || char.IsHighSurrogate(text[link.End-1]) ||
                !PublicSource(link.Url)) return false;
            previous = link.End;
        }
        // A message consisting exclusively of links is not an answer.
        return text.Length > answer.Citations.Sum(c => c.End - c.Start);
    }
}
