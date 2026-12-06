using LefteriaFc.Application.PublicContent;

namespace LefteriaFc.Api.PublicContent;

public static class PublicLiveStatusEndpoints
{
    public static IEndpointRouteBuilder MapPublicLiveStatus(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/live-status", async (
            HttpContext context,
            IPublicLiveStatusReader reader,
            CancellationToken token) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.Pragma = "no-cache";
            try
            {
                var rows = await reader.ReadAsync(token);
                return Results.Ok(PublicLiveStatusSelector.Select(rows));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { return Unavailable(); }
        })
        .AllowAnonymous()
        .WithTags("Public website")
        .WithName("GetPublicLiveStatus")
        .Produces<PublicLiveStatusDocument>(StatusCodes.Status200OK)
        .Produces<PublicContentError>(StatusCodes.Status503ServiceUnavailable);
        return endpoints;
    }

    private static IResult Unavailable() => Results.Json(
        new PublicContentError("Η ζωντανή κατάσταση αγώνα δεν είναι προσωρινά διαθέσιμη.", "public_live_status_unavailable"),
        statusCode: StatusCodes.Status503ServiceUnavailable);
}
