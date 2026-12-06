using LefteriaFc.Application.PublicContent;

namespace LefteriaFc.Api.PublicContent;

public static class PublicCurrentSeasonEndpoints
{
    public static IEndpointRouteBuilder MapPublicCurrentSeason(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/current-season", async (
            string? organization_id,
            HttpContext context,
            IPublicCurrentSeasonReader reader,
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
                var seasonName = await reader.ReadAsync(organization, cancellationToken);
                return Results.Ok(new PublicCurrentSeasonDocument(seasonName));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception) { return Unavailable(); }
        })
        .AllowAnonymous()
        .WithTags("Public website")
        .WithName("GetPublicCurrentSeason")
        .WithDescription("Reads the single current marker of the selected organization in the active published snapshot. Returns only the season name; no live authority or date inference.")
        .Produces<PublicCurrentSeasonDocument>(StatusCodes.Status200OK)
        .Produces<PublicContentError>(StatusCodes.Status400BadRequest)
        .Produces<PublicContentError>(StatusCodes.Status503ServiceUnavailable);
        return endpoints;
    }

    private static IResult Unavailable() => Results.Json(
        new PublicContentError("Η τρέχουσα σεζόν δεν είναι προσωρινά διαθέσιμη.", "public_current_season_unavailable"),
        statusCode: StatusCodes.Status503ServiceUnavailable);
}
