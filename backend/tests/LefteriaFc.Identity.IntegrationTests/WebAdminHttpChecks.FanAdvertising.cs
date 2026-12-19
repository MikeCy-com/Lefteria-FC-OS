using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task FanAdvertisingAsync()
    {
        const string root = "/api/admin/marketing/fan-feed-placements";
        const string owner = "?organization_id=lefteria_fc";
        var manager = await database.SeedAsync(role: "manager", organizations: ["lefteria_fc"]);
        var marketer = await database.SeedAsync(role: "marketing", organizations: ["lefteria_fc"]);
        var editor = await database.SeedAsync(role: "editor", organizations: ["lefteria_fc"]);
        var foreign = await database.SeedAsync(role: "manager", organizations: ["lefteria_fc_academy"]);
        using var main = Client(); using var creative = Client(); using var readOnly = Client(); using var other = Client();
        var m = await LoginAsync(main, manager); var w = await LoginAsync(creative, marketer);
        var r = await LoginAsync(readOnly, editor); var o = await LoginAsync(other, foreign);
        var id = Guid.NewGuid(); var source = await database.SeedFanAdSponsorAsync();
        try
        {
            object Draft(int cadence = 4) => new { source_kind = "sponsor", source_id = source,
                starts_at = DateTimeOffset.UtcNow.AddMinutes(-5), ends_at = DateTimeOffset.UtcNow.AddDays(1), every_n = cadence, priority = 50 };
            async Task<JsonElement> Change(HttpClient client, string cookie, HttpMethod method, string path, object payload, int status)
            {
                using var request = Mutation(path, JsonContent.Create(payload)); request.Method = method;
                request.Headers.Add("Cookie", cookie); using var response = await client.SendAsync(request);
                return await ExpectJsonAsync(response, status);
            }
            using (var response = await main.GetAsync(root + owner)) await ExpectStatusAsync(response, 401);
            using (var response = await GetAsync(other, root + owner, o.Cookie)) await ExpectStatusAsync(response, 403);
            using (var response = await GetAsync(readOnly, root + "/sources" + owner, r.Cookie))
            {
                var sources = await ExpectJsonAsync(response, 200);
                Require(sources.GetProperty("items").EnumerateArray().Any(v => v.GetProperty("source_id").GetString() == source), "Approved sponsor missing from actual picker.");
            }
            await Change(readOnly, r.Cookie, HttpMethod.Put, root + "/" + id + owner, new { expected_revision = 0, draft = Draft() }, 403);
            await Change(creative, w.Cookie, HttpMethod.Put, root + "/" + id + owner, new { expected_revision = 0, draft = Draft(2) }, 422);
            var saved = await Change(creative, w.Cookie, HttpMethod.Put, root + "/" + id + owner, new { expected_revision = 0, draft = Draft() }, 200);
            Require(saved.GetProperty("revision").GetInt32() == 1 && saved.GetProperty("published").ValueKind == JsonValueKind.Null, "Creation published without approval.");
            using var bitmap = new SKBitmap(2560, 1440); bitmap.Erase(SKColors.Gold);
            using var image = SKImage.FromBitmap(bitmap); using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            async Task Upload(string cookie, byte[] bytes, string mime, int expected, int status)
            {
                using var form = new MultipartFormDataContent(); using var body = new ByteArrayContent(bytes);
                body.Headers.ContentType = new MediaTypeHeaderValue(mime); form.Add(body, "file", "creative.png");
                using var request = Mutation(root + "/" + id + "/image" + owner + "&version=" + expected, form);
                request.Headers.Add("Cookie", cookie); using var response = await creative.SendAsync(request);
                await ExpectStatusAsync(response, status);
            }
            await Upload(o.Cookie, [1, 2, 3], "image/png", 1, 403);
            await Upload(w.Cookie, [1, 2, 3], "image/png", 1, 422);
            await Upload(w.Cookie, png.ToArray(), "image/png", 1, 200);
            using (var response = await GetAsync(readOnly, root + "/" + id + "/image" + owner + "&version=2", r.Cookie))
            {
                await ExpectStatusAsync(response, 200);
                Require(response.Headers.CacheControl?.NoStore == true, "Private creative became cacheable.");
                using var decoded = SKBitmap.Decode(await response.Content.ReadAsByteArrayAsync());
                Require(decoded.Width == 1920 && decoded.Height == 1080, "Admin creative not actually Full HD after sanitization.");
            }
            await Change(creative, w.Cookie, HttpMethod.Post, root + "/" + id + "/publication" + owner, new { expected_revision = 2, publish = true }, 403);
            saved = await Change(main, m.Cookie, HttpMethod.Post, root + "/" + id + "/publication" + owner, new { expected_revision = 2, publish = true }, 200);
            Require(saved.GetProperty("published_revision").GetInt32() == 3 && saved.GetProperty("published_has_image").GetBoolean(), "Manager approval did not capture creative.");
            await Change(main, m.Cookie, HttpMethod.Post, root + "/" + id + "/publication" + owner, new { expected_revision = 2, publish = false }, 409);
            saved = await Change(creative, w.Cookie, HttpMethod.Put, root + "/" + id + owner, new { expected_revision = 3, draft = Draft(6) }, 200);
            Require(saved.GetProperty("published").GetProperty("every_n").GetInt32() == 4 &&
                saved.GetProperty("draft").GetProperty("every_n").GetInt32() == 6, "Unapproved draft changed live placement.");
            saved = await Change(main, m.Cookie, HttpMethod.Post, root + "/" + id + "/publication" + owner, new { expected_revision = 4, publish = false }, 200);
            Require(saved.GetProperty("published").ValueKind == JsonValueKind.Null && !saved.GetProperty("published_has_image").GetBoolean(), "Withdrawal retained published image.");
            await database.RevokeOrganizationAsync(marketer, "lefteria_fc");
            await Upload(w.Cookie, png.ToArray(), "image/png", 5, 403);
        }
        finally { await database.RemoveFanAdFixtureAsync(id, source); }
    }
}

internal sealed partial class WebAdminDatabaseFixture
{
    private readonly HashSet<string> fanAdSources = [];
    public async Task<string> SeedFanAdSponsorAsync()
    {
        var id = "cms-" + Guid.NewGuid().ToString("N"); fanAdSources.Add(id);
        await using var db = await OwnerAsync();
        await using var cmd = new NpgsqlCommand("""
          INSERT INTO public_content.sponsorship_editorial(organization_id,kind,item_id,draft_json,published_json,published_at,is_native)
          VALUES('lefteria_fc','sponsor',@id,'{"name":"Fixture sponsor","description":"Public ad creative","image_url":null,"website_url":"https://example.invalid","display_order":1}',
            '{"name":"Fixture sponsor","description":"Public ad creative","image_url":null,"website_url":"https://example.invalid","display_order":1}',now(),true)
          """, db);
        cmd.Parameters.AddWithValue("id", id); await cmd.ExecuteNonQueryAsync(); return id;
    }
    public async Task RemoveFanAdFixtureAsync(Guid id, string source)
    {
        if (!fanAdSources.Remove(source)) throw new InvalidOperationException("Unknown advertising fixture cleanup.");
        await using var db = await OwnerAsync();
        await using var cmd = new NpgsqlCommand("""
          DELETE FROM marketing.fan_ad_placements WHERE id=@id AND organization_id='lefteria_fc' AND draft->>'source_id'=@source;
          DELETE FROM public_content.sponsorship_editorial WHERE item_id=@source AND organization_id='lefteria_fc' AND kind='sponsor' AND is_native
          """, db);
        cmd.Parameters.AddWithValue("id", id); cmd.Parameters.AddWithValue("source", source); await cmd.ExecuteNonQueryAsync();
    }
}
