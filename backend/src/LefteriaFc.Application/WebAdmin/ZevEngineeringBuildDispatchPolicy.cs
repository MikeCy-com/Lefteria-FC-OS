namespace LefteriaFc.Application.WebAdmin;

public sealed record ZevBuildEnvelope(int SchemaVersion,Guid CycleId,int Revision,string BundleSha256,string KeySha256,
    string WrappedKey,string Nonce,string Tag,string Ciphertext);
public sealed record ZevBuildDispatchStatus(Guid CycleId,int Revision,string BundleSha256,string State,
    DateTimeOffset QueuedAt,DateTimeOffset UpdatedAt,DateTimeOffset? LeaseUntil);
public sealed record ZevBuildReport(Guid CycleId,int Revision,string BundleSha256,string ReportSha256,string Payload,string Signature);

public static class ZevEngineeringBuildDispatchPolicy
{
    public const string Domain="ZEV_BUILD_HANDOFF_V1\n";
    public const string FollowupDomain="ZEV_FOLLOWUP_BUILD_HANDOFF_V1\n";
    public static string AssociatedData(Guid id,int revision,string bundle,string key,bool followup=false)=>(followup?FollowupDomain:Domain)+
        id.ToString("D")+"\n"+revision.ToString(System.Globalization.CultureInfo.InvariantCulture)+"\n"+bundle+"\n"+key;
    public static bool Valid(ZevBuildDispatchStatus x)=>x is not null&&x.CycleId!=Guid.Empty&&x.Revision is 2 or 5&&
        ZevEngineeringCyclePolicy.Hash(x.BundleSha256)&&x.UpdatedAt>=x.QueuedAt&&
        (x.State=="leased"?x.LeaseUntil is { } until&&until>x.UpdatedAt:x.LeaseUntil is null)&&
        x.State is "queued" or "leased" or "submitted" or "verified" or "rejected" or "failed" or "expired" or "cancelled";
    public static bool Valid(IReadOnlyList<ZevBuildDispatchStatus> rows)=>rows is {Count:<=50}&&rows.All(Valid)&&
        rows.Select(x=>x.CycleId).Distinct().Count()==rows.Count;
    public static bool Valid(ZevBuildReport r)=>r is not null&&r.CycleId!=Guid.Empty&&r.Revision is 2 or 5&&
        ZevEngineeringCyclePolicy.Hash(r.BundleSha256)&&ZevEngineeringCyclePolicy.Hash(r.ReportSha256)&&
        r.Payload is {Length:>0 and <=8192}&&r.Signature is {Length:88};
}
