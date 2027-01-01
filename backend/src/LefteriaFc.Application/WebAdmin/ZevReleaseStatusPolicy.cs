namespace LefteriaFc.Application.WebAdmin;

public sealed record ZevReleaseHealth(string Api,string Web,string Readiness,string CriticalSmoke);
public sealed record ZevReleaseObservation(Guid ReleaseId,string SourceSha,long Sequence,DateTimeOffset ObservedAt,ZevReleaseHealth Health);
public sealed record ZevReleaseReport(int SchemaVersion,string Repository,string Environment,string TargetId,Guid ReleaseId,string SourceSha,
    string PreviousSha,string PlanSha256,long? Revision,string State,bool ExecutionEnabled,bool AutoRollback,bool RollbackAttempted,
    DateTimeOffset ApprovalExpiresAt,DateTimeOffset RollbackUntil,DateTimeOffset ReportedAt,long Sequence,
    ZevReleaseObservation? Observation,bool ProductionAuthorized,bool MonitorEnabled);
public sealed record ZevReleaseBoard(bool Configured,bool Fresh,ZevReleaseReport? Latest,IReadOnlyList<ZevReleaseReport> History);

public static class ZevReleaseStatusPolicy
{
    public const string Domain="ZEV_PREVIEW_RELEASE_STATUS_V1\n";
    private const long Max=9007199254740991;
    private static bool Sha(string? v,int length)=>v is not null&&v.Length==length&&v.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool Time(DateTimeOffset v)=>v.Offset==TimeSpan.Zero&&v>DateTimeOffset.UnixEpoch;
    private static bool Health(string? v)=>v is "healthy" or "failed" or "unknown";
    public static bool Valid(ZevReleaseReport r,DateTimeOffset now)
    {
        if(r is null||r.SchemaVersion!=1||r.Repository!="MikeCy-com/Lefteria-FC-OS"||r.Environment!="preview"||
            r.TargetId!="lefteria-os-preview"||r.ReleaseId==Guid.Empty||!Sha(r.SourceSha,40)||!Sha(r.PreviousSha,40)||
            r.SourceSha==r.PreviousSha||!Sha(r.PlanSha256,64)||r.Sequence is <1 or >Max||
            r.Revision is <0 or >Max||(r.State=="not_prepared")!=(r.Revision is null)||
            r.State is not ("not_prepared" or "ready" or "deployment_in_progress" or "monitoring" or "healthy" or
                "rollback_required" or "rollback_in_progress" or "rolled_back" or "hold")||
            r.ProductionAuthorized||((r.State is "rollback_in_progress" or "rolled_back")&&!r.RollbackAttempted)||
            (r.RollbackAttempted&&!r.AutoRollback)||(r.State=="not_prepared"&&r.RollbackAttempted)||
            !Time(r.ReportedAt)||!Time(r.ApprovalExpiresAt)||!Time(r.RollbackUntil)||
            r.ReportedAt>now.AddSeconds(30)||r.RollbackUntil<=r.ApprovalExpiresAt||
            r.RollbackUntil-r.ApprovalExpiresAt>TimeSpan.FromHours(2)||r.ReportedAt>=r.RollbackUntil)return false;
        if(r.Observation is not { } o)return true;
        return r.MonitorEnabled&&o.ReleaseId!=Guid.Empty&&o.Sequence is >=1 and <=Max&&Time(o.ObservedAt)&&
            o.ObservedAt<=r.ReportedAt&&r.ReportedAt-o.ObservedAt<=TimeSpan.FromMinutes(2)&&
            (o.ReleaseId==r.ReleaseId?o.SourceSha==r.SourceSha:o.SourceSha==r.PreviousSha)&&
            o.Health is { } h&&Health(h.Api)&&Health(h.Web)&&Health(h.Readiness)&&Health(h.CriticalSmoke);
    }
    public static bool Fresh(ZevReleaseReport r,DateTimeOffset now)=>
        Valid(r,now)&&r.ReportedAt<=now&&now-r.ReportedAt<=TimeSpan.FromMinutes(2)&&now<r.RollbackUntil;
}
