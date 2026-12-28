using System.Text.Json.Serialization;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Domain.Organizations;

namespace LefteriaFc.Application.FootVersWorld;

// A showcase changes presentation only. The member lookup uses an opaque network reference.
// No request accepts an account ID, phone, provenance, tier, payment or club role.
public sealed record FootVersProfilePage(string Tier, string Source, DateTimeOffset? PaidUntil, int Revision,
    bool Visible, string Position, string Foot, int Number, string Theme);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersProfileEdit([property: JsonRequired] int Revision, [property: JsonRequired] bool Visible,
    string Position, string Foot, [property: JsonRequired] int Number, string Theme, bool WithdrawOnly = false);

public sealed record FootVersPageMatch(string Id, string Home, string Away, string Date, string Time,
    string Status, int? HomeScore, int? AwayScore, bool Shared);
public sealed record FootVersPage(string Id, string Name, string Description, bool Official,
    bool Following, int Followers, bool Owned, bool Listed, FootVersPageMatch[] Matches);
public sealed record FootVersPages(FootVersPage[] Pages, bool CanCreateBusiness = false);
public sealed record FootVersOfficialPage(string Id, string Name, string Description, int Revision,
    int Followers, FootVersPageMatch[] Matches);
public sealed record FootVersOfficialPages(FootVersOfficialPage[] Pages);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersPageAction(string PageId, string Action);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersShareMatch(string PageId, string FixtureId, [property: JsonRequired] bool Shared, int Revision);

// Finance has no free text, membership identifiers, page or moderation data.
public sealed record FootVersFinanceRow(string Reference, string Kind, int AmountCents, DateTimeOffset PaidAt,
    bool Reversed, string Method);
public sealed record FootVersFinance(int Revision, bool BankTransfer, bool Card, int Members, int Businesses,
    int SharedMatches, int PaidProfiles, FootVersFinanceRow[] Payments);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersMethods(int Revision, [property: JsonRequired] bool BankTransfer, [property: JsonRequired] bool Card);

public interface IFootVersPageStore
{
    Task<TResult> MemberAsync<TResult>(MobileSession session, string clubId, string operation, Guid? peer,
        object? change, CancellationToken ct);
    Task<TResult> OperatorAsync<TResult>(string digest, string clubId, FootVersStaffOperation operation, object? change, CancellationToken ct);
}

public sealed partial class FootVersWorldService
{
    public Task<FootVersProfilePage> ProfileAsync(MobileSession session, Guid? peer, FootVersProfileEdit? edit, CancellationToken ct)
    {
        if (peer == Guid.Empty || edit is not null && (peer is not null || edit.Revision < 0 ||
            (edit.WithdrawOnly && (edit.Visible || edit.Revision == 0)) ||
            edit.Position is not ("keeper" or "defence" or "midfield" or "attack" or "fan") ||
            edit.Foot is not ("left" or "right" or "both" or "none") || edit.Number is < 0 or > 99 ||
            edit.Theme is not ("gold" or "mint" or "violet")))
            throw new FootVersWorldException(FootVersFailure.Invalid);
        return pages.MemberAsync<FootVersProfilePage>(session, FanClub(session), "profile", peer, edit, ct);
    }

    public Task<FootVersPages> PagesAsync(MobileSession session, FootVersPageAction? action, CancellationToken ct)
    {
        if (action is not null)
        {
            var official = OrganizationIds.IsKnown(action.PageId);
            if ((!official && (!Guid.TryParseExact(action.PageId, "D", out var id) || id == Guid.Empty || id.ToString("D") != action.PageId))
                || action.Action is not ("list" or "unlist" or "follow" or "unfollow")
                || (official && action.Action is "list" or "unlist"))
                throw new FootVersWorldException(FootVersFailure.Invalid);
        }
        return pages.MemberAsync<FootVersPages>(session, FanClub(session), "pages", null, action, ct);
    }

    public Task<FootVersOfficialPages> OfficialPagesAsync(string digest, FootVersShareMatch? update, CancellationToken ct)
    {
        if (update is not null && (!OrganizationIds.IsKnown(update.PageId) || update.Revision < 1 ||
            string.IsNullOrWhiteSpace(update.FixtureId) || update.FixtureId.Length > 200 ||
            update.FixtureId.Any(char.IsControl) || update.FixtureId.Trim() != update.FixtureId))
            throw new FootVersWorldException(FootVersFailure.Invalid);
        return pages.OperatorAsync<FootVersOfficialPages>(digest, Club, FootVersStaffOperation.Pages, update, ct);
    }

    public Task<FootVersFinance> FinanceAsync(string digest, FootVersMethods? methods, CancellationToken ct)
    {
        if (methods is { Revision: < 1 }) throw new FootVersWorldException(FootVersFailure.Invalid);
        return pages.OperatorAsync<FootVersFinance>(digest, Club, FootVersStaffOperation.Finance, methods, ct);
    }
}
