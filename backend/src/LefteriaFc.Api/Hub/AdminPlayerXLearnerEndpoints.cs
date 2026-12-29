using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;

namespace LefteriaFc.Api.Hub;

public static class AdminPlayerXLearnerEndpoints
{
    public static void MapAdminPlayerXLearners(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/admin/playerx/learners").RequireAuthorization(WebAdminServices.Policy)
            .WithMetadata(PlayerXAdminAction.Allowed).WithTags("PlayerX");

        Register(group.MapPost("/search", async (PlayerXLearnerSearch body, HttpContext http, WebAdminConnections db,
            IWebAdminSecrets secrets, CancellationToken ct) =>
        {
            if (http.Request.Query.Count != 0 || !body.Valid()) throw Invalid();
            var digest = Authorize(http, secrets, body.OrganizationId, false);
            return TypedResults.Ok(await PlayerXLearnerStore.SearchAsync(db, digest, body, ct));
        }), "SearchPlayerXLearners").Produces<PlayerXLearnerPage>();

        Register(group.MapGet("/{learner_id:guid}", async (Guid learner_id, string? organization_id,
            HttpContext http, WebAdminConnections db, IWebAdminSecrets secrets, CancellationToken ct) =>
        {
            if (learner_id == Guid.Empty || organization_id is null || http.Request.Query.Count != 1
                || http.Request.Query["organization_id"].Count != 1) throw Invalid();
            var digest = Authorize(http, secrets, organization_id, false);
            return TypedResults.Ok(await PlayerXLearnerStore.ReadAsync(db, digest, organization_id, learner_id, ct));
        }), "ReadPlayerXLearner").Produces<PlayerXLearnerDetail>().Produces<WebAdminError>(404);

        Register(group.MapPost("/{learner_id:guid}/access", async (Guid learner_id, PlayerXAccessChange body,
            HttpContext http, WebAdminConnections db, IWebAdminSecrets secrets, CancellationToken ct) =>
        {
            if (learner_id == Guid.Empty || http.Request.Query.Count != 0 || !body.Valid()) throw Invalid();
            var digest = Authorize(http, secrets, body.OrganizationId, true);
            return TypedResults.Ok(await PlayerXLearnerStore.ChangeAsync(db, digest, learner_id, body, ct));
        }), "ChangePlayerXLearnerAccess").Produces<PlayerXLearnerDetail>()
            .Produces<WebAdminError>(404).Produces<WebAdminError>(409);
    }

    private static RouteHandlerBuilder Register(RouteHandlerBuilder route, string name) => route.WithName(name)
        .Produces<WebAdminError>(400).Produces<WebAdminError>(401).Produces<WebAdminError>(403).Produces<WebAdminError>(503);
    private static WebAdminException Invalid() => new(400, "invalid_learner_request", "Check the school and learner.");
    private static string Authorize(HttpContext http, IWebAdminSecrets secrets, string owner, bool write)
    {
        if (http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session ||
            http.Request.Cookies[WebAdminServices.CookieName] is not { } cookie || !secrets.IsToken(cookie))
            throw new WebAdminException(401, "not_authenticated", "Sign in again.");
        if (!PlayerXLearnerPolicy.Allows(session, owner, write))
            throw new WebAdminException(403, "not_authorized", "School access is required.");
        return secrets.TokenDigest(cookie);
    }
}
