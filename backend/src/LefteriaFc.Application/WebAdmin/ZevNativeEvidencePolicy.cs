namespace LefteriaFc.Application.WebAdmin;

public sealed record ZevNativeEvidenceReport(
    int SchemaVersion,string Repository,string Environment,Guid ReportId,Guid CycleId,int Revision,string BundleSha256,string LineageDossierSha256,
    int SourcePullNumber,int DraftPullNumber,string BaseCommitSha,string CandidateCommitSha,string CandidateTreeSha,string RepairedPath,
    string BuildAttestationPayloadSha256,string BuildAttestationFileSha256,string BuildSignerSha256,DateTimeOffset BuildFinishedAt,
    string SourceEvidenceSha256,string SourceContextSha256,string SourceEvidenceSignerSha256,string SourcePath,string SourceBlobSha,
    string SourceSha256,string ContractPath,string ContractBlobSha,string ContractSha256,string VerifierSha256,string SolverSha256,
    string QuerySha256,DateTimeOffset SourceCheckedAt,DateTimeOffset SourceExpiresAt,string NativeEvidenceSha256,
    string NativeBuildContextSha256,string NativeBuildSignerSha256,DateTimeOffset NativeBuiltAt,DateTimeOffset NativeExpiresAt,
    string ProfileId,string ArtifactKind,string ArtifactName,string ArtifactSha256,int ArtifactSize,string CompilerVersion,
    string CompilerSha256,string RecipeSha256,string TargetOs,string TargetArch,string Goamd64,string ImportPath,string LanguageVersion,
    DateTimeOffset ObservedAt,DateTimeOffset ValidUntil,string ObservationSignerSha256,bool SourceContractVerified,bool CompilationObserved,
    bool ArtifactProvenanceVerified,bool CompilerCorrectnessVerified,bool CompiledSemanticsVerified,bool RepairedSourceVerified,bool ReleaseAuthorized);
public sealed record ZevNativeEvidenceRow(ZevNativeEvidenceReport Report,string Status);
public sealed record ZevNativeEvidenceBoard(bool Configured,DateTimeOffset ReadAt,IReadOnlyList<ZevNativeEvidenceRow> Reports);

public static class ZevNativeEvidencePolicy
{
    public const string Domain="ZEV_NATIVE_EVIDENCE_OBSERVATION_V1\n";
    public const string CompilerSha256="328e7d5a1f90e7d90b553255c1e45ba4196254b2b5fccab2f07bfb5f981faf1f";
    private static bool Sha(string? v,int length)=>v is not null&&v.Length==length&&v.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool Time(DateTimeOffset v)=>v.Offset==TimeSpan.Zero&&v>DateTimeOffset.UnixEpoch;
    private static bool Path(string? v)=>v is {Length:>0 and <=512}&&v.Split('/').All(s=>s.Length>0&&
        (char.IsAsciiLetterOrDigit(s[0])||s[0]=='_')&&s.All(c=>char.IsAsciiLetterOrDigit(c)||c is '_' or '.' or '-')&&
        !s.Equals(".git",StringComparison.OrdinalIgnoreCase));

    // Historical records remain valid after expiry. Only the separate database
    // projection can describe whether their original tuple still matches now.
    public static bool Valid(ZevNativeEvidenceReport r,DateTimeOffset readAt)
    {
        if(r is null||!Time(readAt)||r.SchemaVersion!=1||r.Repository!="MikeCy-com/Lefteria-FC-OS"||r.Environment!="preview"||
            r.ReportId==Guid.Empty||r.CycleId==Guid.Empty||r.Revision is not (2 or 5)||r.SourcePullNumber<1||r.DraftPullNumber<1||
            r.SourcePullNumber==r.DraftPullNumber||r.BaseCommitSha==r.CandidateCommitSha||
            !new[]{r.BaseCommitSha,r.CandidateCommitSha,r.CandidateTreeSha,r.SourceBlobSha,r.ContractBlobSha}.All(v=>Sha(v,40))||
            !new[]{r.BundleSha256,r.LineageDossierSha256,r.BuildAttestationPayloadSha256,r.BuildAttestationFileSha256,r.BuildSignerSha256,r.SourceEvidenceSha256,
                r.SourceContextSha256,r.SourceEvidenceSignerSha256,r.SourceSha256,r.ContractSha256,r.VerifierSha256,r.SolverSha256,
                r.QuerySha256,r.NativeEvidenceSha256,r.NativeBuildContextSha256,r.NativeBuildSignerSha256,r.ArtifactSha256,
                r.CompilerSha256,r.RecipeSha256,r.ObservationSignerSha256}.All(v=>Sha(v,64))||
            new[]{r.BuildSignerSha256,r.SourceEvidenceSignerSha256,r.NativeBuildSignerSha256,r.ObservationSignerSha256}.Distinct().Count()!=4||
            !Path(r.SourcePath)||!Path(r.ContractPath)||!Path(r.RepairedPath)||!r.SourcePath.EndsWith(".go",StringComparison.Ordinal)||
            !r.ContractPath.EndsWith(".json",StringComparison.Ordinal)||new[]{r.SourcePath,r.ContractPath,r.RepairedPath}.Distinct().Count()!=3||
            r.ProfileId!="go1.27.5-linux-amd64-package-v1"||r.CompilerVersion!="go1.27.5"||r.CompilerSha256!=CompilerSha256||
            r.ArtifactKind!="go_package_archive"||r.ArtifactName!="package.a"||r.ArtifactSize is <256 or >1048576||
            r.TargetOs!="linux"||r.TargetArch!="amd64"||r.Goamd64!="v1"||r.ImportPath!="zev/verified-source"||r.LanguageVersion!="go1.23"||
            !r.SourceContractVerified||!r.CompilationObserved||!r.ArtifactProvenanceVerified||r.CompilerCorrectnessVerified||
            r.CompiledSemanticsVerified||r.RepairedSourceVerified||r.ReleaseAuthorized)return false;
        if(!new[]{r.BuildFinishedAt,r.SourceCheckedAt,r.SourceExpiresAt,r.NativeBuiltAt,r.NativeExpiresAt,r.ObservedAt,r.ValidUntil}.All(Time)||
            r.BuildFinishedAt>r.SourceCheckedAt||r.SourceCheckedAt>r.NativeBuiltAt||r.NativeBuiltAt>r.ObservedAt||r.ObservedAt>readAt||
            r.SourceExpiresAt<=r.SourceCheckedAt||r.SourceExpiresAt-r.SourceCheckedAt>TimeSpan.FromMinutes(10)||
            r.NativeExpiresAt<=r.NativeBuiltAt||r.NativeExpiresAt-r.NativeBuiltAt>TimeSpan.FromMinutes(10)||
            r.NativeExpiresAt>r.SourceExpiresAt||r.ValidUntil<=r.ObservedAt)return false;
        try
        {
            return r.ValidUntil==new[]{r.SourceExpiresAt,r.NativeExpiresAt,r.BuildFinishedAt.AddHours(24),r.ObservedAt.AddMinutes(2)}.Min();
        }
        catch(ArgumentOutOfRangeException){return false;}
    }
}
