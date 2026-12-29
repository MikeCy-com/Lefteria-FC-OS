using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LefteriaFc.Tools.FootVersReconciliation;

internal enum StatementKind { Payment, Checkpoint, Profile, Plan }

internal sealed record VerifiedStatement(StatementKind Kind, string Json)
{
    public override string ToString() => "Private FootVers statement";
}

// The trust anchor comes from the isolated finance operator's configuration.
// Neither the envelope nor the payload can select a key, algorithm or destination.
internal static class PaymentStatement
{
    private const string Audience = "footvers:placements:production:v1";
    private const string ProfileAudience = "footvers:profiles:production:v1";
    private const string PlanAudience = "footvers:profiles:production:v2";
    private const string UtcSeconds = "yyyy-MM-dd'T'HH:mm:ss'Z'";
    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false, MaxDepth = 2 };

    public static VerifiedStatement Verify(ReadOnlyMemory<byte> input, string issuer, string club, string pinnedSpki,
        bool profile = false, bool plan = false)
    {
        profile |= plan;
        // Match the sole club authorized by the payment and checkpoint tables.
        if (club != "lefteria_fc" || !ValidIssuer(issuer)) throw new InvalidDataException();
        using var envelope = JsonDocument.Parse(input, Strict);
        var outer = envelope.RootElement;
        ExactFields(outer, ["payload", "signature"]);
        var payload = Decode(Text(outer, "payload"), 4096);
        var signature = Decode(Text(outer, "signature"), 512);
        var spki = Decode(pinnedSpki, 1024);
        using var key = RSA.Create();
        key.ImportSubjectPublicKeyInfo(spki, out var length);
        if (length != spki.Length || key.KeySize is not (3072 or 4096) ||
            !key.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(spki) ||
            signature.Length != key.KeySize / 8 ||
            !key.VerifyData(payload, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
            throw new InvalidDataException();

        using var statement = JsonDocument.Parse(payload, Strict);
        var body = statement.RootElement;
        if (Text(body, "aud") != (plan ? PlanAudience : profile ? ProfileAudience : Audience) || Text(body, "issuer") != issuer || Text(body, "club_id") != club)
            throw new InvalidDataException();

        var state = Text(body, "state") switch
        {
            "settled" => "paid",
            "reversed" or "refunded" or "partially_refunded" or "disputed" or "chargeback" or "voided" => "reversed",
            "checkpoint" => "checkpoint",
            _ => throw new InvalidDataException()
        };
        var occurred = Text(body, "occurred_at");
        if (!DateTimeOffset.TryParseExact(occurred, UtcSeconds, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var stamp) || stamp > DateTimeOffset.UtcNow ||
            stamp.ToString(UtcSeconds, CultureInfo.InvariantCulture) != occurred)
            throw new InvalidDataException();

        var record = new Dictionary<string, object>
        {
            ["state"] = state,
            ["club_id"] = club,
            ["occurred_at"] = occurred,
            ["evidence_digest"] = Digest(payload),
            ["key_digest"] = Digest(spki)
        };
        // The signed payment ID and adverse-event stream are shared across products.
        // Never reinterpret a placement as a profile, or accept a profile checkpoint.
        if (profile && state == "checkpoint") throw new InvalidDataException();
        if (state == "checkpoint")
        {
            ExactFields(body, ["aud", "issuer", "club_id", "state", "occurred_at", "status", "event_count", "ledger_digest"]);
            var status = Text(body, "status");
            var digest = Text(body, "ledger_digest");
            var count = body.GetProperty("event_count").GetInt32();
            if (status is not ("available" or "paused") || count is < 0 or > 1_000_000 ||
                digest.Length != 64 || !digest.All(char.IsAsciiHexDigitLower))
                throw new InvalidDataException();

            // Only the database can compare the signed coverage against its
            // ledger and clock. A recorded checkpoint may still pause delivery.
            record["status"] = status;
            record["event_count"] = count;
            record["ledger_digest"] = digest;
            return new(StatementKind.Checkpoint, JsonSerializer.Serialize(record));
        }

        string[] fields = ["aud", "issuer", "club_id", "state", "payment_id", "occurred_at"];
        // An independent page deposit is never a placement or a profile term.
        var deposit = !profile && state == "paid" && Text(body, "kind") == "ad_balance";
        if (deposit)
            fields = [.. fields, "request_id", "business_id", "kind", "method", "amount_cents",
                "currency", "invoice_reference"];
        else if (profile && state == "paid")
            fields = [.. fields, "fan_id", "kind", "method", "paid_until", "amount_cents", "currency", "invoice_reference"];
        else if (state == "paid")
            fields = [.. fields, "campaign_id", "business_id", "kind", "quote_revision", "days", "amount_cents",
                "currency", "invoice_reference"];
        if (plan && state == "paid")
            fields = [.. fields, "order_id", "plan_id", "revision", "duration_days"];
        ExactFields(body, fields);

        // A finance transaction keeps the same global ID across exports and
        // key rotations. A reversal can arrive before its corresponding credit.
        record["payment_digest"] = Digest(Encoding.ASCII.GetBytes(Id(body, "payment_id")));
        if (state == "paid")
        {
            var kind = Text(body, "kind");
            var invoice = Text(body, "invoice_reference");
            if ((profile ? kind != "dedicated" : kind is not ("ad" or "listing" or "ad_balance")) || Text(body, "currency") != "EUR" ||
                invoice.Length is < 7 or > 64 || !invoice.StartsWith("INV-", StringComparison.Ordinal) ||
                !invoice.Skip(4).All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '-'))
                throw new InvalidDataException();

            if (deposit)
            {
                var method = Text(body, "method");
                if (method is not ("bank_transfer" or "card")) throw new InvalidDataException();
                record["business_id"] = Id(body, "business_id");
                record["request_id"] = Id(body, "request_id");
                record["method"] = method;
            }
            else if (profile)
            {
                var method = Text(body, "method");
                var end = Text(body, "paid_until");
                if (method is not ("bank_transfer" or "card") ||
                    !DateTimeOffset.TryParseExact(end, UtcSeconds, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out var deadline) || deadline <= stamp ||
                    deadline.ToString(UtcSeconds, CultureInfo.InvariantCulture) != end)
                    throw new InvalidDataException();
                record["fan_id"] = Id(body, "fan_id");
                record["method"] = method;
                record["paid_until"] = end;
                if (plan)
                {
                    var days = Positive(body, "duration_days", 366);
                    var revision = Positive(body, "revision", 999_999_999);
                    if (revision < 2 || deadline != stamp.AddDays(days)) throw new InvalidDataException();
                    record["order_id"] = Id(body, "order_id");
                    record["plan_id"] = Id(body, "plan_id");
                    record["revision"] = revision;
                    record["duration_days"] = days;
                }
            }
            else
            {
                record["business_id"] = Id(body, "business_id");
                record["campaign_id"] = Id(body, "campaign_id");
                record["quote_revision"] = Positive(body, "quote_revision", int.MaxValue);
                record["days"] = Positive(body, "days", 90);
            }
            record["kind"] = kind;
            record["amount_cents"] = Positive(body, "amount_cents", plan ? 1_000_000 : 10_000_000);
            record["currency"] = "EUR";
            record["invoice_digest"] = Digest(Encoding.ASCII.GetBytes(invoice));
        }
        var result = state != "paid" ? StatementKind.Payment :
            plan ? StatementKind.Plan : profile ? StatementKind.Profile : StatementKind.Payment;
        return new(result, JsonSerializer.Serialize(record));
    }

    private static void ExactFields(JsonElement obj, string[] fields)
    {
        if (obj.ValueKind != JsonValueKind.Object || obj.EnumerateObject().Count() != fields.Length ||
            fields.Any(field => !obj.TryGetProperty(field, out _))) throw new InvalidDataException();
    }

    private static string Text(JsonElement obj, string field) =>
        obj.GetProperty(field).GetString() ?? throw new InvalidDataException();

    private static string Id(JsonElement obj, string field)
    {
        var value = Text(obj, field);
        if (!Guid.TryParseExact(value, "D", out var id) || id == Guid.Empty || id.ToString("D") != value)
            throw new InvalidDataException();
        return value;
    }

    private static int Positive(JsonElement obj, string field, int maximum)
    {
        var value = obj.GetProperty(field).GetInt32();
        return value >= 1 && value <= maximum ? value : throw new InvalidDataException();
    }

    private static bool ValidIssuer(string value) =>
        value.Length is >= 2 and <= 64 && char.IsAsciiLetterLower(value[0]) &&
        value.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '_' or '.' or '-');

    private static byte[] Decode(string text, int limit)
    {
        if (text.Length == 0 || text.Length > (limit + 2) / 3 * 4) throw new InvalidDataException();
        var bytes = Convert.FromBase64String(text);
        if (bytes.Length > limit || Convert.ToBase64String(bytes) != text) throw new InvalidDataException();
        return bytes;
    }

    private static string Digest(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
