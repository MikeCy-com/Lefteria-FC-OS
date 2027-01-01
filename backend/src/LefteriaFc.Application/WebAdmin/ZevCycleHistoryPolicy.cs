namespace LefteriaFc.Application.WebAdmin;

public sealed record ZevCycleHistoryReport(int SchemaVersion,string Repository,string Environment,Guid ReportId,Guid CycleId,
    int Revision,int SourcePullNumber,int DraftPullNumber,string SourceHeadSha,string DraftHeadSha,string AttestationSha256,
    string? CandidateSha,Guid? ReleaseId,string? PlanSha256,string State,string? Reason,IReadOnlyList<string> Stages,
    DateTimeOffset CheckedAt,long? JournalRevision,string? ObservationSha256,DateTimeOffset? ObservedAt,
    bool DeploymentAuthorized,bool ProductionAuthorized);
public sealed record ZevCycleHistoryBoard(bool Configured,IReadOnlyList<ZevCycleHistoryReport> Reports);

public static class ZevCycleHistoryPolicy
{
    public const string Domain="ZEV_CYCLE_HISTORY_V1\n";
    private static readonly string[] Stages=["signed_isolated_build","independently_reconciled_publication",
        "exact_pull_ci_and_independent_reviews","exact_reviewed_merge_and_tested_blob","exact_main_ci_protection_and_bundle"];
    private static bool Sha(string? v,int length)=>v is not null&&v.Length==length&&v.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool Time(DateTimeOffset v)=>v.Offset==TimeSpan.Zero&&v>DateTimeOffset.UnixEpoch;
    public static bool Valid(ZevCycleHistoryReport r,DateTimeOffset now)
    {
        if(r is null||r.SchemaVersion!=1||r.Repository!="MikeCy-com/Lefteria-FC-OS"||r.Environment!="preview"||
            r.ReportId==Guid.Empty||r.CycleId==Guid.Empty||r.Revision is not (2 or 5)||
            r.SourcePullNumber<1||r.DraftPullNumber<1||r.SourcePullNumber==r.DraftPullNumber||
            !Sha(r.SourceHeadSha,40)||!Sha(r.DraftHeadSha,40)||r.SourceHeadSha==r.DraftHeadSha||!Sha(r.AttestationSha256,64)||
            r.DeploymentAuthorized||r.ProductionAuthorized||!Time(r.CheckedAt)||r.CheckedAt>now.AddSeconds(30)||
            r.JournalRevision is <0 or >9007199254740991||r.Stages is null||r.Stages.Count>6||
            !r.Stages.Take(Math.Min(5,r.Stages.Count)).SequenceEqual(Stages.Take(Math.Min(5,r.Stages.Count))))return false;
        var hasPlan=r.CandidateSha is not null||r.ReleaseId is not null||r.PlanSha256 is not null;
        if(hasPlan&&(!Sha(r.CandidateSha,40)||r.ReleaseId is null||r.ReleaseId==Guid.Empty||!Sha(r.PlanSha256,64)))return false;
        if(r.Stages.Count>=3&&!hasPlan)return false;
        var final=r.State is "verified_preview" or "recovered_previous";
        if(final)
        {
            if(!hasPlan||r.Stages.Count!=6||r.JournalRevision is null||!Sha(r.ObservationSha256,64)||
                r.ObservedAt is not { } observed||!Time(observed)||observed>r.CheckedAt||
                r.CheckedAt-observed>TimeSpan.FromMinutes(2))return false;
            return r.State=="verified_preview"?r.Stages[5]=="candidate_runtime_confirmed"&&r.Reason is null:
                r.Stages[5]=="previous_runtime_recovered"&&r.Reason=="cycle_candidate_not_certified";
        }
        if(r.JournalRevision is not null||r.ObservationSha256 is not null||r.ObservedAt is not null||
            r.Reason is not {Length:>6 and <=80} reason||!reason.StartsWith("cycle_",StringComparison.Ordinal)||
            !reason.All(c=>c is >= 'a' and <= 'z' or '_'))return false;
        return r.State=="blocked"?r.Stages.Count<=5:r.State=="waiting_runtime"&&hasPlan&&r.Stages.Count==5&&
            reason is "cycle_release_not_prepared" or "cycle_monitor_unavailable" or "cycle_runtime_not_confirmed";
    }
}
