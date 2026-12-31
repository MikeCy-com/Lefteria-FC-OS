using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevCycleBuildCommand([property:JsonRequired] string Payload,[property:JsonRequired] string Signature);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevCycleBuildPayload(int SchemaVersion,Guid CycleId,int Revision,string BundleSha256,string HeadSha,
    string CheckId,string Path,string Profile,string ImageId,string BaseBlobSha,string CandidateBlobSha,
    string PatchSha256,string ArchiveSha256,string ReceiptSha256,string State,int? ExitCode,
    bool ContainerRemoved,bool RepositoryModified,bool FullCiVerified,bool ReleaseAuthorized,DateTimeOffset FinishedAt);

public sealed record ZevCycleBuildResult(Guid CycleId,int Revision,string BundleSha256,string State,int? ExitCode,
    string Profile,string ImageId,string CandidateBlobSha,string PatchSha256,string ReceiptSha256,
    string SignerSha256,string AttestationSha256,DateTimeOffset FinishedAt,DateTimeOffset RecordedAt);

public sealed record ZevCycleBuildBoard(bool Enabled,IReadOnlyList<ZevCycleBuildResult> Builds,bool DispatchEnabled,IReadOnlyList<ZevBuildDispatchStatus> Dispatches);
public sealed record ZevVerifiedBuild(ZevCycleBuildPayload Payload,string PayloadText,string Signature,string SignerSha256,string AttestationSha256);

public static class ZevEngineeringBuildPolicy
{
    public const string Domain="ZEV_BUILD_ATTESTATION_V1\n";
    public static bool Image(string? v)=>v is {Length:71}&&v.StartsWith("sha256:",StringComparison.Ordinal)&&ZevEngineeringCyclePolicy.Hash(v[7..]);
    public static bool Outcome(string? state,int? exitCode)=>state switch
    {
        "profile_passed"=>exitCode==0,
        "profile_failed"=>exitCode is >=1 and <=255,
        "timed_out" or "unconfirmed"=>exitCode is null,
        _=>false
    };
    public static bool Valid(ZevCycleBuildPayload p)=>p is not null&&p.SchemaVersion==1&&p.CycleId!=Guid.Empty&&
        p.Revision is 2 or 5&&ZevEngineeringCyclePolicy.Hash(p.BundleSha256)&&ZevEngineeringPolicy.Sha(p.HeadSha)&&
        ZevEngineeringPolicy.CheckId(p.CheckId)&&ZevEngineeringRepairPolicy.PathAllowed(p.Path)&&
        p.Profile==(p.Path.StartsWith("backend/",StringComparison.Ordinal)?"backend":"frontend")&&Image(p.ImageId)&&
        ZevEngineeringPolicy.Sha(p.BaseBlobSha)&&ZevEngineeringPolicy.Sha(p.CandidateBlobSha)&&p.BaseBlobSha!=p.CandidateBlobSha&&
        ZevEngineeringCyclePolicy.Hash(p.PatchSha256)&&ZevEngineeringCyclePolicy.Hash(p.ArchiveSha256)&&
        ZevEngineeringCyclePolicy.Hash(p.ReceiptSha256)&&Outcome(p.State,p.ExitCode)&&p.ContainerRemoved&&!p.RepositoryModified&&
        !p.FullCiVerified&&!p.ReleaseAuthorized&&p.FinishedAt.Offset==TimeSpan.Zero;

    public static bool Matches(ZevCycleBuildPayload p,ZevEngineeringCycle c,DateTimeOffset now)=>
        Valid(p)&&ZevEngineeringCyclePolicy.Valid(c)&&c.State=="awaiting_build"&&p.CycleId==c.Id&&p.Revision==c.Revision&&
        p.BundleSha256==c.BundleSha256&&p.HeadSha==c.HeadSha&&p.CheckId==c.CheckId&&p.Path==c.Location.Path&&
        p.FinishedAt>=c.UpdatedAt&&p.FinishedAt<=now.AddMinutes(5)&&p.FinishedAt>=now.AddHours(-24);

    public static bool Valid(ZevCycleBuildResult r)=>r is not null&&r.CycleId!=Guid.Empty&&r.Revision is 2 or 5&&
        ZevEngineeringCyclePolicy.Hash(r.BundleSha256)&&Outcome(r.State,r.ExitCode)&&r.Profile is "backend" or "frontend"&&
        Image(r.ImageId)&&ZevEngineeringPolicy.Sha(r.CandidateBlobSha)&&ZevEngineeringCyclePolicy.Hash(r.PatchSha256)&&
        ZevEngineeringCyclePolicy.Hash(r.ReceiptSha256)&&ZevEngineeringCyclePolicy.Hash(r.SignerSha256)&&
        ZevEngineeringCyclePolicy.Hash(r.AttestationSha256)&&r.FinishedAt<=r.RecordedAt.AddMinutes(5);

    public static bool Valid(IReadOnlyList<ZevCycleBuildResult> rows)=>rows is {Count:<=50}&&rows.All(Valid)&&
        rows.Select(r=>r.CycleId).Distinct().Count()==rows.Count;
}
