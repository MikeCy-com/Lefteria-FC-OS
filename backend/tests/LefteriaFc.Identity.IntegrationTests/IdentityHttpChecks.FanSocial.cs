using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task FanSocialAsync()
    {
        const string root = "/api/mobile/fan-community/social";
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> {
                ["MobileAuth:TrainingSessionTrackingEnabled"] = "true", ["FanCommunity:VideoProcessingEnabled"] = "true" })));
        HttpClient Open()
        {
            var client = host.CreateClient(new() { AllowAutoRedirect = false });
            var sequence = ++clientSequence;
            database.TrackClient(sequence);
            client.DefaultRequestHeaders.Add("X-Identity-Test-Client", sequence.ToString());
            return client;
        }
        async Task<(Guid Id, Guid Member)> Fan(HttpClient client, bool adult = true)
        {
            var phone = database.NewPhone();
            var id = await database.SeedIdentityAsync(phone, MobileRole.Fan);
            await using var db = database.CreateContext();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.mobile_identities SET birthday=CASE WHEN {adult} THEN DATE '1984-05-12' ELSE CURRENT_DATE-INTERVAL '12 years' END WHERE id={id}");
            await LoginAsync(client, phone, "fan");
            await ExpectAsync(await client.PutAsJsonAsync("/api/mobile/fan-community/profile",
                new { expected_version = 0, handle = "social-" + id.ToString("N")[..10], display_name = "Supporter", bio = "Club", city = "Private city" }), 200);
            if (!adult) return (id, Guid.Empty);
            var submitted = await ExpectAsync(await client.PutAsJsonAsync("/api/mobile/fan-community/network/preferences",
                new { action = "submit", expected_version = 0, discoverable = true, allow_follows = true, allow_messages = true }), 200);
            // Fictional reviewed accounts. Cookie-authenticated moderation is exercised in FanSocialReviewAsync.
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.fan_network_members SET state='listed',reviewed_adult=true,revision=revision+1 WHERE identity_id={id}");
            return (id, submitted.GetProperty("reference").GetGuid());
        }
        static void Status(HttpResponseMessage response, int status)
        { using (response) Check.Equal(status, (int)response.StatusCode, "Unexpected status for a media/guard response."); }
        using var owner = Open(); using var reader = Open(); using var child = Open(); using var anonymous = Open();
        var a = await Fan(owner); var b = await Fan(reader); await Fan(child, false);
        var capabilities = await ExpectAsync(await owner.GetAsync(root + "/capabilities"), 200);
        Check.True(capabilities.GetProperty("video_upload_enabled").GetBoolean(), "Explicit fixture video admission not enabled.");
        var childCapabilities = await ExpectAsync(await child.GetAsync(root + "/capabilities"), 200);
        Check.True(!childCapabilities.GetProperty("video_upload_enabled").GetBoolean(), "Child received video recording permission.");
        await ExpectAsync(await anonymous.GetAsync(root + "/feed"), 401);
        Status(await owner.GetAsync("/api/admin/social/fan-content/posts"), 401);
        var id = Guid.NewGuid(); var path = root + "/posts/" + id;
        var saved = await ExpectAsync(await owner.PutAsJsonAsync(path, new { body = "Training #Club", expected_version = 0 }), 200);
        Check.True(saved.GetProperty("own").GetBoolean(), "Draft ownership missing.");
        Check.Equal("private", saved.GetProperty("audience").GetString(), "Draft shared automatically.");
        await ExpectAsync(await reader.GetAsync(path), 404);
        await ExpectAsync(await reader.PutAsJsonAsync(path, new { body = "Foreign", expected_version = 1 }), 404);
        var legacy = await ExpectAsync(await owner.GetAsync("/api/mobile/fan-community/posts/" + id), 200);
        Check.Equal("private", legacy.GetProperty("audience").GetString(), "Legacy audience changed.");

        var jpeg = AvatarImage(180, 90, SKEncodedImageFormat.Jpeg);
        using (var form = AvatarForm(jpeg, "image/jpeg"))
            saved = await ExpectAsync(await owner.PostAsync(path + "/images/1?version=1", form), 200);
        Status(await reader.GetAsync(path + "/images/1"), 404);
        saved = await ExpectAsync(await owner.PostAsJsonAsync(path + "/publication", new { audience = "public", expected_version = 2 }), 200);
        Check.Equal("checking", saved.GetProperty("state").GetString(), "Publication bypassed automatic checking.");
        Check.Equal("unavailable", saved.GetProperty("moderation").GetProperty("status").GetString(), "Visual media must remain held.");
        await ExpectAsync(await reader.GetAsync(path), 404);
        await ExpectAsync(await owner.GetAsync("/api/mobile/fan-community/posts/" + id), 404);
        await ExpectAsync(await owner.PostAsJsonAsync(path + "/publication", new { audience = "public", expected_version = 2 }), 409);
        async Task FixtureHistoricalMedia()
        {
            await using var db = database.CreateContext();
            var held = await ExpectAsync(await owner.GetAsync(path), 200);
            Check.Equal("checking", held.GetProperty("state").GetString(), "New visual media left its private hold.");
            Check.Equal("unavailable", held.GetProperty("moderation").GetProperty("status").GetString(), "Visual media entered the provider queue.");
            await ExpectAsync(await reader.GetAsync(path), 404);
            // Privileged disposable historical fixture only. Retain the existing
            // published-media authorization, Range and withdrawal coverage.
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.fan_community_posts SET publication_state='published',published_revision=revision,published_at=clock_timestamp() WHERE id={id}");
        }
        await FixtureHistoricalMedia();
        var shared = await ExpectAsync(await reader.GetAsync(path), 200);
        Check.Equal(JsonValueKind.Null, shared.GetProperty("moderation").ValueKind, "Reader received the author's assessment details.");
        Check.True(!shared.GetProperty("own").GetBoolean(), "Second reader became owner.");
        Check.True(!shared.ToString().Contains("Private city", StringComparison.Ordinal), "Shared post exposed private profile fields.");
        using (var response = await reader.GetAsync(path + "/images/1")) {
            Check.Equal(HttpStatusCode.OK, response.StatusCode, "Published photo unavailable.");
            Check.True(response.Headers.CacheControl is { NoStore: true, Private: true }, "Shared media became publicly cacheable.");
        }
        var liked = await ExpectAsync(await reader.PutAsJsonAsync(path + "/like", new { liked = true }), 200);
        Check.Equal(1L, liked.GetProperty("likes_count").GetInt64(), "Like missing.");
        liked = await ExpectAsync(await reader.PutAsJsonAsync(path + "/like", new { liked = true }), 200);
        Check.Equal(1L, liked.GetProperty("likes_count").GetInt64(), "Retried like duplicated.");
        var comment = Guid.NewGuid();
        var commentPath = path + "/comments/" + comment;
        var pending = await ExpectAsync(await reader.PutAsJsonAsync(commentPath, new { body = "Great training", parent_id = (Guid?)null }), 200);
        Check.Equal("pending", pending.GetProperty("state").GetString(), "Comment bypassed moderation.");
        var ownerComments = await ExpectAsync(await owner.GetAsync(path + "/comments"), 200);
        Check.Equal(0, ownerComments.GetProperty("items").GetArrayLength(), "Another member saw a pending comment.");
        await ExpectAsync(await reader.PutAsJsonAsync(commentPath, new { body = "Great training", parent_id = (Guid?)null }), 200);
        await ExpectAsync(await owner.DeleteAsync(commentPath), 404);

        var official = await ExpectAsync(await reader.GetAsync(root + "/targets?kind=official"), 200);
        Check.Equal(2, official.GetProperty("items").GetArrayLength(), "Canonical official pages missing.");
        await ExpectAsync(await reader.PostAsJsonAsync(root + "/targets/official/lefteria_fc/relationships", new { action = "follow" }), 200);
        var followed = await ExpectAsync(await reader.GetAsync(root + "/targets?kind=official&view=following"), 200);
        Check.Equal("lefteria_fc", followed.GetProperty("items")[0].GetProperty("id").GetString(), "Official follow did not persist.");
        await ExpectAsync(await reader.PostAsJsonAsync(root + "/targets/official/other/relationships", new { action = "follow" }), 404);
        await ExpectAsync(await reader.PostAsJsonAsync(root + "/targets/official/lefteria_fc/relationships", new { action = "player_links" }), 422);
        await ExpectAsync(await reader.PostAsJsonAsync(root + "/targets/fan/" + a.Member + "/relationships", new { action = "follow" }), 200);
        await ExpectAsync(await owner.PostAsJsonAsync("/api/mobile/fan-community/network/members/" + b.Member + "/relationships", new { action = "accept" }), 200);
        saved = await ExpectAsync(await owner.PostAsJsonAsync(path + "/publication", new { audience = "followers", expected_version = 3 }), 200);
        await FixtureHistoricalMedia();
        await ExpectAsync(await reader.GetAsync(path), 200);
        await ExpectAsync(await child.GetAsync(path), 404);
        await using (var db = database.CreateContext())
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.fan_community_profiles SET revision=revision+1 WHERE identity_id={b.Id}");
        await ExpectAsync(await reader.GetAsync(path), 404);
        Status(await reader.GetAsync(path + "/images/1"), 404);
        await using (var db = database.CreateContext())
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.fan_network_members SET submitted_profile_revision=submitted_profile_revision+1 WHERE identity_id={b.Id}");
        await ExpectAsync(await reader.GetAsync(path), 200);

        saved = await ExpectAsync(await owner.PutAsJsonAsync(path, new { body = "Private replacement", expected_version = 4 }), 200);
        Check.Equal("draft", saved.GetProperty("state").GetString(), "Editing preserved old approval.");
        Status(await reader.GetAsync(path + "/images/1"), 404);
        using (var deleted = await reader.DeleteAsync(commentPath)) Check.Equal(HttpStatusCode.NoContent, deleted.StatusCode,
            "Comment owner could not remove their words after post withdrawal.");
        await ExpectAsync(await owner.PostAsJsonAsync(path + "/publication", new { audience = "private", expected_version = 5 }), 200);
        var video = Guid.NewGuid(); var videoPath = path + "/video/" + video;
        using (var disabledHost = host.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["FanCommunity:VideoProcessingEnabled"] = "false" }))))
        using (var disabled = disabledHost.CreateClient(new() { AllowAutoRedirect = false })) {
            var sequence = ++clientSequence;
            database.TrackClient(sequence);
            disabled.DefaultRequestHeaders.Add("X-Identity-Test-Client", sequence.ToString());
            disabled.DefaultRequestHeaders.Authorization = owner.DefaultRequestHeaders.Authorization;
            var unavailable = await ExpectAsync(await disabled.GetAsync(root + "/capabilities"), 200);
            Check.True(!unavailable.GetProperty("video_upload_enabled").GetBoolean(), "Disabled processor advertised video availability.");
            using var input = new ByteArrayContent([0x1a, 0x45, 0xdf, 0xa3]);
            input.Headers.ContentType = new MediaTypeHeaderValue("video/webm");
            await ExpectAsync(await disabled.PutAsync(videoPath + "?version=6", input), 503);
        }
        async Task<JsonElement> Upload(byte[] bytes, int expected)
        {
            using var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = MediaTypeHeaderValue.Parse("video/webm;codecs=\"vp8,opus\"");
            return await ExpectAsync(await owner.PutAsync(videoPath + "?version=6", content), expected);
        }
        saved = await Upload([0x1a, 0x45, 0xdf, 0xa3, 0, 0, 0, 0], 202);
        Check.Equal("quarantined", saved.GetProperty("video").GetProperty("state").GetString(), "Uninspected source became ready.");
        await Upload([0x1a, 0x45, 0xdf, 0xa3, 0, 0, 0, 0], 202);
        await Upload([0x1a, 0x45, 0xdf, 0xa3, 1, 0, 0, 0], 409);
        Status(await owner.GetAsync(videoPath + "/content"), 404);
        await ExpectAsync(await owner.DeleteAsync("/api/mobile/fan-community/posts/" + id + "?version=7"), 404);
        await ExpectAsync(await owner.PostAsJsonAsync(path + "/publication", new { audience = "public", expected_version = 7 }), 409);
        // A trusted-worker envelope fixture tests HTTP delivery, not codec acceptance. The actual codec is tested separately.
        byte[] processed = [0, 0, 0, 24, 0x66, 0x74, 0x79, 0x70, 0x69, 0x73, 0x6f, 0x6d, 0, 0, 0, 0];
        await using (var db = database.CreateContext()) {
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.fan_social_video_jobs SET state='ready',finished_at=clock_timestamp() WHERE id={video} AND author_id={a.Id}");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO club.fan_social_video_results(job_id,mp4,thumbnail,duration_ms,width,height) VALUES({video},{processed},{jpeg},1000,640,360)");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM club.fan_social_video_sources WHERE job_id={video}");
        }
        async Task Range(HttpClient client, int expected)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, videoPath + "/content");
            request.Headers.Range = new RangeHeaderValue(0, 7);
            using var response = await client.SendAsync(request);
            Check.Equal(expected, (int)response.StatusCode, "Range request bypassed current audience or did not return partial content.");
            if (expected == 206) {
                Check.Equal("video/mp4", response.Content.Headers.ContentType?.MediaType, "Wrong processed media type.");
                Check.True(response.Headers.CacheControl is { NoStore: true, Private: true }, "Range response cache policy is unsafe.");
                Check.Equal(0L, response.Content.Headers.ContentRange?.From ?? -1, "Range start missing.");
                Check.Equal(7L, response.Content.Headers.ContentRange?.To ?? -1, "Range end missing.");
                Check.True((await response.Content.ReadAsByteArrayAsync()).SequenceEqual(processed.Take(8)), "Range bytes differ from processed output.");
            }
        }
        await Range(owner, 206); await Range(reader, 404);
        await ExpectAsync(await owner.PostAsJsonAsync(path + "/publication", new { audience = "public", expected_version = 7 }), 200);
        await FixtureHistoricalMedia();
        await Range(reader, 206);
        using (var thumbnail = await reader.GetAsync(videoPath + "/thumbnail")) {
            Check.Equal(HttpStatusCode.OK, thumbnail.StatusCode, "Approved thumbnail unavailable.");
            Check.Equal("image/jpeg", thumbnail.Content.Headers.ContentType?.MediaType, "Thumbnail format was not sanitized.");
            Check.True((await thumbnail.Content.ReadAsByteArrayAsync()).SequenceEqual(jpeg), "Thumbnail bytes changed.");
        }
        await ExpectAsync(await owner.PostAsJsonAsync(path + "/publication", new { audience = "private", expected_version = 8 }), 200);
        await Range(reader, 404); await Range(owner, 206);
        Status(await reader.GetAsync(videoPath + "/thumbnail"), 404);
        await ExpectAsync(await owner.DeleteAsync(videoPath + "?version=9"), 200);
        await using (var db = database.CreateContext()) {
            var remaining = await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM club.fan_social_video_sources WHERE job_id={video}").SingleAsync();
            Check.Equal(0, remaining, "Canceled upload retained raw source.");
            var outputs = await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM club.fan_social_video_results WHERE job_id={video}").SingleAsync();
            Check.Equal(0, outputs, "Removed video retained processed output.");
        }
        // A separate text-only submission exercises real HTTP admission and
        // canonical worker completion with a synthetic provider result.
        var textPost = Guid.NewGuid();
        var textPath = root + "/posts/" + textPost;
        await ExpectAsync(await owner.PutAsJsonAsync(textPath, new { body = "Synthetic text fixture", expected_version = 0 }), 200);
        var textSubmission = await ExpectAsync(await owner.PostAsJsonAsync(textPath + "/publication", new { audience = "public", expected_version = 1 }), 200);
        Check.Equal("queued", textSubmission.GetProperty("moderation").GetProperty("status").GetString(), "Text assessment not queued.");
        await ExpectAsync(await reader.GetAsync(textPath), 404);
        await using (var db = database.CreateContext()) {
            var raw = await db.Database.SqlQueryRaw<string>("SELECT coalesce(club.claim_fan_content_check()::text,'null') AS \"Value\"").SingleAsync();
            using var claim = JsonDocument.Parse(raw);
            var row = claim.RootElement;
            Check.Equal(textPost, row.GetProperty("post_id").GetGuid(), "Text assessment claim mismatch.");
            var contentJob = row.GetProperty("job_id").GetGuid(); var lease = row.GetProperty("lease").GetGuid();
            var coverage = new[] { "text" };
            var detail = "{\"profile\":\"fan-content-v1\",\"audio\":\"not_applicable\"}";
            var result = await db.Database.SqlQuery<string>($"SELECT club.finish_fan_content_check({contentJob},{lease},'clean',ARRAY[]::text[],{coverage},NULL,{detail}::jsonb) AS \"Value\"").SingleAsync();
            Check.Equal("clean", result, "Text-only clean revision did not publish.");
        }
        await ExpectAsync(await reader.GetAsync(textPath), 200);
        await ExpectAsync(await owner.DeleteAsync(textPath + "?version=2"), 200);
        var childPost = Guid.NewGuid();
        await ExpectAsync(await child.PutAsJsonAsync(root + "/posts/" + childPost, new { body = "Private text", expected_version = 0 }), 200);
        await ExpectAsync(await child.PostAsJsonAsync(root + "/posts/" + childPost + "/publication", new { audience = "public", expected_version = 1 }), 403);
        using (var large = new StringContent(JsonSerializer.Serialize(new { body = new string('x', 17000), expected_version = 10 }), System.Text.Encoding.UTF8, "application/json"))
            Status(await owner.PutAsync(path.ToUpperInvariant(), large), 413);
        await ExpectAsync(await owner.DeleteAsync(path + "?version=10"), 200);
        await ExpectAsync(await owner.GetAsync(path), 404);
    }
}
