using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;

namespace LefteriaFc.Api.Hub;

/// <summary>School-wide totals without learner, guardian or roster information.</summary>
public static class AdminPlayerXProgressEndpoints
{
    public sealed record Progress(string OrganizationId, long Learners, long AssignedUnits,
        long CompletedLessons, long Assessments);

    public static void MapAdminPlayerXProgress(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/admin/hub/playerx-progress", async (string? organization_id,
            HttpContext http, WebAdminConnections db, IWebAdminSecrets secrets, CancellationToken ct) =>
        {
            const string academy = "lefteria_fc_academy";
            http.Response.Headers.CacheControl = "private, no-store";
            if (http.Request.Query.Count != 1 || http.Request.Query["organization_id"].Count != 1 ||
                organization_id is null)
                throw new WebAdminException(400, "invalid_organization", "Choose one school.");
            if (http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session ||
                http.Request.Cookies[WebAdminServices.CookieName] is not { } cookie || !secrets.IsToken(cookie))
                throw new WebAdminException(401, "not_authenticated", "Sign in again.");
            if (organization_id != academy || session.User.Role is not ("school_manager" or "super_admin") ||
                !AdminPermissions.Has(session.User.Role, "playerx:read") ||
                !session.User.Organizations.Any(o => o.Id == academy))
                throw new WebAdminException(403, "not_authorized", "School access is required.");

            var totals = await PlayerXProgressStore.ReadAsync(db, secrets.TokenDigest(cookie), organization_id, ct);
            return TypedResults.Ok(new Progress(organization_id, totals.Learners, totals.AssignedUnits,
                totals.CompletedLessons, totals.Assessments));
        }).RequireAuthorization(WebAdminServices.Policy).WithMetadata(PlayerXAdminAction.Allowed)
            .WithName("ReadAdminPlayerXProgress").WithTags("PlayerX")
            .Produces<Progress>().Produces<WebAdminError>(400).Produces<WebAdminError>(401)
            .Produces<WebAdminError>(403).Produces<WebAdminError>(503);
    }
}
