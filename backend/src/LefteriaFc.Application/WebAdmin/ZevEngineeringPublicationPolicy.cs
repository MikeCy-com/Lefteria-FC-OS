using System.Text.Json;
using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevCyclePublicationCommand([property:JsonRequired] Guid CycleId,[property:JsonRequired] int Revision,
    [property:JsonRequired] int DraftPullNumber);

public sealed record ZevCyclePublicationResult(Guid CycleId,int Revision,string BundleSha256,int SourcePullNumber,
    string SourceHeadSha,int DraftPullNumber,string DraftHeadSha,string BaseBranch,string Branch,string CandidateBlobSha,
    string AttestationSha256,DateTimeOffset RecordedAt,ZevCycleCiObservation? CiObservation,ZevFollowupStatus? Followup);
public sealed record ZevCyclePublicationBoard(bool Enabled,IReadOnlyList<ZevCyclePublicationResult> Publications,
    bool DispatchEnabled,IReadOnlyList<ZevPublicationDispatchStatus> Dispatches,bool FollowupEnabled,bool FollowupBuildEnabled);
public sealed record ZevPublicationTarget(ZevEngineeringCycle Cycle,ZevCycleBuildResult Build,int DraftPullNumber);
public sealed record ZevVerifiedPublication(int DraftPullNumber,string DraftHeadSha,string BaseBranch,string Branch);

public static class ZevEngineeringPublicationPolicy
{
    private const string Prefix="fix/zev-repair/";
    private const string EvidencePrefix="Signed runner evidence: ";
    public static bool Valid(ZevCyclePublicationCommand c)=>c is not null&&c.CycleId!=Guid.Empty&&c.Revision is 2 or 5&&c.DraftPullNumber>0;
    public static bool Branch(string? value)=>value is {Length:>0 and <=120}&&
        (value.StartsWith("feat/",StringComparison.Ordinal)||value.StartsWith("fix/",StringComparison.Ordinal)||value.StartsWith("rewrite/",StringComparison.Ordinal))&&
        !value.StartsWith(Prefix,StringComparison.Ordinal)&&!value.Contains("..",StringComparison.Ordinal)&&
        value.Split('/').All(s=>s.Length>0&&!s.StartsWith('.')&&!s.EndsWith('.')&&!s.EndsWith(".lock",StringComparison.Ordinal)&&
            s.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '_' or '-'));
    public static string RepairBranch(int pull,string sourceHead,string blob)=>Prefix+"pr-"+pull.ToString(System.Globalization.CultureInfo.InvariantCulture)+
        "-"+sourceHead[..12]+"-"+blob[..12];

    public static bool Valid(ZevPublicationTarget t)=>t is not null&&ZevEngineeringCyclePolicy.Valid(t.Cycle)&&
        ZevEngineeringBuildPolicy.Valid(t.Build)&&t.Cycle.State=="awaiting_build"&&t.Cycle.Id==t.Build.CycleId&&
        t.Cycle.Revision==t.Build.Revision&&t.Cycle.BundleSha256==t.Build.BundleSha256&&
        t.Build.State=="profile_passed"&&t.Build.ExitCode==0&&t.Build.FinishedAt>=t.Cycle.UpdatedAt&&
        t.Build.Profile==(t.Cycle.Location.Path.StartsWith("backend/",StringComparison.Ordinal)?"backend":"frontend")&&
        t.DraftPullNumber>0&&t.DraftPullNumber!=t.Cycle.PullNumber;
    public static bool Valid(ZevVerifiedPublication p,ZevPublicationTarget t)=>Valid(t)&&p is not null&&
        p.DraftPullNumber==t.DraftPullNumber&&ZevEngineeringPolicy.Sha(p.DraftHeadSha)&&p.DraftHeadSha!=t.Cycle.HeadSha&&
        Branch(p.BaseBranch)&&p.Branch==RepairBranch(t.Cycle.PullNumber,t.Cycle.HeadSha,t.Build.CandidateBlobSha);
    public static bool Valid(ZevCyclePublicationResult p)=>p is not null&&p.CycleId!=Guid.Empty&&p.Revision is 2 or 5&&
        ZevEngineeringCyclePolicy.Hash(p.BundleSha256)&&p.SourcePullNumber>0&&p.DraftPullNumber>0&&p.SourcePullNumber!=p.DraftPullNumber&&
        ZevEngineeringPolicy.Sha(p.SourceHeadSha)&&ZevEngineeringPolicy.Sha(p.DraftHeadSha)&&p.DraftHeadSha!=p.SourceHeadSha&&
        ZevEngineeringPolicy.Sha(p.CandidateBlobSha)&&ZevEngineeringCyclePolicy.Hash(p.AttestationSha256)&&Branch(p.BaseBranch)&&
        p.Branch==RepairBranch(p.SourcePullNumber,p.SourceHeadSha,p.CandidateBlobSha)&&
        (p.CiObservation is null||ZevEngineeringCiPolicy.Valid(p.CiObservation)&&p.CiObservation.CheckedAt>=p.RecordedAt)&&
        (p.Followup is null||ZevEngineeringFollowupPolicy.Valid(p.Followup)&&p.Followup.CycleId==p.CycleId&&
            p.Followup.Revision==p.Revision&&p.Followup.HeadSha==p.DraftHeadSha&&
            p.CiObservation is {FailureTarget:{ } failure} ci&&failure.CheckId==p.Followup.CheckId&&p.Followup.RequestedAt>=ci.CheckedAt);
    public static bool Valid(IReadOnlyList<ZevCyclePublicationResult> rows)=>rows is {Count:<=50}&&rows.All(Valid)&&
        rows.Select(p=>p.CycleId).Distinct().Count()==rows.Count&&rows.Select(p=>p.DraftPullNumber).Distinct().Count()==rows.Count;
    public static bool Matches(ZevCyclePublicationResult p,ZevPublicationTarget t,ZevVerifiedPublication remote)=>Valid(p)&&Valid(remote,t)&&
        p.CycleId==t.Cycle.Id&&p.Revision==t.Cycle.Revision&&p.BundleSha256==t.Build.BundleSha256&&
        p.SourcePullNumber==t.Cycle.PullNumber&&p.SourceHeadSha==t.Cycle.HeadSha&&p.DraftPullNumber==remote.DraftPullNumber&&
        p.DraftHeadSha==remote.DraftHeadSha&&p.BaseBranch==remote.BaseBranch&&p.Branch==remote.Branch&&
        p.CandidateBlobSha==t.Build.CandidateBlobSha&&p.AttestationSha256==t.Build.AttestationSha256;

    // The signed payload digest, signer and receipt must match the immutable, already
    // verified build row. The file digest is metadata, not independently verified here.
    public static bool BodyMatches(string? body,ZevPublicationTarget t)
    {
        if(!Valid(t)||body is not {Length:>0 and <=16384})return false;
        var lines=body.Split('\n').Where(l=>l.StartsWith(EvidencePrefix,StringComparison.Ordinal)).ToArray();
        if(lines.Length!=1||lines[0].Length>2048)return false;
        try
        {
            using var doc=JsonDocument.Parse(lines[0][EvidencePrefix.Length..],new JsonDocumentOptions{AllowDuplicateProperties=false,MaxDepth=4});
            var p=doc.RootElement;
            string? Field(string key)=>p.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
            return p.ValueKind==JsonValueKind.Object&&p.EnumerateObject().Count()==7&&
                Field("cycle_id")==t.Cycle.Id.ToString("D")&&p.TryGetProperty("revision",out var revision)&&
                revision.ValueKind==JsonValueKind.Number&&revision.TryGetInt32(out var r)&&r==t.Cycle.Revision&&
                Field("bundle_sha256")==t.Build.BundleSha256&&Field("signer_sha256")==t.Build.SignerSha256&&
                Field("signed_payload_sha256")==t.Build.AttestationSha256&&Field("receipt_sha256")==t.Build.ReceiptSha256&&
                ZevEngineeringCyclePolicy.Hash(Field("attestation_file_sha256"));
        }
        catch(JsonException){return false;}
    }
}
