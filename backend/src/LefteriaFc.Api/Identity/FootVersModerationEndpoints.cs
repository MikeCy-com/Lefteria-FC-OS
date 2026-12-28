using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;

namespace LefteriaFc.Api.Identity;

public static partial class MobileIdentityEndpoints
{
    // Same typed operations and moderation decisions as the OS. Only these
    // club-scoped routes admit a FootVers operator. No marketing permissions.
    private static void MapFootVersModeration(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/admin/footvers/moderation")
            .RequireAuthorization(WebAdminServices.Policy).WithTags("Fan content moderation");
        MapFootVersReports(endpoints, group);
        group.MapGet("/policy", (string organization_id, HttpContext http, WebAdminService service, IWebAdminSecrets secrets,
            WebAdminConnections db, CancellationToken ct) => SocialContentPolicy(http, service, secrets, db, null, ct))
            .WithName("FootVersReadFanContentPolicy").Produces<FanContentPolicy>().Produces(401).Produces(403).Produces(503);
        group.MapPut("/policy", (string organization_id, FanContentPolicyInput input, HttpContext http, WebAdminService service,
            IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) => SocialContentPolicy(http, service, secrets, db, input, ct))
            .WithName("FootVersWriteFanContentPolicy").Produces<FanContentPolicy>().Produces(401).Produces(403).Produces(409).Produces(422).Produces(503);
        group.MapGet("/posts", (string organization_id, string? state, int? offset, HttpContext http, WebAdminService service,
            IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
            SocialReview<FanSocialPostPage>(http, service, secrets, db, "posts", state: state ?? "pending", offset: offset ?? 0, ct: ct))
            .WithName("FootVersListFanSocialPostReviews").Produces<FanSocialPostPage>().Produces(401).Produces(403).Produces(422).Produces(503);
        group.MapPost("/posts/{postId:guid}/review", (string organization_id, Guid postId, FanSocialPostReview input, HttpContext http,
            WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
            SocialReview<FanSocialPost>(http, service, secrets, db, "post_review", postId, input.ExpectedVersion, approve: input.Approve, ct: ct))
            .WithName("FootVersReviewFanSocialPost").Produces<FanSocialPost>().Produces(401).Produces(403).Produces(404).Produces(409).Produces(422).Produces(503);
        group.MapGet("/comments", (string organization_id, string? state, int? offset, HttpContext http, WebAdminService service,
            IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
            SocialReview<FanSocialCommentPage>(http, service, secrets, db, "comments", state: state ?? "pending", offset: offset ?? 0, ct: ct))
            .WithName("FootVersListFanSocialCommentReviews").Produces<FanSocialCommentPage>().Produces(401).Produces(403).Produces(422).Produces(503);
        group.MapPost("/comments/{commentId:guid}/review", (string organization_id, Guid commentId, FanSocialCommentReview input, HttpContext http,
            WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
            SocialReview<FanNetworkChange>(http, service, secrets, db, "comment_review", comment: commentId, approve: input.Approve, ct: ct))
            .WithName("FootVersReviewFanSocialComment").Produces<FanNetworkChange>().Produces(401).Produces(403).Produces(404).Produces(409).Produces(422).Produces(503);
        group.MapGet("/posts/{postId:guid}/images/{slot:int}", (string organization_id, Guid postId, int slot, HttpContext http,
            WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
            SocialModeratorMedia(http, service, secrets, db, postId, slot, null, "image", ct))
            .WithName("FootVersReadFanSocialReviewImage").Produces(200, contentType: "image/jpeg").Produces(401).Produces(403).Produces(404).Produces(503);
        group.MapGet("/posts/{postId:guid}/video/{videoId:guid}/{kind}", (string organization_id, Guid postId, Guid videoId, string kind, HttpContext http,
            WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
            SocialModeratorMedia(http, service, secrets, db, postId, null, videoId, kind, ct))
            .WithName("FootVersReadFanSocialReviewVideo").Produces(200, contentType: "video/mp4").Produces(200, contentType: "image/jpeg")
            .Produces(206).Produces(401).Produces(403).Produces(404).Produces(422).Produces(503);

        var admin=endpoints.MapGroup("/api/admin/footvers/moderation/profiles")
            .RequireAuthorization(WebAdminServices.Policy).WithTags("Fan profile moderation");
        admin.MapGet("/messaging",(string organization_id, HttpContext http,WebAdminService session,IWebAdminSecrets secrets,WebAdminConnections db,CancellationToken ct)=>
            NetworkPolicy(http,session,secrets,db,null,ct)).WithName("FootVersReadFanMessagingPolicy").Produces<FanMessagingPolicy>().Produces(401).Produces(403).Produces(503);
        admin.MapPut("/messaging",(string organization_id, FanMessagingPolicyChange change,HttpContext http,WebAdminService session,IWebAdminSecrets secrets,WebAdminConnections db,CancellationToken ct)=>
            NetworkPolicy(http,session,secrets,db,change,ct)).WithName("FootVersChangeFanMessagingPolicy").Produces<FanMessagingPolicy>().Produces(401).Produces(403).Produces(409).Produces(503);
        admin.MapGet("",(string organization_id, string? state,int? offset,HttpContext http,WebAdminService session,IWebAdminSecrets secrets,WebAdminConnections db,CancellationToken ct)=>
            NetworkReview<FanNetworkReviewPage>(http,session,secrets,db,null,state??"requested",offset??0,ct))
            .WithName("FootVersListFanProfileReviews").Produces<FanNetworkReviewPage>().Produces(401).Produces(403).Produces(422).Produces(503);
        admin.MapPost("",(string organization_id, FanNetworkDecision decision,HttpContext http,WebAdminService session,IWebAdminSecrets secrets,WebAdminConnections db,CancellationToken ct)=>
            NetworkReview<FanNetworkChange>(http,session,secrets,db,decision,null,0,ct))
            .WithName("FootVersDecideFanProfileReview").Produces<FanNetworkChange>().Produces(401).Produces(403).Produces(404).Produces(409).Produces(422).Produces(503);
    }
}
