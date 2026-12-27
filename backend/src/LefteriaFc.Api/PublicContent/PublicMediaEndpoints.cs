using LefteriaFc.Api.WebAdmin;
using Microsoft.AspNetCore.Authentication;
using LefteriaFc.Application.PublicContent;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Api.PublicContent;

public static class PublicMediaEndpoints
{
    // Captured at startup with the same Academy-only release boundary that
    // gates all POS API routes. A private image URL cannot bypass that gate.
    public sealed record MediaAccess(bool PosEnabled);
    public static IEndpointRouteBuilder MapPublicMedia(this IEndpointRouteBuilder endpoints)
    {
        foreach (var method in new[] { "GET", "HEAD" })
            endpoints.MapMethods("/api/uploads/{folder}/{fileName}", [method], Deliver).AllowAnonymous()
                .WithTags("Public website").WithName(method == "GET" ? "GetPublicMedia" : "HeadPublicMedia")
                .Produces(StatusCodes.Status200OK, contentType: "image/jpeg").Produces(StatusCodes.Status404NotFound);
        foreach (var method in new[] { "GET", "HEAD" })
            endpoints.MapMethods("/api/media/{assetId:guid}/{variant}", [method], DeliverAsset).AllowAnonymous()
                .WithTags("Website media").WithName(method == "GET" ? "GetWebsiteMediaAsset" : "HeadWebsiteMediaAsset")
                .Produces(StatusCodes.Status200OK, contentType: "image/jpeg").Produces(StatusCodes.Status404NotFound);
        return endpoints;
    }

    private static IResult Deliver(string folder, string fileName, IConfiguration configuration, HttpContext context)
    {
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers.ContentSecurityPolicy = "sandbox";
        var type = PublicMediaPolicy.ContentType(folder, fileName);
        var root = configuration["PublicMedia:Root"];
        if (type is null || string.IsNullOrWhiteSpace(root)) return NotFound(context);
        var baseDirectory = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        var path = Path.GetFullPath(Path.Combine(baseDirectory, folder, fileName));
        if (!path.StartsWith(baseDirectory, StringComparison.Ordinal) || !File.Exists(path)) return NotFound(context);
        context.Response.Headers.CacheControl = PublicMediaPolicy.CacheControl;
        return Results.File(path, type, enableRangeProcessing: true, lastModified: File.GetLastWriteTimeUtc(path));
    }

    private static IResult NotFound(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        return Results.Json(new PublicContentError("Το αρχείο δεν βρέθηκε.", "media_not_found"), statusCode: 404);
    }
    private static async Task<IResult> DeliverAsset(
        Guid assetId, string variant, HttpContext context, LefteriaDbContext database,
        WebAdminConnections adminConnections, IWebAdminSecrets secrets, MediaAccess access, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        context.Response.Headers.Pragma = "no-cache";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers.ContentSecurityPolicy = "sandbox";
        if (variant is not ("original" or "large" or "medium" or "small"))
            return Results.NotFound();

        MediaReadRow? asset = null;
        try
        {
            asset = await database.Database.SqlQueryRaw<MediaReadRow>(
                """
                SELECT content_type AS "ContentType",payload AS "Payload",
                       width AS "Width",height AS "Height",sha256 AS "Sha256"
                FROM media.read_public_asset({0},{1})
                UNION ALL
                SELECT content_type AS "ContentType",payload AS "Payload",
                       width AS "Width",height AS "Height",sha256 AS "Sha256"
                FROM media.read_published_news_asset({0},{1})
                UNION ALL
                SELECT content_type AS "ContentType",payload AS "Payload",
                       width AS "Width",height AS "Height",sha256 AS "Sha256"
                FROM media.read_published_sponsorship_asset({0},{1})
                UNION ALL
                SELECT content_type AS "ContentType",payload AS "Payload",
                       width AS "Width",height AS "Height",sha256 AS "Sha256"
                FROM media.read_published_club_image_asset({0},{1})
                UNION ALL
                SELECT content_type AS "ContentType",payload AS "Payload",
                       width AS "Width",height AS "Height",sha256 AS "Sha256"
                FROM media.read_published_shop_product_asset({0},{1})
                """, assetId, variant).SingleOrDefaultAsync(ct);
        }
        catch (PostgresException error) when (error.SqlState is "42501" or "42883" or "3F000")
        {
            return Results.NotFound();
        }

        if (asset is null)
        {
            var token = context.Request.Cookies[WebAdminServices.CookieName] ?? "";
            if (!secrets.IsToken(token)) return Results.NotFound();
            // The public route is anonymous by design. Draft access must still
            // pass the normal web-admin session and credential freshness check.
            var authenticated = await context.AuthenticateAsync(WebAdminServices.Scheme);
            if (!authenticated.Succeeded) return Results.NotFound();
            try
            {
                await using var connection = await adminConnections.OpenAsync(ct);
                await using var command = new NpgsqlCommand(
                    """
                    SELECT content_type,payload,width,height,sha256
                    FROM media.read_admin_website_page_asset(@digest,@asset,@variant)
                    UNION ALL
                    SELECT content_type,payload,width,height,sha256
                    FROM media.read_admin_news_draft_asset(@digest,@asset,@variant)
                    UNION ALL
                    SELECT content_type,payload,width,height,sha256
                    FROM media.read_admin_news_article_asset(@digest,@asset,@variant)
                    UNION ALL
                    SELECT content_type,payload,width,height,sha256
                    FROM media.read_admin_sponsorship_asset(@digest,@asset,@variant)
                    UNION ALL
                    SELECT content_type,payload,width,height,sha256
                    FROM media.read_admin_club_image_asset(@digest,@asset,@variant)
                    UNION ALL
                    SELECT content_type,payload,width,height,sha256
                    FROM media.read_admin_shop_product_asset(@digest,@asset,@variant)
                    UNION ALL
                    SELECT content_type,payload,width,height,sha256
                    FROM media.read_admin_academy_group_photo_asset(@digest,@asset,@variant)
                    """ + (access.PosEnabled ? """
                    
                    UNION ALL
                    SELECT content_type,payload,width,height,sha256
                    FROM media.read_admin_pos_product_asset(@digest,@asset,@variant)
                    """ : ""), connection);
                command.Parameters.AddWithValue("digest", NpgsqlTypes.NpgsqlDbType.Text, secrets.TokenDigest(token));
                command.Parameters.AddWithValue("asset", NpgsqlTypes.NpgsqlDbType.Uuid, assetId);
                command.Parameters.AddWithValue("variant", NpgsqlTypes.NpgsqlDbType.Text, variant);
                await using var reader = await command.ExecuteReaderAsync(ct);
                if (!await reader.ReadAsync(ct)) return Results.NotFound();
                asset = new MediaReadRow
                {
                    ContentType = reader.GetString(0),
                    Payload = reader.GetFieldValue<byte[]>(1),
                    Width = reader.GetInt32(2),
                    Height = reader.GetInt32(3),
                    Sha256 = reader.GetString(4)
                };
            }
            catch (PostgresException error) when (error.SqlState is "42501" or "P0001" or "42883" or "3F000")
            {
                return Results.NotFound();
            }
        }

        context.Response.Headers.ETag = "\"" + asset.Sha256 + "\"";
        return Results.File(asset.Payload, asset.ContentType);
    }

    public sealed class MediaReadRow
    {
        public string ContentType { get; set; } = "";
        public byte[] Payload { get; set; } = [];
        public int Width { get; set; }
        public int Height { get; set; }
        public string Sha256 { get; set; } = "";
    }

}
