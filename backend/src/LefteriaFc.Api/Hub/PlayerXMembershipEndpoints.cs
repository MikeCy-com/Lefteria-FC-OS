using LefteriaFc.Api.Identity;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Domain.Organizations;
using LefteriaFc.Infrastructure.Identity;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.AspNetCore.Http.Features;

namespace LefteriaFc.Api.Hub;

internal static class PlayerXMembershipEndpoints
{
    internal static void Map(RouteGroupBuilder learner, RouteGroupBuilder staff)
    {
        learner.MapGet("/subscription/center", (HttpContext http, LefteriaDbContext db,
            PlayerXRegistration registration, IConfiguration config, CancellationToken ct) =>
                Member(http, db, registration, config, null, ct))
            .WithName("ReadPlayerXMemberCenter").Produces<PlayerXMemberCenter>().WithMobileErrors();
        learner.MapPost("/subscription/center", (PlayerXMemberCommand input, HttpContext http, LefteriaDbContext db,
            PlayerXRegistration registration, IConfiguration config, CancellationToken ct) =>
                Member(http, db, registration, config, input, ct))
            .WithName("UpdatePlayerXMemberCenter").Produces<PlayerXMemberCenter>().Produces<MobileAuthError>(409).WithMobileErrors();

        StaffContract(staff.MapGet("/plans", (HttpContext http, WebAdminConnections db, IWebAdminSecrets secrets,
            IConfiguration config, CancellationToken ct) => Staff(http, db, secrets, config, null, ct)), "ReadPlayerXPlans");
        StaffContract(staff.MapPost("/plans", (PlayerXPlanCommand input, HttpContext http,
            WebAdminConnections db, IWebAdminSecrets secrets, IConfiguration config, CancellationToken ct) =>
                Staff(http, db, secrets, config, input, ct)), "ManagePlayerXPlans").Produces<WebAdminError>(409);
    }

    private static bool Unexpected(HttpContext http) => http.Request.QueryString.HasValue ||
        HttpMethods.IsGet(http.Request.Method) && http.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true;

    private static Task<IResult> Member(HttpContext http, LefteriaDbContext db, PlayerXRegistration registration,
        IConfiguration config, PlayerXMemberCommand? input, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        return MobileIdentityEndpoints.Execute(() =>
        {
            registration.Require(external: true);
            if (MobilePrincipal.Read(http.User).Role != MobileRole.Fan) throw PlayerXRegistration.Denied();
            if (Unexpected(http) || input is not null && !input.Valid())
                throw new MobileAuthException(MobileAuthFaultKind.Validation, MobileAuthErrorCode.InvalidInput,
                    "Check the selected plan or notification.");
            return PlayerXMembershipStore.MemberAsync(db, registration.Audience,
                PlayerXSignIn.TokenDigest(PlayerXIdentity.Token(http.Request)!),
                TrainingHubAvailability.CanOfferFanTrack(config, "player"), input, ct);
        }, http);
    }

    private static RouteHandlerBuilder StaffContract(RouteHandlerBuilder route, string name) =>
        route.WithName(name).Produces<PlayerXPlanBoard>().Produces<WebAdminError>(400)
            .Produces<WebAdminError>(401).Produces<WebAdminError>(403).Produces<WebAdminError>(503);

    private static Task<PlayerXPlanBoard> Staff(HttpContext http, WebAdminConnections db, IWebAdminSecrets secrets,
        IConfiguration config, PlayerXPlanCommand? input, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        if (http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session ||
            http.Request.Cookies[WebAdminServices.CookieName] is not { } cookie || !secrets.IsToken(cookie))
            throw new WebAdminException(401, "not_authenticated", "Sign in again.");
        if (session.User.Role != "super_admin" || !session.User.Organizations.Any(o => o.Id == OrganizationIds.Academy))
            throw new WebAdminException(403, "not_authorized", "Academy administration required.");
        if (Unexpected(http) || input is not null && !input.Valid())
            throw new WebAdminException(400, "invalid_offer", "Check the selected action.");
        return PlayerXMembershipStore.StaffAsync(db, secrets.TokenDigest(cookie),
            config["PlayerX:Enabled"] == "true" && TrainingHubAvailability.CanOfferFanTrack(config, "player"), input, ct);
    }
}
