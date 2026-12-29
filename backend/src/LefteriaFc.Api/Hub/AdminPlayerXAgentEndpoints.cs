using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;

namespace LefteriaFc.Api.Hub;

/// <summary>Structured player-only manual briefs. The published library is never mutated here.</summary>
public static class AdminPlayerXAgentEndpoints
{
    public static void MapAdminPlayerXAgents(this IEndpointRouteBuilder endpoints)
    {
        var agents = endpoints.MapGroup("/api/admin/playerx/agents")
            .RequireAuthorization(WebAdminServices.Policy).WithMetadata(PlayerXAdminAction.Allowed)
            .WithTags("PlayerX");

        Register(agents.MapGet("", async (string? organization_id, HttpContext http, WebAdminConnections db,
            IWebAdminSecrets secrets, HubAiEducationSettings provider, CancellationToken ct) =>
        {
            var (owner, digest) = RequireAccess(http, organization_id, secrets, false);
            var rows = await PlayerXAgentStore.ReadAsync(db, digest, owner, ct);
            return TypedResults.Ok(new PlayerXAgentBoard(owner, provider.Enabled, rows));
        }), "ReadAdminPlayerXAgents");

        Register(agents.MapPost("/{agent}/settings", async (string agent, string? organization_id,
            PlayerXAgentSettings body, HttpContext http, WebAdminConnections db, IWebAdminSecrets secrets,
            HubAiEducationSettings provider, CancellationToken ct) =>
        {
            var (owner, digest) = RequireAccess(http, organization_id, secrets, true);
            if (!PlayerXAgentPolicy.Supports(owner, agent) || !PlayerXAgentPolicy.Valid(body))
                throw new WebAdminException(422, "invalid_agent", "Check the school agent settings.");
            var rows = await PlayerXAgentStore.ConfigureAsync(db, digest, owner, agent, body, ct);
            return TypedResults.Ok(new PlayerXAgentBoard(owner, provider.Enabled, rows));
        }), "ConfigureAdminPlayerXAgent");

        Register(agents.MapPost("/{agent}/runs", async (string agent, string? organization_id,
            PlayerXAgentRunRequest body, HttpContext http, WebAdminConnections db, IWebAdminSecrets secrets,
            HubAiEducationSettings provider, CancellationToken ct) =>
        {
            var (owner, digest) = RequireAccess(http, organization_id, secrets, true);
            if (!PlayerXAgentPolicy.Supports(owner, agent) || body.ExpectedRevision is < 1 or >= 9007199254740991)
                throw new WebAdminException(422, "invalid_agent_request", "Check the school agent request.");
            var rows = await PlayerXAgentStore.RunAsync(db, digest, owner, agent, body.ExpectedRevision, ct);
            return TypedResults.Ok(new PlayerXAgentBoard(owner, provider.Enabled, rows));
        }), "RunAdminPlayerXAgent");
    }

    private static void Register(RouteHandlerBuilder route, string name) =>
        route.WithName(name).Produces<PlayerXAgentBoard>().Produces<WebAdminError>(400)
            .Produces<WebAdminError>(401).Produces<WebAdminError>(403).Produces<WebAdminError>(409)
            .Produces<WebAdminError>(422).Produces<WebAdminError>(503);

    private static (string Owner, string Digest) RequireAccess(HttpContext http, string? owner,
        IWebAdminSecrets secrets, bool write)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        if (http.Request.Query.Count != 1 || http.Request.Query["organization_id"].Count != 1 || owner is null)
            throw new WebAdminException(400, "invalid_organization", "Choose one school.");
        if (http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session ||
            http.Request.Cookies[WebAdminServices.CookieName] is not { } cookie || !secrets.IsToken(cookie))
            throw new WebAdminException(401, "not_authenticated", "Sign in again.");
        if (!PlayerXAgentPolicy.Allows(session.User, owner, write))
            throw new WebAdminException(403, "not_authorized", "School access is required.");
        return (owner, secrets.TokenDigest(cookie));
    }
}
