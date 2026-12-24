using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task FanSocialReviewAsync()
    {
        const string path = "/api/admin/social/fan-content";
        var moderator = await database.SeedAsync(role: "super_admin", organizations: ["lefteria_fc"]);
        var manager = await database.SeedAsync(role: "manager", organizations: ["lefteria_fc"]);
        var academy = await database.SeedAsync(role: "super_admin", organizations: ["lefteria_fc_academy"]);
        using var main = Client(); var login = await LoginAsync(main, moderator);
        using var limited = Client(); var limitedLogin = await LoginAsync(limited, manager);
        using var youth = Client(); var youthLogin = await LoginAsync(youth, academy);
        using (var response = await GetAsync(limited, path + "/posts", limitedLogin.Cookie)) await ExpectStatusAsync(response, 403);
        using (var response = await GetAsync(youth, path + "/posts", youthLogin.Cookie)) await ExpectStatusAsync(response, 403);
        using (var response = await GetAsync(limited, path + "/policy", limitedLogin.Cookie)) await ExpectStatusAsync(response, 403);
        using (var response = await GetAsync(youth, path + "/policy", youthLogin.Cookie)) await ExpectStatusAsync(response, 403);
        await FanContentPolicyRoundTripAsync(main, login.Cookie, limited, limitedLogin.Cookie);
        var fixture = await database.SeedFanContentReviewAsync();
        try
        {
            using (var response = await GetAsync(main, path + "/posts?state=pending", login.Cookie)) {
                var queue = await ExpectJsonAsync(response, 200);
                var item = queue.GetProperty("items").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == fixture.Post);
                Require(item.GetProperty("own").ValueKind == System.Text.Json.JsonValueKind.False, "Moderator post ownership must be a boolean false.");
                Require(!queue.GetProperty("items").EnumerateArray().Any(row => row.GetProperty("id").GetGuid() == fixture.PrivatePost), "Owner draft leaked to moderation queue.");
            }
            using (var privateMedia = await GetAsync(main, path + "/posts/" + fixture.PrivatePost + "/images/1", login.Cookie))
                await ExpectStatusAsync(privateMedia, 404);
            async Task Review(int version, bool approve, int expected)
            {
                using var request = Mutation(path + "/posts/" + fixture.Post + "/review", JsonContent.Create(new { expected_version = version, approve }));
                request.Headers.Add("Cookie", login.Cookie);
                using var response = await main.SendAsync(request);
                if (expected != 200) { await ExpectStatusAsync(response, expected); return; }
                var post = await ExpectJsonAsync(response, 200);
                Require(post.GetProperty("state").GetString() == (approve ? "published" : "rejected"), "Review did not persist decision.");
                Require(!post.GetProperty("own").GetBoolean(), "Review response invalid owner projection.");
            }
            await Review(1, true, 200);
            await Review(1, false, 409);
            using (var response = await GetAsync(main, path + "/comments?state=pending", login.Cookie)) {
                var queue = await ExpectJsonAsync(response, 200);
                Require(queue.GetProperty("items").EnumerateArray().Any(row => row.GetProperty("id").GetGuid() == fixture.Comment &&
                    row.GetProperty("post_id").GetGuid() == fixture.Post), "Pending comment not bound to post.");
            }
            using (var request = Mutation(path + "/comments/" + fixture.Comment + "/review", JsonContent.Create(new { approve = true }))) {
                request.Headers.Add("Cookie", login.Cookie);
                using var response = await main.SendAsync(request);
                await ExpectStatusAsync(response, 200);
            }
            await Review(2, false, 200);
            using (var request = Mutation(path + "/posts/" + fixture.PrivatePost + "/review", JsonContent.Create(new { expected_version = 1, approve = true }))) {
                request.Headers.Add("Cookie", login.Cookie);
                using var response = await main.SendAsync(request);
                await ExpectStatusAsync(response, 404);
            }
        }
        finally { await database.RemoveFanReviewAsync(fixture.Id); }
    }

    private static async Task FanContentPolicyRoundTripAsync(HttpClient client, string cookie, HttpClient limited, string limitedCookie)
    {
        const string path = "/api/admin/social/fan-content/policy";
        using var response = await GetAsync(client, path, cookie);
        var original = await ExpectJsonAsync(response, 200);
        var version = original.GetProperty("version").GetInt32();
        var terms = original.GetProperty("blocked_terms").EnumerateArray().Select(v => v.GetString()!).ToArray();
        var categories = original.GetProperty("review_categories").EnumerateArray().Select(v => v.GetString()!).ToArray();
        async Task Write(HttpClient caller, string callerCookie, int expectedVersion, string[] words, string[] selected, int status)
        {
            using var request = Mutation(path, JsonContent.Create(new { expected_version = expectedVersion, blocked_terms = words, review_categories = selected }));
            request.Method = HttpMethod.Put; request.Headers.Add("Cookie", callerCookie);
            using var saved = await caller.SendAsync(request);
            await ExpectStatusAsync(saved, status);
        }
        await Write(limited, limitedCookie, version, ["fixture"], categories, 403);
        await Write(client, cookie, version, [new string('x', 81)], categories, 422);
        await Write(client, cookie, version, ["\uFF9E"], categories, 422);
        await Write(client, cookie, version, ["δοκιμαστική φράση"], ["unsupported"], 422);
        using (var oversized = Mutation(path, new StringContent(new string(' ', 128 * 1024 + 1), System.Text.Encoding.UTF8, "application/json")))
        {
            oversized.Method = HttpMethod.Put; oversized.Headers.Add("Cookie", cookie);
            using var rejected = await client.SendAsync(oversized); await ExpectStatusAsync(rejected, 413);
        }
        await Write(client, cookie, version, ["δοκιμαστική φράση"], categories, 200);
        try
        {
            await Write(client, cookie, version, terms, categories, 409);
            using var read = await GetAsync(client, path, cookie);
            var current = await ExpectJsonAsync(read, 200);
            Require(current.GetProperty("version").GetInt32() == version + 1 &&
                current.GetProperty("blocked_terms")[0].GetString() == "δοκιμαστική φράση", "Policy save did not persist the versioned rules.");
            Require(current.TryGetProperty("worker_last_seen_at", out _) && current.TryGetProperty("queued_count", out _),
                "Policy does not expose actual worker/checking status.");
        }
        finally { await Write(client, cookie, version + 1, terms, categories, 200); }
    }
}

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task<(Guid Id, Guid Post, Guid PrivatePost, Guid Comment)> SeedFanContentReviewAsync()
    {
        var fan = await SeedFanReviewAsync();
        var post = Guid.NewGuid(); var own = Guid.NewGuid(); var comment = Guid.NewGuid();
        var identities = new TestDatabase(fixture, "unused-in-owner-fixture");
        await using var db = identities.CreateContext();
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.fan_network_members SET state='listed',reviewed_adult=true WHERE identity_id={fan.Id}");
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO club.fan_community_posts(id,author_id,body,revision,audience,publication_state) VALUES({post},{fan.Id},'Submitted club story',1,'public','pending'),({own},{fan.Id},'Private diary',1,'private','draft')");
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO club.fan_content_checks(post_id,post_revision,policy_version,state,reasons,coverage,checked_at) SELECT {post},1,version,'flagged',ARRAY['sexual'],ARRAY['text'],clock_timestamp() FROM club.fan_content_policy_settings WHERE id");
        using var bitmap = new SKBitmap(8, 8);
        bitmap.Erase(SKColors.Gold);
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Jpeg, 85);
        var image = encoded.ToArray();
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO club.fan_community_post_images(post_id,slot,sanitized_jpeg) VALUES({own},1,{image})");
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO club.fan_social_comments(id,post_id,fan_id,body) VALUES({comment},{post},{fan.Id},'Pending fixture comment')");
        return (fan.Id, post, own, comment);
    }
}
