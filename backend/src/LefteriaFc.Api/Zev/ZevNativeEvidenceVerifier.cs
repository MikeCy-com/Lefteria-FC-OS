using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

public sealed class ZevNativeEvidenceVerifier
{
    private readonly byte[]? publicKey;
    private readonly string? signerPin;
    private static readonly UTF8Encoding Utf8=new(false,true);
    private static readonly JsonSerializerOptions Wire=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        NumberHandling=JsonNumberHandling.Strict,RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,MaxDepth=8
    };
    public ZevNativeEvidenceVerifier(IConfiguration config)
    {
        if(!string.Equals(config["Zev:NativeEvidence:Enabled"],"true",StringComparison.OrdinalIgnoreCase)||
            config["Zev:NativeEvidence:PublicKey"] is not {Length:>0 and <=512} configured||
            config["Zev:NativeEvidence:SignerSha256"] is not {Length:64} pin)return;
        try
        {
            var bytes=Convert.FromBase64String(configured);
            using var key=ECDsa.Create();key.ImportSubjectPublicKeyInfo(bytes,out var read);
            if(read!=bytes.Length||key.KeySize!=256||key.ExportParameters(false).Curve.Oid.Value!="1.2.840.10045.3.1.7"||
                !key.ExportSubjectPublicKeyInfo().SequenceEqual(bytes)||Hash(bytes)!=pin)return;
            publicKey=bytes;signerPin=pin;
        }
        catch(Exception){/* Malformed or absent configuration stays disabled. */}
    }
    public bool Available=>publicKey is not null;
    private static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    public ZevNativeEvidenceReport? Verify(string? payload,string? signature,DateTimeOffset readAt)
    {
        if(publicKey is null||payload is not {Length:>0 and <=8192}||signature is not {Length:88})return null;
        try
        {
            var bytes=Utf8.GetBytes(payload);var sig=Convert.FromBase64String(signature);
            if(bytes.Length>8192||sig.Length!=64||Convert.ToBase64String(sig)!=signature)return null;
            using var key=ECDsa.Create();key.ImportSubjectPublicKeyInfo(publicKey,out _);
            if(!key.VerifyData(Utf8.GetBytes(ZevNativeEvidencePolicy.Domain+payload),sig,HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation))return null;
            using var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{AllowDuplicateProperties=false,MaxDepth=8});
            var report=doc.RootElement.Deserialize<ZevNativeEvidenceReport>(Wire);
            return report is not null&&report.ObservationSignerSha256==signerPin&&ZevNativeEvidencePolicy.Valid(report,readAt)?report:null;
        }
        catch(Exception){return null;}
    }
    public ZevNativeEvidenceBoard? VerifyBoard(string raw,DateTimeOffset now)
    {
        if(!Available||raw.Length>1000000)return null;
        try
        {
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{AllowDuplicateProperties=false,MaxDepth=8});
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object||root.EnumerateObject().Count()!=2)return null;
            var readAt=root.GetProperty("read_at").GetDateTimeOffset();var rows=root.GetProperty("reports");
            if(readAt.Offset!=TimeSpan.Zero||readAt<=DateTimeOffset.UnixEpoch||readAt>now||now-readAt>TimeSpan.FromSeconds(30)||
                rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength()>50)return null;
            var reports=new List<ZevNativeEvidenceRow>();var seen=new HashSet<Guid>();
            foreach(var e in rows.EnumerateArray())
            {
                if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=8)return null;
                var payload=e.GetProperty("payload").GetString();var report=Verify(payload,e.GetProperty("signature").GetString(),readAt);
                if(report is null||payload is null||!seen.Add(report.ReportId)||e.GetProperty("report_id").GetGuid()!=report.ReportId||
                    e.GetProperty("cycle_id").GetGuid()!=report.CycleId||e.GetProperty("revision").GetInt32()!=report.Revision||
                    e.GetProperty("observed_at").GetDateTimeOffset()!=report.ObservedAt||
                    e.GetProperty("payload_sha256").GetString()!=Hash(Utf8.GetBytes(payload))||
                    (reports.Count>0&&reports[^1].Report.ObservedAt<report.ObservedAt))return null;
                // This flag is a fresh database projection, never part of the
                // immutable signed report and never inferred from its metadata.
                var current=e.GetProperty("current_binding").GetBoolean();
                reports.Add(new(report,!current?"superseded":readAt>=report.ValidUntil?"expired":"fresh"));
            }
            return new(true,readAt,reports);
        }
        catch(Exception){return null;}
    }
}
