using System.Data.Common;
using System.Text;
using System.Text.Json;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Identity;

public static partial class MobileIdentityEndpoints
{
    private static void MapFanSocialModeration(IEndpointRouteBuilder endpoints)
    {
        MapFootVersModeration(endpoints);
        var group = endpoints.MapGroup("/api/admin/social/fan-content")
            .RequireAuthorization(WebAdminServices.Policy).WithTags("Fan content moderation");
        group.MapGet("/policy", (HttpContext http, WebAdminService service, IWebAdminSecrets secrets,
            WebAdminConnections db, CancellationToken ct) => SocialContentPolicy(http, service, secrets, db, null, ct))
            .WithName("ReadFanContentPolicy").Produces<FanContentPolicy>().Produces(401).Produces(403).Produces(503);
        group.MapPut("/policy", (FanContentPolicyInput input, HttpContext http, WebAdminService service,
            IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) => SocialContentPolicy(http, service, secrets, db, input, ct))
            .WithName("WriteFanContentPolicy").Produces<FanContentPolicy>().Produces(401).Produces(403).Produces(409).Produces(422).Produces(503);
        group.MapGet("/posts", (string? state, int? offset, HttpContext http, WebAdminService service,
            IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
            SocialReview<FanSocialPostPage>(http, service, secrets, db, "posts", state: state ?? "pending", offset: offset ?? 0, ct: ct))
            .WithName("ListFanSocialPostReviews").Produces<FanSocialPostPage>().Produces(401).Produces(403).Produces(422).Produces(503);
        group.MapPost("/posts/{postId:guid}/review", (Guid postId, FanSocialPostReview input, HttpContext http,
            WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
            SocialReview<FanSocialPost>(http, service, secrets, db, "post_review", postId, input.ExpectedVersion, approve: input.Approve, ct: ct))
            .WithName("ReviewFanSocialPost").Produces<FanSocialPost>().Produces(401).Produces(403).Produces(404).Produces(409).Produces(422).Produces(503);
        group.MapGet("/comments", (string? state, int? offset, HttpContext http, WebAdminService service,
            IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
            SocialReview<FanSocialCommentPage>(http, service, secrets, db, "comments", state: state ?? "pending", offset: offset ?? 0, ct: ct))
            .WithName("ListFanSocialCommentReviews").Produces<FanSocialCommentPage>().Produces(401).Produces(403).Produces(422).Produces(503);
        group.MapPost("/comments/{commentId:guid}/review", (Guid commentId, FanSocialCommentReview input, HttpContext http,
            WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
            SocialReview<FanNetworkChange>(http, service, secrets, db, "comment_review", comment: commentId, approve: input.Approve, ct: ct))
            .WithName("ReviewFanSocialComment").Produces<FanNetworkChange>().Produces(401).Produces(403).Produces(404).Produces(409).Produces(422).Produces(503);
        group.MapGet("/posts/{postId:guid}/images/{slot:int}", (Guid postId, int slot, HttpContext http,
            WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
            SocialModeratorMedia(http, service, secrets, db, postId, slot, null, "image", ct))
            .WithName("ReadFanSocialReviewImage").Produces(200, contentType: "image/jpeg").Produces(401).Produces(403).Produces(404).Produces(503);
        group.MapGet("/posts/{postId:guid}/video/{videoId:guid}/{kind}", (Guid postId, Guid videoId, string kind, HttpContext http,
            WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
            SocialModeratorMedia(http, service, secrets, db, postId, null, videoId, kind, ct))
            .WithName("ReadFanSocialReviewVideo").Produces(200, contentType: "video/mp4").Produces(200, contentType: "image/jpeg")
            .Produces(206).Produces(401).Produces(403).Produces(404).Produces(422).Produces(503);
    }

    private static async Task<IResult> SocialContentPolicy(HttpContext http, WebAdminService service, IWebAdminSecrets secrets,
        WebAdminConnections db, FanContentPolicyInput? input, CancellationToken ct)
    {
        var digest = await FanModeratorDigest(http, service, secrets, ct);
        if (input is not null && (input.ExpectedVersion < 1 || input.BlockedTerms is null || input.ReviewCategories is null ||
            input.BlockedTerms.Length > 100 || input.ReviewCategories.Length is < 1 or > 13 ||
            input.BlockedTerms.Any(term => string.IsNullOrWhiteSpace(term) || term.EnumerateRunes().Count() > 80 ||
                term.Any(char.IsControl) || !term.Normalize(NormalizationForm.FormKC).EnumerateRunes().Any(Rune.IsLetterOrDigit))))
            throw new WebAdminException(422, "invalid_policy", "Check the current version and bounded moderation rules.");
        var result = await SocialAdminCommand(db, "club.fan_content_policy", digest,
            [("action", NpgsqlDbType.Text, input is null ? "read" : "write"),
             ("version", NpgsqlDbType.Integer, input?.ExpectedVersion),
             ("terms", NpgsqlDbType.Array | NpgsqlDbType.Text, input?.BlockedTerms),
             ("categories", NpgsqlDbType.Array | NpgsqlDbType.Text, input?.ReviewCategories)], false, ct);
        return result is string json && JsonSerializer.Deserialize<FanContentPolicy>(json, CommunityJson) is { } value
            ? Results.Ok(value) : Results.Problem(statusCode: 503);
    }

    private static async Task<IResult> SocialReview<T>(HttpContext http, WebAdminService service, IWebAdminSecrets secrets,
        WebAdminConnections db, string action, Guid? post = null, int? version = null, Guid? comment = null,
        bool? approve = null, string? state = null, int? offset = null, CancellationToken ct = default)
    {
        var digest = await FanModeratorDigest(http, service, secrets, ct);
        var result = await SocialAdminCommand(db, "club.fan_social_moderate", digest,
            [("action", NpgsqlDbType.Text, action), ("post", NpgsqlDbType.Uuid, post),
             ("version", NpgsqlDbType.Integer, version), ("comment", NpgsqlDbType.Uuid, comment),
             ("approve", NpgsqlDbType.Boolean, approve), ("state", NpgsqlDbType.Text, state),
             ("offset", NpgsqlDbType.Integer, offset)], false, ct);
        if (result is null or DBNull) throw new WebAdminException(404, "not_found", "The submitted item is unavailable.");
        return result is string json && JsonSerializer.Deserialize<T>(json, CommunityJson) is { } value
            ? Results.Ok(value) : Results.Problem(statusCode: 503);
    }

    private static async Task<IResult> SocialModeratorMedia(HttpContext http, WebAdminService service, IWebAdminSecrets secrets,
        WebAdminConnections db, Guid post, int? slot, Guid? video, string kind, CancellationToken ct)
    {
        var digest = await FanModeratorDigest(http, service, secrets, ct);
        if (post == Guid.Empty || kind is not ("image" or "content" or "thumbnail") ||
            kind == "image" && slot is not (>= 1 and <= 4) || kind != "image" && (video is null || video == Guid.Empty))
            throw new WebAdminException(422, "invalid_media", "Select a submitted media item.");
        var result = await SocialAdminCommand(db, "club.fan_social_moderator_media", digest,
            [("post", NpgsqlDbType.Uuid, post), ("slot", NpgsqlDbType.Integer, slot),
             ("video", NpgsqlDbType.Uuid, video), ("kind", NpgsqlDbType.Text, kind)], true, ct);
        return SocialMediaFile(http, result, kind);
    }

    private static async Task<object?> SocialAdminCommand(WebAdminConnections db, string function, string digest,
        (string Name, NpgsqlDbType Type, object? Value)[] fields, bool binary, CancellationToken ct)
    {
        try
        {
            await using var connection = await db.OpenAsync(ct);
            var sql = "SELECT " + function + "(@digest," + string.Join(',', fields.Select(f => "@" + f.Name)) + ")" + (binary ? "" : "::text");
            await using var cmd = new NpgsqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("digest", digest);
            foreach (var f in fields) cmd.Parameters.AddWithValue(f.Name, f.Type, f.Value ?? DBNull.Value);
            return await cmd.ExecuteScalarAsync(ct);
        }
        catch (PostgresException e) when (e.SqlState is "42501" or "40001" or "22023" or "23514")
        {
            throw new WebAdminException(e.SqlState == "42501" ? 403 : e.SqlState == "40001" ? 409 : 422,
                "review_unavailable", "The submitted version changed or is unavailable for this review.");
        }
        catch (DbException) { throw new WebAdminException(503, "service_unavailable", "Fan content moderation is unavailable."); }
    }
}
