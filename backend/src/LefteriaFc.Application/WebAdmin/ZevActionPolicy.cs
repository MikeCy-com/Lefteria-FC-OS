using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record ZevActionCommand(
    [property:JsonRequired] Guid RequestId,[property:JsonRequired] Guid? PlanId,
    [property:JsonRequired] string Action,[property:JsonRequired] DateOnly? Month,
    [property:JsonRequired] string? Agent,[property:JsonRequired] long? ExpectedRevision,
    [property:JsonRequired] bool Confirmed);

public sealed record ZevTrainingSummary(int IssuedCount,int CancelledCount,long CancelledCents,
    long IssuedCents,long PaidCents,long OpenCents,long ReviewCents);
public sealed record ZevGeneralSummary(int IssuedCount,long IssuedCents,long CollectedCents,long OutstandingCents,int OverdueCount);
public sealed record ZevFeeResult(string Currency,ZevTrainingSummary Training,ZevGeneralSummary General);
public sealed record ZevSafetyResult(long Total,long Urgent,long Unassigned);
public sealed record ZevDraftResult(Guid BriefId,string Status,long AgentRevision,short AgeMin,short AgeMax,string Language);
public sealed record ZevActionReceipt(Guid Id,Guid? PlanId,string Action,DateOnly? Month,string? Agent,
    long? ExpectedRevision,DateTimeOffset CreatedAt,ZevFeeResult? Fees,ZevSafetyResult? Safety,ZevDraftResult? Draft);
public sealed record ZevActionBoard(int Total,IReadOnlyList<ZevActionReceipt> Receipts);

public static class ZevActionPolicy
{
    public const int Capacity=10000;
    private static bool Month(DateOnly? month)=>month is {Day:1,Year:>=2020 and <=2100};
    private static bool Agent(string? agent)=>agent is not null&&PlayerXAgentPolicy.Supports("lefteria_fc_academy",agent);
    private static bool Revision(long? revision)=>revision is >=1 and <ZevMonitorPolicy.MaxRevision;

    public static bool Valid(ZevActionCommand input)=>
        input.RequestId!=Guid.Empty&&input.PlanId!=Guid.Empty&&
        (input.Action switch
        {
            "academy_fee_report"=>Month(input.Month)&&input.Agent is null&&input.ExpectedRevision is null&&!input.Confirmed,
            "footvers_safety_report"=>input.Month is null&&input.Agent is null&&input.ExpectedRevision is null&&!input.Confirmed,
            "playerx_draft"=>input.Month is null&&Agent(input.Agent)&&Revision(input.ExpectedRevision)&&input.Confirmed,
            _=>false
        });

    private static bool Amount(long value)=>value>=0&&value<=ZevMonitorPolicy.MaxRevision;
    private static bool Valid(ZevFeeResult f)
    {
        if(f.Currency!="EUR"||f.Training is null||f.General is null)return false;
        var t=f.Training;var g=f.General;
        return t.IssuedCount>=0&&t.CancelledCount>=0&&
            new[]{t.CancelledCents,t.IssuedCents,t.PaidCents,t.OpenCents,t.ReviewCents,
                g.IssuedCents,g.CollectedCents,g.OutstandingCents}.All(Amount)&&
            t.PaidCents+t.OpenCents+t.ReviewCents==t.IssuedCents&&g.IssuedCount>=0&&
            g.OverdueCount>=0&&g.OverdueCount<=g.IssuedCount;
    }
    private static bool Valid(ZevSafetyResult s)=>Amount(s.Total)&&s.Urgent>=0&&s.Urgent<=s.Total&&
        s.Unassigned>=0&&s.Unassigned<=s.Total;

    public static bool Valid(ZevActionReceipt receipt)
    {
        var input=new ZevActionCommand(receipt.Id,receipt.PlanId,receipt.Action,receipt.Month,
            receipt.Agent,receipt.ExpectedRevision,receipt.Action=="playerx_draft");
        if(!Valid(input))return false;
        return receipt.Action switch
        {
            "academy_fee_report"=>receipt.Fees is { } f&&Valid(f)&&receipt.Safety is null&&receipt.Draft is null,
            "footvers_safety_report"=>receipt.Safety is { } s&&Valid(s)&&receipt.Fees is null&&receipt.Draft is null,
            "playerx_draft"=>receipt.Draft is { } d&&receipt.Fees is null&&receipt.Safety is null&&
                d.BriefId==receipt.Id&&d.Status=="pending"&&d.AgentRevision==receipt.ExpectedRevision+1&&
                d.AgeMin is >=6 and <=18&&d.AgeMax>=d.AgeMin&&d.AgeMax<=18&&d.Language is "el" or "en",
            _=>false
        };
    }

    public static bool Matches(ZevActionReceipt r,ZevActionCommand c)=>Valid(r)&&Valid(c)&&
        r.Id==c.RequestId&&r.PlanId==c.PlanId&&r.Action==c.Action&&r.Month==c.Month&&
        r.Agent==c.Agent&&r.ExpectedRevision==c.ExpectedRevision;

    public static bool Valid(ZevActionBoard board)=>board.Total is >=0 and <=Capacity&&
        board.Receipts.Count==Math.Min(board.Total,30)&&board.Receipts.Select(r=>r.Id).Distinct().Count()==board.Receipts.Count&&
        board.Receipts.All(Valid);
}
