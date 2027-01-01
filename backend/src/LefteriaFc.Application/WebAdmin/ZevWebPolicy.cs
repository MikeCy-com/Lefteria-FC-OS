using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevWebQuestion(Guid RequestId, string Question, string Language, bool ConfirmPublic)
{
    public override string ToString() => "ZEV public question (redacted)";
}

public sealed record ZevWebCitation(int Start, int End, string Url);
public sealed record ZevWebAnswer(Guid RequestId, DateTimeOffset SearchedAt, string Text, ZevWebCitation[] Citations)
{
    public override string ToString() => "ZEV web answer (redacted)";
}

public static class ZevWebPolicy
{
    // Defense in depth. A free-text filter cannot certify that a question is public.
    private static readonly Regex Private = new(
        @"@|://|www\.|[\p{L}\d-]+\.[\p{L}]{2,}\b|(?:\d[ ().+-]*){7}|[a-z0-9_-]{32}|sk-[a-z0-9_-]{8}|" +
        @"\b(?:password|passcode|secret|bearer|api[ _-]?key|token|otp|iban|cookie|κωδικός πρόσβασης|συνθηματικό)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static bool Valid(ZevWebQuestion input) =>
        input.ConfirmPublic && input.RequestId != Guid.Empty && input.Language is "en-US" or "el-GR" &&
        input.Question is { Length: >= 3 and <= 240 } q && q.Trim() == q && q.Any(char.IsLetter) &&
        !q.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) &&
        !Private.IsMatch(q.Normalize(System.Text.NormalizationForm.FormKC));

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
