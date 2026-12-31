using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevEngineeringCommand([property:JsonRequired] Guid RequestId);
public sealed record ZevEngineeringChecks(int Total,int Observed,int Success,int Failure,int Pending,int Other);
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
        (long)c.Success+c.Failure+c.Pending+c.Other==c.Observed;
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
