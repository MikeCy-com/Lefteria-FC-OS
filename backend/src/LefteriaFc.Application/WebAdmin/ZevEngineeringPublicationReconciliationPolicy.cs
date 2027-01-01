namespace LefteriaFc.Application.WebAdmin;

public sealed record ZevPublicationReconciliation(int Attempt,string State,DateTimeOffset CheckedAt);
public sealed record ZevPublicationReconcileLease(Guid Id,Guid Lease,ZevEngineeringCycle Cycle,ZevCycleBuildResult Build,
    int DraftPullNumber,string DraftHeadSha)
{
    public ZevPublicationTarget Target()=>new(Cycle,Build,DraftPullNumber);
}

public static class ZevEngineeringPublicationReconciliationPolicy
{
    public static bool Valid(ZevPublicationReconciliation x)=>x is not null&&x.Attempt is >=1 and <=4&&
        x.State is "reserved" or "verified" or "unconfirmed" or "cancelled";
    public static bool Valid(ZevPublicationReconcileLease x)=>x is not null&&x.Id!=Guid.Empty&&x.Lease!=Guid.Empty&&
        ZevEngineeringPublicationPolicy.Valid(x.Target())&&ZevEngineeringPolicy.Sha(x.DraftHeadSha)&&x.DraftHeadSha!=x.Cycle.HeadSha;
    public static bool Matches(ZevPublicationReconcileLease x,ZevVerifiedPublication? p)=>Valid(x)&&p is not null&&
        ZevEngineeringPublicationPolicy.Valid(p,x.Target())&&p.DraftHeadSha==x.DraftHeadSha;
}
