using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.Media;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.PublicContent;

public static class AdminWebsiteMediaEndpoints
{
    private enum OwnerKind { WebsitePage, NewsDraft, NewsArticle, Sponsor, Partner, ClubImage, PosProduct, ShopProduct, AcademyGroupPhoto }
    private static readonly Regex SlugPattern = new("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant);

    public static IEndpointRouteBuilder MapAdminWebsiteMedia(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/admin/website/pages/{slug}/media", Upload)
            .RequireAuthorization(WebAdminServices.Policy)
            .DisableAntiforgery()
            .WithTags("Website administration")
            .WithName("UploadAdminWebsitePageMedia");
        endpoints.MapPost("/api/admin/website/news-drafts/{id}/media", UploadNewsDraft)
            .RequireAuthorization(WebAdminServices.Policy)
            .DisableAntiforgery()
            .WithTags("Website administration")
            .WithName("UploadAdminWebsiteNewsDraftMedia");
        endpoints.MapPost("/api/admin/website/news/{id}/media", UploadNewsArticle)
            .RequireAuthorization(WebAdminServices.Policy)
            .DisableAntiforgery()
            .WithTags("Website administration")
            .WithName("UploadAdminWebsiteNewsArticleMedia");
        endpoints.MapPost("/api/admin/website/sponsorships/{kind}/{id}/media", UploadSponsorship)
            .RequireAuthorization(WebAdminServices.Policy)
            .DisableAntiforgery()
            .WithTags("Website administration")
            .WithName("UploadAdminSponsorshipMedia");
        endpoints.MapPost("/api/admin/club/media/{slot}", UploadClubImage)
            .RequireAuthorization(WebAdminServices.Policy)
            .DisableAntiforgery()
            .WithTags("Club settings")
            .WithName("UploadAdminClubImage");
        return endpoints;
    }

    private static Task<IResult> Upload(
        string slug, string? organization_id, HttpContext context,
        IMediaImageSanitizer sanitizer, IWebAdminSecrets secrets, CancellationToken ct) =>
        UploadOwned(slug, organization_id, OwnerKind.WebsitePage, context, sanitizer, secrets, ct);

    private static Task<IResult> UploadNewsDraft(
        string id, string? organization_id, HttpContext context,
        IMediaImageSanitizer sanitizer, IWebAdminSecrets secrets, CancellationToken ct) =>
        UploadOwned(id, organization_id, OwnerKind.NewsDraft, context, sanitizer, secrets, ct);

    private static Task<IResult> UploadNewsArticle(
        string id, string? organization_id, HttpContext context,
        IMediaImageSanitizer sanitizer, IWebAdminSecrets secrets, CancellationToken ct) =>
        UploadOwned(id, organization_id, OwnerKind.NewsArticle, context, sanitizer, secrets, ct);

    private static Task<IResult> UploadSponsorship(
        string kind, string id, string? organization_id, HttpContext context,
        IMediaImageSanitizer sanitizer, IWebAdminSecrets secrets, CancellationToken ct) =>
        UploadOwned(id, organization_id, kind switch
        {
            "sponsor" => OwnerKind.Sponsor,
            "partner" => OwnerKind.Partner,
            _ => throw new WebAdminException(422,"sponsorship_invalid","Choose a sponsor or partner.")
        }, context, sanitizer, secrets, ct);

    private static Task<IResult> UploadClubImage(
        string slot, string? organization_id, HttpContext context,
        IMediaImageSanitizer sanitizer, IWebAdminSecrets secrets, CancellationToken ct) =>
        UploadOwned(slot, organization_id, OwnerKind.ClubImage, context, sanitizer, secrets, ct);

    internal static Task<IResult> UploadPosProduct(
        string id, string? organization_id, HttpContext context,
        IMediaImageSanitizer sanitizer, IWebAdminSecrets secrets, CancellationToken ct) =>
        UploadOwned(id, organization_id, OwnerKind.PosProduct, context, sanitizer, secrets, ct);

    internal static Task<IResult> UploadShopProduct(
        string id, string? organization_id, HttpContext context,
        IMediaImageSanitizer sanitizer, IWebAdminSecrets secrets, CancellationToken ct) =>
        UploadOwned(id, organization_id, OwnerKind.ShopProduct, context, sanitizer, secrets, ct);

    internal static Task<IResult> UploadAcademyGroupPhoto(
        string groupId, string? organization_id, HttpContext context,
        IMediaImageSanitizer sanitizer, IWebAdminSecrets secrets, CancellationToken ct) =>
        UploadOwned(groupId, organization_id, OwnerKind.AcademyGroupPhoto, context, sanitizer, secrets, ct);

    // Select only a fixed owner-specific wrapper, never a caller-supplied routine.
    private static async Task<IResult> UploadOwned(
        string slug, string? organization_id, OwnerKind kind, HttpContext context,
        IMediaImageSanitizer sanitizer, IWebAdminSecrets secrets, CancellationToken ct)
    {
        NoStore(context);
        var owner = organization_id switch
        {
            "lefteria_fc" => "lefteria_fc",
            "lefteria_fc_academy" => "lefteria_fc_academy",
            _ => throw new WebAdminException(400,"website_organization_invalid","Choose a valid website.")
        };
        if (kind != OwnerKind.WebsitePage && context.Request.Query["organization_id"].Count != 1)
            throw new WebAdminException(400,"invalid_organization","Choose one organization.");
        if (kind == OwnerKind.NewsDraft && !Regex.IsMatch(slug, @"\Adraft_[0-9a-f]{32}\z", RegexOptions.CultureInvariant))
            throw new WebAdminException(422,"invalid_news_draft","Invalid news draft.");
        if (kind == OwnerKind.NewsArticle && (string.IsNullOrWhiteSpace(slug) || slug.Length > 128 ||
            slug.Any(char.IsControl) || slug.Contains('/') || slug.Contains('\\')))
            throw new WebAdminException(400,"invalid_article","Choose an existing published article.");
        var sponsorship = kind is OwnerKind.Sponsor or OwnerKind.Partner;
        var sponsorshipKind = kind == OwnerKind.Sponsor ? "sponsor" : "partner";
        var clubImage = kind == OwnerKind.ClubImage;
        var posProduct = kind == OwnerKind.PosProduct;
        var shopProduct = kind == OwnerKind.ShopProduct;
        var academyGroupPhoto = kind == OwnerKind.AcademyGroupPhoto;
        if (academyGroupPhoto && (owner != "lefteria_fc_academy" ||
            !Regex.IsMatch(slug, @"\A[A-Za-z0-9_-]{1,128}\z", RegexOptions.CultureInvariant)))
            throw new WebAdminException(400,"academy_group_photo_invalid","Choose one Academy group.");
        var capability = academyGroupPhoto ? "academy:write" : posProduct ? "shop:write" : shopProduct ? "shop:write" :
            clubImage ? "settings:write" : sponsorship ? "sponsors:write" : "news:write";
        if (shopProduct && (string.IsNullOrWhiteSpace(slug) || slug is "." or ".." || slug.Length>128 ||
            slug.Trim()!=slug || slug.Any(char.IsControl) || slug.Contains('/') || slug.Contains('\\')))
            throw new WebAdminException(400,"invalid_shop_product","Choose an existing merchandise item.");
        if (posProduct && !Regex.IsMatch(slug, @"\A[A-Za-z0-9_-]{1,80}\z", RegexOptions.CultureInvariant))
            throw new WebAdminException(400,"invalid_product","Choose an existing product.");
        if (clubImage && slug is not ("logo" or "stadium"))
            throw new WebAdminException(422,"invalid_club_profile","Choose a club crest or stadium image.");
        if (sponsorship && (string.IsNullOrWhiteSpace(slug) || slug.Length > 128 ||
            slug.Trim() != slug || slug.Any(char.IsControl) || slug.Contains('/') || slug.Contains('\\')))
            throw new WebAdminException(422,"sponsorship_invalid","Choose an existing sponsor or partner.");
        if (kind == OwnerKind.WebsitePage && (slug.Length is < 2 or > 80 || !SlugPattern.IsMatch(slug)))
            throw new WebAdminException(422,"website_slug_invalid","Invalid page slug.");
        if (!string.Equals(context.Request.Headers["X-Lefteria-Admin"],"1",StringComparison.Ordinal))
            throw new WebAdminException(403,"admin_request_guard","Reload the admin workspace and try again.");

        var cookie=context.Request.Cookies[WebAdminServices.CookieName] ?? "";
        if (!secrets.IsToken(cookie)) throw new WebAdminException(401,"not_authenticated","Sign in again.");
        var digest=secrets.TokenDigest(cookie);
        if (!Guid.TryParse(context.Request.Headers["Idempotency-Key"],out var requestId))
            throw new WebAdminException(422,"media_idempotency_key_required","Retry with a new upload request.");
        // Reject out-of-scope actors before bounded multipart parsing/decoding.
        // The staging transaction independently rechecks authorization.
        await WebsitePageEndpoints.Authorized(context,owner,capability,
            async (db,tx,_,_) =>
            {
                if (kind == OwnerKind.WebsitePage) return true;
                if (academyGroupPhoto)
                {
                    await using var targetPhoto = new NpgsqlCommand(
                        "SELECT media.read_admin_academy_group_photo(@digest,@id)::text",db,tx);
                    targetPhoto.Parameters.AddWithValue("digest",digest);
                    targetPhoto.Parameters.AddWithValue("id",slug);
                    try
                    {
                        if (await targetPhoto.ExecuteScalarAsync(ct) is not string) throw MissingOwner(kind);
                    }
                    catch(PostgresException error) { throw SqlError(error,kind); }
                    return true;
                }
                if (shopProduct)
                {
                    await using var shopTarget = new NpgsqlCommand("""
                        SELECT EXISTS(SELECT 1 FROM jsonb_array_elements(
                          media.read_admin_shop_product_images(@digest,@org)->'products') p WHERE p->>'id'=@id)
                        """,db,tx);
                    shopTarget.Parameters.AddWithValue("digest",digest);
                    shopTarget.Parameters.AddWithValue("org",owner);
                    shopTarget.Parameters.AddWithValue("id",slug);
                    try
                    {
                        if (await shopTarget.ExecuteScalarAsync(ct) is not true) throw MissingOwner(kind);
                    }
                    catch(PostgresException error) { throw SqlError(error,kind); }
                    return true;
                }
                if (posProduct)
                {
                    // The restricted admin runtime has no direct POS table grant.
                    // Reuse the reviewed catalog reader, returning only existence.
                    await using var productTarget = new NpgsqlCommand("""
                        SELECT EXISTS(SELECT 1 FROM jsonb_array_elements(
                          pos.read_admin_catalog(@digest,@org)->'products') p WHERE p->>'id'=@id)
                        """,db,tx);
                    productTarget.Parameters.AddWithValue("digest",digest);
                    productTarget.Parameters.AddWithValue("org",owner);
                    productTarget.Parameters.AddWithValue("id",slug);
                    if (await productTarget.ExecuteScalarAsync(ct) is not true) throw MissingOwner(kind);
                    return true;
                }
                if (clubImage)
                {
                    await using var clubTarget = new NpgsqlCommand("""
                        SELECT EXISTS(SELECT 1 FROM public_content.import_state s
                          WHERE s.id='initial' AND s.documents_count=(SELECT count(*) FROM public_content.documents))
                          AND (SELECT count(*) FROM public_content.documents
                            WHERE kind='club' AND organization_id=@org)=1
                        """,db,tx);
                    clubTarget.Parameters.AddWithValue("org",owner);
                    if (await clubTarget.ExecuteScalarAsync(ct) is not true)
                        throw new WebAdminException(503,"public_content_unavailable","Public club profile is not available.");
                    return true;
                }
                if (sponsorship)
                {
                    await using var sponsorshipTarget = new NpgsqlCommand("""
                        SELECT CASE WHEN EXISTS(SELECT 1 FROM public_content.sponsorship_editorial
                          WHERE organization_id=@org AND kind=@kind AND item_id=@id AND is_native)
                          THEN NOT public_content.current_sponsorship_exists(@org,@kind,@id)
                          ELSE public_content.current_sponsorship_exists(@org,@kind,@id) END
                        """,db,tx);
                    sponsorshipTarget.Parameters.AddWithValue("org",owner);
                    sponsorshipTarget.Parameters.AddWithValue("kind",sponsorshipKind);
                    sponsorshipTarget.Parameters.AddWithValue("id",slug);
                    if (await sponsorshipTarget.ExecuteScalarAsync(ct) is not true) throw MissingOwner(kind);
                    return true;
                }
                if (kind == OwnerKind.NewsArticle)
                {
                    await using var ready = new NpgsqlCommand("""
                        SELECT EXISTS(SELECT 1 FROM public_content.import_state s
                          WHERE s.id='initial' AND s.documents_count=(SELECT count(*) FROM public_content.documents))
                        """,db,tx);
                    if (await ready.ExecuteScalarAsync(ct) is not true)
                        throw new WebAdminException(503,"public_content_unavailable","Public content is not initialized.");
                }
                await using var target = new NpgsqlCommand(
                    kind == OwnerKind.NewsDraft
                    ? "SELECT EXISTS(SELECT 1 FROM public_content.news_drafts WHERE organization_id=@org AND id=@id)"
                    : """
                        SELECT EXISTS(SELECT 1 FROM public_content.documents d
                          WHERE d.kind='news' AND d.organization_id=@org AND d.id=@id
                            AND EXISTS(SELECT 1 FROM public_content.published_news_routes r
                              WHERE r.organization_id=d.organization_id AND r.article_id=d.id AND r.alias=r.canonical_slug))
                        """,db,tx);
                target.Parameters.AddWithValue("org",owner);
                target.Parameters.AddWithValue("id",slug);
                if (await target.ExecuteScalarAsync(ct) is not true)
                    throw MissingOwner(kind);
                return true;
            },ct);
        var file=await ReadSingleImageAsync(context.Request,ct);
        SanitizedMediaImage? image=null;
        try
        {
            image=sanitizer.Sanitize(file.Bytes,file.ContentType,ct);
            var sanitized=image;
            var assetId=await WebsitePageEndpoints.Authorized(context,owner,capability,
                async (db,tx,actor,session) =>
                {
                    await using var command=new NpgsqlCommand(kind switch
                    {
                        OwnerKind.NewsDraft => """
                            SELECT media.stage_news_draft_asset(
                              @digest,@org,@slug,@request,@alt,@variants,@types,@widths,@heights,@payloads)
                            """,
                        OwnerKind.NewsArticle => """
                            SELECT media.stage_news_article_asset(
                              @digest,@org,@slug,@request,@alt,@variants,@types,@widths,@heights,@payloads)
                            """,
                        OwnerKind.Sponsor or OwnerKind.Partner => """
                            SELECT media.stage_sponsorship_asset(
                              @digest,@org,@ownerKind,@slug,@request,@alt,@variants,@types,@widths,@heights,@payloads)
                            """,
                        OwnerKind.ClubImage => """
                            SELECT media.stage_club_image_asset(
                              @digest,@org,@slug,@request,@alt,@variants,@types,@widths,@heights,@payloads)
                            """,
                        OwnerKind.PosProduct => """
                            SELECT media.stage_pos_product_asset(
                              @digest,@org,@slug,@request,@alt,@variants,@types,@widths,@heights,@payloads)
                            """,
                        OwnerKind.AcademyGroupPhoto => """
                            SELECT media.stage_academy_group_photo(
                              @digest,@slug,@request,@alt,@variants,@types,@widths,@heights,@payloads)
                            """,
                        OwnerKind.ShopProduct => """
                            SELECT media.stage_shop_product_asset(
                              @digest,@org,@slug,@request,@alt,@variants,@types,@widths,@heights,@payloads)
                            """,
                        _ => """
                            SELECT media.stage_website_page_asset(
                              @digest,@org,@slug,@request,@alt,@variants,@types,@widths,@heights,@payloads)
                            """
                    },db,tx);
                    command.Parameters.AddWithValue("digest",NpgsqlDbType.Text,digest);
                    command.Parameters.AddWithValue("org",NpgsqlDbType.Text,owner);
                    command.Parameters.AddWithValue("slug",NpgsqlDbType.Text,slug);
                    if(sponsorship)command.Parameters.AddWithValue("ownerKind",NpgsqlDbType.Text,sponsorshipKind);
                    command.Parameters.AddWithValue("request",NpgsqlDbType.Uuid,requestId);
                    command.Parameters.AddWithValue("alt",NpgsqlDbType.Text,file.Alt);
                    command.Parameters.AddWithValue("variants",NpgsqlDbType.Array|NpgsqlDbType.Text,sanitized.Variants.Select(v=>v.Name).ToArray());
                    command.Parameters.AddWithValue("types",NpgsqlDbType.Array|NpgsqlDbType.Text,sanitized.Variants.Select(v=>v.ContentType).ToArray());
                    command.Parameters.AddWithValue("widths",NpgsqlDbType.Array|NpgsqlDbType.Integer,sanitized.Variants.Select(v=>v.Width).ToArray());
                    command.Parameters.AddWithValue("heights",NpgsqlDbType.Array|NpgsqlDbType.Integer,sanitized.Variants.Select(v=>v.Height).ToArray());
                    command.Parameters.AddWithValue("payloads",NpgsqlDbType.Array|NpgsqlDbType.Bytea,sanitized.Variants.Select(v=>v.Bytes).ToArray());
                    try
                    {
                        return await command.ExecuteScalarAsync(ct) is Guid id
                            ? id
                            : throw new WebAdminException(503,"media_storage_unavailable","Image storage is unavailable.");
                    }
                    catch(PostgresException error) { throw SqlError(error,kind); }
                },ct);

            var preferred=sanitized.Variants.FirstOrDefault(v=>v.Name=="large") ?? sanitized.Variants[0];
            return Results.Ok(new
            {
                asset_id=assetId,
                url=$"/api/media/{assetId:D}/{preferred.Name}",
                variant=preferred.Name,
                content_type=preferred.ContentType,
                width=preferred.Width,
                height=preferred.Height,
                variants=sanitized.Variants.Select(v=>new {name=v.Name,content_type=v.ContentType,width=v.Width,height=v.Height,bytes=v.Bytes.Length})
            });
        }
        catch(MediaImageException error)
        {
            throw error.Failure switch
            {
                MediaImageFailure.InvalidInput => new WebAdminException(422,"media_image_invalid","Choose one complete JPEG, PNG or WebP image."),
                MediaImageFailure.TooLarge => new WebAdminException(413,"media_upload_too_large","Image exceeds the permitted file or pixel limit."),
                MediaImageFailure.ProcessingBusy => new WebAdminException(503,"media_processing_busy","Image processing is busy. Retry shortly."),
                _ => new WebAdminException(503,"media_processing_unavailable","Image processing is temporarily unavailable.")
            };
        }
        catch(PostgresException error) { throw SqlError(error,kind); }
        finally
        {
            CryptographicOperations.ZeroMemory(file.Bytes);
            if(image is not null)
                foreach(var variant in image.Variants) CryptographicOperations.ZeroMemory(variant.Bytes);
        }
    }

    // Contract: one UTF-8 'alt' field followed by exactly one 'file' part.
    // The parser is independently exercised by the isolated integration suite.
    public static async Task<(byte[] Bytes,string? ContentType,string Alt)> ReadSingleImageAsync(HttpRequest request,CancellationToken ct)
    {
        if(request.ContentLength>MediaImageLimits.RequestBytes)
            throw new WebAdminException(413,"media_upload_too_large","Image exceeds 10 MiB.");
        if(request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is {IsReadOnly:false} feature)
            feature.MaxRequestBodySize=MediaImageLimits.RequestBytes;
        if(!MediaTypeHeaderValue.TryParse(request.ContentType,out var mediaType) ||
            !string.Equals(mediaType.MediaType.Value,"multipart/form-data",StringComparison.OrdinalIgnoreCase))
            throw InvalidForm();
        var boundary=HeaderUtilities.RemoveQuotes(mediaType.Boundary).Value;
        if(string.IsNullOrEmpty(boundary)||boundary.Length>70)throw InvalidForm();
        var reader=new MultipartReader(boundary,request.Body)
        {
            HeadersCountLimit=16,HeadersLengthLimit=4096,
            BodyLengthLimit=MediaImageLimits.InputBytes
        };
        try
        {
            var alt=await ReadAltAsync(reader,ct);
            var section=await reader.ReadNextSectionAsync(ct);
            if(section is null ||
               !ContentDispositionHeaderValue.TryParse(section.ContentDisposition,out var disposition) ||
               !string.Equals(disposition.DispositionType.Value,"form-data",StringComparison.OrdinalIgnoreCase) ||
               HeaderUtilities.RemoveQuotes(disposition.Name).Value!="file" ||
               (!disposition.FileName.HasValue&&!disposition.FileNameStar.HasValue))
                throw InvalidForm();
            using var output=new MemoryStream();
            var buffer=ArrayPool<byte>.Shared.Rent(64*1024);
            try
            {
                int read;
                while((read=await section.Body.ReadAsync(buffer.AsMemory(),ct))!=0)
                {
                    if(output.Length+read>MediaImageLimits.InputBytes)
                        throw new WebAdminException(413,"media_upload_too_large","Image exceeds 10 MiB.");
                    await output.WriteAsync(buffer.AsMemory(0,read),ct);
                }
            }
            finally { ArrayPool<byte>.Shared.Return(buffer,clearArray:true); }
            if(output.Length==0 || await reader.ReadNextSectionAsync(ct) is not null)throw InvalidForm();
            return (output.ToArray(),section.ContentType,alt);
        }
        catch(BadHttpRequestException error) when(error.StatusCode==StatusCodes.Status413PayloadTooLarge)
        { throw new WebAdminException(413,"media_upload_too_large","Image exceeds 10 MiB."); }
        catch(InvalidDataException) { throw InvalidForm(); }
        catch(IOException) { throw InvalidForm(); }
    }

    private static async Task<string> ReadAltAsync(MultipartReader reader,CancellationToken ct)
    {
        var section=await reader.ReadNextSectionAsync(ct);
        if(section is null ||
           !ContentDispositionHeaderValue.TryParse(section.ContentDisposition,out var disposition) ||
           !string.Equals(disposition.DispositionType.Value,"form-data",StringComparison.OrdinalIgnoreCase) ||
           HeaderUtilities.RemoveQuotes(disposition.Name).Value!="alt" ||
           disposition.FileName.HasValue || disposition.FileNameStar.HasValue)
            throw InvalidAlt();

        // A 500-character UTF-8 description fits in at most 2000 bytes.
        // Read one extra byte to detect oversized fields without buffering them.
        var bytes=new byte[2001];
        var count=0;
        while(count<bytes.Length)
        {
            var read=await section.Body.ReadAsync(bytes.AsMemory(count),ct);
            if(read==0)break;
            count+=read;
        }
        if(count>2000)throw InvalidAlt();
        string alt;
        try { alt=new UTF8Encoding(false,true).GetString(bytes,0,count); }
        catch(DecoderFallbackException) { throw InvalidAlt(); }
        if(string.IsNullOrWhiteSpace(alt) || alt.Length>500 || alt.Any(char.IsControl))
            throw InvalidAlt();
        return alt;
    }

    private static WebAdminException InvalidAlt() =>
        new(422,"media_alt_text_required","Add a short description for accessibility.");

    private static void NoStore(HttpContext context)
    {
        context.Response.Headers.CacheControl="private, no-store";
        context.Response.Headers.Pragma="no-cache";
        context.Response.Headers.XContentTypeOptions="nosniff";
        context.Response.Headers.ContentSecurityPolicy="sandbox";
    }

    private static WebAdminException InvalidForm() =>
        new(422,"media_upload_form_invalid","Select exactly one image file.");

    private static WebAdminException MissingOwner(OwnerKind kind) => kind switch
    {
        OwnerKind.NewsDraft => new(404,"news_draft_not_found","This draft is not available."),
        OwnerKind.NewsArticle => new(404,"news_article_not_found","The published article does not exist."),
        OwnerKind.Sponsor or OwnerKind.Partner => new(404,"sponsorship_not_found","The sponsor or partner does not exist."),
        OwnerKind.ClubImage => new(404,"club_profile_not_found","The public club profile does not exist."),
        OwnerKind.PosProduct => new(404,"pos_product_not_found","The product does not exist."),
        OwnerKind.ShopProduct => new(404,"shop_product_not_found","The public merchandise item does not exist."),
        OwnerKind.AcademyGroupPhoto => new(404,"academy_group_photo_not_found","The Academy group is unavailable."),
        _ => new(404,"website_page_not_found","The website page was not found.")
    };

    private static WebAdminException SqlError(PostgresException error,OwnerKind kind) => error.SqlState switch
    {
        "42501" => new(403,"media_access_denied","Your website access changed. Reload and try again."),
        "23503" => MissingOwner(kind),
        "55000" when kind is OwnerKind.NewsArticle or OwnerKind.ClubImage or OwnerKind.ShopProduct => new(503,"public_content_unavailable","Public content is not initialized."),
        "55000" when kind is OwnerKind.Sponsor or OwnerKind.Partner => new(503,"sponsorship_source_unavailable","Published sponsors are not initialized."),
        "22023" => new(422,"media_image_invalid","The image or its metadata is invalid."),
        "23505" => new(409,"media_upload_conflict","This upload request conflicts with an earlier attempt."),
        "54000" => new(413,"media_quota_exceeded","The image storage limit has been reached."),
        "42883" or "3F000" => new(503,"media_storage_unavailable","Image storage is not enabled."),
        _ => new(503,"media_storage_unavailable","Image storage is temporarily unavailable.")
    };
}
