using System.Text.Json;
using LefteriaFc.Api.Audiences;
using LefteriaFc.Api.PublicContent;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class HomepageBirthdayChecks
{
    public static void Run()
    {
        const string home = "canonical-home-sections";
        const string owner = "lefteria_fc";
        string[] previous = ["hero","sponsors","reviews","standings","destinations","news","match-center",
            "academy-spotlight","player-of-the-month","sideline-promo","editorial"];
        var layout = previous.Select(id => new WebsiteNativeSectionPlacement(id,id != "standings")).ToArray();
        WebsitePageContent Page(IReadOnlyList<WebsiteNativeSectionPlacement> placements) =>
            new("Home","","","","hidden",0,[], NativeSections:new WebsiteNativeSectionLayout(1,placements));
        var legacy = Page(layout);
        WebsitePageEndpoints.ValidateNativeSectionLayout(owner,home,legacy);
        if (!legacy.NativeSections!.Placements.Select(row => row.Id).SequenceEqual(previous) ||
            legacy.NativeSections.Placements.Single(row => row.Id == "standings").Enabled)
            throw new InvalidOperationException("The saved homepage order and hidden standings must survive.");
        WebsitePageEndpoints.ValidateNativeSectionLayout(owner,home,Page([..layout,new("birthdays",false)]));
        foreach (var invalid in new[] { layout[..^1], [..layout[..^1], layout[1]], [..layout[..^1],new("birthdays",true)] })
        {
            try { WebsitePageEndpoints.ValidateNativeSectionLayout(owner,home,Page(invalid)); }
            catch (WebAdminException e) when (e.Status == 422) { continue; }
            throw new InvalidOperationException("An incomplete or duplicated homepage layout was accepted.");
        }

        var window = new WebsiteShopWindow(new(2026,12,30), new(2027,1,1), "catalog");
        WebsitePageContent Scheduled(WebsiteShopWindow setting) =>
            legacy with { NativeSections = legacy.NativeSections! with { ShopWindow = setting } };
        WebsitePageEndpoints.ValidateNativeSectionLayout(owner, home, Scheduled(window));
        foreach (var invalid in new[] { window with { StartsOn = new(2027,1,2) }, window with { Artwork = "external" } })
        {
            try { WebsitePageEndpoints.ValidateNativeSectionLayout(owner, home, Scheduled(invalid)); }
            catch (WebAdminException e) when (e.Status == 422) { continue; }
            throw new InvalidOperationException("An invalid public shop window was accepted.");
        }

        var options = new JsonSerializerOptions { PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower };
        foreach (var missing in new[] { "{}", """{"expected_revision":0}""", """{"consented":false}""" })
        {
            try { JsonSerializer.Deserialize<AdminPlayerBirthdayEndpoints.BirthdayPublicationCommand>(missing, options); }
            catch (JsonException) { continue; }
            throw new InvalidOperationException("An incomplete birthday publication command was accepted.");
        }
        var valid = JsonSerializer.Deserialize<AdminPlayerBirthdayEndpoints.BirthdayPublicationCommand>(
            """{"expected_revision":0,"consented":false}""", options);
        if (valid is not { ExpectedRevision:0, Consented:false })
            throw new InvalidOperationException("Explicit consent withdrawal must be retained.");
    }
}
