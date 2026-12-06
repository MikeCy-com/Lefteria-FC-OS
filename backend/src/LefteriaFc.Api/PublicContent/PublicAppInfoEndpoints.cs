using LefteriaFc.Application.PublicContent;

namespace LefteriaFc.Api.PublicContent;

public static class PublicAppInfoEndpoints
{
    public static IEndpointRouteBuilder MapPublicAppInfo(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/app/info", async (
            HttpContext context,
            IPublicAppInfoReader reader,
            CancellationToken token) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.Pragma = "no-cache";
            try
            {
                return Results.Ok(await reader.ReadAsync(token));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { return Unavailable(); }
        })
        .AllowAnonymous()
        .WithTags("Public website")
        .WithName("GetPublicAppInfo")
        .Produces<PublicAppInfoDocument>(StatusCodes.Status200OK)
        .Produces<PublicContentError>(StatusCodes.Status503ServiceUnavailable);
        return endpoints;
    }

    private static IResult Unavailable() => Results.Json(
        new PublicContentError("Οι πληροφορίες εφαρμογής δεν είναι προσωρινά διαθέσιμες.", "public_app_info_unavailable"),
        statusCode: StatusCodes.Status503ServiceUnavailable);
}
