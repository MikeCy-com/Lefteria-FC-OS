using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record ZevReleaseRequestCommand([property:JsonRequired] Guid RequestId,[property:JsonRequired] Guid ReleaseId,
    [property:JsonRequired] string PlanSha256,[property:JsonRequired] long Revision,[property:JsonRequired] long ReportSequence,
    [property:JsonRequired] string Action,[property:JsonRequired] bool Consent);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevReleaseRequestCancel([property:JsonRequired] Guid RequestId);
public sealed record ZevReleaseRequestView(Guid RequestId,Guid ReleaseId,string PlanSha256,long Revision,long ReportSequence,
    string Action,string State,DateTimeOffset RequestedAt,DateTimeOffset ExpiresAt,DateTimeOffset? ResolvedAt);
public sealed record ZevReleaseRequestsBoard(bool Enabled,IReadOnlyList<ZevReleaseRequestView> Requests);

public static class ZevReleaseRequestPolicy
{
    private const long Max=9007199254740991;
    private static bool Hash(string? s)=>s is {Length:64}&&s.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool Action(string? s)=>s is "deploy" or "pause" or "rollback";
    public static bool Valid(ZevReleaseRequestCommand c)=>c is not null&&c.Consent&&c.RequestId!=Guid.Empty&&c.ReleaseId!=Guid.Empty&&
        Hash(c.PlanSha256)&&c.Revision is >=0 and <=Max&&c.ReportSequence is >=1 and <=Max&&Action(c.Action);
    public static bool Eligible(ZevReleaseReport r,string action,DateTimeOffset now)
    {
        if(!Action(action)||!ZevReleaseStatusPolicy.Fresh(r,now)||r.Revision is null||!r.ExecutionEnabled)return false;
        if(action=="pause")return r.State is not ("deployment_in_progress" or "rollback_in_progress" or "rolled_back");
        if(!r.MonitorEnabled||r.Observation is not { } o||o.ObservedAt>now||now-o.ObservedAt>TimeSpan.FromMinutes(2))return false;
        var health=new[]{o.Health.Api,o.Health.Web,o.Health.Readiness,o.Health.CriticalSmoke};
        return action=="deploy"?r.State=="ready"&&r.ApprovalExpiresAt>now&&o.ReleaseId!=r.ReleaseId&&
            o.SourceSha==r.PreviousSha&&health.All(s=>s=="healthy"):
            r.State=="rollback_required"&&r.AutoRollback&&!r.RollbackAttempted&&o.ReleaseId==r.ReleaseId&&
            o.SourceSha==r.SourceSha&&health.All(s=>s is "healthy" or "failed")&&health.Contains("failed");
    }
    public static bool Matches(ZevReleaseRequestCommand c,ZevReleaseReport r,DateTimeOffset now)=>
        Valid(c)&&Eligible(r,c.Action,now)&&r.ReleaseId==c.ReleaseId&&r.PlanSha256==c.PlanSha256&&
        r.Revision==c.Revision&&r.Sequence==c.ReportSequence;
    public static bool Valid(ZevReleaseRequestView v)=>v is not null&&v.RequestId!=Guid.Empty&&v.ReleaseId!=Guid.Empty&&
        Hash(v.PlanSha256)&&v.Revision is >=0 and <=Max&&v.ReportSequence is >=1 and <=Max&&Action(v.Action)&&
        (v.State is "pending_review" or "reviewed" or "declined" or "cancelled" or "expired" or "execution_claimed" or
            "execution_dispatched" or "execution_paused" or "execution_unconfirmed")&&
        (v.State!="execution_paused"||v.Action=="pause")&&(v.State!="execution_dispatched"||v.Action is "deploy" or "rollback")&&
        v.RequestedAt>DateTimeOffset.UnixEpoch&&v.ExpiresAt>v.RequestedAt&&v.ExpiresAt-v.RequestedAt<=TimeSpan.FromMinutes(5)&&
        (v.State=="pending_review"?v.ResolvedAt is null:v.ResolvedAt is { } t&&t>=v.RequestedAt&&t<=v.ExpiresAt);
    public static bool Matches(ZevReleaseRequestView v,ZevReleaseRequestCommand c)=>Valid(v)&&v.RequestId==c.RequestId&&v.ReleaseId==c.ReleaseId&&
        v.PlanSha256==c.PlanSha256&&v.Revision==c.Revision&&v.ReportSequence==c.ReportSequence&&v.Action==c.Action;
    public static bool Valid(IReadOnlyList<ZevReleaseRequestView> rows)=>rows.Count<=50&&rows.All(Valid)&&
        rows.Select(r=>r.RequestId).Distinct().Count()==rows.Count&&
        rows.Zip(rows.Skip(1)).All(pair=>pair.First.RequestedAt>=pair.Second.RequestedAt);
}
