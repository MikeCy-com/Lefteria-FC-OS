using System.Text.Json.Serialization;
using LefteriaFc.Domain.AdminAuth;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record PlayerXAgentSettings(
    [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] bool Enabled,
    [property: JsonRequired] short AgeMin,
    [property: JsonRequired] short AgeMax,
    [property: JsonRequired] string Language);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record PlayerXAgentRunRequest([property: JsonRequired] long ExpectedRevision);

public sealed record PlayerXAgentRun(Guid RunId, string Status, DateTimeOffset RequestedAt,
    DateTimeOffset? CompletedAt, short AgeMin, short AgeMax, string Language, short Attempts, Guid? DraftId);

public sealed record PlayerXAgent(string Agent, long Revision, bool Enabled, short AgeMin, short AgeMax,
    string Language, IReadOnlyList<PlayerXAgentRun> Runs);

public sealed record PlayerXAgentBoard(string OrganizationId, bool ProviderEnabled, IReadOnlyList<PlayerXAgent> Agents);

public static class PlayerXAgentPolicy
{
    public static bool Allows(WebAdminIdentityDto user, string owner, bool write) =>
        user.Role is "school_manager" or "super_admin" &&
        AdminPermissions.Has(user.Role, write ? "playerx:write" : "playerx:read") &&
        owner is "lefteria_fc" or "lefteria_fc_academy" && user.Organizations.Any(o => o.Id == owner);

    public static bool Supports(string owner, string agent) => owner is "lefteria_fc" or "lefteria_fc_academy" &&
        (agent is "confidence" or "teamwork" or "resilience" or "learning" or "wellbeing" ||
         owner == "lefteria_fc_academy" && agent is "passing_decisions" or "passing_execution");

    public static bool Valid(PlayerXAgentSettings input) =>
        input.ExpectedRevision is >= 0 and < 9007199254740991 &&
        input.AgeMin >= 6 && input.AgeMax <= 18 && input.AgeMin <= input.AgeMax &&
        input.Language is "el" or "en";
}
