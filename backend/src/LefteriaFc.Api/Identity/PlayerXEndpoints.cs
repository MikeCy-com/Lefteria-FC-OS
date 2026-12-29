using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Api.Identity;

public static partial class MobileIdentityEndpoints
{
    // Throttling and OTP share the club's database-backed verifier. Return a
    // retryable, neutral response if either backend is temporarily unreachable.
    private static Task<IResult> ExecutePlayerX<T>(Func<Task<T>> action, HttpContext http) =>
        Execute(async () =>
        {
            try { return await action(); }
            catch (System.Data.Common.DbException) { throw PlayerXRegistration.Unavailable(); }
        }, http);

    internal static void MapPlayerXIdentity(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/mobile/auth/playerx/authorize",
            (PlayerXAuthorization body, PlayerXSignIn service, HttpContext http, CancellationToken ct) =>
                ExecutePlayerX(() => service.ApproveAsync(MobilePrincipal.Read(http.User), body, RequestContext(http), ct), http))
            .RequireAuthorization(IdentityServices.Policy).WithTags("PlayerX")
            .WithName("ApprovePlayerXHandoff").Produces<PlayerXGrant>().WithMobileErrors();

        var auth = endpoints.MapGroup("/api/playerx/auth").WithTags("PlayerX");
        auth.MapPost("/exchange", (PlayerXExchange body, PlayerXSignIn service, HttpContext http, CancellationToken ct) =>
                ExecutePlayerX(() => service.ExchangeAsync(body, RequestContext(http), ct), http))
            .WithName("ExchangePlayerXHandoff").Produces<PlayerXLogin>().WithMobileErrors();
        auth.MapPost("/verify-otp", (PlayerXOtp body, PlayerXSignIn service, HttpContext http, CancellationToken ct) =>
                ExecutePlayerX(() => service.VerifyAsync(body, RequestContext(http), ct), http))
            .WithName("VerifyPlayerXOtp").Produces<PlayerXLogin>().WithMobileErrors();
        auth.MapGet("/me", (PlayerXSignIn service, HttpContext http, CancellationToken ct) =>
                ExecutePlayerX(() => service.MeAsync(MobilePrincipal.Read(http.User),
                    PlayerXIdentity.Token(http.Request)!, ct), http))
            .RequireAuthorization(PlayerXIdentity.Policy)
            .WithName("GetPlayerXIdentity").Produces<PlayerXUser>().WithMobileErrors();
        auth.MapPost("/logout", (PlayerXSignIn service, HttpContext http, CancellationToken ct) =>
                ExecutePlayerX(() => service.LogoutAsync(PlayerXIdentity.Token(http.Request)!, ct), http))
            .RequireAuthorization(PlayerXIdentity.Policy)
            .WithName("LogoutPlayerX").Produces<PlayerXLogout>().WithMobileErrors();
    }
}
