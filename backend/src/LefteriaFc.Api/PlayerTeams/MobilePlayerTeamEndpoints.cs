using LefteriaFc.Api.Identity;
using LefteriaFc.Infrastructure.PlayerTeams;

namespace LefteriaFc.Api.PlayerTeams;

public static class MobilePlayerTeamEndpoints
{
    public static IEndpointRouteBuilder MapMobilePlayerTeams(this IEndpointRouteBuilder endpoints)
    {
        var teams = endpoints.MapGroup("/api/mobile/player/teams")
            .RequireAuthorization(IdentityServices.Policy).WithTags("Mobile player teams");
        teams.MapGet("", (HttpContext context, PostgresPlayerTeamStore store, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            return MobileIdentityEndpoints.Execute(() => store.ListAsync(MobilePrincipal.Read(context.User), ct), context);
        }).WithName("GetMobilePlayerTeams").Produces<PlayerTeamsResult>().WithMobileErrors();
        teams.MapGet("/{kind}/{team_id}", (string kind, string team_id, HttpContext context, PostgresPlayerTeamStore store, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            return MobileIdentityEndpoints.Execute(() => store.DetailAsync(MobilePrincipal.Read(context.User), kind, team_id, ct), context);
        }).WithName("GetMobilePlayerTeam").Produces<PlayerTeamDetail>().WithMobileErrors();
        return endpoints;
    }
}
