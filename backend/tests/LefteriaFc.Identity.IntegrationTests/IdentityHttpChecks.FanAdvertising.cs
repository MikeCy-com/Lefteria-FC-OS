using System.Net;
using System.Text.Json;
using LefteriaFc.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task FanAdvertisementsAsync()
    {
        const string root = "/api/mobile/fan-community/social/advertisements";
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["MobileAuth:TrainingSessionTrackingEnabled"] = "true" })));
        HttpClient Open()
        {
            var client = host.CreateClient(new() { AllowAutoRedirect = false }); var sequence = ++clientSequence;
            database.TrackClient(sequence); client.DefaultRequestHeaders.Add("X-Identity-Test-Client", sequence.ToString()); return client;
        }
        using var fan = Open(); using var anonymous = Open(); using var parent = Open();
        var phone = database.NewPhone(); var fanId = await database.SeedIdentityAsync(phone, MobileRole.Fan);
        await using var db = database.CreateContext();
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.mobile_identities SET birthday=CURRENT_DATE-INTERVAL '12 years' WHERE id={fanId}");
        await LoginAsync(fan, phone, "fan");
        var otherPhone = database.NewPhone(); await database.SeedIdentityAsync(otherPhone, MobileRole.Parent); await LoginAsync(parent, otherPhone, "parent");
        var id = Guid.NewGuid(); var source = "cms-" + Guid.NewGuid().ToString("N");
        var image = AvatarImage(1920, 1080, SKEncodedImageFormat.Jpeg);
        var draft = JsonSerializer.Serialize(new { source_kind = "sponsor", source_id = source,
            starts_at = DateTimeOffset.UtcNow.AddHours(-1), ends_at = DateTimeOffset.UtcNow.AddHours(1), every_n = 3, priority = 10 });
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO public_content.sponsorship_editorial(organization_id,kind,item_id,draft_json,published_json,published_at,is_native) VALUES('lefteria_fc','sponsor',{source},'{{\"name\":\"Approved fixture sponsor\",\"image_url\":null}}'::jsonb,'{{\"name\":\"Approved fixture sponsor\",\"image_url\":null}}'::jsonb,now(),true)");
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO marketing.fan_ad_placements(id,organization_id,revision,draft,published,published_revision,published_at,draft_image,published_image) VALUES({id},'lefteria_fc',2,{draft}::jsonb,{draft}::jsonb,2,now(),{image},{image})");
            await ExpectAsync(await anonymous.GetAsync(root), 401); await ExpectAsync(await parent.GetAsync(root), 403);
            var page = await ExpectAsync(await fan.GetAsync(root), 200);
            var item = page.GetProperty("items").EnumerateArray().Single(v => v.GetProperty("id").GetGuid() == id);
            Check.True(item.EnumerateObject().All(p => p.Name is "id" or "organization_id" or "revision" or "starts_at" or "ends_at" or "every_n" or "priority" or "creative"), "Fan projection leaked administration fields.");
            Check.Equal(30, page.GetProperty("refresh_after_seconds").GetInt32(), "Ad authorization lease changed.");
            var imageUrl = item.GetProperty("creative").GetProperty("image_url").GetString()!;
            using (var response = await fan.GetAsync(imageUrl))
            {
                Check.Equal(HttpStatusCode.OK, response.StatusCode, "Current fan cannot read published creative.");
                Check.True(response.Headers.CacheControl?.NoStore == true, "Ad image became public cache content.");
                Check.True((await response.Content.ReadAsByteArrayAsync()).SequenceEqual(image), "Image response did not bind published bytes.");
            }
            async Task MissingImage(string imagePath)
            {
                using var response = await fan.GetAsync(imagePath);
                Check.Equal(HttpStatusCode.NotFound, response.StatusCode, "Unavailable creative did not return 404.");
                Check.True(response.Headers.CacheControl is { NoStore: true, Private: true }, "Unavailable creative lost its private no-store policy.");
                Check.Equal(0, (await response.Content.ReadAsByteArrayAsync()).Length, "Unavailable creative returned content.");
            }
            await MissingImage(root + "/" + id + "/image?revision=1");
            var privateReplacement = AvatarImage(100, 100, SKEncodedImageFormat.Jpeg);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE marketing.fan_ad_placements SET draft_image={privateReplacement},revision=3 WHERE id={id}");
            using (var response = await fan.GetAsync(imageUrl))
                Check.True((await response.Content.ReadAsByteArrayAsync()).SequenceEqual(image), "Private replacement leaked into published creative.");
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE public_content.sponsorship_editorial SET published_json=NULL,published_at=NULL WHERE item_id={source}");
            page = await ExpectAsync(await fan.GetAsync(root), 200);
            Check.True(!page.GetProperty("items").EnumerateArray().Any(v => v.GetProperty("id").GetGuid() == id), "Withdrawn source remained an active advertisement.");
            await MissingImage(imageUrl);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.mobile_identities SET is_active=false WHERE id={fanId}");
            await ExpectAsync(await fan.GetAsync(root), 403);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM marketing.fan_ad_placements WHERE id={id}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM public_content.sponsorship_editorial WHERE item_id={source} AND is_native");
        }
    }
}
