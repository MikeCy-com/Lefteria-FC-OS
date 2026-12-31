using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevEngineeringCommand([property:JsonRequired] Guid RequestId);
public sealed record ZevEngineeringLocation(string Path,int StartLine,int EndLine,string Level);
public sealed record ZevEngineeringFailure(string CheckId,string? Name,string Conclusion,IReadOnlyList<ZevEngineeringLocation>? Locations);
public sealed record ZevEngineeringChecks(int Total,int Observed,int Success,int Failure,int Pending,int Other,
    IReadOnlyList<ZevEngineeringFailure>? FailureDetails=null);
public sealed record ZevEngineeringPull(int Number,string Title,string HeadSha,bool Draft,
    DateTimeOffset CreatedAt,DateTimeOffset UpdatedAt,ZevEngineeringChecks? Checks);
public sealed record ZevEngineeringResult(string MainSha,IReadOnlyList<ZevEngineeringPull> Pulls);
public sealed record ZevEngineeringInspection(Guid Id,string State,DateTimeOffset RequestedAt,DateTimeOffset? FinishedAt,
    string? MainSha,IReadOnlyList<ZevEngineeringPull> Pulls);
public sealed record ZevEngineeringIntake(bool Claimed,ZevEngineeringInspection Inspection);
public sealed record ZevEngineeringHistory(int Total,IReadOnlyList<ZevEngineeringInspection> Inspections);
public sealed record ZevEngineeringBoard(bool Enabled,int Total,IReadOnlyList<ZevEngineeringInspection> Inspections);

public static class ZevEngineeringPolicy
{
    public const string Repository="MikeCy-com/Lefteria-FC-OS";
    public static bool Sha(string? sha)=>sha is {Length:40}&&sha.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    public static bool Valid(ZevEngineeringCommand command)=>command.RequestId!=Guid.Empty;
    public static bool Valid(ZevEngineeringChecks c)=>c.Total>=0&&c.Observed==Math.Min(c.Total,20)&&
        c.Success>=0&&c.Failure>=0&&c.Pending>=0&&c.Other>=0&&
        (long)c.Success+c.Failure+c.Pending+c.Other==c.Observed&&
        (c.FailureDetails is null||(c.FailureDetails.Count==Math.Min(c.Failure,5)&&
          c.FailureDetails.All(Valid)&&c.FailureDetails.Select(f=>f.CheckId).Distinct(StringComparer.Ordinal).Count()==c.FailureDetails.Count));
    public static bool CheckId(string? id)=>id is {Length:>0 and <=19}&&id[0]!='0'&&
        id.All(char.IsAsciiDigit)&&long.TryParse(id,System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,out var number)&&number>0;
    public static bool FailureConclusion(string? conclusion)=>conclusion is "failure" or "timed_out" or "action_required" or "startup_failure";
    public static bool Valid(ZevEngineeringFailure f)=>f is not null&&CheckId(f.CheckId)&&FailureConclusion(f.Conclusion)&&
        (f.Name is null||(f.Name.Length is >0 and <=120&&f.Name==f.Name.Trim()&&
          !f.Name.Any(c=>char.IsControl(c)||char.IsSurrogate(c))))&&
        (f.Locations is null||(f.Locations.Count<=5&&f.Locations.All(Valid)&&f.Locations.Distinct().Count()==f.Locations.Count));
    public static bool SourcePath(string? path)=>path is {Length:>0 and <=200}&&path.Split('/').All(segment=>
        segment.Length>0&&segment!="."&&segment!=".."&&segment.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '_' or '-'));
    public static bool Valid(ZevEngineeringLocation location)=>location is not null&&SourcePath(location.Path)&&
        location.StartLine>0&&location.EndLine>=location.StartLine&&location.Level is "failure" or "warning" or "notice";
    public static bool Valid(ZevEngineeringPull p)=>p.Number>0&&p.Title is {Length:>0 and <=256}&&
        p.Title==p.Title.Trim()&&!p.Title.Any(c=>char.IsControl(c)||char.IsSurrogate(c))&&Sha(p.HeadSha)&&
        p.UpdatedAt>=p.CreatedAt&&(p.Checks is null||Valid(p.Checks));
    public static bool Valid(ZevEngineeringResult r)=>Sha(r.MainSha)&&r.Pulls is {Count:<=5}&&
        r.Pulls.All(Valid)&&r.Pulls.Select(p=>p.Number).Distinct().Count()==r.Pulls.Count&&
        r.Pulls.Select(p=>p.CreatedAt).SequenceEqual(r.Pulls.Select(p=>p.CreatedAt).Order());
    public static bool Valid(ZevEngineeringInspection i)
    {
        if(i.Id==Guid.Empty||i.Pulls is null)return false;
        if(i.State=="reserved")return i.FinishedAt is null&&i.MainSha is null&&i.Pulls.Count==0;
        if(i.FinishedAt is null||i.FinishedAt<i.RequestedAt)return false;
        return i.State=="failed"?i.MainSha is null&&i.Pulls.Count==0:
            i.State=="completed"&&i.MainSha is { } sha&&Valid(new ZevEngineeringResult(sha,i.Pulls));
    }
    public static bool Valid(ZevEngineeringHistory history)=>history.Total is >=0 and <=1000&&
        history.Inspections is not null&&history.Inspections.Count==Math.Min(history.Total,20)&&
        history.Inspections.All(Valid)&&history.Inspections.Select(i=>i.Id).Distinct().Count()==history.Inspections.Count;
}
