using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record ZevResearchScheduleCommand(
    [property:JsonRequired] long ExpectedRevision,[property:JsonRequired] bool Enabled,
    [property:JsonRequired] string Topic,[property:JsonRequired] int IntervalHours);
public sealed record ZevResearchSchedule(long Revision,bool Enabled,string Topic,int IntervalHours,
    DateTimeOffset? NextDueAt,bool Running,ZevResearchSearch? LastSearch);
public sealed record ZevResearchScheduleBoard(bool WorkerConfigured,ZevResearchSchedule Schedule);
public sealed record ZevResearchLease(Guid Id,string Topic,Guid Lease);
public static class ZevResearchSchedulePolicy
{
    public static bool Valid(ZevResearchScheduleCommand input)=>input.ExpectedRevision is >=0 and <ZevMonitorPolicy.MaxRevision&&
        ZevResearchPolicy.Query(input.Topic)!=null&&input.IntervalHours is 24 or 48 or 72 or 168;
    public static bool Valid(ZevResearchSchedule row)=>row.Revision is >=0 and <=ZevMonitorPolicy.MaxRevision&&
        ZevResearchPolicy.Query(row.Topic)!=null&&row.IntervalHours is 24 or 48 or 72 or 168&&
        row.Enabled==row.NextDueAt.HasValue&&(!row.Running||row.Enabled&&row.LastSearch?.State=="reserved")&&
        (row.LastSearch is null||ZevResearchPolicy.Valid(row.LastSearch));
    public static bool Valid(ZevResearchLease lease)=>lease.Id!=Guid.Empty&&lease.Lease!=Guid.Empty&&
        ZevResearchPolicy.Query(lease.Topic)!=null;
}
