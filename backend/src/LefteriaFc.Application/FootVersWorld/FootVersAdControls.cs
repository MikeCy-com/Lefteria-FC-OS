using System.Text.Json.Serialization;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Application.FootVersWorld;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersAdReportRequest(Guid BusinessId, Guid CampaignId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersAdBudgetPreview(Guid BusinessId, Guid CampaignId, int Revision, int ControlRevision,
    int BudgetCents);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersAdChange(Guid BusinessId, Guid CampaignId, int Revision, int ControlRevision,
    string Action, int? BudgetCents = null, Guid? EstimateId = null, int? ExpectedCreditCents = null);

public sealed record FootVersAdChanged(bool Updated, Guid CampaignId);

// All monetary fields are EUR cents. Keep fractions of a cent for the ratio.
// Paid reach covers the whole run, independent of the page's reporting window.
public sealed record FootVersAdReport(Guid BusinessId, Guid CampaignId, int Revision, int ControlRevision,
    string Kind, string Label, int Days, string State, DateTimeOffset? ExpiresAt, int? BudgetCents, int SpendCents,
    int? EstimatedLower, int? EstimatedUpper, long Reach, long Interactions, decimal? CostPerInteractionCents,
    bool CanPause, bool CanResume, bool CanStop, bool CanChangeBudget, Guid? ReplacementId,
    int ReservedCents = 0, long AvailableCents = 0, int FundingDueCents = 0, bool FundsHeld = false,
    int? UnitCostCents = null, bool FundingReceived = false, bool CanApplyCredit = false);

public sealed partial class FootVersWorldService
{
    public Task<FootVersAdReport> AdReportAsync(MobileSession session, FootVersAdReportRequest request, CancellationToken ct)
    {
        if (request.BusinessId == Guid.Empty || request.CampaignId == Guid.Empty) throw BadRequest();
        return pages.MemberAsync<FootVersAdReport>(session, FanClub(session), "ad-report", null, request, ct);
    }

    public Task<FootVersReachEstimate> AdBudgetPreviewAsync(MobileSession session, FootVersAdBudgetPreview request,
        CancellationToken ct)
    {
        if (request.BusinessId == Guid.Empty || request.CampaignId == Guid.Empty || request.Revision < 1 ||
            request.ControlRevision < 1 || request.BudgetCents is < 1 or > 10_000_000) throw BadRequest();
        return pages.MemberAsync<FootVersReachEstimate>(session, FanClub(session), "ad-budget-preview", null, request, ct);
    }

    public Task<FootVersAdChanged> AdChangeAsync(MobileSession session, FootVersAdChange request, CancellationToken ct)
    {
        if (request.BusinessId == Guid.Empty || request.CampaignId == Guid.Empty || request.Revision < 1 ||
            request.ControlRevision < 1 || !(request.Action switch
            {
                "pause" or "resume" or "stop" => request.BudgetCents is null && request.EstimateId is null &&
                    request.ExpectedCreditCents is null,
                "apply-credit" => request.BudgetCents is null && request.EstimateId is null &&
                    request.ExpectedCreditCents is >= 1 and <= 10_000_000,
                "budget" => request.ExpectedCreditCents is null && request.BudgetCents is >= 1 and <= 10_000_000 &&
                    request.EstimateId is not null && request.EstimateId != Guid.Empty,
                _ => false
            })) throw BadRequest();
        return pages.MemberAsync<FootVersAdChanged>(session, FanClub(session), "ad-change", null, request, ct);
    }
}
