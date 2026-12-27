using System.Text.Json.Serialization;
using LefteriaFc.Infrastructure.Persistence;
using NpgsqlTypes;

namespace LefteriaFc.Api.Identity;

public sealed record FanStoryItem(Guid Id, int Revision, Guid MemberId, string Name, bool Own,
    DateTimeOffset ExpiresAt, string? AvatarUrl);
public sealed record FanStoryPage(DateTimeOffset ServerTime, FanStoryItem[] Items, int? NextOffset);
public sealed record FanSocialSource(DateTimeOffset ServerTime, DateTimeOffset? ExpiresAt, FanSocialPost Post, bool CanReply);
public sealed record FanShareFriend(Guid MemberId, string Handle, string Name, string? AvatarUrl,
    DateTimeOffset? LastMessageAt, string? LastKind, bool? Outgoing);
public sealed record FanShareFriends(bool Enabled, FanShareFriend[] Items, int? NextOffset);
public sealed record FanMessageReceipt(long Number, Guid MemberId, Guid ClientId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanStoryDraft(string Body);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanReferenceMessage(Guid ClientId, int ExpectedRevision, string Body);

public static partial class MobileIdentityEndpoints
{
    private static void MapFanStories(RouteGroupBuilder group)
    {
        group.MapGet("/stories", (int offset, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => offset is < 0 or > 10000 ? throw SocialInvalid() :
                SocialQuery<FanStoryPage>(db, MobilePrincipal.Read(http.User), "club.fan_social_stories",
                    [("offset", NpgsqlDbType.Integer, offset)], ct), http))
            .WithName("ListActiveFanStories").Produces<FanStoryPage>().WithMobileErrors();

        group.MapPut("/stories/{postId:guid}/draft", (Guid postId, FanStoryDraft input, HttpContext http,
            LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => postId == Guid.Empty || input.Body is null or { Length: > 2000 } ? throw SocialInvalid() :
                SocialPosts<FanSocialPost>(db, MobilePrincipal.Read(http.User), "story", postId, 0, input.Body, ct: ct), http))
            .WithName("CreateFanStoryDraft").Produces<FanSocialPost>().Produces(409).WithMobileErrors();

        group.MapGet("/stories/{postId:guid}", (Guid postId, int revision, HttpContext http,
            LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => postId == Guid.Empty || revision < 1 ? throw SocialInvalid() :
                SocialQuery<FanSocialSource>(db, MobilePrincipal.Read(http.User), "club.fan_social_story",
                    [("post", NpgsqlDbType.Uuid, postId), ("revision", NpgsqlDbType.Integer, revision)], ct), http))
            .WithName("ReadActiveFanStory").Produces<FanSocialSource>().WithMobileErrors();

        group.MapGet("/share-friends", (string? query, int offset, HttpContext http,
            LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => offset is < 0 or > 10000 || query is { Length: > 60 } ? throw SocialInvalid() :
                SocialQuery<FanShareFriends>(db, MobilePrincipal.Read(http.User), "club.fan_social_friends",
                    [("query", NpgsqlDbType.Text, query?.Trim() ?? ""), ("offset", NpgsqlDbType.Integer, offset)], ct), http))
            .WithName("ListFanShareFriends").Produces<FanShareFriends>().WithMobileErrors();

        group.MapPost("/stories/{postId:guid}/replies", (Guid postId, FanReferenceMessage input, HttpContext http,
            LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SendFanReference(db, http, "story", postId, null, input, ct), http))
            .WithName("ReplyPrivatelyToFanStory").Produces<FanMessageReceipt>().Produces(409).WithMobileErrors();

        group.MapPost("/posts/{postId:guid}/messages/{memberId:guid}", (Guid postId, Guid memberId, FanReferenceMessage input,
            HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SendFanReference(db, http, "post", postId, memberId, input, ct), http))
            .WithName("SendFanPostToFriend").Produces<FanMessageReceipt>().Produces(409).WithMobileErrors();

        group.MapGet("/messages/{number:long}/source", (long number, Guid memberId, HttpContext http,
            LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => number < 1 || memberId == Guid.Empty ? throw SocialInvalid() :
                SocialQuery<FanSocialSource>(db, MobilePrincipal.Read(http.User), "club.fan_social_message_source",
                    [("member", NpgsqlDbType.Uuid, memberId), ("number", NpgsqlDbType.Bigint, number)], ct), http))
            .WithName("OpenFanMessageSource").Produces<FanSocialSource>().WithMobileErrors();
    }

    private static Task<FanMessageReceipt> SendFanReference(LefteriaDbContext db, HttpContext http, string kind,
        Guid postId, Guid? memberId, FanReferenceMessage input, CancellationToken ct)
    {
        if (input.ClientId == Guid.Empty || input.ExpectedRevision < 1 || postId == Guid.Empty || memberId == Guid.Empty
            || input.Body is null or { Length: > 1000 } || (kind == "story" && string.IsNullOrWhiteSpace(input.Body)))
            throw SocialInvalid();
        return SocialQuery<FanMessageReceipt>(db, MobilePrincipal.Read(http.User), "club.fan_social_send_reference",
            [("member", NpgsqlDbType.Uuid, memberId), ("client", NpgsqlDbType.Uuid, input.ClientId),
             ("body", NpgsqlDbType.Text, input.Body.Trim()), ("kind", NpgsqlDbType.Text, kind),
             ("post", NpgsqlDbType.Uuid, postId), ("revision", NpgsqlDbType.Integer, input.ExpectedRevision)], ct);
    }
}
