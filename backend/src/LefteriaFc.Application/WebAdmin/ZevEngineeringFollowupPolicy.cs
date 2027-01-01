using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevFollowupCommand([property:JsonRequired] Guid RequestId,[property:JsonRequired] Guid CycleId,
    [property:JsonRequired] int Revision,[property:JsonRequired] string HeadSha,[property:JsonRequired] string CheckId,
    [property:JsonRequired] bool Consent,bool AutoBuild=false);
public sealed record ZevFollowupStatus(Guid RequestId,Guid CycleId,int Revision,string HeadSha,string CheckId,
    string State,DateTimeOffset RequestedAt,DateTimeOffset? FinishedAt,string? BundleSha256,ZevFollowupRetest? Retest);
public sealed record ZevFollowupClaim(bool Claimed,ZevFollowupStatus Status);
public sealed record ZevFollowupResult(ZevFollowupStatus Status,ZevEngineeringRepairDraft? Draft,string? BundleJson);

public static class ZevEngineeringFollowupPolicy
{
    public static bool Valid(ZevFollowupCommand x)=>x is not null&&x.Consent&&x.RequestId!=Guid.Empty&&x.CycleId!=Guid.Empty&&
        x.Revision is 2 or 5&&ZevEngineeringPolicy.Sha(x.HeadSha)&&ZevEngineeringPolicy.CheckId(x.CheckId);
    public static bool Valid(ZevFollowupStatus x)=>x is not null&&x.RequestId!=Guid.Empty&&x.CycleId!=Guid.Empty&&
        x.Revision is 2 or 5&&ZevEngineeringPolicy.Sha(x.HeadSha)&&ZevEngineeringPolicy.CheckId(x.CheckId)&&
        (x.State=="reserved"?x.FinishedAt is null:x.FinishedAt is { } finished&&finished>=x.RequestedAt)&&
        (x.State=="proposal"?ZevEngineeringCyclePolicy.Hash(x.BundleSha256):x.BundleSha256 is null)&&
        (x.Retest is null||ZevEngineeringFollowupRetestPolicy.Valid(x.Retest,x))&&
        x.State is "reserved" or "proposal" or "inconclusive" or "failed" or "expired" or "cancelled";
    public static bool Matches(ZevFollowupStatus x,ZevFollowupCommand c)=>Valid(x)&&Valid(c)&&x.RequestId==c.RequestId&&
        x.CycleId==c.CycleId&&x.Revision==c.Revision&&x.HeadSha==c.HeadSha&&x.CheckId==c.CheckId;
    public static bool Valid(ZevFollowupClaim x,ZevFollowupCommand c)=>x is not null&&Matches(x.Status,c)&&
        (!x.Claimed||x.Status.State=="reserved");
    public static bool Eligible(ZevFollowupCommand command,ZevEngineeringCycle cycle,ZevCycleBuildResult build,
        ZevCyclePublicationResult publication,DateTimeOffset now)
    {
        if(!Valid(command)||!ZevEngineeringPublicationPolicy.Valid(publication)||
            !ZevEngineeringPublicationPolicy.Matches(publication,new(cycle,build,publication.DraftPullNumber),
                new(publication.DraftPullNumber,publication.DraftHeadSha,publication.BaseBranch,publication.Branch))||
            publication.CycleId!=command.CycleId||publication.Revision!=command.Revision||publication.DraftHeadSha!=command.HeadSha||
            publication.CiObservation is not {State:"observed",Failure:>0,FailureTarget:{ } failure} ci||
            ci.CheckedAt<now.AddHours(-24)||ci.CheckedAt>now.AddMinutes(5)||
            !ZevEngineeringCiFailurePolicy.Valid(failure)||failure.CheckId!=command.CheckId||failure.Path!=cycle.Location.Path)
            return false;
        return publication.Followup is null||Matches(publication.Followup,command)&&publication.Followup.State=="reserved";
    }
}
