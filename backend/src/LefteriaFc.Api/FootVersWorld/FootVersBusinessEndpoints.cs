using LefteriaFc.Api.Identity;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.FootVersWorld;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.FootVersWorld;

public static partial class FootVersWorldEndpoints
{
    private static void MapBusiness(RouteGroupBuilder fan, IEndpointRouteBuilder endpoints)
    {
        Document<FootVersPagePosts<FanSocialPost>>(fan.MapPost("/page-posts", (FootVersPagePostsRequest request,
            HttpContext http, FootVersWorldService service, CancellationToken ct) => Execute(http,
                () => service.PagePostsAsync<FanSocialPost>(MobilePrincipal.Read(http.User), request, ct))),
            "ReadFootVersBusinessPosts");
        Document<FootVersInsights>(fan.MapPost("/insights", (FootVersInsightsRequest request, HttpContext http,
            FootVersWorldService service, CancellationToken ct) => Execute(http,
                () => service.InsightsAsync(MobilePrincipal.Read(http.User), request, ct))), "ReadFootVersBusinessInsights");
        Document<FootVersSponsored<FanSocialPost>>(fan.MapPost("/sponsored", (FootVersSponsoredRequest request,
            HttpContext http, FootVersWorldService service, CancellationToken ct) => Execute(http,
                () => service.SponsoredAsync<FanSocialPost>(MobilePrincipal.Read(http.User), request, ct))),
            "SelectFootVersSponsoredPost");
        BusinessWrite<FootVersPagePost>(fan, "/page-post", "ChangeFootVersBusinessPost");
        BusinessWrite<FootVersBoost>(fan, "/boost", "BoostFootVersBusinessPost");
        BusinessWrite<FootVersInteraction>(fan, "/interaction", "RecordFootVersInteraction");

        var staff = endpoints.MapGroup("/api/admin/footvers/business-verification")
            .WithTags("FootVers administration").RequireAuthorization(WebAdminServices.Policy);
        Document<FootVersBusinessVerification>(staff.MapGet("", (Guid member_id, HttpContext http, WebAdminService admin,
            IWebAdminSecrets secrets, FootVersWorldService service, CancellationToken ct) =>
            Execute(http, async () => await service.BusinessVerificationAsync(await FootVersControlEndpoints.OperatorDigest(
                http, admin, secrets, FootVersWorldService.Club, ct), member_id, null, ct), "member_id")),
            "ReadFootVersBusinessVerification");
        Document<FootVersBusinessVerification>(staff.MapPut("", (FootVersVerifyBusiness change, HttpContext http,
            WebAdminService admin, IWebAdminSecrets secrets, FootVersWorldService service, CancellationToken ct) =>
            Execute(http, async () => await service.BusinessVerificationAsync(await FootVersControlEndpoints.OperatorDigest(
                http, admin, secrets, FootVersWorldService.Club, ct), change.MemberId, change, ct))),
            "ChangeFootVersBusinessVerification");
    }

    private static void BusinessWrite<T>(RouteGroupBuilder fan, string route, string name) where T : class =>
        Document<FootVersWorldUpdate>(fan.MapPost(route, ([Microsoft.AspNetCore.Mvc.FromBody] T request,
            HttpContext http, FootVersWorldService service, CancellationToken ct) => Execute(http,
                () => service.BusinessChangeAsync(MobilePrincipal.Read(http.User), request, ct))), name);
}
