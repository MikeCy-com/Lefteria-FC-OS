using LefteriaFc.Api.Identity;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.FootVersWorld;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.FootVersWorld;

public static partial class FootVersWorldEndpoints
{
    private static void MapAdvertising(RouteGroupBuilder fan, IEndpointRouteBuilder endpoints)
    {
        Document<FootVersAdWallet>(fan.MapPost("/ad-wallet", (FootVersWalletRequest request, HttpContext http,
            FootVersWorldService service, CancellationToken ct) => Execute(http,
                () => service.WalletAsync(MobilePrincipal.Read(http.User), request, ct))), "ReadFootVersAdWallet");
        Document<FootVersWorldUpdate>(fan.MapPost("/ad-top-up", (FootVersTopUp request, HttpContext http,
            FootVersWorldService service, CancellationToken ct) => Execute(http,
                () => service.TopUpAsync(MobilePrincipal.Read(http.User), request, ct))), "RequestFootVersAdTopUp");
        Document<FootVersWorldUpdate>(fan.MapPost("/ad-top-up/cancel", (FootVersCancelTopUp request, HttpContext http,
            FootVersWorldService service, CancellationToken ct) => Execute(http,
                () => service.CancelTopUpAsync(MobilePrincipal.Read(http.User), request, ct))), "CancelFootVersAdTopUp");

        var staff = endpoints.MapGroup("/api/admin/footvers/advertising")
            .WithTags("FootVers administration").RequireAuthorization(WebAdminServices.Policy);
        Document<FootVersAdvertising>(staff.MapGet("", (Guid? before, HttpContext http, WebAdminService admin,
            IWebAdminSecrets secrets, FootVersWorldService service, CancellationToken ct) =>
            Execute(http, async () => await service.AdvertisingAsync(await FootVersControlEndpoints.OperatorDigest(
                http, admin, secrets, FootVersWorldService.Club, ct), before, ct), "before")), "ReadFootVersAdvertising");
        Document<FootVersWorldUpdate>(staff.MapPut("", (FootVersSetAdPrice price, HttpContext http, WebAdminService admin,
            IWebAdminSecrets secrets, FootVersWorldService service, CancellationToken ct) =>
            Execute(http, async () => await service.SetAdPriceAsync(await FootVersControlEndpoints.OperatorDigest(
                http, admin, secrets, FootVersWorldService.Club, ct), price, ct))), "UpdateFootVersImpressionPrice");
        Document<FootVersWorldUpdate>(staff.MapPost("/verify", (FootVersVerifyDeposit receipt, HttpContext http,
            WebAdminService admin, IWebAdminSecrets secrets, FootVersWorldService service, CancellationToken ct) =>
            Execute(http, async () => await service.VerifyDepositAsync(await FootVersControlEndpoints.OperatorDigest(
                http, admin, secrets, FootVersWorldService.Club, ct), receipt, ct))), "VerifyFootVersAdDeposit");
    }
}
