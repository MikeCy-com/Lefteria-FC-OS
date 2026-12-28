using System.Text.Json.Serialization;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Application.FootVersWorld;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersWalletRequest(Guid BusinessId, string Filter, string? Before = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersTopUp(Guid BusinessId, Guid RequestId, int AmountCents, string Method);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersCancelTopUp(Guid BusinessId, Guid RequestId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersSetAdPrice(int Revision, int UnitCostCents);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersVerifyDeposit(Guid BusinessId, Guid RequestId, int AmountCents, string InvoiceReference)
{
    public override string ToString() => "Private FootVers payment verification";
}

public sealed record FootVersAdDeposit(Guid RequestId, Guid BusinessId, string BusinessName,
    int AmountCents, string Method, string Status, DateTimeOffset RequestedAt, DateTimeOffset? PaidAt);
public sealed record FootVersAdvertising(int Revision, int UnitCostCents, DateTimeOffset ChangedAt,
    string PaymentStatus, DateTimeOffset? PaidDeliveryUntil, FootVersAdDeposit[] Requests, Guid? NextBefore);
public sealed record FootVersAdEntry(string Kind, string Status, int AmountCents, DateTimeOffset OccurredAt,
    string Method, Guid? CampaignId, Guid? RequestId, int? QuoteRevision, int? Impressions, int? UnitCostCents,
    DateTimeOffset? VerifiedAt);
public sealed record FootVersAdWallet(Guid BusinessId, long AvailableCents, long ReservedCents, long SpendCents,
    long ShortfallCents, bool FundsHeld, int UnitCostCents, bool CanTopUp, bool BankTransfer, bool Card,
    FootVersAdDeposit? Pending, FootVersAdEntry[] Entries, string? NextBefore);

public sealed partial class FootVersWorldService
{
    public Task<FootVersAdWallet> WalletAsync(MobileSession session, FootVersWalletRequest request, CancellationToken ct)
    {
        if (request.BusinessId == Guid.Empty || request.Filter is not ("all" or "payments" or "spending") ||
            request.Before is { } cursor && (cursor.Length is < 1 or > 120 ||
                cursor.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_'))))
            throw BadRequest();
        return pages.MemberAsync<FootVersAdWallet>(session, FanClub(session), "ad-wallet", null, request, ct);
    }

    public Task<FootVersWorldUpdate> TopUpAsync(MobileSession session, FootVersTopUp request, CancellationToken ct)
    {
        if (request.BusinessId == Guid.Empty || request.RequestId == Guid.Empty ||
            request.Method is not ("card" or "bank_transfer") || request.AmountCents is < 1 or > 10_000_000)
            throw BadRequest();
        return pages.MemberAsync<FootVersWorldUpdate>(session, FanClub(session), "ad-top-up", null, request, ct);
    }

    public Task<FootVersWorldUpdate> CancelTopUpAsync(MobileSession session, FootVersCancelTopUp request, CancellationToken ct)
    {
        if (request.BusinessId == Guid.Empty || request.RequestId == Guid.Empty) throw BadRequest();
        return pages.MemberAsync<FootVersWorldUpdate>(session, FanClub(session), "ad-top-up-cancel", null, request, ct);
    }

    public Task<FootVersAdvertising> AdvertisingAsync(string digest, Guid? before, CancellationToken ct)
    {
        if (before == Guid.Empty) throw BadRequest();
        return pages.OperatorAsync<FootVersAdvertising>(digest, Club, FootVersStaffOperation.Advertising,
            new { action = "read", before }, ct);
    }

    public Task<FootVersWorldUpdate> SetAdPriceAsync(string digest, FootVersSetAdPrice price, CancellationToken ct)
    {
        if (price.Revision < 1 || price.UnitCostCents is < 1 or > 10_000_000) throw BadRequest();
        return pages.OperatorAsync<FootVersWorldUpdate>(digest, Club, FootVersStaffOperation.Advertising,
            new { action = "price", price.Revision, price.UnitCostCents }, ct);
    }

    public Task<FootVersWorldUpdate> VerifyDepositAsync(string digest, FootVersVerifyDeposit receipt, CancellationToken ct)
    {
        if (receipt.RequestId == Guid.Empty || receipt.BusinessId == Guid.Empty ||
            receipt.AmountCents is < 1 or > 10_000_000 || !Invoice(receipt.InvoiceReference))
            throw BadRequest();
        return pages.OperatorAsync<FootVersWorldUpdate>(digest, Club, FootVersStaffOperation.Advertising,
            new { action = "verify", receipt.BusinessId, receipt.RequestId, receipt.AmountCents, receipt.InvoiceReference }, ct);
    }
}
