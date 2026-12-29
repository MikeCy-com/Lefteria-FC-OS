using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;

namespace LefteriaFc.Api.Hub;

public static class AdminPlayerXCatalogEndpoints
{
    public static void MapAdminPlayerXCatalog(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/admin/playerx/catalog/search", async (PlayerXCatalogSearch body,
            HttpContext http, WebAdminConnections db, IWebAdminSecrets secrets, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            if (http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session ||
                http.Request.Cookies[WebAdminServices.CookieName] is not { } cookie || !secrets.IsToken(cookie))
                throw new WebAdminException(401, "not_authenticated", "Sign in again.");
            if (http.Request.Query.Count != 0 || body is null || !body.Valid())
                throw new WebAdminException(400, "invalid_search", "Invalid school filters.");
            if (session.User.Role is not ("super_admin" or "school_manager") ||
                !AdminPermissions.Has(session.User.Role, "playerx:read") ||
                !session.User.Organizations.Any(o => o.Id == body.OrganizationId))
                throw new WebAdminException(403, "not_authorized", "School access is required.");
            return TypedResults.Ok(await PlayerXCatalogStore.SearchAsync(db, secrets.TokenDigest(cookie), body, ct));
        }).RequireAuthorization(WebAdminServices.Policy).WithMetadata(PlayerXAdminAction.Allowed)
            .WithName("SearchPlayerXCatalog").WithTags("PlayerX")
            .Produces<PlayerXCatalogPage>().Produces<WebAdminError>(400).Produces<WebAdminError>(401)
            .Produces<WebAdminError>(403).Produces<WebAdminError>(503);
    }
}
