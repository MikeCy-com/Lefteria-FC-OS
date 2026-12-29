using System.Text.Json.Serialization;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Application.FootVersWorld;

public enum FootVersStaffOperation { Pages, Finance, Verification, Advertising, SubscriptionPlans, SubscriptionHistory }

public sealed record FootVersBusinessVerification(Guid MemberId, int MemberRevision, int Revision, bool Verified);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersVerifyBusiness(Guid MemberId, int MemberRevision, [property: JsonRequired] int Revision,
    [property: JsonRequired] bool Verified);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersPagePostsRequest(Guid BusinessId, [property: JsonRequired] int Offset,
    [property: JsonRequired] bool Available);
public sealed record FootVersPagePosts<T>(Guid BusinessId, string Name, bool Owned, bool Listed,
    bool Eligible, T[] Items, int? NextOffset);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersPagePost(Guid BusinessId, Guid PostId, int Revision, [property: JsonRequired] bool Attach);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersBoost(Guid Id, Guid BusinessId, Guid PostId, int Revision, int Days, int BudgetCents,
    FootVersAdAudience? Audience = null, Guid? EstimateId = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersInsightsRequest(Guid BusinessId, [property: JsonRequired] int Days,
    [property: JsonRequired] int Offset);
public sealed record FootVersMetrics(long Visits, long Impressions, long Reach, long Clicks, long Likes, long Comments,
    long Saves, long Reposts, long Shares, long Follows, long Unfollows, long Served, long SpendCents);
public sealed record FootVersInsightRow(Guid Id, string Label, string Kind, string State,
    long SpendCents, FootVersMetrics Metrics);
public sealed record FootVersInsights(Guid BusinessId, string Name, int Days, long Followers,
    FootVersMetrics Totals, FootVersInsightRow[] Posts, FootVersInsightRow[] Ads, int? NextOffset);

// Viewer identity, spend, selection weights and counts never come from the client.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersSponsoredRequest;
public sealed record FootVersSponsoredItem<T>(Guid BusinessId, string Name, Guid CampaignId, string Copy,
    T? Post, Guid DeliveryId, DateTimeOffset Until);
public sealed record FootVersSponsored<T>(FootVersSponsoredItem<T>? Item);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersInteraction(Guid BusinessId, string Action, Guid? PostId = null, Guid? CampaignId = null,
    Guid? DeliveryId = null);

public sealed partial class FootVersWorldService
{
    private static bool ValidPageOffset(int offset) => offset is >= 0 and <= 1_000_000_000 && offset % 20 == 0;
    private static FootVersWorldException BadRequest() => new(FootVersFailure.Invalid);

    public Task<FootVersBusinessVerification> BusinessVerificationAsync(string digest, Guid member,
        FootVersVerifyBusiness? edit, CancellationToken ct)
    {
        if (member == Guid.Empty || edit is not null &&
            (member != edit.MemberId || edit.MemberRevision < 1 || edit.Revision < 0)) throw BadRequest();
        object request = edit is null ? new { MemberId = member } : edit;
        return pages.OperatorAsync<FootVersBusinessVerification>(digest, Club, FootVersStaffOperation.Verification, request, ct);
    }

    public Task<FootVersPagePosts<T>> PagePostsAsync<T>(MobileSession session, FootVersPagePostsRequest request, CancellationToken ct)
    {
        if (request.BusinessId == Guid.Empty || !ValidPageOffset(request.Offset)) throw BadRequest();
        return pages.MemberAsync<FootVersPagePosts<T>>(session, FanClub(session), "page-posts", null, request, ct);
    }

    public Task<FootVersInsights> InsightsAsync(MobileSession session, FootVersInsightsRequest request, CancellationToken ct)
    {
        if (request.BusinessId == Guid.Empty || !ValidPageOffset(request.Offset) || request.Days is not (0 or 7 or 30 or 90))
            throw BadRequest();
        return pages.MemberAsync<FootVersInsights>(session, FanClub(session), "insights", null, request, ct);
    }

    public Task<FootVersSponsored<T>> SponsoredAsync<T>(MobileSession session, FootVersSponsoredRequest request, CancellationToken ct) =>
        pages.MemberAsync<FootVersSponsored<T>>(session, FanClub(session), "sponsored", null, request, ct);

    public Task<FootVersWorldUpdate> BusinessChangeAsync(MobileSession session, object request, CancellationToken ct)
    {
        var operation = request switch
        {
            FootVersPagePost p when p.BusinessId != Guid.Empty && p.PostId != Guid.Empty && p.Revision > 0 => "page-post",
            FootVersBoost b when b.Id != Guid.Empty && b.BusinessId != Guid.Empty && b.PostId != Guid.Empty &&
                b.Revision > 0 && b.Days is >= 1 and <= 90 && b.BudgetCents is >= 1 and <= 10_000_000
                && PreviewPair(b.Audience, b.EstimateId) => "boost",
            FootVersInteraction i when i.BusinessId != Guid.Empty && i.PostId != Guid.Empty && i.CampaignId != Guid.Empty
                && i.DeliveryId != Guid.Empty && (i.DeliveryId is null || i.CampaignId is not null)
                && (i.Action == "visit" ? i.PostId is null && i.CampaignId is null :
                    i.Action is "impression" or "click" && (i.PostId is null) != (i.CampaignId is null)) => "interaction",
            _ => throw BadRequest()
        };
        return pages.MemberAsync<FootVersWorldUpdate>(session, FanClub(session), operation, null, request, ct);
    }
}
