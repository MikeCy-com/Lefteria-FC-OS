using System.Text.Json.Serialization;
using LefteriaFc.Domain.AdminAuth;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXLearnerSearch(string OrganizationId, string Status, string Kind,
    string Q, int? Offset, int? Limit)
{
    public bool Valid() => Status is "all" or "active" or "paused"
        && Kind is "all" or "academy_player" or "fan_player" or "first_team_player"
        && Q is { Length: <= 15 } && Q.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
        && Offset is >= 0 and <= 1000000 && Limit is >= 1 and <= 50;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXAccessChange(string OrganizationId, string Action, string Reason, long? ExpectedRevision)
{
    public bool Valid() => ExpectedRevision is >= 0 &&
        ((Action == "pause" && Reason is "school_review" or "learner_request" or "safeguarding")
        || (Action == "resume" && Reason == "resolved"));
}

public sealed record PlayerXLearner(string OrganizationId, Guid LearnerId, string DisplayName, string Kind,
    string? AgeBand, string? Position, DateTimeOffset? StartedAt, DateTimeOffset JoinedAt,
    long AssignedUnits, long CompletedLessons, long Assessments, string Access, long Revision);
public sealed record PlayerXLearnerPage(string OrganizationId, long Total, long Active, long Paused, PlayerXLearner[] Items);
public sealed record PlayerXUnit(int UnitNumber, string Title, int LessonCount, int CompletedLessons, bool Assessed,
    DateTimeOffset ReleasedAt);
public sealed record PlayerXAccessEvent(string Action, string Reason, long Revision, DateTimeOffset OccurredAt);
public sealed record PlayerXLearnerDetail(string OrganizationId, PlayerXLearner Learner,
    PlayerXAccessEvent[] History, PlayerXUnit[] Units);

public static class PlayerXLearnerPolicy
{
    public static bool Allows(WebAdminSessionDto session, string owner, bool write) =>
        owner is "lefteria_fc" or "lefteria_fc_academy"
        && session.User.Role is "school_manager" or "super_admin"
        && AdminPermissions.Has(session.User.Role, write ? "playerx:write" : "playerx:read")
        && session.User.Organizations.Any(o => o.Id == owner);
}
