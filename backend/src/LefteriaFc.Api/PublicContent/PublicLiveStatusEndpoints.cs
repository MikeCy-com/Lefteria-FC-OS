using LefteriaFc.Application.PublicContent;

namespace LefteriaFc.Api.PublicContent;

public static class PublicLiveStatusEndpoints
{
    public static IEndpointRouteBuilder MapPublicLiveStatus(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/live-status", async (HttpContext context, IConfiguration configuration, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.Pragma = "no-cache";
            if (!bool.TryParse(configuration["FootballLive:PublicReadEnabled"], out var enabled) || !enabled)
                return Unavailable();
            try
            {
                var reader = context.RequestServices.GetRequiredService<IPublicLiveStatusReader>();
                return Results.Ok(await reader.ReadAsync(ct));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { return Unavailable(); }
        })
        .AllowAnonymous()
        .WithTags("Public website")
        .WithName("GetPublicLiveStatus")
        .WithDescription("Reads verified native First Team coverage only. Disabled by default; unavailable or unverifiable coverage returns no card.")
        .Produces<PublicLiveStatusDocument>(StatusCodes.Status200OK)
        .Produces<PublicContentError>(StatusCodes.Status503ServiceUnavailable);
        return endpoints;
    }

    private static IResult Unavailable() => Results.Json(
        new PublicContentError("Δεν είναι διαθέσιμη η ζωντανή ενημέρωση.", "public_live_status_unavailable"),
        statusCode: StatusCodes.Status503ServiceUnavailable);
}
