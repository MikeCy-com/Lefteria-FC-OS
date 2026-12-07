using LefteriaFc.Api.Identity;
using LefteriaFc.Infrastructure.Family;

namespace LefteriaFc.Api.Family;

public static class MobileFamilyTeamEndpoints
{
    public static IEndpointRouteBuilder MapMobileFamilyTeams(this IEndpointRouteBuilder endpoints)
    {
        var teams = endpoints.MapGroup("/api/mobile/family/children/{player_id}/teams")
            .RequireAuthorization(IdentityServices.Policy).WithTags("Mobile family");
        teams.MapGet("", (string player_id, HttpContext context, PostgresFamilyTeamStore store, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            return MobileIdentityEndpoints.Execute(() => store.ListAsync(MobilePrincipal.Read(context.User), player_id, ct), context);
        }).WithName("GetMobileFamilyChildTeams").Produces<FamilyTeamsResult>().WithMobileErrors();
        teams.MapGet("/{kind}/{team_id}", (string player_id, string kind, string team_id, HttpContext context, PostgresFamilyTeamStore store, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            return MobileIdentityEndpoints.Execute(() => store.DetailAsync(MobilePrincipal.Read(context.User), player_id, kind, team_id, ct), context);
        }).WithName("GetMobileFamilyChildTeam").Produces<FamilyTeamDetail>().WithMobileErrors();
        return endpoints;
    }
}
