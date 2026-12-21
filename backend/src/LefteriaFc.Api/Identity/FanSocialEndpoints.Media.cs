using System.Security.Cryptography;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.FanCommunity;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Features;
using NpgsqlTypes;

namespace LefteriaFc.Api.Identity;

public static partial class MobileIdentityEndpoints
{
    // Admission also has atomic PostgreSQL quotas; this bounds API-process memory while a body is read.
    private static readonly SemaphoreSlim FanVideoUploads = new(1, 1);

    private static void MapFanSocialMedia(RouteGroupBuilder group)
    {
        group.MapGet("/capabilities", (HttpContext http, LefteriaDbContext db, IConfiguration configuration, CancellationToken ct) =>
            Execute(async () => {
                var actor = MobilePrincipal.Read(http.User);
                var profile = await FanProfileAsync(db, actor, "read", null, null, null, ct);
                var network = await NetworkOwner(db, actor, null, ct);
                return new FanSocialCapabilities(configuration.GetValue<bool>("FanCommunity:VideoProcessingEnabled") &&
                    profile.CanUseCover && network.State != "suspended", FanMediaInputPolicy.MaxSourceBytes, 60);
            }, http)).WithName("ReadFanSocialCapabilities").Produces<FanSocialCapabilities>().WithMobileErrors();
        const string imagePath = "/posts/{postId:guid}/images/{slot:int}";
        group.MapGet(imagePath, (Guid postId, int slot, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            ExecuteResult(() => ReadSocialMedia(http, db, postId, slot, null, "image", ct), http))
            .WithName("ReadFanSocialImage").Produces(200, contentType: "image/jpeg").WithMobileErrors();
        group.MapPost(imagePath, (Guid postId, int slot, int version, HttpContext http, LefteriaDbContext db,
            IAvatarImageSanitizer sanitizer, CancellationToken ct) => Execute(async () => {
                if (slot is < 1 or > 4) throw SocialInvalid();
                var actor = MobilePrincipal.Read(http.User);
                await AuthorizeSocialMediaUpload(db, actor, postId, version, null, ct);
                return await WithFanImageAsync(http.Request, sanitizer, ct,
                    jpeg => SocialPosts<FanSocialPost>(db, actor, "image_set", postId, version, slot: slot, image: jpeg, ct: ct));
            }, http)).DisableAntiforgery().Accepts<MobileAvatarUploadBody>("multipart/form-data")
            .WithName("SaveFanSocialImage").Produces<FanSocialPost>().Produces(409).Produces(413).WithMobileErrors();
        group.MapDelete(imagePath, (Guid postId, int slot, int version, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialPosts<FanSocialPost>(db, MobilePrincipal.Read(http.User), "image_remove", postId, version, slot: slot, ct: ct), http))
            .WithName("RemoveFanSocialImage").Produces<FanSocialPost>().Produces(409).WithMobileErrors();

        const string videoPath = "/posts/{postId:guid}/video/{videoId:guid}";
        group.MapPut(videoPath, (Guid postId, Guid videoId, int version, HttpContext http, LefteriaDbContext db, IConfiguration configuration, CancellationToken ct) =>
            ExecuteResult(() => UploadSocialVideo(http, db, configuration, postId, videoId, version, ct), http))
            .DisableAntiforgery().Accepts<FanVideoUploadBody>("video/mp4", "video/webm", "video/quicktime")
            .WithName("QueueFanSocialVideo").Produces<FanSocialPost>(202).Produces(409).Produces(413).WithMobileErrors();
        group.MapDelete(videoPath, (Guid postId, Guid videoId, int version, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(() => SocialPosts<FanSocialPost>(db, MobilePrincipal.Read(http.User), "video_remove", postId, version, videoId.ToString("D"), ct: ct), http))
            .WithName("RemoveFanSocialVideo").Produces<FanSocialPost>().Produces(409).WithMobileErrors();
        group.MapGet(videoPath + "/{kind}", (Guid postId, Guid videoId, string kind, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            ExecuteResult(() => ReadSocialMedia(http, db, postId, null, videoId, kind, ct), http))
            .WithName("ReadFanSocialVideo").Produces(200, contentType: "video/mp4").Produces(200, contentType: "image/jpeg")
            .Produces(206).WithMobileErrors();
    }

    private static async Task AuthorizeSocialMediaUpload(LefteriaDbContext db, MobileSession actor,
        Guid post, int version, Guid? retryVideo, CancellationToken ct)
    {
        if (post == Guid.Empty || version < 1 || retryVideo == Guid.Empty) throw SocialInvalid();
        var current = await SocialPosts<FanSocialPost>(db, actor, "read", post, ct: ct);
        if (!current.Own) throw SocialNotFound();
        if (current.Revision != version && (retryVideo is null || current.Video?.Id != retryVideo)) throw SocialConflict();
        var owner = await FanProfileAsync(db, actor, "read", null, null, null, ct);
        if (!owner.CanUseCover) throw CommunityDenied();
    }

    private static async Task<IResult> UploadSocialVideo(HttpContext http, LefteriaDbContext db, IConfiguration configuration,
        Guid post, Guid video, int version, CancellationToken ct)
    {
        var actor = MobilePrincipal.Read(http.User);
        await AuthorizeSocialMediaUpload(db, actor, post, version, video, ct);
        RequireFanVideoProcessing(configuration);
        var type = FanMediaInputPolicy.NormalizeVideoType(http.Request.ContentType) ?? throw SocialInvalid();
        if (http.Request.ContentLength > FanMediaInputPolicy.MaxSourceBytes) throw FanVideoTooLarge();
        if (!await FanVideoUploads.WaitAsync(0, ct))
            throw new MobileAuthException(MobileAuthFaultKind.TooManyRequests, MobileAuthErrorCode.RateLimited, "A video upload is in progress. Try again shortly.");
        try
        {
            var bytes = await ReadFanVideoBody(http.Request, ct);
            try
            {
                RequireFanVideoProcessing(configuration);
                var saved = await SocialQuery<FanSocialPost>(db, actor, "club.enqueue_fan_video",
                    [("post", NpgsqlDbType.Uuid, post), ("version", NpgsqlDbType.Integer, version),
                     ("job", NpgsqlDbType.Uuid, video), ("type", NpgsqlDbType.Text, type), ("source", NpgsqlDbType.Bytea, bytes)], ct);
                return Results.Accepted($"/api/mobile/fan-community/social/posts/{post:D}", saved);
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        finally { FanVideoUploads.Release(); }
    }

    private static async Task<byte[]> ReadFanVideoBody(HttpRequest request, CancellationToken ct)
    {
        if (request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
            feature.MaxRequestBodySize = FanMediaInputPolicy.MaxSourceBytes;
        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        try
        {
            int count;
            while ((count = await request.Body.ReadAsync(chunk, ct)) != 0)
            {
                if (buffer.Length + count > FanMediaInputPolicy.MaxSourceBytes) throw FanVideoTooLarge();
                await buffer.WriteAsync(chunk.AsMemory(0, count), ct);
            }
            if (buffer.Length == 0) throw SocialInvalid();
            return buffer.ToArray();
        }
        catch (BadHttpRequestException e) when (e.StatusCode == 413) { throw FanVideoTooLarge(); }
        finally
        {
            CryptographicOperations.ZeroMemory(chunk);
            if (buffer.TryGetBuffer(out var bytes)) CryptographicOperations.ZeroMemory(bytes.AsSpan());
        }
    }

    private static async Task<IResult> ReadSocialMedia(HttpContext http, LefteriaDbContext db,
        Guid post, int? slot, Guid? video, string kind, CancellationToken ct)
    {
        if (post == Guid.Empty || kind is not ("image" or "content" or "thumbnail") ||
            kind == "image" && slot is not (>= 1 and <= 4) || kind != "image" && (video is null || video == Guid.Empty)) throw SocialInvalid();
        var value = await SocialCommand(db, MobilePrincipal.Read(http.User), "club.fan_social_media",
            [("post", NpgsqlDbType.Uuid, post), ("slot", NpgsqlDbType.Integer, slot),
             ("video", NpgsqlDbType.Uuid, video), ("kind", NpgsqlDbType.Text, kind)], true, ct);
        return SocialMediaFile(http, value, kind);
    }

    private static IResult SocialMediaFile(HttpContext http, object? value, string kind)
    {
        http.Response.Headers.XContentTypeOptions = "nosniff";
        http.Response.Headers.CacheControl = "private, no-store";
        if (value is not byte[] data) return Results.NotFound();
        var maximum = kind == "content" ? FanMediaInputPolicy.MaxVideoBytes : FanMediaInputPolicy.MaxImageBytes;
        if (data.Length is < 4 || data.Length > maximum) return Results.Problem(statusCode: 503);
        return Results.File(data, kind == "content" ? "video/mp4" : "image/jpeg", enableRangeProcessing: kind == "content");
    }

    private static MobileAuthException FanVideoTooLarge() => new(MobileAuthFaultKind.PayloadTooLarge,
        MobileAuthErrorCode.InvalidInput, "Video must be at most 50 MiB.");

    private static void RequireFanVideoProcessing(IConfiguration configuration)
    {
        if (!configuration.GetValue<bool>("FanCommunity:VideoProcessingEnabled"))
            throw new MobileAuthException(MobileAuthFaultKind.ServiceUnavailable, MobileAuthErrorCode.AccountUnavailable,
                "Video processing is not enabled. Your text and photos remain available.");
    }
}
