using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.Extensions.Options;

namespace LefteriaFc.Api.Health;

public sealed record HealthResponse(string Status);

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/health").WithTags("Health");
        group.MapGet("/live", () => TypedResults.Ok(new HealthResponse("live")))
            .WithName("GetLiveness");
        group.MapGet("/ready", CheckReadiness)
            .WithName("GetReadiness")
            .Produces<HealthResponse>()
            .Produces<HealthResponse>(StatusCodes.Status503ServiceUnavailable);
        // The deployment probes stay private at the preview edge. Only an authenticated
        // settings reader can request the same bounded, non-diagnostic result here.
        endpoints.MapGet("/api/admin/health", CheckReadiness)
            .RequireAuthorization(WebAdminServices.Policy)
            .AddEndpointFilter((context, next) =>
            {
                var http = context.HttpContext;
                http.Response.Headers.CacheControl = "private, no-store";
                if (http.Items[typeof(WebAdminSessionDto)] is WebAdminSessionDto session &&
                    session.User.Role is "super_admin" or "manager" &&
                    AdminPermissions.Has(session.User.Role, "settings:read"))
                    return next(context);
                return ValueTask.FromResult<object?>(Results.Json(
                    new WebAdminError("Access denied.", "not_authorized"), statusCode: 403));
            })
            .WithTags("Health")
            .WithName("GetAdminHealth")
            .Produces<HealthResponse>()
            .Produces<WebAdminError>(401)
            .Produces<WebAdminError>(403)
            .Produces<HealthResponse>(503);
        return endpoints;
    }

    private static async Task<IResult> CheckReadiness(
        HttpContext context,
        LefteriaDbContext database,
        WebAdminConnections adminConnections,
        IOptions<WebAdminOptions> adminOptions,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        // Never let a proxy cache a previously ready container after a schema
        // revocation or during a release/migration transition.
        context.Response.Headers.CacheControl="no-store, max-age=0";
        context.Response.Headers.Pragma="no-cache";
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(TimeSpan.FromSeconds(3));
        var logger = loggerFactory.CreateLogger("Readiness");
        try
        {
            if (await RuntimeReadiness.CheckAsync(
                database,adminConnections,adminOptions,budget.Token))
            {
                return TypedResults.Ok(new HealthResponse("ready"));
            }
            logger.LogWarning("Runtime database schema or least-privilege grants are not ready");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Database readiness check exceeded its time budget");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Database readiness check failed ({ExceptionType})", exception.GetType().Name);
        }

        return TypedResults.Json(
            new HealthResponse("unavailable"),
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}
