using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Application.FootVersWorld;

// A published offer is never an entitlement. The existing paid-term ledger remains authoritative.
public sealed record FootVersSubscriptionPlan(Guid PlanId, int Revision, string Name, int DurationDays,
    int AmountCents, string Status, int InterestedCount, DateTimeOffset UpdatedAt);
public sealed record FootVersSubscriptionPlans(FootVersSubscriptionPlan[] Plans);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersSubscriptionPlanChange(
    [property: JsonRequired] Guid PlanId, [property: JsonRequired] int Revision,
    [property: JsonRequired] string Action, [property: JsonRequired] string Name,
    [property: JsonRequired] int DurationDays, [property: JsonRequired] int AmountCents);

public sealed record FootVersMemberPlan(Guid PlanId, int Revision, string Name, int DurationDays,
    int AmountCents, bool Interested);
public sealed record FootVersMemberPlans(bool CanExpressInterest, FootVersMemberPlan[] Plans);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersPlanInterest([property: JsonRequired] Guid PlanId, [property: JsonRequired] int Revision,
    [property: JsonRequired] bool Interested);

public sealed partial class FootVersWorldService
{
    [GeneratedRegex(@"\A[A-Za-zΑ-ΡΣ-Ωα-ωΆΈΉΊΌΎΏάέήίόύώϊϋΐΰΪΫ0-9 +-]{2,48}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlanName();

    public Task<FootVersSubscriptionPlans> SubscriptionPlansAsync(string digest, FootVersSubscriptionPlanChange? change,
        CancellationToken ct)
    {
        if (change is not null)
        {
            if (change.PlanId == Guid.Empty || change.Action is not ("create" or "edit" or "publish" or "pause" or "archive")
                || (change.Action == "create" ? change.Revision != 0 : change.Revision < 1)
                || change.DurationDays is < 1 or > 366 || change.AmountCents is < 1 or > 1_000_000
                || string.IsNullOrWhiteSpace(change.Name) || change.Name.Length > 144)
                throw new FootVersWorldException(FootVersFailure.Invalid);

            var name = change.Name.Trim().Normalize(NormalizationForm.FormC);
            if (!PlanName().IsMatch(name) || name.Contains("  ", StringComparison.Ordinal) || !name.Any(char.IsLetter))
                throw new FootVersWorldException(FootVersFailure.Invalid);
            change = change with { Name = name };
        }
        return pages.OperatorAsync<FootVersSubscriptionPlans>(digest, Club, FootVersStaffOperation.SubscriptionPlans, change, ct);
    }

    public Task<FootVersMemberPlans> MemberPlansAsync(MobileSession session, FootVersPlanInterest? change, CancellationToken ct)
    {
        if (change is not null && (change.PlanId == Guid.Empty || change.Revision < 2))
            throw new FootVersWorldException(FootVersFailure.Invalid);
        return pages.MemberAsync<FootVersMemberPlans>(session, FanClub(session), "subscription-plans", null, change, ct);
    }
}
