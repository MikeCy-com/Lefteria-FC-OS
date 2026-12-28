using System.Text.Json.Serialization;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Application.FootVersWorld;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersAdAudience([property: JsonRequired] string[] Districts,
    [property: JsonRequired] string[] AgeBands, [property: JsonRequired] string[] Interests);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersReadPreferences;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersSetPreferences([property: JsonRequired] int Revision, [property: JsonRequired] bool Enabled,
    string? District, [property: JsonRequired] string[] Interests)
{
    public override string ToString() => "Private FootVers advertising preferences";
}

public sealed record FootVersAdPreferences(int Revision, bool Eligible, bool Enabled, string? District, string[] Interests)
{
    public override string ToString() => "Private FootVers advertising preferences";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersReachRequest(Guid BusinessId, int Days, int BudgetCents,
    [property: JsonRequired] FootVersAdAudience Audience, Guid? PostId = null, int? Revision = null, string? Copy = null);

public sealed record FootVersReachEstimate(string Status, int? Lower, int? Upper, Guid? EstimateId,
    DateTimeOffset? ValidUntil, int CreditCents = 0, int FundingDueCents = 0, int UnitCostCents = 1,
    int SpendCents = 0);

public sealed partial class FootVersWorldService
{
    private static readonly string[] Districts = ["nicosia", "limassol", "larnaca", "paphos", "famagusta", "kyrenia"];
    private static readonly string[] Bands = ["18_24", "25_34", "35_44", "45_54", "55_plus"];
    private static readonly string[] Interests = [
        "matches", "local", "international", "transfers", "training", "tactics", "goalkeeping", "equipment"
    ];

    private static bool Selection(string[]? values, string[] allowed) =>
        values is not null && values.Length <= allowed.Length && values.All(v => allowed.Contains(v, StringComparer.Ordinal))
        && values.Distinct(StringComparer.Ordinal).Count() == values.Length;
    private static bool ValidAudience(FootVersAdAudience? audience) => audience is not null &&
        Selection(audience.Districts, Districts) && Selection(audience.AgeBands, Bands) && Selection(audience.Interests, Interests);

    // Old clients may request only a broad ad. A selector, even an empty object
    // of three arrays, always needs its own fresh server estimate.
    private static bool PreviewPair(FootVersAdAudience? audience, Guid? estimateId) => audience is null
        ? estimateId is null : estimateId is not null && estimateId != Guid.Empty && ValidAudience(audience);

    public Task<FootVersAdPreferences> PreferencesAsync(MobileSession session, FootVersSetPreferences? edit, CancellationToken ct)
    {
        if (edit is not null && (edit.Revision < 0 || !Selection(edit.Interests, Interests)
            || edit.District is not null && !Districts.Contains(edit.District, StringComparer.Ordinal)
            || !edit.Enabled && (edit.District is not null || edit.Interests.Length != 0))) throw BadRequest();
        return pages.MemberAsync<FootVersAdPreferences>(session, FanClub(session),
            edit is null ? "ad-preferences" : "set-preferences", null, edit is null ? new FootVersReadPreferences() : edit, ct);
    }

    public Task<FootVersReachEstimate> ReachAsync(MobileSession session, FootVersReachRequest request, CancellationToken ct)
    {
        if (request.BusinessId == Guid.Empty || request.Days is < 1 or > 90 || request.BudgetCents is < 1 or > 10_000_000 ||
            !ValidAudience(request.Audience) || (request.PostId is null
                ? request.Revision is not null || !Text(request.Copy, 1, 200)
                : request.PostId == Guid.Empty || request.Revision is not > 0 || request.Copy is not null))
            throw BadRequest();
        return pages.MemberAsync<FootVersReachEstimate>(session, FanClub(session), "reach", null, request, ct);
    }
}
