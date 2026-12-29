using LefteriaFc.Api.Identity;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.FootVersWorld;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.FootVersWorld;

namespace LefteriaFc.Api.FootVersWorld;

public static partial class FootVersWorldEndpoints
{
    public static void AddFootVersWorld(IServiceCollection services)
    {
        AddScans(services);
        services.AddSingleton<FootVersSamples>();
        services.AddScoped<PostgresFootVersWorldStore>();
        services.AddScoped<IFootVersWorldStore>(sp => sp.GetRequiredService<PostgresFootVersWorldStore>());
        services.AddScoped<IFootVersPageStore>(sp => sp.GetRequiredService<PostgresFootVersWorldStore>());
        services.AddScoped<FootVersWorldService>();
    }

    public static void MapFootVersWorld(IEndpointRouteBuilder endpoints)
    {
        MapPages(endpoints);
        var fan = endpoints.MapGroup("/api/mobile/footvers/world")
            .RequireAuthorization(IdentityServices.Policy).WithTags("FootVers");
        MapScans(fan);
        MapBusiness(fan, endpoints);
        MapAdvertising(fan, endpoints);
        Document<FootVersWorldView>(fan.MapGet("", (HttpContext http, FootVersWorldService service, CancellationToken ct) =>
            Execute(http, () => service.ReadAsync(MobilePrincipal.Read(http.User), ct))), "ReadFootVersWorld");

        Save<FootVersBusinessRequest>(fan, "/businesses", "CreateFootVersBusiness");
        Save<FootVersCampaignRequest>(fan, "/campaigns", "RequestFootVersCampaign");
        Save<FootVersWithdrawal>(fan, "/withdraw", "WithdrawFootVersBusinessOrCampaign");
        Save<FootVersMeetupRequest>(fan, "/meetups", "InviteFootVersFriend");
        Save<FootVersMeetupReply>(fan, "/meetups/respond", "RespondToFootVersMeetup");
        Save<FootVersPresenceStop>(fan, "/presence/stop", "StopFootVersPresence");

        Document<FootVersPresenceLease>(fan.MapPost("/presence/start", (FootVersPresenceStart request,
            HttpContext http, FootVersWorldService service, CancellationToken ct) =>
            Execute(http, () => service.StartAsync(MobilePrincipal.Read(http.User), request, ct))), "StartFootVersPresence");
        Document<FootVersWorldUpdate>(fan.MapPost("/presence/update", (FootVersPresenceSample sample,
            HttpContext http, FootVersWorldService service, CancellationToken ct) =>
            Execute(http, () => service.PublishAsync(MobilePrincipal.Read(http.User), sample, ct))), "UpdateFootVersPresence");

        var staff = endpoints.MapGroup("/api/admin/footvers/world")
            .RequireAuthorization(WebAdminServices.Policy).WithTags("FootVers administration");
        Document<FootVersWorldReview>(staff.MapGet("", (HttpContext http, WebAdminService admin,
            IWebAdminSecrets secrets, FootVersWorldService service, CancellationToken ct) =>
            Execute(http, async () => await service.ReviewQueueAsync(await FootVersControlEndpoints.OperatorDigest(
                http, admin, secrets, FootVersWorldService.Club, ct), ct))), "ReadFootVersWorldReview");
        Document<FootVersWorldUpdate>(staff.MapPost("/review", (FootVersReviewRequest review, HttpContext http,
            WebAdminService admin, IWebAdminSecrets secrets, FootVersWorldService service, CancellationToken ct) =>
            Execute(http, async () => await service.ReviewAsync(await FootVersControlEndpoints.OperatorDigest(
                http, admin, secrets, FootVersWorldService.Club, ct), review, ct))), "ReviewFootVersBusinessOrCampaign");
    }

    private static void Save<T>(RouteGroupBuilder fan, string route, string name) where T : class =>
        Document<FootVersWorldUpdate>(fan.MapPost(route, ([Microsoft.AspNetCore.Mvc.FromBody] T request,
            HttpContext http, FootVersWorldService service, CancellationToken ct) =>
            Execute(http, () => service.SaveAsync(MobilePrincipal.Read(http.User), request, ct))), name);

    private static void Document<T>(RouteHandlerBuilder builder, string name) => builder
        .WithName(name).Produces<T>().Produces<FootVersWorldError>(400).Produces<FootVersWorldError>(401)
        .Produces<FootVersWorldError>(403).Produces<FootVersWorldError>(409).Produces<FootVersWorldError>(429)
        .Produces<FootVersWorldError>(503);

    private static async Task<IResult> Execute<T>(HttpContext http, Func<Task<T>> action, string? singleQuery = null)
    {
        // Never reinterpret a requested organization or account as the registered club.
        if (http.Request.Query.Count != 0 && (singleQuery is null || http.Request.Query.Count != 1 ||
            !http.Request.Query.TryGetValue(singleQuery, out var value) || value.Count != 1 || string.IsNullOrWhiteSpace(value[0])))
            return Error(400, "invalid_input");
        try { return Results.Ok(await action()); }
        catch (MobileAuthException) { return Error(401, "session_invalid"); }
        catch (FootVersWorldException error)
        {
            return error.Failure switch
            {
                FootVersFailure.Invalid => Error(400, "invalid_input"),
                FootVersFailure.Denied => Error(403, "world_access_denied"),
                FootVersFailure.Conflict => Error(409, "world_conflict"),
                FootVersFailure.Rate => Error(429, "rate_limited"),
                _ => Error(503, "world_unavailable")
            };
        }
    }

    private static IResult Error(int status, string code) => Results.Json(
        new FootVersWorldError("Η ενέργεια στο FootVers δεν ολοκληρώθηκε.", code), statusCode: status);
}
