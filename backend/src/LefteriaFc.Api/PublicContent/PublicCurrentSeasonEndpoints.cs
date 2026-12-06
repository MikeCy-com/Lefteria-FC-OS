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
            var organization = organization_id ?? "lefteria_fc";
            if (!PublicContentService.IsOrganization(organization))
                return Results.Json(new PublicContentError("Μη έγκυρος οργανισμός.", "invalid_organization"), statusCode: StatusCodes.Status400BadRequest);
            try
            {
                var season = await reader.ReadAsync(organization, cancellationToken);
                return Results.Ok(new PublicCurrentSeasonDocument(season));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception) { return Unavailable(); }
        })
        .AllowAnonymous()
        .WithTags("Public website")
        .WithName("GetPublicCurrentSeason")
        .Produces<PublicCurrentSeasonDocument>(StatusCodes.Status200OK)
        .Produces<PublicContentError>(StatusCodes.Status400BadRequest)
        .Produces<PublicContentError>(StatusCodes.Status503ServiceUnavailable);
        return endpoints;
    }

    private static IResult Unavailable() => Results.Json(
        new PublicContentError("Η τρέχουσα σεζόν δεν είναι προσωρινά διαθέσιμη.", "public_current_season_unavailable"),
        statusCode: StatusCodes.Status503ServiceUnavailable);
}
