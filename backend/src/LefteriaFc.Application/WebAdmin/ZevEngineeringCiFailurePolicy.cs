namespace LefteriaFc.Application.WebAdmin;

// Metadata only. The next repair still needs current source/check verification
// and separately authorized drafting. No raw annotation, log, or source text.
public sealed record ZevCiFailureTarget(string CheckId,string Path,int StartLine,int EndLine,string ErrorCode)
{
    public ZevEngineeringRepairTarget RepairTarget(string head)=>new(head,CheckId,"failure",new(Path,StartLine,EndLine,"failure"));
}

public static class ZevEngineeringCiFailurePolicy
{
    public static bool Valid(ZevCiFailureTarget? x)=>x is not null&&x.Path is not null&&x.ErrorCode is not null&&
        ZevEngineeringPolicy.CheckId(x.CheckId)&&ZevEngineeringRepairPolicy.PathAllowed(x.Path)&&
        x.StartLine>0&&x.EndLine>=x.StartLine&&(long)x.EndLine-x.StartLine<5&&
        ZevEngineeringRepairPolicy.RelevantCode(x.Path,x.ErrorCode);
    public static bool Matches(ZevCiFailureTarget? x,ZevCiLease lease)=>Valid(x)&&
        x!.Path==lease.RepairPath&&ZevEngineeringRepairPolicy.Valid(x.RepairTarget(lease.DraftHeadSha));
}
