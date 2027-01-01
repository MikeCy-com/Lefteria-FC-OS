using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

public sealed class ZevCycleHistoryVerifier
{
    private readonly byte[]? publicKey;
    private static readonly UTF8Encoding Utf8=new(false,true);
    private static readonly JsonSerializerOptions Wire=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        NumberHandling=JsonNumberHandling.Strict,RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,MaxDepth=8
    };
    public ZevCycleHistoryVerifier(IConfiguration config)
    {
        if(!string.Equals(config["Zev:CycleHistory:Enabled"],"true",StringComparison.OrdinalIgnoreCase)||
            config["Zev:CycleHistory:PublicKey"] is not {Length:>0 and <=512} configured||
            config["Zev:CycleHistory:SignerSha256"] is not {Length:64} pin)return;
        try
        {
            var bytes=Convert.FromBase64String(configured);
            using var key=ECDsa.Create();key.ImportSubjectPublicKeyInfo(bytes,out var read);
            if(read!=bytes.Length||key.KeySize!=256||key.ExportParameters(false).Curve.Oid.Value!="1.2.840.10045.3.1.7"||
                !key.ExportSubjectPublicKeyInfo().SequenceEqual(bytes)||Hash(bytes)!=pin)return;
            publicKey=bytes;
        }
        catch(Exception){/* Remain disabled on malformed configuration. */}
    }
    public bool Available=>publicKey is not null;
    private static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    public ZevCycleHistoryReport? Verify(string? payload,string? signature,DateTimeOffset now)
    {
        if(publicKey is null||payload is not {Length:>0 and <=8192}||signature is not {Length:88})return null;
        try
        {
            var bytes=Utf8.GetBytes(payload);var sig=Convert.FromBase64String(signature);
            if(bytes.Length>8192||sig.Length!=64||Convert.ToBase64String(sig)!=signature)return null;
            using var key=ECDsa.Create();key.ImportSubjectPublicKeyInfo(publicKey,out _);
            if(!key.VerifyData(Utf8.GetBytes(ZevCycleHistoryPolicy.Domain+payload),sig,HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation))return null;
            using var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{AllowDuplicateProperties=false,MaxDepth=8});
            var report=doc.RootElement.Deserialize<ZevCycleHistoryReport>(Wire);
            return report is not null&&ZevCycleHistoryPolicy.Valid(report,now)?report:null;
        }
        catch(Exception){return null;}
    }
    public ZevCycleHistoryBoard? VerifyBoard(string raw,DateTimeOffset now)
    {
        if(!Available||raw.Length>1000000)return null;
        try
        {
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{AllowDuplicateProperties=false,MaxDepth=8});
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Array||root.GetArrayLength()>50)return null;
            var reports=new List<ZevCycleHistoryReport>();var seen=new HashSet<Guid>();
            foreach(var e in root.EnumerateArray())
            {
                if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=7)return null;
                var payload=e.GetProperty("payload").GetString();
                var report=Verify(payload,e.GetProperty("signature").GetString(),now);
                if(report is null||payload is null||!seen.Add(report.ReportId)||
                    e.GetProperty("report_id").GetGuid()!=report.ReportId||e.GetProperty("cycle_id").GetGuid()!=report.CycleId||
                    e.GetProperty("revision").GetInt32()!=report.Revision||
                    e.GetProperty("checked_at").GetDateTimeOffset()!=report.CheckedAt||
                    e.GetProperty("payload_sha256").GetString()!=Hash(Utf8.GetBytes(payload))||
                    (reports.Count>0&&reports[^1].CheckedAt<report.CheckedAt))return null;
                reports.Add(report);
            }
            return new ZevCycleHistoryBoard(true,reports);
        }
        catch(Exception){return null;}
    }
}
