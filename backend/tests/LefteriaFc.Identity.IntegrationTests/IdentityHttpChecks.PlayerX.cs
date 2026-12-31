using System.Buffers.Text;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LefteriaFc.Api.Hub;
using LefteriaFc.Api.Identity;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    // Reuse the accepted synthetic Academy roster, season, guardian review and
    // payment ledger fixture. The test host provides a local capturing SMS sender.
    internal async Task PlayerXSignInAsync()
    {
        await WebAdminHttpChecks.WithPlayerXStaffAsync(PlayerXFixturePath, database.Fixture, async staff =>
        {
            schoolStaff = staff;
            try
            {
                await TrainingEnrollmentAcceptanceAsync(false, paidFanFourWeeks: true, playerX: true);
                await using var db = database.CreateContext();
                await PlayerXAgentChecks.RunAsync(staff.Manager, staff.Admin, staff.WrongScope, db);
            }
            finally { schoolStaff = null; }
        });
        await using var pilot = new IdentityApplicationFactory(database.Fixture, academyMvpMode: true);
        using var client = pilot.CreateClient();
        client.DefaultRequestHeaders.Add("X-Identity-Test-Client", "22");
        foreach (var path in new[] {"/api/playerx/subscription", "/api/playerx/lessons/next",
            "/api/admin/settings/providers/playerx", "/api/playerx/auth/verify-otp"})
        {
            using var response = path.EndsWith("otp", StringComparison.Ordinal)
                ? await client.PostAsJsonAsync(path, new { }) : await client.GetAsync(path);
            var held = await ExpectAsync(response, 503);
            Check.Equal("mvp_feature_disabled", held.GetProperty("code").GetString(), "MVP fan boundary changed.");
        }
        await GetAsync(client, "/api/playerx/auth/me", 401);
        await PostAsync(client, "/api/mobile/auth/playerx/authorize", new { }, 401);
    }

    private async Task CheckPlayerXAsync(HttpClient client, LefteriaDbContext db, PhoneNumber phone,
        Guid playerId, Guid fanId, string player, string osToken, Func<Task> parentCapture,
        Func<Task> pendingPlayer, Func<string, Task> settlePlayer)
    {
        const string approve = "/api/mobile/auth/playerx/authorize";
        const string exchange = "/api/playerx/auth/exchange";
        const string verify = "/api/playerx/auth/verify-otp";
        const string me = "/api/playerx/auth/me";
        const string logout = "/api/playerx/auth/logout";
        const string subscription = "/api/playerx/subscription";
        const string enrollment = "/api/mobile/hub/training-enrollment";
        const string externalLesson = "/api/playerx/lessons/next";
        const string clubMe = "/api/mobile/auth/me";
        const string change = "/api/mobile/auth/switch-role";
        var verifier = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var consent = new { client = "ios", state, challenge, consent = true };
        void Bearer(string? token) => client.DefaultRequestHeaders.Authorization = token is null ? null : new("Bearer", token);
        async Task<string> Grant(string platform = "ios")
        {
            var grant = await PostAsync(client, approve, consent with { client = platform }, 200);
            var callback = platform == "web"
                ? "https://playerx.lefteriafc.cy/auth/web-callback"
                : "https://playerx.lefteriafc.cy/auth/callback";
            Check.Equal(callback, grant.GetProperty("redirect_uri").GetString(),
                "The callback did not match the fixed PlayerX receiver for this client.");
            Check.Equal(state, grant.GetProperty("state").GetString(), "State changed.");
            return grant.GetProperty("code").GetString()!;
        }
        object Redeem(string code, string platform = "ios") => new { client = platform, state, code, verifier };
        async Task CheckLearner(Guid id, string role)
        {
            using var response = await client.GetAsync(me);
            Check.True(response.Headers.CacheControl?.NoStore == true, "PlayerX identity was cacheable.");
            var user = await ExpectAsync(response, 200);
            Check.True(user.EnumerateObject().Select(x => x.Name).ToHashSet().SetEquals(["role", "identity_id", "expires_at", "school_code"])
                && user.GetProperty("identity_id").GetGuid() == id && user.GetProperty("role").GetString() == role,
                "PlayerX identity must be scoped and minimal.");
            var codeValue = user.GetProperty("school_code").GetString()!;
            Check.True(codeValue.Length == 15 && codeValue.StartsWith("PX-", StringComparison.Ordinal)
                && codeValue[3..].All(char.IsAsciiHexDigitUpper), "Invalid school code.");
            await CheckSchoolMemberAsync(codeValue, role, id, phone.Digits);
            await GetAsync(client, clubMe, 401);
            await PostAsync(client, change, new { role = "parent" }, 401);
            await PostAsync(client, approve, consent, 401);
            await GetAsync(client, "/api/mobile/hub/education?organization_id=lefteria_fc_academy", 401);
            await GetAsync(client, "/api/mobile/hub/fan-subscription?organization_id=lefteria_fc_academy", 401);
            await PostAsync(client, "/api/mobile/hub/training-achievements/guardian/share", new { }, 401);
        }

        var now = DateTimeOffset.UtcNow;
        var active = new MobileFanHubStatus("lefteria_fc_academy", "active", false, true, now.AddMinutes(2), null);
        Check.True(PlayerXIdentity.ActivePlayerTrack(active, now)
            && !PlayerXIdentity.ActivePlayerTrack(active with { ExpiresAt = now }, now)
            && !PlayerXIdentity.ActivePlayerTrack(active with { AudiencePlayer = false, AudienceParent = true }, now)
            && !PlayerXIdentity.ActivePlayerTrack(active with { OrganizationId = "lefteria_fc" }, now)
            && !PlayerXIdentity.ActivePlayerTrack(active with { Status = "pending" }, now),
            "Only a live Academy player track can authorize external training.");

        Check.True(!await db.Database.SqlQueryRaw<bool>("SELECT EXISTS(SELECT 1 FROM hub.playerx_reading_topics) AS \"Value\"").SingleAsync(),
            "Reading checks require a fresh disposable school.");
        try
        {
            await GetAsync(client, Reading, 401);
            await GetAsync(client, GuidedReading, 401);
            await PostAsync(client, AnswerReading, ReadingAnswer(0), 401);
            await GetAsync(client, me, 401); // No OS JWT in the school.
            await PostAsync(client, approve, consent with { consent = false }, 403);
            await PostAsync(client, approve, consent with { client = "https://other.invalid/callback" }, 403);
            var code = await Grant();
            Bearer(null);
            await PostAsync(client, exchange, new { client = "web", state, code, verifier }, 403);
            await PostAsync(client, exchange, new { client = "ios", state = verifier, code, verifier }, 403);
            await PostAsync(client, exchange, new { client = "ios", state, code, verifier = state }, 403);
            var concurrent = await Task.WhenAll(client.PostAsJsonAsync(exchange, Redeem(code)),
                client.PostAsJsonAsync(exchange, Redeem(code)));
            using var ok = concurrent.Single(x => (int)x.StatusCode == 200);
            using var denied = concurrent.Single(x => (int)x.StatusCode == 403);
            Check.True(ok.Headers.CacheControl?.NoStore == true, "PlayerX login was cacheable.");
            var result = await ExpectAsync(ok, 200);
            var token = result.GetProperty("token").GetString()!;
            Check.True(token.StartsWith("px1.", StringComparison.Ordinal) && token != osToken
                && result.GetProperty("expires_at").GetDateTimeOffset() <= DateTimeOffset.UtcNow.AddHours(24),
                "PlayerX must issue an independent, bounded credential.");
            Bearer(token);
            await CheckLearner(playerId, "player");
            await CheckReadingPlayerAsync(client, db, player);
            await GetAsync(client, subscription, 403);
            await GetAsync(client, externalLesson, 403);
            var academy = await GetAsync(client, enrollment, 200);
            Check.Equal("not_started", academy.GetProperty("status").GetString(), "Free Academy enrollment unavailable.");
            await ExpectAsync(await client.PostAsync(enrollment + "/start", null), 200);
            await PostAsync(client, logout, new { }, 200);
            await GetAsync(client, Reading, 401);
            await GetAsync(client, GuidedReading, 401);
            await GetAsync(client, me, 401);

            Bearer(osToken);
            await GetAsync(client, clubMe, 200);
            await CheckReadingFirstTeamAsync(client, db, player, async () =>
                (await PostAsync(client, exchange, Redeem(await Grant()), 200)).GetProperty("token").GetString()!);
            var expired = await Grant("android");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE identity.playerx_handoffs SET issued_at=clock_timestamp()-interval '2 minutes',
                  expires_at=clock_timestamp()-interval '90 seconds' WHERE actor={playerId}
                """);
            await PostAsync(client, exchange, Redeem(expired, "android"), 403);
            var browser = await Grant("web");
            Bearer(null);
            await PostAsync(client, exchange, Redeem(browser, "android"), 403);
            var second = await PostAsync(client, exchange, Redeem(browser, "web"), 200);
            Bearer(second.GetProperty("token").GetString());
            await CheckLearner(playerId, "player");
            var returning = await OnlyReadingAsync(client, 2);
            await CheckSingleGuidedAsync(client, "shoulder_check", 2, "practice");
            Check.True(returning.GetProperty("last_correct").GetBoolean() && !returning.GetProperty("review_due").GetBoolean(),
                "The learner's progress did not carry over to web sign-in.");
            Bearer(osToken);
            var toRevoke = await Grant();
            var rotated = await PostAsync(client, change, new { role = "fan" }, 200);
            await PostAsync(client, exchange, Redeem(toRevoke), 403);
            Bearer(second.GetProperty("token").GetString());
            await GetAsync(client, me, 401);
            Bearer(rotated.GetProperty("token").GetString());
            await PostAsync(client, approve, consent, 403);
            await GetAsync(client, me, 401);

            Bearer(null);
            await RequestAsync(client, phone);
            var otp = new { phone = phone.WireValue, code = factory.Sms.Latest(phone) };
            await PostAsync(client, verify, otp with { code = Wrong(otp.code) }, 400);
            var external = await PostAsync(client, verify, otp, 200);
            await PostAsync(client, verify, otp, 400);
            Bearer(external.GetProperty("token").GetString());
            await CheckLearner(fanId, "fan");
            Check.Equal("none", (await GetAsync(client, subscription, 200)).GetProperty("status").GetString(),
                "Unpaid learner received a subscription.");
            await GetAsync(client, Reading, 403);
            await GetAsync(client, GuidedReading, 403);
            await PostAsync(client, AnswerReading, ReadingAnswer(0, revision: 3), 403);
            await GetAsync(client, enrollment, 403);
            await GetAsync(client, externalLesson, 403);
            await parentCapture();
            await GetAsync(client, Reading, 403);
            await GetAsync(client, GuidedReading, 403);
            await PostAsync(client, AnswerReading, ReadingAnswer(0, revision: 3), 403);
            await GetAsync(client, enrollment, 403);
            await GetAsync(client, externalLesson, 403);
            await pendingPlayer();
            await GetAsync(client, Reading, 403);
            await GetAsync(client, GuidedReading, 403);
            await PostAsync(client, AnswerReading, ReadingAnswer(0, revision: 3), 403);
            await GetAsync(client, enrollment, 403);
            await GetAsync(client, externalLesson, 403);
            await settlePlayer("capture");
            Check.Equal("active", (await GetAsync(client, subscription, 200)).GetProperty("status").GetString(),
                "Verified player capture did not unlock the classroom.");
            Check.Equal("player", (await GetAsync(client, externalLesson, 200)).GetProperty("audience").GetString(),
                "The paid player lesson returned a different audience.");
            await GetAsync(client, enrollment, 200);
            await ExpectAsync(await client.PostAsync(enrollment + "/start", null), 200);
            await GetAsync(client, "/api/mobile/hub/learning/next?organization_id=lefteria_fc_academy", 403);
            await OnlyReadingAsync(client, 0);
            await CheckSingleGuidedAsync(client, "shoulder_check", 0, "new");
            await PostAsync(client, AnswerReading, ReadingAnswer(0, revision: 3), 200);
            await CheckUnityTransferAsync(client, db, () => settlePlayer("refund"));
            await GetAsync(client, Reading, 403);
            await GetAsync(client, GuidedReading, 403);
            await PostAsync(client, AnswerReading, ReadingAnswer(1, revision: 3), 403);
            await GetAsync(client, externalLesson, 403);
            await GetAsync(client, enrollment, 403);
            await CheckSchoolHoldAsync("fan", async () =>
            {
                await GetAsync(client, me, 401);
                Bearer(null);
                await RequestAsync(client, phone);
                await PostAsync(client, verify, new { phone = phone.WireValue, code = factory.Sms.Latest(phone) }, 403);
            });
            Bearer(external.GetProperty("token").GetString());
            await GetAsync(client, me, 401);

            Bearer(null);
            await LoginAsync(client, phone, "player");
            var freshOs = client.DefaultRequestHeaders.Authorization!.Parameter!;
            var browserNumber = ++clientSequence;
            database.TrackClient(browserNumber);
            client.DefaultRequestHeaders.Remove("X-Identity-Test-Client");
            client.DefaultRequestHeaders.Add("X-Identity-Test-Client", browserNumber.ToString());
            var beforePause = await PostAsync(client, exchange, Redeem(await Grant()), 200);
            var pending = await Grant();
            await CheckSchoolHoldAsync("player", async () =>
            {
                await GetAsync(client, clubMe, 200);
                await PostAsync(client, approve, consent, 403);
                await PostAsync(client, exchange, Redeem(pending), 403);
                Bearer(beforePause.GetProperty("token").GetString());
                await GetAsync(client, me, 401);
                await GetAsync(client, enrollment, 401);
                await GetAsync(client, Reading, 401);
                await GetAsync(client, GuidedReading, 401);
                await PostAsync(client, AnswerReading, ReadingAnswer(2, revision: 3), 401);
            });
            await GetAsync(client, me, 401);
            Bearer(freshOs);
            var rosterBound = await Grant();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.players SET is_transferred=true WHERE id={player}");
            await PostAsync(client, exchange, Redeem(rosterBound), 403);
            await PostAsync(client, approve, consent, 403);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.players SET is_transferred=false WHERE id={player}");
            await database.SeedIdentityAsync(phone, MobileRole.Parent);
            await PostAsync(client, approve, consent, 403);
            await LoginAsync(client, phone, "parent");
            await PostAsync(client, approve, consent, 403);
            await GetAsync(client, Reading, 401);
            await GetAsync(client, GuidedReading, 401);
            Console.WriteLine("PASS PlayerX reading approvals, scoped eligibility, private reviews and replay denial.");
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM identity.playerx_handoffs WHERE actor={playerId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM identity.playerx_sessions WHERE actor IN ({playerId},{fanId})");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM hub.playerx_reading_progress WHERE member_id IN (
                  SELECT id FROM hub.playerx_members WHERE subject_key IN (
                    hub.playerx_subject('lefteria_fc_academy','academy_player',{player}),
                    hub.playerx_subject('lefteria_fc_academy','fan_player',{fanId}::text)));
                DELETE FROM hub.playerx_reading_events WHERE (organization_id,topic) IN
                  (('lefteria_fc_academy','shoulder_check'),('lefteria_fc','free_turn'));
                DELETE FROM hub.playerx_reading_topics WHERE (organization_id,topic) IN
                  (('lefteria_fc_academy','shoulder_check'),('lefteria_fc','free_turn'));
                DELETE FROM hub.playerx_access_events WHERE member_id IN (
                  SELECT id FROM hub.playerx_members WHERE subject_key IN (
                    hub.playerx_subject('lefteria_fc_academy','academy_player',{player}),
                    hub.playerx_subject('lefteria_fc_academy','fan_player',{fanId}::text)));
                DELETE FROM hub.playerx_members WHERE subject_key IN (
                  hub.playerx_subject('lefteria_fc_academy','academy_player',{player}),
                  hub.playerx_subject('lefteria_fc_academy','fan_player',{fanId}::text))
                """);
            await database.CleanupPlayerXThrottleAsync(playerId);
        }
    }
}

internal sealed partial class TestDatabase
{
    internal async Task CleanupPlayerXThrottleAsync(Guid playerId)
    {
        var keys = clients.SelectMany(client => new[]
        {
            Fingerprint("OtpVerify", $"playerx:approve:192.0.2.{client}"),
            Fingerprint("OtpVerify", $"playerx:exchange:192.0.2.{client}")
        }).Append(Fingerprint("OtpVerify", $"playerx:player:{playerId:N}")).ToArray();
        await using var db = CreateContext();
        await db.AuthRateBuckets.Where(bucket => keys.Contains(bucket.Key)).ExecuteDeleteAsync();
    }
}
