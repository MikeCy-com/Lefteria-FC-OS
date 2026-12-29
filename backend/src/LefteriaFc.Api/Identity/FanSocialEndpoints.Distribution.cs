using System.Text.Json.Serialization;
using LefteriaFc.Infrastructure.Persistence;
using NpgsqlTypes;

namespace LefteriaFc.Api.Identity;

public sealed record FanSocialMention(Guid MemberId, string Handle);
public sealed record FanSocialSuggestions(FanSocialMention[] Items);
public sealed record FanSocialSignals(FanSocialMention[] Mentions, string Relationship, bool CanFollow, bool CanRepost,
    bool CanShare, bool Reposted, long RepostsCount, FanSocialMention? RepostedBy, bool Saved);
public sealed record FanSocialLink(Guid Reference);
public sealed record FanSocialTopics(string[] Tags);
public sealed record FanSocialChoices(int Revision, bool Mentions, bool Reposts, bool Sharing, bool PortraitAvailable, bool Portrait);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanSocialChoiceInput([property: JsonRequired] int ExpectedRevision, [property: JsonRequired] bool Mentions,
    [property: JsonRequired] bool Reposts, [property: JsonRequired] bool Sharing, [property: JsonRequired] bool Portrait);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanSocialMarkInput([property: JsonRequired] int ExpectedRevision, [property: JsonRequired] bool Enabled);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanSocialLinkInput([property: JsonRequired] int ExpectedRevision);

public static partial class MobileIdentityEndpoints
{
    private static void MapDistribution(RouteGroupBuilder group)
    {
        group.MapGet("/feed", (string? view, int? offset, Guid? author, string? tag, HttpContext http,
            LefteriaDbContext db, CancellationToken ct) => Execute(() =>
        {
            if (tag is { Length: > 128 } || http.Request.Query.Any(q => q.Value.Count != 1 ||
                q.Key is not ("view" or "offset" or "author" or "tag"))) throw SocialInvalid();
            return SocialQuery<FanSocialPostPage>(db, MobilePrincipal.Read(http.User), "club.fan_social_timeline",
                [("view", NpgsqlDbType.Text, view ?? "for-you"), ("offset", NpgsqlDbType.Integer, offset ?? 0),
                 ("author", NpgsqlDbType.Uuid, author), ("tag", NpgsqlDbType.Text, tag)], ct);
        }, http)).WithName("ListFanSocialFeed").Produces<FanSocialPostPage>().WithMobileErrors();

        group.MapGet("/topics", (HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialQuery<FanSocialTopics>(db, MobilePrincipal.Read(http.User), "club.fan_social_topics", [], ct), http))
            .WithName("ListFanSocialTopics").Produces<FanSocialTopics>().WithMobileErrors();

        group.MapGet("/mentions", (string query, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => query.Length is < 2 or > 30 ? throw SocialInvalid() :
                SocialQuery<FanSocialSuggestions>(db, MobilePrincipal.Read(http.User), "club.fan_social_suggestions",
                    [("query", NpgsqlDbType.Text, query.ToLowerInvariant())], ct), http))
            .WithName("SuggestFanMentions").Produces<FanSocialSuggestions>().WithMobileErrors();

        group.MapGet("/preferences", (HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => Choices(db, http, null, ct), http))
            .WithName("ReadFanSocialChoices").Produces<FanSocialChoices>().WithMobileErrors();
        group.MapPut("/preferences", (FanSocialChoiceInput input, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => Choices(db, http, input, ct), http))
            .WithName("SetFanSocialChoices").Produces<FanSocialChoices>().Produces(409).WithMobileErrors();

        group.MapPut("/posts/{postId:guid}/repost", (Guid postId, FanSocialMarkInput input, HttpContext http,
            LefteriaDbContext db, CancellationToken ct) => Execute(() =>
                Distribution<FanSocialPost>(db, http, "repost", postId, input.ExpectedRevision, input.Enabled, null, ct), http))
            .WithName("SetFanRepost").Produces<FanSocialPost>().Produces(409).WithMobileErrors();
        group.MapPut("/posts/{postId:guid}/save", (Guid postId, FanSocialMarkInput input, HttpContext http,
            LefteriaDbContext db, CancellationToken ct) => Execute(() =>
                Distribution<FanSocialPost>(db, http, "save", postId, input.ExpectedRevision, input.Enabled, null, ct), http))
            .WithName("SetSavedFanPost").Produces<FanSocialPost>().Produces(409).WithMobileErrors();
        group.MapPut("/posts/{postId:guid}/share", (Guid postId, FanSocialLinkInput input, HttpContext http,
            LefteriaDbContext db, CancellationToken ct) => Execute(() =>
                Distribution<FanSocialLink>(db, http, "share", postId, input.ExpectedRevision, true, null, ct), http))
            .WithName("CreateFanShareLink").Produces<FanSocialLink>().Produces(409).WithMobileErrors();
        group.MapGet("/shared", (Guid reference, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => Distribution<FanSocialPost>(db, http, "resolve", null, null, null, reference, ct), http))
            .WithName("ResolveFanShareLink").Produces<FanSocialPost>().WithMobileErrors();
    }

    private static Task<FanSocialChoices> Choices(LefteriaDbContext db, HttpContext http, FanSocialChoiceInput? input, CancellationToken ct)
    {
        if (input is { ExpectedRevision: < 0 or int.MaxValue }) throw SocialInvalid();
        return SocialQuery<FanSocialChoices>(db, MobilePrincipal.Read(http.User), "club.fan_social_settings",
            [("expected", NpgsqlDbType.Integer, input?.ExpectedRevision), ("mentions", NpgsqlDbType.Boolean, input?.Mentions),
             ("reposts", NpgsqlDbType.Boolean, input?.Reposts), ("sharing", NpgsqlDbType.Boolean, input?.Sharing),
             ("portrait", NpgsqlDbType.Boolean, input?.Portrait)], ct);
    }

    private static Task<T> Distribution<T>(LefteriaDbContext db, HttpContext http, string action, Guid? post,
        int? revision, bool? enabled, Guid? reference, CancellationToken ct)
    {
        if (post == Guid.Empty || reference == Guid.Empty || revision is < 1) throw SocialInvalid();
        return SocialQuery<T>(db, MobilePrincipal.Read(http.User), "club.fan_social_distribution",
            [("action", NpgsqlDbType.Text, action), ("post", NpgsqlDbType.Uuid, post), ("revision", NpgsqlDbType.Integer, revision),
             ("enabled", NpgsqlDbType.Boolean, enabled), ("reference", NpgsqlDbType.Uuid, reference)], ct);
    }
}
