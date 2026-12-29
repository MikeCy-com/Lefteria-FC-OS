using System.Text.Json.Serialization;
using LefteriaFc.Infrastructure.Persistence;
using NpgsqlTypes;

namespace LefteriaFc.Api.Identity;

public sealed record FanTopicPreferences(int Revision, string[] Followed, string[] Muted);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanTopicChange([property: JsonRequired] int ExpectedRevision, string Tag, string Action);
public sealed record FanDayItem(string Kind, Guid Id, DateTimeOffset PublishedAt, int? Revision, string? OrganizationId,
    string Format, string? Name, string? AvatarUrl);
public sealed record FanDayPage(DateTimeOffset ServerTime, FanDayItem[] Items);
public sealed record FanActivityItem(Guid PostId, int Revision, Guid? CommentId, string Kind, DateTimeOffset CreatedAt,
    string Excerpt, string Name);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanThreadReply(Guid PostId, int ExpectedRevision, string Body);
public sealed record FanActivityPage(FanActivityItem[] Items, int? NextOffset);

public static partial class MobileIdentityEndpoints
{
    private static void MapFanDiscovery(RouteGroupBuilder group)
    {
        group.MapGet("/my-topics", (HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => FanInterests(db, http, null, ct), http))
            .WithName("ReadFanTopicPreferences").Produces<FanTopicPreferences>().WithMobileErrors();
        group.MapPut("/my-topics", (FanTopicChange input, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => FanInterests(db, http, input, ct), http))
            .WithName("ChangeFanTopicPreference").Produces<FanTopicPreferences>().Produces(409).WithMobileErrors();

        group.MapGet("/day", (HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialQuery<FanDayPage>(db, MobilePrincipal.Read(http.User), "club.fan_social_day", [], ct), http))
            .WithName("ListFanDayHighlights").Produces<FanDayPage>().WithMobileErrors();
        group.MapGet("/feed-videos", (string view, string? tag, int offset, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => view is not ("for-you" or "following" or "topics" or "tag") || (view == "tag") != (tag is not null)
                || tag is { Length: > 128 } || offset is < 0 or > 10000 ? throw SocialInvalid() :
                SocialQuery<OfficialReelPage>(db, MobilePrincipal.Read(http.User), "club.fan_social_feed_videos",
                    [("view", NpgsqlDbType.Text, view), ("tag", NpgsqlDbType.Text, tag),
                     ("offset", NpgsqlDbType.Integer, offset)], ct), http))
            .WithName("ListFanFeedVideos").Produces<OfficialReelPage>().WithMobileErrors();

        group.MapGet("/activity", (string filter, int offset, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => filter is not ("all" or "conversation" or "mentions" or "reposts") || offset is < 0 or > 10000
                ? throw SocialInvalid()
                : SocialQuery<FanActivityPage>(db, MobilePrincipal.Read(http.User), "club.fan_social_activity",
                    [("filter", NpgsqlDbType.Text, filter), ("offset", NpgsqlDbType.Integer, offset)], ct), http))
            .WithName("ListPersonalFanActivity").Produces<FanActivityPage>().WithMobileErrors();
        group.MapGet("/activity/thread", (Guid postId, int revision, Guid commentId, HttpContext http,
            LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => postId == Guid.Empty || commentId == Guid.Empty || revision < 1 ? throw SocialInvalid() :
                SocialQuery<FanSocialCommentPage>(db, MobilePrincipal.Read(http.User), "club.fan_social_thread",
                    [("post", NpgsqlDbType.Uuid, postId), ("revision", NpgsqlDbType.Integer, revision),
                     ("comment", NpgsqlDbType.Uuid, commentId)], ct), http))
            .WithName("ReadPersonalFanThread").Produces<FanSocialCommentPage>().WithMobileErrors();

        group.MapPut("/activity/thread/{commentId:guid}/replies/{replyId:guid}", (Guid commentId, Guid replyId, FanThreadReply input,
            HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => input.PostId == Guid.Empty || commentId == Guid.Empty || replyId == Guid.Empty || replyId == commentId
                || input.ExpectedRevision < 1 || string.IsNullOrWhiteSpace(input.Body) || input.Body.Length > 1000 ? throw SocialInvalid() :
                SocialQuery<FanSocialComment>(db, MobilePrincipal.Read(http.User), "club.fan_social_thread_reply",
                    [("post", NpgsqlDbType.Uuid, input.PostId), ("revision", NpgsqlDbType.Integer, input.ExpectedRevision),
                     ("comment", NpgsqlDbType.Uuid, commentId), ("reply", NpgsqlDbType.Uuid, replyId),
                     ("body", NpgsqlDbType.Text, input.Body)], ct), http))
            .WithName("ReplyToPersonalFanThread").Produces<FanSocialComment>().Produces(409).WithMobileErrors();
    }

    private static Task<FanTopicPreferences> FanInterests(LefteriaDbContext db, HttpContext http, FanTopicChange? input,
        CancellationToken ct)
    {
        if (input is not null && (input.ExpectedRevision is < 0 or int.MaxValue || input.Tag is null or { Length: < 1 or > 128 }
            || input.Action is not ("follow" or "mute" or "clear"))) throw SocialInvalid();
        return SocialQuery<FanTopicPreferences>(db, MobilePrincipal.Read(http.User), "club.fan_social_my_topics",
            [("expected", NpgsqlDbType.Integer, input?.ExpectedRevision), ("tag", NpgsqlDbType.Text, input?.Tag),
             ("action", NpgsqlDbType.Text, input?.Action ?? "read")], ct);
    }
}
