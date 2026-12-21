using System.Security.Cryptography;
using LefteriaFc.Api.Identity;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;

namespace LefteriaFc.Api.Crm;

public static partial class FanFeedPlacementEndpoints
{
    private static void MapImages(RouteGroupBuilder group)
    {
        group.MapGet("/{id:guid}/image", async (Guid id, string? organization_id, int version, HttpContext http,
            WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
        {
            var digest = await Authorize(http, service, secrets, organization_id, false, false, ct, true);
            if (id == Guid.Empty || version < 1) throw Invalid();
            await using var connection = await db.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand("SELECT marketing.fan_ad_admin_image(@digest,@owner,@id,@version)", connection);
            cmd.Parameters.AddWithValue("digest", digest); cmd.Parameters.AddWithValue("owner", organization_id!);
            cmd.Parameters.AddWithValue("id", id); cmd.Parameters.AddWithValue("version", version);
            object? result;
            try { result = await cmd.ExecuteScalarAsync(ct); }
            catch (PostgresException e) { throw DatabaseError(e); }
            http.Response.Headers.ContentSecurityPolicy = "sandbox";
            return result is byte[] bytes ? Results.File(bytes, "image/jpeg") : throw Missing();
        }).WithName("ReadFanFeedDraftImage").Produces(200, contentType: "image/jpeg").Produces(401).Produces(403).Produces(404).Produces(422).Produces(503);
        group.MapDelete("/{id:guid}/image", async (Guid id, string? organization_id, int version, HttpContext http,
            WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
        {
            var digest = await Authorize(http, service, secrets, organization_id, true, false, ct, true);
            if (id == Guid.Empty || version is < 1 or > 2147483646) throw Invalid();
            return Result<FanAdPlacement>(await Command(db, digest, organization_id!, "image_remove", id, version, null, null, ct));
        }).WithName("RemoveFanFeedDraftImage").Produces<FanAdPlacement>().Produces(401).Produces(403).Produces(404).Produces(409).Produces(422).Produces(503);
        group.MapPost("/{id:guid}/image", async (Guid id, string? organization_id, int version, HttpContext http,
            WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, IAvatarImageSanitizer sanitizer, CancellationToken ct) =>
        {
            var digest = await Authorize(http, service, secrets, organization_id, true, false, ct, true);
            if (id == Guid.Empty || version is < 1 or > 2147483646) throw Invalid();
            // Do not admit or decode a body before current organization/item/version authority.
            _ = Result<FanAdPlacement>(await Command(db, digest, organization_id!, "authorize_image", id, version, null, null, ct));
            var (input, contentType) = await AdminProfilePhotoEndpoints.ReadSinglePhotoAsync(http.Request, ct);
            SanitizedMobileAvatar image;
            try
            {
                if (contentType is not ("image/jpeg" or "image/png" or "image/webp") || input.AsSpan().StartsWith("GIF8"u8)) throw Invalid();
                try { image = sanitizer.SanitizeAdvertisement(input, contentType, ct); }
                catch (MobileAuthException e)
                {
                    throw new WebAdminException(e.Kind switch { MobileAuthFaultKind.TooManyRequests => 429,
                        MobileAuthFaultKind.ServiceUnavailable => 503, MobileAuthFaultKind.PayloadTooLarge => 413, _ => 422 },
                        "fan_ad_image_invalid", "Use a valid JPEG, PNG or WebP image within the advertised limits.");
                }
            }
            finally { CryptographicOperations.ZeroMemory(input); }
            try
            {
                // The database rechecks current authority and revision after decode.
                return Result<FanAdPlacement>(await Command(db, digest, organization_id!, "image_set", id, version, null, image.JpegBytes, ct));
            }
            finally { CryptographicOperations.ZeroMemory(image.JpegBytes); }
        }).DisableAntiforgery().Accepts<MobileAvatarUploadBody>("multipart/form-data")
            .WithName("UploadFanFeedDraftImage").Produces<FanAdPlacement>().Produces(401).Produces(403).Produces(404).Produces(409)
            .Produces(413).Produces(422).Produces(429).Produces(503);
    }
}
