using System.Text.Json.Serialization;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Application.FootVersWorld;

// Public business premises and private friend locations have separate contracts.
// A business never receives the identities of viewers, invitees or visitors.
public sealed record FootVersBusiness(Guid Id, string Name, string Address, string Description, string Category,
    double Latitude, double Longitude, string State, int Revision, bool Mine, FootVersCampaign[] Campaigns,
    long? AvailableCents = null, bool FundsHeld = false, int? UnitCostCents = null);
public sealed record FootVersCampaign(Guid Id, string Kind, string Copy, int Days, string State, int Revision,
    int? AmountCents, DateTimeOffset? ExpiresAt, bool Sponsored, int? BudgetCents = null, Guid? PostId = null, int? PostRevision = null,
    FootVersAdAudience? Audience = null, bool OwnerPaused = false, Guid? DeliveryId = null,
    int? FundingDueCents = null, int? ReservedCents = null, int? SpendCents = null, bool FundingReceived = false, int? UnitCostCents = null);
public sealed record FootVersFriend(Guid MemberId, string DisplayName);
public sealed record FootVersMeetup(Guid Id, Guid BusinessId, string BusinessName, string Address, Guid MemberId,
    string DisplayName, DateTimeOffset StartsAt, bool Incoming, string State);
// During a payment or owner hold, participants can still withdraw. Keep this contract
// separate so a venue name, address or ID cannot enter the held view.
public sealed record FootVersHeldMeetup(Guid Id, Guid MemberId, string DisplayName,
    DateTimeOffset StartsAt, bool Incoming, string State);
public sealed record FootVersPresence(Guid Id, Guid MemberId, string DisplayName, DateTimeOffset ExpiresAt,
    double? Latitude, double? Longitude, double? SpeedKph, DateTimeOffset? ObservedAt)
{
    public override string ToString() => "Private FootVers presence";
}

public sealed record FootVersWorldView(FootVersBusiness[] Businesses, FootVersFriend[] Friends,
    FootVersMeetup[] Meetups, FootVersPresence[] Presence, bool PaidListings, bool Ads,
    bool MeetupsEnabled, bool PresenceEnabled, DateTimeOffset? PaidDeliveryUntil = null,
    FootVersHeldMeetup[]? HeldMeetups = null, bool CanCreateBusiness = false)
{
    public override string ToString() => "Private FootVers world";
}
// Only staff receive reconciliation status. Never return payment identifiers,
// issuer configuration, evidence digests or ledger counts to either client.
public sealed record FootVersWorldReview(FootVersBusiness[] Businesses,
    string? PaymentStatus = null, DateTimeOffset? PaidDeliveryUntil = null);
public sealed record FootVersWorldUpdate(bool Updated);
public sealed record FootVersPresenceLease(Guid Id, DateTimeOffset ExpiresAt);
public sealed record FootVersWorldError(string Detail, string Code);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersBusinessRequest(Guid Id, string Name, string Address, string Description, string Category,
    [property: JsonRequired] double Latitude, [property: JsonRequired] double Longitude);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersCampaignRequest(Guid Id, Guid BusinessId, string Kind, string Copy, int Days, int? BudgetCents = null,
    FootVersAdAudience? Audience = null, Guid? EstimateId = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersWithdrawal(Guid Id, string Target, int Revision);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersReviewRequest(Guid Id, string Target, int Revision, string Decision,
    int? AmountCents = null, string? InvoiceReference = null)
{
    public override string ToString() => "Private FootVers review";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersMeetupRequest(Guid Id, Guid BusinessId, Guid MemberId, DateTimeOffset StartsAt);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersMeetupReply(Guid Id, string Decision);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersPresenceStart(Guid MemberId, int Minutes);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersPresenceSample(Guid Id, [property: JsonRequired] double Latitude,
    [property: JsonRequired] double Longitude, DateTimeOffset ObservedAt, double? SpeedKph = null)
{
    public override string ToString() => "Private FootVers sample";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersPresenceStop(Guid Id);

// Repository-only projections. Counterpart lease IDs never cross the HTTP boundary.
public sealed record FootVersPeerLease(Guid Id, Guid MemberId, string DisplayName, DateTimeOffset ExpiresAt,
    Guid? PeerLease, DateTimeOffset? PeerExpiresAt);
public sealed record FootVersWorldSnapshot(FootVersBusiness[] Businesses, FootVersFriend[] Friends,
    FootVersMeetup[] Meetups, FootVersPeerLease[] Presence, bool PaidListings, bool Ads,
    bool MeetupsEnabled, bool PresenceEnabled, DateTimeOffset? PaidDeliveryUntil = null,
    FootVersHeldMeetup[]? HeldMeetups = null, bool CanCreateBusiness = false);

public interface IFootVersWorldStore
{
    Task<TResult> FanAsync<TResult>(MobileSession session, string clubId, string action, object? request, CancellationToken ct);
    Task<TResult> StaffAsync<TResult>(string digest, string clubId, FootVersReviewRequest? review, CancellationToken ct);
}

public enum FootVersFailure { Denied, Invalid, Conflict, Rate, Unavailable }
public sealed class FootVersWorldException(FootVersFailure failure) : Exception("FootVers world request failed")
{
    public FootVersFailure Failure { get; } = failure;
}
