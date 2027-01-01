using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.Media;
using LefteriaFc.Api.Hub;
using System.Data.Common;
using System.Text.RegularExpressions;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.Extensions.Options;

namespace LefteriaFc.Api.WebAdmin;

public sealed record WebAdminError(string Detail, string Code);

public static class WebAdminRequestGuards
{
    public static IApplicationBuilder UseWebAdminGuards(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (!context.Request.Path.StartsWithSegments("/api/admin")) { await next(context); return; }
        context.Response.Headers.CacheControl = "no-store";
        // Once the native product is configured, moderation belongs exclusively
        // to the scoped FootVers routes. Keep deployments without FootVers intact.
        if ((context.Request.Path.StartsWithSegments("/api/admin/social/fan-content") ||
             context.Request.Path.StartsWithSegments("/api/admin/social/fan-profiles")) &&
            context.RequestServices.GetRequiredService<FootVersRegistry>().Enabled)
        {
            await Reject(context, 410, "moved_to_footvers", "Ο έλεγχος της κοινότητας μεταφέρθηκε στο FootVers.");
            return;
        }
        try
        {
            if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
            {
                var options = context.RequestServices.GetRequiredService<IOptions<WebAdminOptions>>().Value;
                if (!TrustedMutation(context.Request, options))
                {
                    await Reject(context, 403, "request_origin_denied", "The request origin is not allowed.");
                    return;
                }
                // Only explicitly named private image uploads may be multipart.
                // All writes retain the exact Origin + custom-header guard.
                var ownPhotoUpload = HttpMethods.IsPost(context.Request.Method) &&
                    context.Request.Path == "/api/admin/auth/profile/photo";
                var drillImageUpload = HttpMethods.IsPost(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                        @"\A/api/admin/academy/drills/[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}/versions/[0-9]{1,10}/images/?\z",
                        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
                var drillVideoUpload = HttpMethods.IsPost(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                        @"\A/api/admin/academy/drills/[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}/versions/[0-9]{1,10}/videos/?\z",
                        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
                var approvedVideoBody = drillVideoUpload && context.Request.ContentType=="video/mp4";
                var fanAdImageUpload = HttpMethods.IsPost(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                        @"\A/api/admin/marketing/fan-feed-placements/[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}/image\z",
                        RegexOptions.CultureInvariant);
                var websiteMediaUpload = HttpMethods.IsPost(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                        @"\A/api/admin/website/pages/(?=[a-z0-9-]{2,80}/media\z)[a-z0-9]+(?:-[a-z0-9]+)*/media\z",
                        RegexOptions.CultureInvariant);
                var newsMediaUpload = HttpMethods.IsPost(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                        @"\A/api/admin/website/news-drafts/draft_[0-9a-f]{32}/media\z",
                        RegexOptions.CultureInvariant);
                var newsArticleMediaUpload = HttpMethods.IsPost(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                        @"\A/api/admin/website/news/[^/]{1,128}/media\z",
                        RegexOptions.CultureInvariant);
                var sponsorshipMediaUpload = HttpMethods.IsPost(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                        @"\A/api/admin/website/sponsorships/(sponsor|partner)/[^/]{1,128}/media\z",
                        RegexOptions.CultureInvariant);
                var clubImageUpload = HttpMethods.IsPost(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                        @"\A/api/admin/club/media/(logo|stadium)\z",
                        RegexOptions.CultureInvariant);
                var posProductImageUpload = HttpMethods.IsPost(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                        @"\A/api/admin/pos/products/[A-Za-z0-9_-]{1,80}/media\z",
                        RegexOptions.CultureInvariant);
                var shopProductImageUpload = HttpMethods.IsPost(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                        @"\A/api/admin/website/shop-products/[^/]{1,128}/media\z",
                        RegexOptions.CultureInvariant);
                var academyGroupPhotoUpload = HttpMethods.IsPost(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                        @"\A/api/admin/football/academy-group-profiles/[A-Za-z0-9_-]{1,128}/media\z",
                        RegexOptions.CultureInvariant);
                var academyCoachPhotoUpload = HttpMethods.IsPost(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                        @"\A/api/admin/football/coaches/[^/\\\\\x00-\x1F\x7F]{1,128}/photo\z",
                        RegexOptions.CultureInvariant);
                var academyPlayerPhotoUpload = HttpMethods.IsPost(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                        @"\A/api/admin/football/players/[^/\\\\\x00-\x1F\x7F]{1,128}/private-profile/photo\z",
                        RegexOptions.CultureInvariant);
                var approvedPhotoForm = (ownPhotoUpload || drillImageUpload || fanAdImageUpload || websiteMediaUpload || newsMediaUpload || newsArticleMediaUpload || sponsorshipMediaUpload || clubImageUpload || posProductImageUpload || shopProductImageUpload || academyGroupPhotoUpload || academyCoachPhotoUpload || academyPlayerPhotoUpload) &&
                    context.Request.ContentType?.StartsWith(
                        "multipart/form-data;", StringComparison.OrdinalIgnoreCase) == true;
                if (!context.Request.HasJsonContentType() && !approvedPhotoForm && !approvedVideoBody)
                {
                    await Reject(context, 415, "json_required", "A JSON request is required.");
                    return;
                }
                // Safe full public history/description are independently bounded;
                // credential and session endpoints keep their original small cap.
                // Only the exact transcription POST may send 20 s of encoded PCM.
                var speechUpload = HttpMethods.IsPost(context.Request.Method) &&
                    context.Request.Path.Value == "/api/admin/zev/private-voice/transcribe";
                // The trusted Origin/header check above remains compulsory.
                var mediaPath = HttpMethods.IsPost(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                      @"\A/api/admin/communications/announcement-drafts/ann_[0-9a-f]{32}/media\z",
                      RegexOptions.CultureInvariant);
                var hubImagePath = HttpMethods.IsPost(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                      @"\A/api/admin/hub/editorial/[0-9a-fA-F-]{36}/images/quarantine\z",
                      RegexOptions.CultureInvariant);
                // The exact private adult editorial POST has its own strict UTF-8 JSON parser.
                var adultEditorial = HttpMethods.IsPost(context.Request.Method) &&
                    string.Equals(context.Request.Path.Value, AdminTrainingAdultEditorialEndpoints.Route, StringComparison.Ordinal);
                // 100 literal terms x 80 Unicode scalars, including JSON surrogate escapes.
                // The policy endpoint also validates count, length, categories and optimistic version.
                var fanContentPolicy = HttpMethods.IsPut(context.Request.Method) &&
                    (string.Equals(context.Request.Path.Value?.TrimEnd('/'), "/api/admin/social/fan-content/policy", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(context.Request.Path.Value?.TrimEnd('/'), "/api/admin/footvers/moderation/policy", StringComparison.OrdinalIgnoreCase));
                var limit = (websiteMediaUpload || newsMediaUpload || newsArticleMediaUpload || sponsorshipMediaUpload || clubImageUpload || posProductImageUpload || shopProductImageUpload || academyGroupPhotoUpload) ? MediaImageLimits.RequestBytes :
                    drillVideoUpload ? LefteriaFc.Domain.DrillMedia.DrillMediaInputPolicy.MaxVideoBytes :
                    (ownPhotoUpload || drillImageUpload || fanAdImageUpload || academyCoachPhotoUpload || academyPlayerPhotoUpload) ? MobileAvatarLimits.RequestBytes :
                    hubImagePath ? 2 * 1024 * 1024 + 8192 :
                    adultEditorial ? AdminTrainingAdultEditorialEndpoints.RequestLimitBytes :
                    speechUpload ? 855_000 :
                    fanContentPolicy ? 128 * 1024 :
                    mediaPath ? 4 * 1024 * 1024 + 128 * 1024 :
                    HttpMethods.IsPut(context.Request.Method) && context.Request.Path == "/api/admin/club"
                    ? 1024 * 1024 :
                    HttpMethods.IsPut(context.Request.Method) &&
                    Regex.IsMatch(context.Request.Path.Value ?? "",
                        @"\A/api/admin/website/news/[^/]{1,128}\z", RegexOptions.CultureInvariant)
                    ? 256 * 1024 :
                    (HttpMethods.IsPost(context.Request.Method) &&
                     context.Request.Path == "/api/admin/website/news-drafts" ||
                     HttpMethods.IsPut(context.Request.Method) &&
                     Regex.IsMatch(context.Request.Path.Value ?? "",
                        @"\A/api/admin/website/news-drafts/draft_[0-9a-f]{32}\z",
                        RegexOptions.CultureInvariant))
                    ? 256 * 1024 :
                    (context.Request.Path.StartsWithSegments("/api/admin/website/pages", StringComparison.OrdinalIgnoreCase))
                    ? 256 * 1024 : 16 * 1024;
                if (context.Request.ContentLength > limit)
                {
                    await Reject(context, 413, "request_too_large", "The request is too large.");
                    return;
                }
                // Drill uploads authorize the target before reading any body.
                // Their endpoint independently bounds both total and file bytes.
                if (drillImageUpload || drillVideoUpload || fanAdImageUpload || websiteMediaUpload || newsMediaUpload || newsArticleMediaUpload || sponsorshipMediaUpload || clubImageUpload || posProductImageUpload || shopProductImageUpload || academyGroupPhotoUpload || academyCoachPhotoUpload || academyPlayerPhotoUpload)
                {
                    await next(context);
                    return;
                }
                // Bound unknown-length bodies before Minimal API model binding as well.
                await using var buffered = new MemoryStream();
                var chunk = new byte[4096];
                int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) != 0)
                {
                    if (buffered.Length + count > limit)
                    {
                        await Reject(context, 413, "request_too_large", "The request is too large.");
                        return;
                    }
                    await buffered.WriteAsync(chunk.AsMemory(0, count), context.RequestAborted);
                }
                buffered.Position = 0;
                var original = context.Request.Body;
                context.Request.Body = buffered;
                try { await next(context); }
                finally { context.Request.Body = original; }
            }
            else await next(context);
        }
        catch (WebAdminException error) when (!context.Response.HasStarted)
        { await Reject(context, error.Status, error.Code, error.Message); }
        catch (Exception error) when (error is DbException or TimeoutException && !context.Response.HasStarted)
        {
            context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("WebAdmin")
                .LogWarning("Admin authentication storage unavailable ({ExceptionType})", error.GetType().Name);
            await Reject(context, 503, "admin_auth_unavailable", "Admin authentication is temporarily unavailable.");
        }
    });

    private static bool TrustedMutation(HttpRequest request, WebAdminOptions options)
    {
        var origins = request.Headers.Origin;
        if (request.Headers["X-Lefteria-Admin"].Count != 1 || request.Headers["X-Lefteria-Admin"] != "1" || origins.Count != 1 ||
            !Uri.TryCreate(origins[0], UriKind.Absolute, out var origin) || origin.UserInfo.Length != 0 ||
            origin.AbsolutePath != "/" || origin.Query.Length != 0 || origin.Fragment.Length != 0 ||
            !Uri.TryCreate(options.PublicOrigin, UriKind.Absolute, out var expected) ||
            !string.Equals(origin.GetLeftPart(UriPartial.Authority), expected.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)) return false;
        var site = request.Headers["Sec-Fetch-Site"];
        return site.Count == 0 || site.Count == 1 && site[0] is "same-origin" or "none";
    }

    private static Task Reject(HttpContext context, int status, string code, string detail)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new WebAdminError(detail, code));
    }
}
