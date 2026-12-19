using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Api.Crm;

namespace LefteriaFc.Api.Identity;

public static partial class MobileIdentityEndpoints
{
    private static void MapFanSocial(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/mobile/fan-community/social")
            .RequireAuthorization(IdentityServices.Policy).WithTags("Fan social community");
        group.MapGet("/feed", (string? view, int? offset, Guid? author, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialPosts<FanSocialPostPage>(db, MobilePrincipal.Read(http.User), "feed",
                view: view ?? "for-you", offset: offset ?? 0, author: author, ct: ct), http))
            .WithName("ListFanSocialFeed").Produces<FanSocialPostPage>().WithMobileErrors();
        group.MapGet("/posts/{postId:guid}", (Guid postId, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialPosts<FanSocialPost>(db, MobilePrincipal.Read(http.User), "read", postId, ct: ct), http))
            .WithName("ReadFanSocialPost").Produces<FanSocialPost>().WithMobileErrors();
        group.MapPut("/posts/{postId:guid}", (Guid postId, FanPostEdit input, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialPosts<FanSocialPost>(db, MobilePrincipal.Read(http.User), "write", postId,
                input.ExpectedVersion, input.Body, ct: ct), http))
            .WithName("WriteFanSocialPost").Produces<FanSocialPost>().Produces(409).WithMobileErrors();
        group.MapDelete("/posts/{postId:guid}", (Guid postId, int version, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialPosts<FanPostRemoval>(db, MobilePrincipal.Read(http.User), "delete", postId, version, ct: ct), http))
            .WithName("DeleteFanSocialPost").Produces<FanPostRemoval>().Produces(409).WithMobileErrors();
        group.MapPost("/posts/{postId:guid}/publication", (Guid postId, FanSocialPublication input, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialPosts<FanSocialPost>(db, MobilePrincipal.Read(http.User), "publication", postId,
                input.ExpectedVersion, audience: input.Audience, ct: ct), http))
            .WithName("SubmitFanSocialPublication").Produces<FanSocialPost>().Produces(409).WithMobileErrors();

        group.MapPut("/posts/{postId:guid}/like", (Guid postId, FanSocialLikeInput input, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialEngagement<FanSocialLike>(db, MobilePrincipal.Read(http.User), "like", postId, liked: input.Liked, ct: ct), http))
            .WithName("LikeFanSocialPost").Produces<FanSocialLike>().WithMobileErrors();
        group.MapGet("/posts/{postId:guid}/comments", (Guid postId, int? offset, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialEngagement<FanSocialCommentPage>(db, MobilePrincipal.Read(http.User), "comments", postId, offset: offset ?? 0, ct: ct), http))
            .WithName("ListFanSocialComments").Produces<FanSocialCommentPage>().WithMobileErrors();
        group.MapPut("/posts/{postId:guid}/comments/{commentId:guid}", (Guid postId, Guid commentId, FanSocialCommentInput input, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialEngagement<FanSocialComment>(db, MobilePrincipal.Read(http.User), "comment", postId,
                commentId, input.ParentId, input.Body, ct: ct), http))
            .WithName("WriteFanSocialComment").Produces<FanSocialComment>().Produces(409).WithMobileErrors();
        group.MapDelete("/posts/{postId:guid}/comments/{commentId:guid}", (Guid postId, Guid commentId, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            ExecuteResult(async () => {
                await SocialEngagement<bool>(db, MobilePrincipal.Read(http.User), "remove", postId, commentId, ct: ct);
                return Results.NoContent();
            }, http)).WithName("DeleteFanSocialComment").Produces(204).WithMobileErrors();

        group.MapGet("/targets", (string? kind, string? query, string? view, int? offset, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialTargets<FanSocialTargetPage>(db, MobilePrincipal.Read(http.User), "list", kind ?? "all",
                query: query ?? "", view: view ?? "discover", offset: offset ?? 0, ct: ct), http))
            .WithName("ListFanSocialTargets").Produces<FanSocialTargetPage>().WithMobileErrors();
        group.MapPost("/targets/{kind}/{targetId}/relationships", (string kind, string targetId, FanRelationshipAction input, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => {
                if (input.Action is not ("follow" or "unfollow")) throw SocialInvalid();
                return SocialTargets<FanNetworkChange>(db, MobilePrincipal.Read(http.User), input.Action, kind, targetId, ct: ct);
            }, http))
            .WithName("ChangeFanSocialFollow").Produces<FanNetworkChange>().WithMobileErrors();
        group.MapGet("/player-links", (HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialTargets<FanSocialPlayerLinkPage>(db, MobilePrincipal.Read(http.User), "player_links", ct: ct), http))
            .WithName("ListOwnPublicPlayerLinks").Produces<FanSocialPlayerLinkPage>().WithMobileErrors();
        group.MapPut("/player-links/{playerId}", (string playerId, FanSocialPlayerLinkInput input, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialTargets<FanNetworkChange>(db, MobilePrincipal.Read(http.User), "link_player", "player", playerId, linked: input.Linked, ct: ct), http))
            .WithName("ChangeOwnPublicPlayerLink").Produces<FanNetworkChange>().WithMobileErrors();

        MapFanSocialMedia(group);
        MapFanAdvertisements(group);
        endpoints.MapFanFeedPlacements();
        MapFanSocialModeration(endpoints);
    }
}
