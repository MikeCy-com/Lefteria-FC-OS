using LefteriaFc.Api.Identity;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.FootVersWorld;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.FootVersWorld;

public static partial class FootVersWorldEndpoints
{
    private static void MapPages(IEndpointRouteBuilder endpoints)
    {
        var member = endpoints.MapGroup("/api/mobile/footvers").WithTags("FootVers")
            .RequireAuthorization(IdentityServices.Policy);
        Document<FootVersProfilePage>(member.MapGet("/profile-page", (Guid? member_id, HttpContext http,
            FootVersWorldService service, CancellationToken ct) => Execute(http,
                () => service.ProfileAsync(MobilePrincipal.Read(http.User), member_id, null, ct), "member_id")),
            "ReadFootVersProfilePage");
        Document<FootVersProfilePage>(member.MapPut("/profile-page", (FootVersProfileEdit edit, HttpContext http,
            FootVersWorldService service, CancellationToken ct) => Execute(http,
                () => service.ProfileAsync(MobilePrincipal.Read(http.User), null, edit, ct))),
            "EditFootVersProfilePage");
        Document<FootVersPages>(member.MapGet("/pages", (HttpContext http, FootVersWorldService service,
            CancellationToken ct) => Execute(http, () => service.PagesAsync(MobilePrincipal.Read(http.User), null, ct))),
            "ReadFootVersPages");
        Document<FootVersPages>(member.MapPut("/pages", (FootVersPageAction edit, HttpContext http,
            FootVersWorldService service, CancellationToken ct) => Execute(http,
                () => service.PagesAsync(MobilePrincipal.Read(http.User), edit, ct))), "ChangeFootVersPage");

        Document<FootVersMemberPlans>(member.MapGet("/subscription-plans", (HttpContext http, FootVersWorldService service,
            CancellationToken ct) => Execute(http, () => service.MemberPlansAsync(MobilePrincipal.Read(http.User), null, ct))),
            "ReadFootVersMemberPlans");
        Document<FootVersMemberPlans>(member.MapPut("/subscription-plans", (FootVersPlanInterest change, HttpContext http,
            FootVersWorldService service, CancellationToken ct) => Execute(http,
                () => service.MemberPlansAsync(MobilePrincipal.Read(http.User), change, ct))), "SetFootVersPlanInterest");

        Document<FootVersOrders>(member.MapGet("/subscription-orders", (HttpContext http, FootVersWorldService service,
            CancellationToken ct) => Execute(http, () => service.OrdersAsync(MobilePrincipal.Read(http.User), null, ct))),
            "ReadFootVersOrders");
        Document<FootVersOrders>(member.MapPut("/subscription-orders", (FootVersOrderAction change, HttpContext http,
            FootVersWorldService service, CancellationToken ct) => Execute(http,
                () => service.OrdersAsync(MobilePrincipal.Read(http.User), change, ct))), "ChangeFootVersOrder");

        var staff = endpoints.MapGroup("/api/admin/footvers").WithTags("FootVers administration")
            .RequireAuthorization(WebAdminServices.Policy);
        Document<FootVersOfficialPages>(staff.MapGet("/pages", (string organization_id, HttpContext http,
            WebAdminService admin, IWebAdminSecrets secrets, FootVersWorldService service, CancellationToken ct) =>
            Execute(http, async () => await service.OfficialPagesAsync(await FootVersControlEndpoints.OperatorDigest(
                http, admin, secrets, organization_id, ct), null, ct), "organization_id")), "ReadFootVersOfficialPages");
        Document<FootVersOfficialPages>(staff.MapPut("/pages", (string organization_id, FootVersShareMatch edit,
            HttpContext http, WebAdminService admin, IWebAdminSecrets secrets, FootVersWorldService service,
            CancellationToken ct) => Execute(http, async () => await service.OfficialPagesAsync(
                await FootVersControlEndpoints.OperatorDigest(http, admin, secrets, organization_id, ct), edit, ct),
                "organization_id")), "ShareFootVersOfficialMatch");

        var finance = endpoints.MapGroup("/api/admin/footvers/finance").WithTags("FootVers finance")
            .RequireAuthorization(WebAdminServices.Policy);
        Document<FootVersFinance>(finance.MapGet("", (string organization_id, HttpContext http, WebAdminService admin,
            IWebAdminSecrets secrets, FootVersWorldService service, CancellationToken ct) => Execute(http,
                async () => await service.FinanceAsync(await FinanceDigest(http, admin, secrets, organization_id, ct),
                    null, ct), "organization_id")), "ReadFootVersFinance");
        Document<FootVersFinance>(finance.MapPut("", (string organization_id, FootVersMethods edit, HttpContext http,
            WebAdminService admin, IWebAdminSecrets secrets, FootVersWorldService service, CancellationToken ct) =>
            Execute(http, async () => await service.FinanceAsync(
                await FinanceDigest(http, admin, secrets, organization_id, ct), edit, ct), "organization_id")),
            "ChangeFootVersPaymentMethods");
        Document<FootVersSubscriptionPlans>(finance.MapGet("/subscription-plans", (string organization_id, HttpContext http,
            WebAdminService admin, IWebAdminSecrets secrets, FootVersWorldService service, CancellationToken ct) =>
            Execute(http, async () => await service.SubscriptionPlansAsync(
                await FinanceDigest(http, admin, secrets, organization_id, ct), null, ct), "organization_id")),
            "ReadFootVersSubscriptionPlans");
        Document<FootVersSubscriptionPlans>(finance.MapPut("/subscription-plans", (string organization_id,
            FootVersSubscriptionPlanChange change, HttpContext http, WebAdminService admin, IWebAdminSecrets secrets,
            FootVersWorldService service, CancellationToken ct) => Execute(http, async () => await service.SubscriptionPlansAsync(
                await FinanceDigest(http, admin, secrets, organization_id, ct), change, ct), "organization_id")),
            "ChangeFootVersSubscriptionPlan");
        Document<FootVersSubscriptionHistory>(finance.MapGet("/subscription-history", (string organization_id,
            HttpContext http, WebAdminService admin, IWebAdminSecrets secrets, FootVersWorldService service, CancellationToken ct) =>
            Execute(http, async () => await service.SubscriptionHistoryAsync(
                await FinanceDigest(http, admin, secrets, organization_id, ct), ct), "organization_id")),
            "ReadFootVersSubscriptionHistory");
    }

    private static Task<string> FinanceDigest(HttpContext http, WebAdminService admin, IWebAdminSecrets secrets,
        string club, CancellationToken ct)
    {
        if (http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto { User.Role: "super_admin" })
            throw new FootVersWorldException(FootVersFailure.Denied);
        return FootVersControlEndpoints.OperatorDigest(http, admin, secrets, club, ct);
    }
}
