namespace LefteriaFc.Application.WebAdmin;

public sealed record ZevCycleActivity(bool Enabled,string? OperationId,string? Stage,string Phase,
    string? PauseReason,DateTimeOffset? NextRun);
public sealed record ZevActivityAdmission(bool StartAllowed,string Reason);
public sealed record ZevCodeActivity(string? SourceSha256,DateTimeOffset? CheckedAt,string CheckState,
    IReadOnlyList<string> CheckedTargets,Guid? ProposalId,string? ProposalSourceSha256,string Approval);
public sealed record ZevActivitySource(string SourceId,long Revision,DateTimeOffset SourceObservedAt,
    DateTimeOffset ChangedAt,ZevCycleActivity Cycle,ZevActivityAdmission Admission,ZevCodeActivity Code);
public sealed record ZevActivityBoard(DateTimeOffset ObservedAt,string Freshness,string? SourceId,
    DateTimeOffset? SourceObservedAt,long? Revision,DateTimeOffset? ChangedAt,ZevCycleActivity? Cycle,
    ZevActivityAdmission? Admission,ZevCodeActivity? Code);

/// <summary>Public worker metadata only. No prompts, reasoning, private records or executable actions.</summary>
public static class ZevActivityPolicy
{
    public const int FreshSeconds=10;
    private const long Max=9007199254740991;
    private static bool Hash(string? s)=>s is {Length:64}&&s.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool Id(string? s)=>s is {Length:32}&&Guid.TryParseExact(s,"N",out var id)&&id!=Guid.Empty&&s==s.ToLowerInvariant();
    private static bool Time(DateTimeOffset t)=>t>DateTimeOffset.UnixEpoch&&t.Offset==TimeSpan.Zero;
    public static bool Reason(string? s)=>s is "ready" or "user_requests" or "quiet_period" or "memory_pressure" or
        "cpu_pressure" or "stale_load" or "load_unavailable" or "capacity_unconfigured" or "activity_unconfigured" or
        "admission_unavailable" or "invalid_load" or "stopping";
    public static bool Valid(ZevActivitySource? s,DateTimeOffset now)
    {
        if(s is null||!Id(s.SourceId)||s.Revision is <0 or >Max||!Time(s.SourceObservedAt)||
            !Time(s.ChangedAt)||s.ChangedAt>s.SourceObservedAt||s.SourceObservedAt>now||
            s.Cycle is not {} c||s.Admission is not {} a||s.Code is not {} code)return false;
        if(c.OperationId is not null&&!Id(c.OperationId)||
            c.Stage is not(null or "code" or "improvement" or "lesson" or "quiz" or "game" or "session" or "drill")||
            c.Phase is not("off" or "waiting" or "testing" or "researching" or "verifying" or "retrying" or "backoff" or "unavailable")||
            (c.PauseReason is not null&&(!Reason(c.PauseReason)||c.PauseReason=="ready"))||
            (c.NextRun is {} due&&!Time(due))||(!c.Enabled)!=(c.Phase=="off")||
            (c.Phase is "testing" or "researching" or "verifying" &&(c.OperationId is null||c.Stage is null))||
            c.Phase=="testing"&&c.Stage!="code"||!Reason(a.Reason)||a.StartAllowed!=(a.Reason=="ready"))return false;
        if(code.SourceSha256 is not null&&!Hash(code.SourceSha256)||
            code.CheckState is not("not_run" or "running" or "passed" or "failed" or "interrupted" or "unconfirmed")||
            code.CheckedTargets is null||code.CheckedTargets.Count>3||
            code.CheckedTargets.Any(t=>t is not("reader_excerpt" or "answer_verification" or "retrieval_controls"))||
            code.CheckedTargets.Distinct().Count()!=code.CheckedTargets.Count||
            (code.CheckState=="not_run"&&(code.CheckedTargets.Count!=0||code.SourceSha256 is not null))||
            (code.CheckState!="not_run"&&code.SourceSha256 is null)||
            (code.CheckState is "not_run" or "running")!=(code.CheckedAt is null)||
            (code.CheckedAt is {} at&&(!Time(at)||at>s.SourceObservedAt))||
            (code.CheckState=="passed"&&(!code.CheckedTargets.Contains("reader_excerpt")||!code.CheckedTargets.Contains("retrieval_controls"))))return false;
        return code.ProposalId is null
            ? code.ProposalSourceSha256 is null&&code.Approval=="none"
            : code.ProposalId!=Guid.Empty&&Hash(code.ProposalSourceSha256)&&code.SourceSha256 is not null&&
                code.Approval=="external_review_required";
    }
}
