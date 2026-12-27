using System.Text.Json.Serialization;

namespace LefteriaFc.Api.Identity;

public sealed record FanSocialAuthor(Guid? MemberId, string? Handle, string DisplayName, string? AvatarUrl);
public sealed record FanSocialVideo(Guid Id, string State, string? MimeType, int? DurationMs, int? Width, int? Height, int? Bytes);
public sealed record FanSocialModeration(string Status, string[] ReasonCodes, DateTimeOffset? CheckedAt);
public sealed record FanSocialPost(Guid Id, string Body, string[] Tags, int Revision, DateTimeOffset CreatedAt,
    DateTimeOffset ChangedAt, string Audience, string State, DateTimeOffset? PublishedAt, bool Own,
    FanSocialAuthor Author, int[] Images, FanSocialVideo? Video, long LikesCount, long CommentsCount, bool Liked,
    FanSocialModeration? Moderation = null, FanSocialSignals? Signals = null, bool IsStory = false,
    DateTimeOffset? StoryExpiresAt = null, bool StoryActive = false);
public sealed record FanSocialPostPage(FanSocialPost[] Items, int? NextOffset);
public sealed record FanSocialTarget(string Kind, string Id, string? Handle, string DisplayName, string Bio,
    string? AvatarUrl, string? OrganizationId, Guid? MemberId, string Relationship, bool CanFollow, bool CanMessage);
public sealed record FanSocialTargetPage(FanSocialTarget[] Items, int? NextOffset);
public sealed record FanSocialPlayerLink(string PlayerId, string Name, bool Linked);
public sealed record FanSocialPlayerLinkPage(FanSocialPlayerLink[] Items);
public sealed record FanSocialComment(Guid Id, Guid? ParentId, string Body, string AuthorName, bool Own,
    string State, DateTimeOffset CreatedAt, Guid? PostId = null, FanSocialMention[]? Mentions = null);
public sealed record FanSocialCommentPage(FanSocialComment[] Items, int? NextOffset);
public sealed record FanSocialLike(bool Liked, long LikesCount);
public sealed record FanSocialCapabilities(bool VideoUploadEnabled, long MaxVideoBytes, int MaxVideoSeconds);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanSocialPublication(string Audience, int ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanSocialCommentInput(string Body, Guid? ParentId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanSocialLikeInput(bool Liked);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanSocialPlayerLinkInput(bool Linked);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanSocialPostReview(int ExpectedVersion, bool Approve);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanSocialCommentReview(bool Approve);
public sealed record FanContentPolicy(int Version, string[] BlockedTerms, string[] ReviewCategories,
    DateTimeOffset UpdatedAt, DateTimeOffset? WorkerLastSeenAt, long QueuedCount, long UnavailableCount);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanContentPolicyInput(int ExpectedVersion, string[] BlockedTerms, string[] ReviewCategories);

// OpenAPI marker: the actual endpoint reads one bounded raw stream, never JSON or multipart video.
public sealed record FanVideoUploadBody;
