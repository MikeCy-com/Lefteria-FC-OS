using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

public sealed class ZevReleaseStatusVerifier
{
    private readonly byte[]? publicKey;
    private static readonly UTF8Encoding Utf8=new(false,true);
    private static readonly JsonSerializerOptions Wire=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        NumberHandling=JsonNumberHandling.Strict,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,MaxDepth=8
    };
    public ZevReleaseStatusVerifier(IConfiguration configuration)
    {
        if(!string.Equals(configuration["Zev:Release:StatusEnabled"],"true",StringComparison.OrdinalIgnoreCase))return;
        if(configuration["Zev:Release:StatusPublicKey"] is not {Length:>0 and <=512} configured||
            configuration["Zev:Release:StatusSignerSha256"] is not {Length:64} pin)return;
        try
        {
            var bytes=Convert.FromBase64String(configured);
            using var key=ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(bytes,out var read);
            if(read!=bytes.Length||key.KeySize!=256||key.ExportParameters(false).Curve.Oid.Value!="1.2.840.10045.3.1.7"||
                !key.ExportSubjectPublicKeyInfo().SequenceEqual(bytes)||
                Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()!=pin)return;
            publicKey=bytes;
        }
        catch(Exception){/* Remain disabled on invalid configuration. */}
    }
    public bool Available=>publicKey is not null;
    public ZevReleaseReport? Verify(string? payload,string? signature,DateTimeOffset now)
    {
        if(publicKey is null||payload is not {Length:>0 and <=8192}||signature is not {Length:88})return null;
        try
        {
            var bytes=Utf8.GetBytes(payload);
            var sig=Convert.FromBase64String(signature);
            if(bytes.Length>8192||sig.Length!=64||Convert.ToBase64String(sig)!=signature)return null;
            using var key=ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(publicKey,out _);
            if(!key.VerifyData(Utf8.GetBytes(ZevReleaseStatusPolicy.Domain+payload),sig,HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation))return null;
            using var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{AllowDuplicateProperties=false,MaxDepth=8});
            var report=doc.RootElement.Deserialize<ZevReleaseReport>(Wire);
            return report is not null&&ZevReleaseStatusPolicy.Valid(report,now)?report:null;
        }
        catch(Exception){return null;}
    }
    public ZevReleaseBoard? VerifyBoard(string raw,DateTimeOffset now)
    {
        if(!Available||raw.Length>1000000)return null;
        try
        {
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{AllowDuplicateProperties=false,MaxDepth=8});
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object||root.EnumerateObject().Count()!=2||
                !root.TryGetProperty("latest",out var latest)||!root.TryGetProperty("history",out var history)||
                history.ValueKind!=JsonValueKind.Array||history.GetArrayLength()>50)return null;
            ZevReleaseReport? Read(JsonElement e)
            {
                if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=2||
                    !e.TryGetProperty("payload",out var p)||p.ValueKind!=JsonValueKind.String||
                    !e.TryGetProperty("signature",out var s)||s.ValueKind!=JsonValueKind.String)return null;
                return Verify(p.GetString(),s.GetString(),now);
            }
            if(latest.ValueKind==JsonValueKind.Null)
                return history.GetArrayLength()==0?new ZevReleaseBoard(true,false,null,[]):null;
            var current=Read(latest);if(current is null||history.GetArrayLength()==0)return null;
            var rows=new List<ZevReleaseReport>();long previous=long.MaxValue;
            foreach(var item in history.EnumerateArray())
            {
                var report=Read(item);
                if(report is null||report.Sequence>=previous||report.Sequence>current.Sequence||
                    report.ReportedAt>current.ReportedAt||(rows.Count>0&&report.ReportedAt>rows[^1].ReportedAt))return null;
                previous=report.Sequence;rows.Add(report);
            }
            var newest=rows[0];
            if(newest.ReleaseId!=current.ReleaseId||newest.PlanSha256!=current.PlanSha256||newest.State!=current.State||
                (newest.Sequence==current.Sequence&&newest!=current))return null;
            return new ZevReleaseBoard(true,ZevReleaseStatusPolicy.Fresh(current,now),current,rows);
        }
        catch(Exception){return null;}
    }
}
