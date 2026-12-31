using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace LefteriaFc.Application.MobileAuth;

public sealed record PlayerXOffer(Guid Id, string Label, long PriceCents, string State, int Version);
public sealed record PlayerXPaymentRequest(Guid Id, int Revision, string State, DateTimeOffset CreatedAt,
    string SchoolCode, string Label, long PriceCents, bool CurrentOffer);
public sealed record PlayerXNotice(long Id, string Kind, DateTimeOffset OccurredAt, bool Seen);
public sealed record PlayerXMemberCenter(string SchoolCode, bool NeedsReview, PlayerXOffer? Offer,
    PlayerXPaymentRequest? Request, PlayerXNotice[] Notices);
public sealed record PlayerXPlanBoard(int Revision, PlayerXOffer[] Offers, int QueueSize, PlayerXPaymentRequest[] Requests);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXMemberCommand(string Action, Guid? Id = null, Guid? OfferId = null,
    int? Version = null, long? PriceCents = null, bool? Consent = null, long? Through = null)
{
    public bool Valid() => Action switch
    {
        "request" => Id is { } id && id != Guid.Empty && OfferId is { } offer && offer != Guid.Empty &&
            Version > 0 && PriceCents is >= 100 and <= 1000000 && Consent == true && Through is null,
        "withdraw" => Id is { } id && id != Guid.Empty && Version > 0 &&
            OfferId is null && PriceCents is null && Consent is null && Through is null,
        "seen" => Through is > 0 and <= 9007199254740991 && Id is null && Version is null &&
            OfferId is null && PriceCents is null && Consent is null,
        _ => false
    };
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXPlanCommand(string Action, int? Revision, Guid? Id = null,
    string? Label = null, long? PriceCents = null)
{
    public bool Valid() => Revision is >= 0 and < int.MaxValue && Action switch
    {
        "create" => Id is null && Label is { Length: >= 2 and <= 64 } && Label.Trim() == Label &&
            Label.EnumerateRunes().Count() >= 2 && !Label.Any(c => c is '<' or '>') &&
            !Label.EnumerateRunes().Any(c => Rune.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format) &&
            PriceCents is >= 100 and <= 1000000,
        "publish" or "pause" or "archive" or "review" or "decline" or "close" =>
            Id is { } id && id != Guid.Empty && Label is null && PriceCents is null && Revision > 0,
        _ => false
    };
}
