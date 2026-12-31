using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record ZevMonitorSettingsCommand(
    [property:JsonRequired] long ExpectedRevision,
    [property:JsonRequired] bool Enabled,
    [property:JsonRequired] int IntervalMinutes);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevMonitorRequest([property:JsonRequired] Guid RequestId);

public sealed record ZevMonitorJob(Guid Id,string Source,string Action,DateTimeOffset RequestedAt,
    DateTimeOffset ExpiresAt,string State,DateTimeOffset? FinishedAt,bool? ClubSchema,bool? PlayerxSchema,bool? FootversSchema);
public sealed record ZevMonitorSnapshot(long Revision,bool Enabled,int IntervalMinutes,DateTimeOffset? NextDueAt,
    DateTimeOffset? LastTickAt,string? LastTickState,int QueuedCount,int TotalCount,IReadOnlyList<ZevMonitorJob> Jobs);
public sealed record ZevMonitorBoard(bool WorkerConfigured,ZevMonitorSnapshot Monitor);

public static class ZevMonitorPolicy
{
    public const long MaxRevision=9007199254740991;
    public static bool Allows(WebAdminIdentityDto user) =>
        user.Role=="super_admin" && user.Permissions.Contains("*:*") &&
        user.Organizations.Any(o=>o.Id=="lefteria_fc") &&
        user.Organizations.Any(o=>o.Id=="lefteria_fc_academy");

    public static bool Valid(ZevMonitorSettingsCommand input) =>
        input.ExpectedRevision>=0 && input.ExpectedRevision<MaxRevision && input.IntervalMinutes is >=5 and <=60;

    public static bool Valid(ZevMonitorSnapshot input) =>
        input.Revision is >=0 and <=MaxRevision && input.IntervalMinutes is >=5 and <=60 &&
        input.Enabled==input.NextDueAt.HasValue &&
        (input.LastTickAt is null ? input.LastTickState is null :
          input.LastTickState is "paused" or "idle" or "completed" or "expired" or "capacity") &&
        input.QueuedCount is >=0 and <=32 && input.TotalCount is >=0 and <=25000 &&
        input.QueuedCount<=input.TotalCount && input.Jobs.Count==Math.Min(input.TotalCount,50) &&
        input.Jobs.Select(j=>j.Id).Distinct().Count()==input.Jobs.Count &&
        input.Jobs.Count(j=>j.State=="queued")==input.QueuedCount && input.Jobs.All(ValidJob);

    private static bool ValidJob(ZevMonitorJob job) =>
        job.Id!=Guid.Empty && job.Source is "operator" or "scheduled" &&
        job.Action=="inspect_platform_schema" &&
        job.ExpiresAt-job.RequestedAt==TimeSpan.FromHours(24) &&
        (job.State=="queued" ? job.FinishedAt is null : job.FinishedAt.HasValue && job.FinishedAt.Value>=job.RequestedAt) &&
        (job.State=="completed" ? job.ClubSchema.HasValue && job.PlayerxSchema.HasValue && job.FootversSchema.HasValue :
            job.State is "queued" or "cancelled" or "expired" &&
            job.ClubSchema is null && job.PlayerxSchema is null && job.FootversSchema is null);
}
