using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

/// <summary>Verifies a separately trusted runner's P-256 attestation.
/// No private key, arbitrary runner dispatch, source, logs or release authority.</summary>
public sealed class ZevEngineeringBuildVerifier
{
    private readonly byte[]? publicKey;
    private readonly string? signer;
    private static readonly UTF8Encoding Utf8=new(false,true);
    private static readonly JsonSerializerOptions Wire=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,MaxDepth=8
    };

    public ZevEngineeringBuildVerifier(IConfiguration configuration)
    {
        if(!string.Equals(configuration["Zev:Engineering:BuildEvidenceEnabled"],"true",StringComparison.OrdinalIgnoreCase))return;
        var configured=configuration["Zev:Engineering:BuildVerifierPublicKey"];
        if(configured is not {Length:>0 and <=512})return;
        try
        {
            var bytes=Convert.FromBase64String(configured);
            using var key=ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(bytes,out var read);
            if(read!=bytes.Length||key.KeySize!=256||key.ExportParameters(false).Curve.Oid.Value!="1.2.840.10045.3.1.7"||
                !key.ExportSubjectPublicKeyInfo().SequenceEqual(bytes))return;
            publicKey=bytes;signer=Hash(bytes);
        }
        catch(Exception){/* Invalid configuration remains unavailable. */}
    }
    public bool Available=>publicKey is not null&&signer is not null;
    public bool Trusts(string hash)=>Available&&string.Equals(signer,hash,StringComparison.Ordinal);

    public ZevVerifiedBuild? Verify(ZevCycleBuildCommand input)=>VerifyCore(input,ZevEngineeringBuildPolicy.Domain);
    public ZevVerifiedBuild? VerifyFollowup(ZevCycleBuildCommand input)=>VerifyCore(input,ZevEngineeringFollowupRetestPolicy.Domain);
    private ZevVerifiedBuild? VerifyCore(ZevCycleBuildCommand input,string domain)
    {
        if(!Available||publicKey is null||signer is null||input.Payload is not {Length:>0 and <=8192}||
            input.Signature is not {Length:88})return null;
        try
        {
            var bytes=Utf8.GetBytes(input.Payload);
            var signature=Convert.FromBase64String(input.Signature);
            if(bytes.Length>8192||signature.Length!=64||Convert.ToBase64String(signature)!=input.Signature)return null;
            using var key=ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(publicKey,out _);
            if(!key.VerifyData(Utf8.GetBytes(domain+input.Payload),signature,
                HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation))return null;
            using var document=JsonDocument.Parse(bytes,new JsonDocumentOptions{AllowDuplicateProperties=false,MaxDepth=8});
            var payload=document.RootElement.Deserialize<ZevCycleBuildPayload>(Wire);
            return payload is not null&&ZevEngineeringBuildPolicy.Valid(payload)?
                new(payload,input.Payload,input.Signature,signer,Hash(bytes)):null;
        }
        catch(Exception){return null;} // Never log upstream payload or key material.
    }

    private static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
