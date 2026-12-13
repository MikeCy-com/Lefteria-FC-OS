using LefteriaFc.Application.PublicContent;

namespace LefteriaFc.Api.PublicContent;

public static class PublicAcademyGroupsEndpoints
{
    public static IEndpointRouteBuilder MapPublicAcademyGroups(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/academy-groups", async (
            HttpContext context,
            PublicContentService service,
            CancellationToken cancellationToken) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.Pragma = "no-cache";
            if (context.Request.Query.Count != 0)
                return Results.Json(new PublicContentError("Μη έγκυρα φίλτρα.", "invalid_filters"), statusCode: StatusCodes.Status400BadRequest);
            try
            {
                var navigation = await service.GetAcademyNavigationAsync(cancellationToken);
                if (navigation is null) return Unavailable();
                return Results.Ok(navigation.AcademyGroups);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception) { return Unavailable(); }
        })
        .AllowAnonymous()
        .WithTags("Public website")
        .WithName("GetPublicAcademyGroups")
        .WithDescription("Returns the published academy directory as a bare array. It does not accept a query, insert groups, or read cookies or tokens.")
        .Produces<IReadOnlyList<PublicAcademyGroup>>(StatusCodes.Status200OK)
        .Produces<PublicContentError>(StatusCodes.Status400BadRequest)
        .Produces<PublicContentError>(StatusCodes.Status503ServiceUnavailable);
        return endpoints;
    }

    private static IResult Unavailable() => Results.Json(
        new PublicContentError("Το περιεχόμενο δεν είναι προσωρινά διαθέσιμο.", "public_content_unavailable"),
        statusCode: StatusCodes.Status503ServiceUnavailable);
}
