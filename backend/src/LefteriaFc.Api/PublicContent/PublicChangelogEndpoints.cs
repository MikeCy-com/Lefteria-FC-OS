using LefteriaFc.Application.PublicContent;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Api.PublicContent;

public static class PublicChangelogEndpoints
{
    public static IEndpointRouteBuilder MapPublicChangelog(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/changelog", async (
            HttpContext context,
            IConfiguration configuration,
            IPublicChangelogReader reader,
            CancellationToken token) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.Pragma = "no-cache";
            var version = configuration["Changelog:Version"];
            if (string.IsNullOrWhiteSpace(version))
                return Unavailable();
            try
            {
                var items = await reader.ReadAsync(token);
                return Results.Ok(new PublicChangelogDocument(version, items));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { return Unavailable(); }
        })
        .AllowAnonymous()
        .WithTags("Public website")
        .WithName("GetPublicChangelog")
        .Produces<PublicChangelogDocument>(StatusCodes.Status200OK)
        .Produces<PublicContentError>(StatusCodes.Status503ServiceUnavailable);
        return endpoints;
    }

    private static IResult Unavailable() => Results.Json(
        new PublicContentError("Το ιστορικό αλλαγών δεν είναι προσωρινά διαθέσιμο.", "public_changelog_unavailable"),
        statusCode: StatusCodes.Status503ServiceUnavailable);
}
