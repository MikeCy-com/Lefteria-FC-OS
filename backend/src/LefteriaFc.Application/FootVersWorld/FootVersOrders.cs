using System.Text.Json.Serialization;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Application.FootVersWorld;

// This projection belongs only to the authenticated owner. It never grants access.
public sealed record FootVersOrders(bool CanRequest, bool BankTransfer, bool Card, int UnreadCount, FootVersOrder[] Orders);
public sealed record FootVersOrder(Guid OrderId, Guid PlanId, int Revision, string Name, int DurationDays, int AmountCents,
    string Method, string Status, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset? PaidUntil, bool Unread);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersOrderAction(
    [property: JsonRequired] string Action, [property: JsonRequired] Guid OrderId, [property: JsonRequired] Guid PlanId,
    [property: JsonRequired] int Revision, [property: JsonRequired] int AmountCents, [property: JsonRequired] int DurationDays,
    [property: JsonRequired] string Method, [property: JsonRequired] string Status);

// No payment references, member identifiers or individual activity in staff history.
public sealed record FootVersSubscriptionHistory(bool RequestsEnabled, bool BankTransfer, bool Card, string PaymentStatus,
    int PendingCount, int SettledCount, int ReversedCount, long NetCents, FootVersPlanRevision[] History);
public sealed record FootVersPlanRevision(Guid PlanId, int Revision, string Name, int DurationDays, int AmountCents,
    string Status, DateTimeOffset ChangedAt, int PendingCount, int SettledCount, int ReversedCount, long NetCents);

public sealed partial class FootVersWorldService
{
    public Task<FootVersOrders> OrdersAsync(MobileSession session, FootVersOrderAction? change, CancellationToken ct)
    {
        if (change is not null && (change.OrderId == Guid.Empty || change.PlanId == Guid.Empty ||
            change.Revision is < 2 or > 999_999_999 || change.AmountCents is < 1 or > 1_000_000 ||
            change.DurationDays is < 1 or > 366 || change.Method is not ("bank_transfer" or "card") ||
            (change.Action, change.Status) is not (("request", "new") or ("cancel", "pending") or
                ("read", "pending" or "cancelled" or "expired" or "verifying" or "active" or "expiring" or "ended" or "reversed"))))
            throw new FootVersWorldException(FootVersFailure.Invalid);
        return pages.MemberAsync<FootVersOrders>(session, FanClub(session), "subscription-orders", null, change, ct);
    }

    public Task<FootVersSubscriptionHistory> SubscriptionHistoryAsync(string digest, CancellationToken ct) =>
        pages.OperatorAsync<FootVersSubscriptionHistory>(digest, Club, FootVersStaffOperation.SubscriptionHistory, null, ct);
}
