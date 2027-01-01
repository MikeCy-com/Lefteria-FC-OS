using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LefteriaFc.Api.Zev;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevNativeEvidenceChecks
{
    private static readonly JsonSerializerOptions Wire=new(){PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true};
    private static string Hash(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    // Transport/policy fixture only. Actual source/Z3/archive production is
    // exercised by the Node tests and the separate API-backed browser fixture.
    internal static async Task RunAsync(NpgsqlConnection connection,NpgsqlTransaction transaction,Guid cycle,
        string ownerDigest,string otherDigest,string managerDigest,string narrowDigest)
    {
        async Task<object?> Run(string sql,params (string Name,object Value)[] parameters)
        {
            await using var command=new NpgsqlCommand(sql,connection,transaction);
            foreach(var (name,value) in parameters)command.Parameters.AddWithValue(name,value);
            return await command.ExecuteScalarAsync();
        }
        async Task Refuse(string state,string sql,params (string Name,object Value)[] p)
        {
            await transaction.SaveAsync("native_refusal");
            try{await Run(sql,p);}
            catch(PostgresException e) when(e.SqlState==state)
            {await transaction.RollbackAsync("native_refusal");await transaction.ReleaseAsync("native_refusal");return;}
            throw new InvalidOperationException("Native evidence accepted an invalid publication or reader.");
        }
        const string read="SELECT zev.admin_read_native_evidence(@digest)::text";
        const string publish="SELECT zev.publish_native_evidence(@payload,@signature)";
        async Task<string> Read(string digest)=>(string)(await Run(read,("digest",digest))??throw new InvalidOperationException());
        await Run("SET LOCAL TimeZone='UTC'");
        var dossierText=(string)(await Run("SELECT zev.cycle_lineage_packet(@id,2)::text",("id",cycle))??throw new InvalidOperationException());
        using var dossier=JsonDocument.Parse(dossierText);var d=dossier.RootElement;
        using var build=JsonDocument.Parse(d.GetProperty("payload").GetString()!);
        var dossierHash=(string)(await Run("""
            SELECT encode(sha256(convert_to((SELECT '{'||string_agg(to_jsonb(e.key)::text||':'||e.value::text,','
              ORDER BY e.key COLLATE "C")||'}' FROM jsonb_each(@d::jsonb) e),'UTF8')),'hex')
            """,("d",dossierText))??throw new InvalidOperationException());
        using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);var der=key.ExportSubjectPublicKeyInfo();
        var pin=Convert.ToHexString(SHA256.HashData(der)).ToLowerInvariant();
        var settings=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["Zev:NativeEvidence:Enabled"]="true",["Zev:NativeEvidence:PublicKey"]=Convert.ToBase64String(der),
            ["Zev:NativeEvidence:SignerSha256"]=pin}).Build();
        var verifier=new ZevNativeEvidenceVerifier(settings);
        var built=build.RootElement.GetProperty("finished_at").GetDateTimeOffset();
        // The pre-existing v1 transport fixture allows a 1-second future build.
        // Native observations do not: wait for that actual timestamp to pass.
        var wait=built-DateTimeOffset.UtcNow;
        if(wait>TimeSpan.FromSeconds(2))throw new InvalidOperationException("Unexpected future fixture build.");
        if(wait>TimeSpan.Zero)await Task.Delay(wait+TimeSpan.FromMilliseconds(3));
        var now=DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        string Iso(DateTimeOffset at)=>at.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'",System.Globalization.CultureInfo.InvariantCulture);
        var data=new JsonObject{
            ["schema_version"]=1,["repository"]="MikeCy-com/Lefteria-FC-OS",["environment"]="preview",["report_id"]=Guid.NewGuid(),
            ["cycle_id"]=cycle,["revision"]=2,["bundle_sha256"]=d.GetProperty("bundle_sha256").GetString(),["lineage_dossier_sha256"]=dossierHash,
            ["source_pull_number"]=d.GetProperty("source_pull_number").GetInt32(),["draft_pull_number"]=d.GetProperty("draft_pull_number").GetInt32(),
            ["base_commit_sha"]=d.GetProperty("source_head_sha").GetString(),["candidate_commit_sha"]=d.GetProperty("draft_head_sha").GetString(),
            ["candidate_tree_sha"]=new string('f',40),["repaired_path"]=d.GetProperty("path").GetString(),
            ["build_attestation_payload_sha256"]=d.GetProperty("attestation_sha256").GetString(),
            ["build_attestation_file_sha256"]=Hash("synthetic canonical envelope file"),["build_signer_sha256"]=d.GetProperty("signer_sha256").GetString(),
            ["build_finished_at"]=build.RootElement.GetProperty("finished_at").GetString(),["source_evidence_sha256"]=Hash("source packet"),["source_context_sha256"]=Hash("source context"),
            ["source_evidence_signer_sha256"]=Hash("source purpose"),["source_path"]="native/budget.go",["source_blob_sha"]=new string('e',40),
            ["source_sha256"]=Hash("source bytes"),["contract_path"]="native/budget.contract.json",["contract_blob_sha"]=new string('d',40),
            ["contract_sha256"]=Hash("contract bytes"),["verifier_sha256"]=Hash("verifier"),["solver_sha256"]=Hash("solver"),
            ["query_sha256"]=Hash("query"),["source_checked_at"]=Iso(now),["source_expires_at"]=Iso(now.AddMinutes(5)),
            ["native_evidence_sha256"]=Hash("native packet"),["native_build_context_sha256"]=Hash("native context"),
            ["native_build_signer_sha256"]=Hash("native purpose"),["native_built_at"]=Iso(now),["native_expires_at"]=Iso(now.AddMinutes(4)),
            ["profile_id"]="go1.27.5-linux-amd64-package-v1",["artifact_kind"]="go_package_archive",["artifact_name"]="package.a",
            ["artifact_sha256"]=Hash("synthetic archive identity"),["artifact_size"]=512,["compiler_version"]="go1.27.5",
            ["compiler_sha256"]=ZevNativeEvidencePolicy.CompilerSha256,["recipe_sha256"]=Hash("recipe"),["target_os"]="linux",["target_arch"]="amd64",
            ["goamd64"]="v1",["import_path"]="zev/verified-source",["language_version"]="go1.23",["observed_at"]=Iso(now),
            ["valid_until"]=Iso(new[]{now.AddMinutes(2),built.AddHours(24)}.Min()),["observation_signer_sha256"]=pin,
            ["source_contract_verified"]=true,["compilation_observed"]=true,["artifact_provenance_verified"]=true,
            ["compiler_correctness_verified"]=false,["compiled_semantics_verified"]=false,["repaired_source_verified"]=false,["release_authorized"]=false};
        string Signature(string payload)=>Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(ZevNativeEvidencePolicy.Domain+payload),
            HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        var payload=data.ToJsonString();var signature=Signature(payload);
        Check.True(data.Count==60&&verifier.Available&&verifier.Verify(payload,signature,now) is not null,"Native report fixture invalid.");

        var migration=new ZevNativeEvidenceObservations();
        async Task Apply(IReadOnlyList<MigrationOperation> operations)
        {
            Check.True(operations.Count>0&&operations.All(x=>x is SqlOperation {SuppressTransaction:false}),"Native migration omitted a non-SQL operation.");
            foreach(var operation in operations.Cast<SqlOperation>())await Run(operation.Sql);
        }
        await transaction.SaveAsync("native_empty_recovery");
        Check.True(await Run("SELECT count(*)=0 FROM zev.native_evidence_observations") is true,"Native recovery fixture must start empty.");
        await Apply(migration.DownOperations);
        Check.True(await Run("SELECT to_regclass('zev.native_evidence_observations') IS NULL") is true,"Empty native Down did not remove table.");
        await Apply(migration.UpOperations);
        Check.True(await Run("SELECT relrowsecurity FROM pg_class WHERE oid='zev.native_evidence_observations'::regclass") is true&&
            await Run("""
              SELECT NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
                WHERE p.oid='zev.publish_native_evidence(text,text)'::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE')
              """) is true,
            "Native Up did not restore RLS and deny public publication.");
        await transaction.RollbackAsync("native_empty_recovery");await transaction.ReleaseAsync("native_empty_recovery");

        await Refuse("42501",read,("digest",managerDigest));await Refuse("42501",read,("digest",narrowDigest));
        await Refuse("42501",read,("digest",new string('0',64)));
        foreach(var field in new[]{"release_authorized","compiled_semantics_verified","compiler_correctness_verified","repaired_source_verified"})
        {
            var bad=(JsonObject)data.DeepClone();bad[field]=true;var text=bad.ToJsonString();
            Check.True(verifier.Verify(text,Signature(text),now) is null,"Native verifier accepted unsupported authority or proof.");
            await Refuse("22023",publish,("payload",text),("signature",Signature(text)));
        }
        foreach(var field in new[]{"bundle_sha256","lineage_dossier_sha256","candidate_commit_sha","build_attestation_payload_sha256"})
        {
            var bad=(JsonObject)data.DeepClone();bad[field]=new string('e',field=="candidate_commit_sha"?40:64);var text=bad.ToJsonString();
            await Refuse("55000",publish,("payload",text),("signature",Signature(text)));
        }
        var confused=(JsonObject)data.DeepClone();confused["build_attestation_payload_sha256"]=data["build_attestation_file_sha256"]!.DeepClone();
        await Refuse("55000",publish,("payload",confused.ToJsonString()),("signature",Signature(confused.ToJsonString())));
        var duplicate=payload[..^1]+",\"revision\":2}";
        await Refuse("22023",publish,("payload",duplicate),("signature",Signature(duplicate)));
        Check.True(verifier.Verify(duplicate,Signature(duplicate),now) is null&&verifier.Verify(payload+" ",signature,now) is null,
            "Native verifier accepted duplicate or altered payload bytes.");
        var extra=(JsonObject)data.DeepClone();extra["actor_id"]=Guid.NewGuid();var extraText=extra.ToJsonString();
        await Refuse("22023",publish,("payload",extraText),("signature",Signature(extraText)));
        Check.True(verifier.Verify(extraText,Signature(extraText),now) is null,"Host-supplied actor metadata accepted.");
        var record=JsonSerializer.Deserialize<ZevNativeEvidenceReport>(payload,Wire)!;
        var near=record with{BuildFinishedAt=now.AddHours(-24).AddSeconds(5),ValidUntil=now.AddSeconds(5)};
        Check.True(ZevNativeEvidencePolicy.Valid(near,now)&&!ZevNativeEvidencePolicy.Valid(near with{ValidUntil=now.AddMinutes(2)},now),
            "Original build24-hour expiry was not enforced independently of native context expiry.");
        Check.True(!ZevNativeEvidencePolicy.Valid(record with{ObservationSignerSha256=record.BuildSignerSha256},now)&&
            !ZevNativeEvidencePolicy.Valid(record with{ObservedAt=now.AddMilliseconds(1)},now),"Purpose reuse or future observation accepted.");
        Check.True(await Run(publish,("payload",payload),("signature",signature)) is true&&
            await Run(publish,("payload",payload),("signature",signature)) is false,"Native publication accepted replay.");
        var raw=await Read(ownerDigest);var board=verifier.VerifyBoard(raw,DateTimeOffset.UtcNow);
        Check.True(board is {Reports.Count:1}&&board.Reports[0].Status=="fresh"&&board.Reports[0].Report==record,
            "Native owner board did not preserve the signed report.");
        Check.True(verifier.VerifyBoard(await Read(otherDigest),DateTimeOffset.UtcNow) is {Reports.Count:0},"Cross-owner native metadata disclosed.");
        var expired=JsonNode.Parse(raw)!;expired["read_at"]=Iso(record.ValidUntil);
        Check.True(verifier.VerifyBoard(expired.ToJsonString(),record.ValidUntil) is {Reports:[{Status:"expired"}]},
            "Expired signed observation did not remain historical.");
        Check.True(verifier.VerifyBoard(raw,DateTimeOffset.UtcNow.AddMinutes(1)) is null,"Old database read incorrectly accepted as current.");
        foreach(var field in new[]{"payload_sha256","signature","report_id","current_binding"})
        {
            var bad=JsonNode.Parse(raw)!;bad["reports"]![0]![field]=field=="current_binding"?JsonValue.Create("true"):JsonValue.Create("invalid");
            Check.True(verifier.VerifyBoard(bad.ToJsonString(),DateTimeOffset.UtcNow) is null,"Malformed row left a partially trusted board.");
        }
        await transaction.SaveAsync("native_superseded");
        await Run("UPDATE zev.engineering_cycles SET state='cancelled',revision=3,bundle_sha256=NULL WHERE id=@id",("id",cycle));
        Check.True(verifier.VerifyBoard(await Read(ownerDigest),DateTimeOffset.UtcNow) is {Reports:[{Status:"superseded"}]} superseded&&
            superseded.Reports[0].Report==record,"Superseded cycle changed its historical observation.");
        await transaction.RollbackAsync("native_superseded");await transaction.ReleaseAsync("native_superseded");
        await Run("SET LOCAL TimeZone='Pacific/Honolulu'");
        Check.True(verifier.VerifyBoard(await Read(ownerDigest),DateTimeOffset.UtcNow) is {Reports:[{Status:"fresh"}]},
            "Caller timezone altered the closed dossier identity.");
        await Run("SET LOCAL TimeZone='UTC'");
        await transaction.SaveAsync("native_nonempty_recovery");
        try{await Apply(migration.DownOperations);throw new InvalidOperationException("Native Down destroyed immutable history.");}
        catch(PostgresException e) when(e.MessageText=="zev_native_evidence_requires_forward_recovery")
        {await transaction.RollbackAsync("native_nonempty_recovery");await transaction.ReleaseAsync("native_nonempty_recovery");}
        Check.True(verifier.VerifyBoard(await Read(ownerDigest),DateTimeOffset.UtcNow) is {Reports.Count:1},"Failed Down damaged observation history.");
        settings["Zev:NativeEvidence:Enabled"]="false";Check.True(!new ZevNativeEvidenceVerifier(settings).Available,"Native verifier enabled by default.");
    }
}
