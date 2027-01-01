using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevCycleEnqueue([property:JsonRequired] Guid RequestId,[property:JsonRequired] Guid InspectionId,
    [property:JsonRequired] int PullNumber,[property:JsonRequired] string CheckId,[property:JsonRequired] int LocationIndex,
    [property:JsonRequired] int Priority);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevCycleDispatchCommand([property:JsonRequired] Guid RequestId,[property:JsonRequired] Guid Id,
    [property:JsonRequired] int ExpectedRevision,[property:JsonRequired] bool Consent,bool AutoBuild=false);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevCycleControl([property:JsonRequired] Guid Id,[property:JsonRequired] int ExpectedRevision,
    [property:JsonRequired] string Action);
public sealed record ZevEngineeringCycle(Guid Id,Guid InspectionId,int PullNumber,string HeadSha,string CheckId,int LocationIndex,
    ZevEngineeringLocation Location,int Priority,string State,int Revision,int Attempts,DateTimeOffset CreatedAt,DateTimeOffset UpdatedAt,
    DateTimeOffset? LeaseUntil,string? BundleSha256);
public sealed record ZevCycleBoard(bool Enabled,IReadOnlyList<ZevEngineeringCycle> Cycles,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? RepairProvider=null);
public sealed record ZevCycleClaim(bool Claimed,ZevEngineeringCycle? Cycle);
public sealed record ZevCycleDispatch(bool Claimed,ZevEngineeringCycle? Cycle,ZevEngineeringRepairDraft? Draft,string? BundleJson);

public static class ZevEngineeringCyclePolicy
{
    public static bool Hash(string? value)=>value is {Length:64}&&value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    public static bool Valid(ZevCycleEnqueue c)=>c.RequestId!=Guid.Empty&&c.Priority is 0 or 1&&
        ZevEngineeringPolicy.Valid(new ZevEngineeringSourceCommand(c.InspectionId,c.PullNumber,c.CheckId,c.LocationIndex));
    public static bool Valid(ZevCycleDispatchCommand c)=>c.RequestId!=Guid.Empty&&c.Id!=Guid.Empty&&c.ExpectedRevision is >=0 and <=3&&c.Consent;
    public static bool Valid(ZevCycleControl c)=>c.Id!=Guid.Empty&&c.ExpectedRevision is >=0 and <=6&&c.Action is "cancel" or "retry";
    public static ZevEngineeringSourceCommand Source(ZevEngineeringCycle c)=>new(c.InspectionId,c.PullNumber,c.CheckId,c.LocationIndex);
    public static ZevEngineeringRepairTarget Target(ZevEngineeringCycle c)=>new(c.HeadSha,c.CheckId,"failure",c.Location);
    public static bool Valid(ZevEngineeringCycle c)=>c is not null&&c.Id!=Guid.Empty&&ZevEngineeringPolicy.Valid(Source(c))&&
        ZevEngineeringRepairPolicy.Valid(Target(c))&&c.Priority is 0 or 1&&c.Revision is >=0 and <=6&&
        c.Attempts is >=0 and <=2&&c.Revision>=c.Attempts&&c.UpdatedAt>=c.CreatedAt&&
        (c.State=="drafting"?c.Attempts>0&&c.LeaseUntil is { } lease&&lease>c.UpdatedAt:c.LeaseUntil is null)&&
        (c.State=="awaiting_build"?c.Attempts>0&&Hash(c.BundleSha256):c.BundleSha256 is null)&&
        (c.State switch
        {
            "queued"=>c.Attempts<2,
            "drafting" or "awaiting_build" or "inconclusive" or "failed"=>c.Attempts>0,
            "cancelled"=>true,
            _=>false
        });
    public static bool Valid(IReadOnlyList<ZevEngineeringCycle> rows)=>rows is {Count:<=50}&&rows.All(Valid)&&
        rows.Select(c=>c.Id).Distinct().Count()==rows.Count;
    public static bool Valid(ZevCycleClaim c)=>c.Cycle is null?!c.Claimed:Valid(c.Cycle)&&(!c.Claimed||c.Cycle.State=="drafting");
    public static bool Live(ZevEngineeringCycle reserved,IReadOnlyList<ZevEngineeringCycle> rows)=>
        rows.Any(c=>c.Id==reserved.Id&&c.Revision==reserved.Revision&&c.Attempts==reserved.Attempts&&
            c.State=="drafting"&&c.LeaseUntil>DateTimeOffset.UtcNow);

    // Bytes returned to the owner are the exact bytes hashed in the durable queue.
    // The application stores only the digest, never source, model text or patch bytes.
    public static string Bundle(ZevEngineeringRepairDraft draft)=>JsonSerializer.Serialize(new{
        schema_version=1,repository=ZevEngineeringPolicy.Repository,head_sha=draft.HeadSha,check_id=draft.CheckId,
        path=draft.Path,start_line=draft.StartLine,original_lines=draft.OriginalLines,
        replacement_lines=draft.ReplacementLines,error_codes=draft.ErrorCodes
    })+"\n";
    public static string Digest(string bundle)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(bundle))).ToLowerInvariant();
}
