using LefteriaFc.Application.PublicContent;

namespace LefteriaFc.Api.PublicContent;

public static class PublicClubEndpoints
{
    public static IEndpointRouteBuilder MapPublicClub(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/club", async (
            string? organization_id,
            HttpContext context,
            PublicContentService service,
            CancellationToken cancellationToken) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.Pragma = "no-cache";
            var query = context.Request.Query;
            var hasOrganization = query.TryGetValue("organization_id", out var selected);
            var organization = organization_id ?? "lefteria_fc";
            if (query.Keys.Any(key => key != "organization_id")
                || (hasOrganization && (selected.Count != 1 || string.IsNullOrEmpty(organization_id) || selected[0] != organization_id))
                || !PublicContentService.IsOrganization(organization))
                return Results.Json(new PublicContentError("Μη έγκυρος οργανισμός.", "invalid_organization"), statusCode: StatusCodes.Status400BadRequest);
            try
            {
                var site = await service.GetSiteAsync(organization, cancellationToken);
                if (site is null) return Unavailable();
                if (site.Club is null)
                    return Results.Json(new PublicContentError("Το προφίλ του συλλόγου δεν βρέθηκε.", "not_found"), statusCode: StatusCodes.Status404NotFound);
                return Results.Ok(site.Club);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception) { return Unavailable(); }
        })
        .AllowAnonymous()
        .WithTags("Public website")
        .WithName("GetPublicClub")
        .WithDescription("Reads the published public club projection for the query-selected organization. Does not insert a profile, and cookies or tokens cannot change the organization.")
        .Produces<PublicClub>(StatusCodes.Status200OK)
        .Produces<PublicContentError>(StatusCodes.Status400BadRequest)
        .Produces<PublicContentError>(StatusCodes.Status404NotFound)
        .Produces<PublicContentError>(StatusCodes.Status503ServiceUnavailable);
        return endpoints;
    }

    private static IResult Unavailable() => Results.Json(
        new PublicContentError("Το περιεχόμενο δεν είναι προσωρινά διαθέσιμο.", "public_content_unavailable"),
        statusCode: StatusCodes.Status503ServiceUnavailable);
}
