using LefteriaFc.Application.MobileAuth;

namespace LefteriaFc.Api.Identity;

public static partial class MobileIdentityEndpoints
{
    private static void MapFootVers(IEndpointRouteBuilder endpoints)
    {
        LefteriaFc.Api.WebAdmin.FootVersControlEndpoints.MapFootVersControls(endpoints);
        LefteriaFc.Api.FootVersWorld.FootVersWorldEndpoints.MapFootVersWorld(endpoints);
        LefteriaFc.Api.FootVersAlerts.FootVersAlertEndpoints.MapFootVersAlerts(endpoints);
        var group = endpoints.MapGroup("/api/mobile/footvers").WithTags("FootVers");

        group.MapGet("/clients/{clientId}", (string clientId, FootVersRegistry registry, HttpContext http) =>
            Execute(() => Task.FromResult(registry.Require(clientId)), http))
            .WithName("FootVersClientRegistration").Produces<FootVersClient>().WithMobileErrors();

        group.MapPost("/authorize", (FootVersApproval body, FootVersService service, HttpContext http, CancellationToken ct) =>
            Execute(() => service.ApproveAsync(MobilePrincipal.Read(http.User), body, RequestContext(http), ct), http))
            .RequireAuthorization(IdentityServices.Policy).WithName("ApproveFootVersLogin").Produces<FootVersGrant>().WithMobileErrors();

        group.MapPost("/exchange", (FootVersExchange body, FootVersService service, HttpContext http, CancellationToken ct) =>
            Execute(() => service.RedeemAsync(body, RequestContext(http), ct), http))
            .WithName("ExchangeFootVersCode").Produces<FootVersLogin>().WithMobileErrors();

        group.MapPost("/request-otp", (OtpRequestBody body, MobileAuthService service, FootVersRegistry registry,
            HttpContext http, CancellationToken ct) => Execute(() =>
                service.RequestOtpAsync(body.Phone, FanContext(http, registry), ct), http))
            .WithName("RequestFootVersOtp").Produces<OtpRequestResult>().WithMobileErrors();

        group.MapPost("/register-fan", (FanRegistrationBody body, MobileAuthService service, FootVersRegistry registry,
            HttpContext http, CancellationToken ct) => Execute(() =>
                service.RegisterFanAsync(new(body.Phone, body.FirstName, body.LastName, body.Name, body.Birthday),
                    FanContext(http, registry), ct), http))
            .WithName("RegisterFootVersFan").Produces<FanRegistrationResult>().WithMobileErrors();

        group.MapPost("/verify-otp", (OtpVerificationBody body, MobileAuthService service, FootVersRegistry registry,
            HttpContext http, CancellationToken ct) => Execute(async () =>
            {
                if (body.Role is not (null or "fan") || body.RequestedRole is not (null or "fan")) throw FootVersRegistry.Denied();
                var result = await service.VerifyOtpAsync(new(body.Phone, body.Code, "fan", null, ParseRemember(body.RememberDays)),
                    FanContext(http, registry), ct);
                return result is MobileLoginResult { Role: "fan" } login
                    ? new FootVersLogin(login.Token) : throw FootVersRegistry.Denied();
            }, http))
            .WithName("VerifyFootVersOtp").Produces<FootVersLogin>().WithMobileErrors();
    }

    private static MobileAuthRequestContext FanContext(HttpContext http, FootVersRegistry registry)
    {
        if (!registry.Enabled) throw FootVersRegistry.Unavailable();
        return RequestContext(http) with { IsFootVers = true };
    }
}
