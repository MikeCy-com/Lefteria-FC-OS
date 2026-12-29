using LefteriaFc.Application.PublicContent;

namespace LefteriaFc.Api.PublicContent;

public static class PublicContentEndpoints
{
    public static IEndpointRouteBuilder MapPublicContentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/public").AllowAnonymous().WithTags("Public website");
        group.MapGet("/site", async (string? organization_id, PublicContentService service, TimeProvider clock, HttpContext context, CancellationToken token) =>
        {
            var now = clock.GetUtcNow();
            return await Execute(organization_id,service,context,token,site=>SiteView(site,now),matchRoutesAt:now);
        })
            .WithName("GetPublicSite").Produces<PublicSiteResult>().Produces<PublicContentError>(400).Produces<PublicContentError>(503);
        group.MapGet("/academy/navigation", async (PublicContentService service, HttpContext context, CancellationToken token) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            if (!string.Equals(context.Request.Path.Value, "/api/public/academy/navigation", StringComparison.Ordinal))
                return Results.NotFound();
            if (context.Request.Query.Count != 0)
                return Results.Json(new PublicContentError("Μη έγκυρα φίλτρα.", "invalid_filters"), statusCode: 400);
            try
            {
                var navigation = await service.GetAcademyNavigationAsync(token);
                return navigation is null ? Unavailable() : Results.Ok(navigation);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { return Unavailable(); }
        }).WithName("GetPublicAcademyNavigation").Produces<PublicAcademyNavigation>()
            .Produces<PublicContentError>(400).Produces(404).Produces<PublicContentError>(503);
        group.MapGet("/news", async (string? organization_id, string? category, int? offset, int? limit, bool? summaries,
            PublicContentService service, HttpContext context, CancellationToken token) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            if (offset is < 0 or > 20000 || limit is < 1 or > 100 || category?.Length > 200)
                return Results.Json(new PublicContentError("Μη έγκυρα φίλτρα.", "invalid_filters"), statusCode: 400);
            return await ExecuteNews(organization_id, service, context, token, news =>
            {
                var rows = news.Where(row => category is null || row.Category == category).ToArray();
                var page = rows.Skip(offset ?? 0).Take(limit ?? 20);
                if (summaries is not true)
                    return new PublicNewsResult(page.ToArray(), rows.Length, offset ?? 0, limit ?? 20);
                // Only count the already scoped, deduplicated public feed.
                return new PublicNewsResult(page.Select(row => row with { Content = string.Empty }).ToArray(),
                    rows.Length, offset ?? 0, limit ?? 20)
                {
                    Categories = news.Where(row => !string.IsNullOrWhiteSpace(row.Category) && row.Category.Length <= 200)
                        .GroupBy(row => row.Category, StringComparer.Ordinal)
                        .Select(group => new PublicNewsCategory(group.Key, group.Count())).ToArray()
                };
            });
        }).WithName("GetPublicNews").Produces<PublicNewsResult>().Produces<PublicContentError>(400).Produces<PublicContentError>(503);
        group.MapGet("/news/{id}", async (string id, string? organization_id, PublicContentService service, HttpContext context, CancellationToken token) =>
            await ExecuteNews(organization_id, service, context, token, news => news.SingleOrDefault(), notFoundWhenNull: true, articleId: id))
            .WithName("GetPublicNewsArticle").Produces<PublicArticle>().Produces<PublicContentError>(400).Produces<PublicContentError>(404).Produces<PublicContentError>(503);
        group.MapGet("/matches/lookup", async (string? selector, PublicContentService service, HttpContext context, CancellationToken token) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            if (context.Request.Query.Count != 1 || context.Request.Query["selector"].Count != 1 ||
                selector is null || selector.Length is < 1 or > 400 || selector.Any(char.IsControl) ||
                selector.Contains('/') || selector.Contains('\\'))
                return MatchNotFound();
            try
            {
                var results = await service.GetMatchAsync(selector, token);
                if (results is null || results.Count > 1) return Unavailable();
                if (results.Count == 0) return MatchNotFound();
                var fixture = results[0];
                return Results.Ok(new PublicMatchLookup(fixture, PublicFixtureClock.KickoffAt(fixture.MatchDate, fixture.MatchTime)));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { return Unavailable(); }
        }).WithName("LookupPublicMatch").Produces<PublicMatchLookup>().Produces<PublicContentError>(404).Produces<PublicContentError>(503);
        return endpoints;
    }
    private static async Task<IResult> ExecuteNews<T>(string? organization, PublicContentService service, HttpContext context, CancellationToken token,
        Func<IReadOnlyList<PublicArticle>, T> project, bool notFoundWhenNull = false, string? articleId = null)
    {
        context.Response.Headers.CacheControl = "no-store";
        // Absence is a global public feed, not a third organization and not a
        // CMS ownership grant. An explicit selector remains exact visibility.
        if (organization is not null && !PublicContentService.IsOrganization(organization))
            return Results.Json(new PublicContentError("Μη έγκυρος οργανισμός.", "invalid_organization"), statusCode: 400);
        try
        {
            var news = await service.GetNewsAsync(organization, token, articleId);
            if (news is null) return Unavailable();
            var result = project(news);
            return notFoundWhenNull && result is null
                ? Results.Json(new PublicContentError("Το άρθρο δεν βρέθηκε.", "not_found"), statusCode: 404) : Results.Ok(result);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception) { return Unavailable(); }
    }

    private static PublicSiteResult SiteView(PublicSiteResult site, DateTimeOffset now)
    {
        var fixtures = PublicFixtureClock.SelectSiteFixtures(site.Fixtures,now);
        return site with { News = site.News.Take(20).ToArray(), Fixtures = fixtures, GeneratedAt = now,
            TimeZone = PublicFixtureClock.TimeZone,
            FixtureClock = fixtures.Select(row => new PublicFixtureInstant(row.Id, PublicFixtureClock.KickoffAt(row.MatchDate, row.MatchTime))).ToArray() };
    }
    private static async Task<IResult> Execute<T>(string? organization, PublicContentService service, HttpContext context, CancellationToken token,
        Func<PublicSiteResult, T> project, bool notFoundWhenNull = false, DateTimeOffset? matchRoutesAt = null)
    {
        // Public organization selection never reads an admin cookie/principal.
        organization ??= "lefteria_fc";
        context.Response.Headers.CacheControl = "no-store";
        if (!PublicContentService.IsOrganization(organization))
            return Results.Json(new PublicContentError("Μη έγκυρος οργανισμός.", "invalid_organization"), statusCode: 400);
        try
        {
            var site = await service.GetSiteAsync(organization, token, matchRoutesAt);
            if (site is null) return Unavailable();
            var result = project(site);
            return notFoundWhenNull && result is null
                ? Results.Json(new PublicContentError("Το άρθρο δεν βρέθηκε.", "not_found"), statusCode: 404) : Results.Ok(result);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            // Never expose database/input/source-document details in responses.
            return Unavailable();
        }
    }
    private static IResult MatchNotFound() => Results.Json(new PublicContentError("Ο αγώνας δεν βρέθηκε.", "not_found"), statusCode: 404);
    private static IResult Unavailable() => Results.Json(new PublicContentError("Το περιεχόμενο δεν είναι προσωρινά διαθέσιμο.", "public_content_unavailable"), statusCode: 503);
}
