using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;

namespace LefteriaFc.Api.AdminAssistant;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AdminAssistantIntentRequest(string[] Tokens, string Language);
public sealed record AdminAssistantIntentResponse(string Intent);

public static class AdminAssistantEndpoints
{
    public static IServiceCollection AddAdminAssistant(this IServiceCollection services)
    {
        services.AddHttpClient("admin-assistant")
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                ActivityHeadersPropagator = null,
                MaxConnectionsPerServer = 2,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            });
        services.AddSingleton<AdminAssistantProvider>();
        return services;
    }

    public static IEndpointRouteBuilder MapAdminAssistant(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/admin/assistant/intent", Classify)
            .RequireAuthorization(WebAdminServices.Policy)
            .WithName("ClassifyAdminAssistantIntent")
            .WithTags("Admin assistant")
            .Produces<AdminAssistantIntentResponse>()
            .Produces<WebAdminError>(400)
            .Produces<WebAdminError>(401)
            .Produces<WebAdminError>(403)
            .Produces<WebAdminError>(429)
            .Produces<WebAdminError>(503);
        return endpoints;
    }

    // Intent is a UI hint. This endpoint neither reads records nor grants access
    // to the corresponding actions. Each operation still verifies its own scope.
    private static async Task<IResult> Classify(HttpContext context, AdminAssistantIntentRequest request,
        AdminAssistantProvider provider, CancellationToken cancellationToken)
    {
        if (context.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session ||
            !AdminPermissions.IsKnownRole(session.User.Role) ||
            !session.User.Organizations.Any(x => x.Id is "lefteria_fc" or "lefteria_fc_academy"))
            throw new WebAdminException(403, "not_authorized", "Access denied.");

        var intent = await provider.ClassifyAsync(session.User.Id, request, cancellationToken);
        return Results.Ok(new AdminAssistantIntentResponse(intent));
    }
}
