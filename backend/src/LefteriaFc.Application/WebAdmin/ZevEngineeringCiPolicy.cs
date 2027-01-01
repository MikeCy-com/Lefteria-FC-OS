namespace LefteriaFc.Application.WebAdmin;

public sealed record ZevCycleCiObservation(int Attempt,string State,DateTimeOffset CheckedAt,int? Total,int? Success,int? Failure,int? Pending,int? Other,ZevCiFailureTarget? FailureTarget);
public sealed record ZevCiLease(Guid Id,Guid Lease,int SourcePullNumber,string SourceHeadSha,int DraftPullNumber,
    string DraftHeadSha,string BaseBranch,string Branch,string? RepairPath=null);
public sealed record ZevCiOutcome(string State,int? Total=null,int? Success=null,int? Failure=null,int? Pending=null,int? Other=null,ZevCiFailureTarget? FailureTarget=null);

public static class ZevEngineeringCiPolicy
{
    public static bool Valid(ZevCiLease x)=>x is not null&&x.Id!=Guid.Empty&&x.Lease!=Guid.Empty&&x.SourcePullNumber>0&&
        x.DraftPullNumber>0&&x.DraftPullNumber!=x.SourcePullNumber&&ZevEngineeringPolicy.Sha(x.SourceHeadSha)&&
        ZevEngineeringPolicy.Sha(x.DraftHeadSha)&&x.SourceHeadSha!=x.DraftHeadSha&&ZevEngineeringPublicationPolicy.Branch(x.BaseBranch)&&
        x.Branch is {Length:<=120}&&x.Branch.StartsWith("fix/zev-repair/pr-"+x.SourcePullNumber.ToString(System.Globalization.CultureInfo.InvariantCulture)+
            "-"+x.SourceHeadSha[..12]+"-",StringComparison.Ordinal)&&
        x.Branch.Split('/').All(s=>s.Length>0&&s.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_'))&&
        (x.RepairPath is null||ZevEngineeringRepairPolicy.PathAllowed(x.RepairPath));
    public static bool Valid(ZevCiOutcome x)=>x is not null&&
        (x.FailureTarget is null||x.State=="observed"&&x.Failure is >0&&ZevEngineeringCiFailurePolicy.Valid(x.FailureTarget))&&
        (x.State=="observed"?x.Total is >=0 and <=100&&x.Success is >=0 and <=100&&x.Failure is >=0 and <=100&&
            x.Pending is >=0 and <=100&&x.Other is >=0 and <=100&&x.Success+x.Failure+x.Pending+x.Other==x.Total:
            x.State is "unconfirmed" or "stale"&&x.Total is null&&x.Success is null&&x.Failure is null&&x.Pending is null&&x.Other is null);
    public static bool Valid(ZevCycleCiObservation x)=>x is not null&&x.Attempt is >=1 and <=12&&
        (x.State=="reserved"?x.Total is null&&x.Success is null&&x.Failure is null&&x.Pending is null&&x.Other is null&&x.FailureTarget is null:
            Valid(new ZevCiOutcome(x.State,x.Total,x.Success,x.Failure,x.Pending,x.Other,x.FailureTarget)));
}
