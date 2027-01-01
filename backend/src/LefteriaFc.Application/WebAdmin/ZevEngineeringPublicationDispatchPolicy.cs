using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevPublicationApprovalCommand([property:JsonRequired] Guid CycleId,[property:JsonRequired] int Revision,
    [property:JsonRequired] string AttestationSha256,[property:JsonRequired] bool Consent);
public sealed record ZevPublicationDispatchStatus(Guid CycleId,int Revision,string BundleSha256,string KeySha256,string State,
    DateTimeOffset QueuedAt,DateTimeOffset UpdatedAt,DateTimeOffset? ClaimedAt,DateTimeOffset? LeaseUntil,
    string? ApprovedAttestationSha256,int? DraftPullNumber,string? DraftHeadSha,ZevPublicationReconciliation? Reconciliation);

public static class ZevEngineeringPublicationDispatchPolicy
{
    public static bool Valid(ZevPublicationApprovalCommand c)=>c is not null&&c.Consent&&c.CycleId!=Guid.Empty&&
        c.Revision is 2 or 5&&ZevEngineeringCyclePolicy.Hash(c.AttestationSha256);
    public static bool Valid(ZevPublicationDispatchStatus x)=>x is not null&&x.CycleId!=Guid.Empty&&x.Revision is 2 or 5&&
        ZevEngineeringCyclePolicy.Hash(x.BundleSha256)&&ZevEngineeringCyclePolicy.Hash(x.KeySha256)&&x.UpdatedAt>=x.QueuedAt&&
        (x.ClaimedAt is null||(x.ClaimedAt>=x.QueuedAt&&x.ClaimedAt<=x.UpdatedAt))&&
        (x.State=="leased"?x.ClaimedAt is not null&&x.LeaseUntil is { } until&&until>x.UpdatedAt:x.LeaseUntil is null)&&
        (x.ApprovedAttestationSha256 is null?x.State is "staged" or "expired" or "cancelled":
            ZevEngineeringCyclePolicy.Hash(x.ApprovedAttestationSha256))&&
        (x.State=="reported"?x.ClaimedAt is not null&&x.DraftPullNumber is >0&&ZevEngineeringPolicy.Sha(x.DraftHeadSha):
            x.DraftPullNumber is null&&x.DraftHeadSha is null)&&
        (x.State!="unconfirmed"||x.ClaimedAt is not null)&&
        (x.Reconciliation is null||x.State=="reported"&&ZevEngineeringPublicationReconciliationPolicy.Valid(x.Reconciliation)&&x.Reconciliation.CheckedAt>=x.UpdatedAt)&&
        x.State is "staged" or "approved" or "leased" or "reported" or "unconfirmed" or "expired" or "cancelled";
    public static bool Valid(IReadOnlyList<ZevPublicationDispatchStatus> rows)=>rows is {Count:<=50}&&rows.All(Valid)&&
        rows.Select(x=>x.CycleId).Distinct().Count()==rows.Count;
}
