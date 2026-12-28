using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Domain.Organizations;

namespace LefteriaFc.Application.FootVersWorld;

public sealed partial class FootVersWorldService(IFootVersWorldStore store, IFootVersPageStore pages, FootVersSamples samples,
    FootVersRegistry registry, TimeProvider clock)
{
    // One reviewed issuer today. No tenant comes from an untrusted request body.
    public const string Club = OrganizationIds.Club;

    private string FanClub(MobileSession session)
    {
        if (session is not { IsFootVers: true, Role: MobileRole.Fan, TrainingGeneration: > 0 }
            || !registry.Enabled || session.ExpiresAt <= clock.GetUtcNow())
            throw new FootVersWorldException(FootVersFailure.Denied);
        return Club;
    }

    public async Task<FootVersWorldView> ReadAsync(MobileSession session, CancellationToken ct)
    {
        var data = await store.FanAsync<FootVersWorldSnapshot>(session, FanClub(session), "read", null, ct);
        return new(data.Businesses, data.Friends, data.Meetups,
            data.PresenceEnabled ? data.Presence.Select(samples.Project).ToArray() : [],
            data.PaidListings, data.Ads, data.MeetupsEnabled, data.PresenceEnabled, data.PaidDeliveryUntil,
            data.MeetupsEnabled && data.PaidListings ? data.HeldMeetups ?? [] : [], data.CanCreateBusiness);
    }

    public async Task<FootVersWorldUpdate> SaveAsync(MobileSession session, object request, CancellationToken ct)
    {
        var club = FanClub(session);
        var action = request switch
        {
            FootVersBusinessRequest b when b.Id != Guid.Empty && Text(b.Name, 2, 80) && Text(b.Address, 3, 180)
                && Text(b.Description, 1, 400) && b.Category is "cafe" or "restaurant" or "sport" or "other"
                && Coordinates(b.Latitude, b.Longitude) => "business",
            FootVersCampaignRequest c when c.Id != Guid.Empty && c.BusinessId != Guid.Empty
                && (c.Kind == "listing" && c.BudgetCents is null && c.Audience is null && c.EstimateId is null ||
                    c.Kind == "ad" && c.BudgetCents is >= 1 and <= 10_000_000 && PreviewPair(c.Audience, c.EstimateId))
                && Text(c.Copy, 1, 200) && c.Days is >= 1 and <= 90 => "campaign",
            FootVersWithdrawal w when w.Id != Guid.Empty && w.Revision > 0
                && w.Target is "business" or "campaign" => "withdraw",
            FootVersMeetupRequest m when m.Id != Guid.Empty && m.BusinessId != Guid.Empty
                && m.MemberId != Guid.Empty && m.StartsAt != default => "invite",
            FootVersMeetupReply r when r.Id != Guid.Empty && r.Decision is "accept" or "decline" or "cancel" => "reply",
            FootVersPresenceStop p when p.Id != Guid.Empty => "stop",
            _ => throw new FootVersWorldException(FootVersFailure.Invalid)
        };
        var result = await store.FanAsync<FootVersWorldUpdate>(session, club, action, request, ct);
        if (request is FootVersPresenceStop stop) samples.Forget(stop.Id);
        return result;
    }

    public Task<FootVersPresenceLease> StartAsync(MobileSession session, FootVersPresenceStart request,
        CancellationToken ct)
    {
        var club = FanClub(session);
        if (request.MemberId == Guid.Empty || request.Minutes is < 5 or > 60)
            throw new FootVersWorldException(FootVersFailure.Invalid);
        return store.FanAsync<FootVersPresenceLease>(session, club, "start", request, ct);
    }

    public async Task<FootVersWorldUpdate> PublishAsync(MobileSession session, FootVersPresenceSample sample,
        CancellationToken ct)
    {
        var club = FanClub(session);
        if (sample.Id == Guid.Empty || !Coordinates(sample.Latitude, sample.Longitude)
            || sample.SpeedKph is double speed && !(speed is >= 0 and <= 400))
            throw new FootVersWorldException(FootVersFailure.Invalid);

        // Database authorization uses only the random lease ID. The sample never enters the repository.
        var lease = await store.FanAsync<FootVersPresenceLease>(session, club, "sample", new { sample.Id }, ct);
        samples.Update(sample, lease);
        return new(true);
    }

    public Task<FootVersWorldReview> ReviewQueueAsync(string digest, CancellationToken ct) =>
        store.StaffAsync<FootVersWorldReview>(digest, Club, null, ct);

    public Task<FootVersWorldUpdate> ReviewAsync(string digest, FootVersReviewRequest review, CancellationToken ct)
    {
        if (review.Id == Guid.Empty || review.Revision < 1 || review.Target is not ("business" or "campaign")
            || !(review.Decision switch
            {
                "quote" or "settle" => review.Target == "campaign" && review.AmountCents is >= 1 and <= 10_000_000
                    && (review.Decision == "quote" ? review.InvoiceReference is null : Invoice(review.InvoiceReference)),
                "approve" or "reject" or "revoke" => (review.Decision != "approve" || review.Target == "business")
                    && review.AmountCents is null && review.InvoiceReference is null,
                _ => false
            }))
            throw new FootVersWorldException(FootVersFailure.Invalid);
        return store.StaffAsync<FootVersWorldUpdate>(digest, Club, review, ct);
    }

    private static bool Text(string? text, int min, int max) =>
        text is not null && text.Length >= min && text.Length <= max && text.Trim() == text
        && !text.Any(c => char.IsControl(c) || c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069');

    private static bool Coordinates(double latitude, double longitude) =>
        latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180;

    private static bool Invoice(string? value) => value is { Length: >= 7 and <= 64 }
        && value.StartsWith("INV-", StringComparison.Ordinal)
        && value.Skip(4).All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '-');
}
