namespace LefteriaFc.Application.WebAdmin;

// An isolated follow-up test is deliberately not ordinary publication evidence.
public sealed record ZevFollowupRetest(string State,DateTimeOffset QueuedAt,DateTimeOffset UpdatedAt,DateTimeOffset? LeaseUntil,
    ZevCycleBuildResult? Evidence);

public static class ZevEngineeringFollowupRetestPolicy
{
    public const string Domain="ZEV_FOLLOWUP_BUILD_ATTESTATION_V1\n";
    public static bool Valid(ZevFollowupRetest x,ZevFollowupStatus parent)=>x is not null&&parent.State=="proposal"&&
        parent.FinishedAt is { } finished&&x.QueuedAt>=finished&&x.UpdatedAt>=x.QueuedAt&&
        (x.State=="leased"?x.LeaseUntil is { } until&&until>x.UpdatedAt:x.LeaseUntil is null)&&
        (x.State=="verified"?x.Evidence is { } e&&ZevEngineeringBuildPolicy.Valid(e)&&e.CycleId==parent.RequestId&&
            e.Revision==parent.Revision&&e.BundleSha256==parent.BundleSha256&&e.FinishedAt>=x.QueuedAt&&
            e.RecordedAt==x.UpdatedAt:x.Evidence is null)&&
        x.State is "queued" or "leased" or "submitted" or "verified" or "rejected" or "failed" or "expired" or "cancelled";
}
