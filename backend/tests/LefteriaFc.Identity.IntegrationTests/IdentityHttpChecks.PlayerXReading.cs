using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private const string Reading = "/api/playerx/reading";
    private const string AnswerReading = Reading + "/answer";
    private const string ReadingAdmin = "/api/admin/playerx/reading";
    private const string AcademyReading = ReadingAdmin + "?organization_id=" + AcademyOwner;
    private const string FirstTeamReading = ReadingAdmin + "?organization_id=lefteria_fc";

    private static object ReadingAnswer(int attempts, string choice = "b", int revision = 1,
        string topic = "shoulder_check", int version = 1) =>
        new { topic, version, revision, expected_attempts = attempts, choice_id = choice };

    private static async Task<JsonElement> ToggleReadingAsync(HttpClient client, bool enabled,
        int revision, int status, string topic = "shoulder_check", string organization = AcademyOwner, int version = 1)
    {
        using var response = await client.PutAsJsonAsync(ReadingAdmin, new
        {
            organization_id = organization, topic, version, enabled, expected_revision = revision
        });
        Check.True(response.Headers.CacheControl?.NoStore == true, "Reading controls were cacheable.");
        return await ExpectAsync(response, status);
    }

    private static JsonElement ReadingTopic(JsonElement board, string id = "shoulder_check") =>
        board.GetProperty("topics").EnumerateArray().Single(t => t.GetProperty("topic").GetString() == id);

    private static async Task<JsonElement> OnlyReadingAsync(HttpClient client, int attempts,
        string topic = "shoulder_check")
    {
        using var response = await client.GetAsync(Reading);
        Check.True(response.Headers.CacheControl?.NoStore == true, "Reading practice was cacheable.");
        var lesson = (await ExpectAsync(response, 200)).GetProperty("lessons").EnumerateArray().Single();
        Check.True(lesson.GetProperty("topic").GetString() == topic && lesson.GetProperty("version").GetInt32() == 1
            && lesson.GetProperty("attempts").GetInt32() == attempts && lesson.GetProperty("revision").GetInt64() > 0
            && !lesson.TryGetProperty("outcomes", out _) && !lesson.TryGetProperty("last_choice", out _)
            && !lesson.TryGetProperty("member_id", out _) && !lesson.TryGetProperty("organization_id", out _)
            && lesson.GetProperty("choices").EnumerateArray().All(c =>
                c.EnumerateObject().Select(f => f.Name).ToHashSet().SetEquals(["id", "label"])),
            "The player projection exposed an answer, identifier, stale attempt or another topic.");
        foreach (var field in new[] { "review_at", "last_correct", "reminder" })
            Check.True((lesson.GetProperty(field).ValueKind == JsonValueKind.Null) == (attempts == 0),
                "A saved review must be complete, and an untouched topic must have no review.");
        return lesson;
    }

    private static void CheckReadingContent(JsonElement board)
    {
        var topics = board.GetProperty("topics").EnumerateArray().ToArray();
        Check.True(topics.Length == 12 && topics.DistinctBy(t => t.GetProperty("topic").GetString()).Count() == 12 &&
            topics.All(t => !t.GetProperty("enabled").GetBoolean() && t.GetProperty("revision").GetInt64() == 0),
            "Reading scenes must remain unpublished until school approval.");
        foreach (var category in new[] { "scan", "support", "switch", "transition" })
            Check.Equal(3, topics.Count(t => t.GetProperty("preview").GetProperty("category").GetString() == category),
                "Reading progression is missing a category.");
        foreach (var topic in topics)
        {
            var preview = topic.GetProperty("preview");
            var markers = preview.GetProperty("markers").EnumerateArray().ToArray();
            var numbers = markers.Select(m => m.GetProperty("number").GetInt32()).ToHashSet();
            var choices = preview.GetProperty("choices").EnumerateArray().ToArray();
            var outcomes = topic.GetProperty("outcomes").EnumerateArray().ToArray();
            Check.True(preview.GetProperty("topic").GetString() == topic.GetProperty("topic").GetString()
                && preview.GetProperty("attempts").GetInt32() == 0 && !preview.GetProperty("review_due").GetBoolean()
                && markers.Length is >= 5 and <= 7 && markers.Length == numbers.Count && numbers.All(n => n is >= 1 and <= 22)
                && markers.Count(m => m.GetProperty("kind").GetString() == "self") == 1
                && markers.Any(m => m.GetProperty("number").GetInt32() == preview.GetProperty("ball").GetInt32()
                    && m.GetProperty("kind").GetString() != "space")
                && markers.All(m => m.GetProperty("x").GetInt32() is >= 0 and <= 100
                    && m.GetProperty("y").GetInt32() is >= 0 and <= 100
                    && m.GetProperty("kind").GetString() is "self" or "teammate" or "opponent" or "space"
                    && m.GetProperty("label").GetString() is { Length: > 0 } && m.GetProperty("cue").GetString() is { Length: > 0 })
                && choices.Select(c => c.GetProperty("id").GetString()).SequenceEqual(["a", "b", "c"])
                && outcomes.Length == 3 && outcomes.Count(o => o.GetProperty("correct").GetBoolean()) == 1
                && outcomes.All(o => numbers.Contains(o.GetProperty("target").GetInt32())
                    && o.GetProperty("explanation").GetString() is { Length: > 0 }
                    && o.GetProperty("reflection").GetString() is { Length: > 0 }
                    && o.GetProperty("reminder").GetString() is { Length: > 0 }),
                "An exercise is missing accessible cues, legal pitch geometry, or choice-specific feedback.");
        }
    }

    private async Task CheckReadingPlayerAsync(HttpClient client, LefteriaDbContext db, string player)
    {
        var staff = schoolStaff!;
        CheckReadingContent(await GetAsync(staff.Manager, AcademyReading, 200));
        await GetAsync(staff.ClubManager, AcademyReading, 403);
        await GetAsync(staff.WrongScope, AcademyReading, 403);
        await GetAsync(staff.Admin, FirstTeamReading, 403);
        await GetAsync(staff.Admin, AcademyReading + "&organization_id=lefteria_fc", 400);
        await GetAsync(client, Reading + "?organization_id=lefteria_fc", 400);
        await ToggleReadingAsync(staff.ClubManager, true, 0, 403);
        await ToggleReadingAsync(staff.WrongScope, true, 0, 403);
        await ToggleReadingAsync(staff.Manager, true, 0, 400, "unknown");
        await ToggleReadingAsync(staff.Manager, true, 0, 409, version: 2);
        staff.Manager.DefaultRequestHeaders.Remove("Origin");
        try { await ToggleReadingAsync(staff.Manager, true, 0, 403); }
        finally { staff.Manager.DefaultRequestHeaders.Add("Origin", WebAdminApplicationFactory.Origin); }

        await ToggleReadingAsync(staff.WrongScope, true, 0, 200, "free_turn", "lefteria_fc");
        Check.Equal(0, (await GetAsync(client, Reading, 200)).GetProperty("lessons").GetArrayLength(),
            "A different organization enabled Academy content.");
        await ReadGuidedAsync(client, 0);
        await PostAsync(client, AnswerReading, ReadingAnswer(0), 409);
        var board = await ToggleReadingAsync(staff.Manager, true, 0, 200);
        Check.Equal(1, ReadingTopic(board).GetProperty("revision").GetInt32(), "Topic approval was not recorded.");
        await ToggleReadingAsync(staff.Admin, false, 0, 409);
        var lesson = await OnlyReadingAsync(client, 0);
        Check.True(!lesson.GetProperty("review_due").GetBoolean(), "A first encounter was counted as a review.");
        await CheckGuidedAdaptationAsync(client, staff.Manager, db, schoolIds["player"], board);
        await PostAsync(client, AnswerReading, ReadingAnswer(0, "x"), 400);
        await PostAsync(client, AnswerReading, ReadingAnswer(0, version: 2), 409);
        await PostAsync(client, AnswerReading, ReadingAnswer(0, topic: "free_turn"), 409);
        await PostAsync(client, AnswerReading, ReadingAnswer(2), 409);
        using (var spoofed = await client.PostAsJsonAsync(AnswerReading, new
            { topic = "shoulder_check", version = 1, revision = 1, expected_attempts = 0, choice_id = "a", correct = true }))
            Check.Equal(HttpStatusCode.BadRequest, spoofed.StatusCode, "A learner supplied a computed field.");

        // DOB changes and live release withdrawal must stop both read and save, even after a valid GET.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE club.academy_player_private_profiles SET birth_date_override=CURRENT_DATE WHERE player_id={player}
            """);
        try
        {
            await GetAsync(client, Reading, 403);
            await GetAsync(client, GuidedReading, 403);
            await PostAsync(client, AnswerReading, ReadingAnswer(0), 403);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE club.academy_player_private_profiles SET birth_date_override=
                  ((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '9 years')::date WHERE player_id={player}
                """);
        }
        await db.Database.ExecuteSqlRawAsync("UPDATE hub.training_delivery_release SET enabled=false WHERE singleton");
        try { await PostAsync(client, AnswerReading, ReadingAnswer(0), 403); }
        finally { await db.Database.ExecuteSqlRawAsync("UPDATE hub.training_delivery_release SET enabled=true WHERE singleton"); }

        var requests = await Task.WhenAll(client.PostAsJsonAsync(AnswerReading, ReadingAnswer(0, "a")),
            client.PostAsJsonAsync(AnswerReading, ReadingAnswer(0, "a")));
        using var ok = requests.Single(r => r.StatusCode == HttpStatusCode.OK);
        using var stale = requests.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        var missed = await ExpectAsync(ok, 200);
        var soon = missed.GetProperty("review_at").GetDateTimeOffset();
        Check.True(!missed.GetProperty("correct").GetBoolean() && !missed.GetProperty("review_due").GetBoolean()
            && missed.GetProperty("attempts").GetInt32() == 1 && missed.GetProperty("target").GetInt32() == 6
            && soon > DateTimeOffset.UtcNow.AddHours(23) && soon < DateTimeOffset.UtcNow.AddHours(25),
            "A missed cue must suggest an earlier, private review.");
        await PostAsync(client, AnswerReading, ReadingAnswer(0, "a"), 409);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE hub.playerx_reading_progress SET answered_at=clock_timestamp()-interval '25 hours'
              WHERE member_id={schoolIds["player"]} AND topic='shoulder_check'
            """);
        var due = await OnlyReadingAsync(client, 1);
        Check.True(due.GetProperty("review_due").GetBoolean() && !due.GetProperty("last_correct").GetBoolean() &&
            due.GetProperty("reminder").GetString() == missed.GetProperty("reminder").GetString(),
            "The returning learner lost the saved cue.");

        await ToggleReadingAsync(staff.Admin, false, 1, 200);
        Check.Equal(0, (await GetAsync(client, Reading, 200)).GetProperty("lessons").GetArrayLength(),
            "Withdrawing a topic must remove it immediately.");
        await ReadGuidedAsync(client, 0);
        await PostAsync(client, AnswerReading, ReadingAnswer(1), 409);
        await ToggleReadingAsync(staff.Manager, true, 2, 200);
        await PostAsync(client, AnswerReading, ReadingAnswer(1), 409);
        var right = await PostAsync(client, AnswerReading, ReadingAnswer(1, revision: 3), 200);
        Check.True(right.GetProperty("correct").GetBoolean() && right.GetProperty("attempts").GetInt32() == 2 &&
            right.GetProperty("explanation").GetString() != missed.GetProperty("explanation").GetString() &&
            right.GetProperty("review_at").GetDateTimeOffset() > soon.AddHours(47) &&
            right.GetProperty("review_at").GetDateTimeOffset() < soon.AddHours(49),
            "Targeted feedback or the longer review interval was not saved.");
        var summary = ReadingTopic(await GetAsync(staff.Admin, AcademyReading, 200));
        Check.True(summary.GetProperty("learners").ValueKind == JsonValueKind.Null &&
            summary.GetProperty("attempts").ValueKind == JsonValueKind.Null &&
            summary.GetProperty("preview").GetProperty("attempts").GetInt32() == 0,
            "The school board exposed a small group or personal response.");
        await CheckReadingAggregateAsync(staff, client, db);
    }

    private static async Task CheckReadingAggregateAsync(PlayerXStaff staff, HttpClient client, LefteriaDbContext db)
    {
        var synthetic = Enumerable.Range(1, 4).Select(_ => Guid.NewGuid()).ToArray();
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO hub.playerx_members(id,organization_id,kind,subject_key)
                  SELECT id,'lefteria_fc_academy','fan_player',hub.playerx_subject('lefteria_fc_academy','fan_player',id::text)
                  FROM unnest({synthetic}) AS rows(id);
                INSERT INTO hub.playerx_reading_progress(member_id,organization_id,topic,version,attempts,last_choice,answered_at)
                  SELECT id,'lefteria_fc_academy','shoulder_check',1,1,'c',clock_timestamp()
                  FROM unnest({synthetic}) AS rows(id);
                """);
            var summary = ReadingTopic(await GetAsync(staff.Admin, AcademyReading, 200));
            Check.True(summary.GetProperty("learners").GetInt64() == 5 && summary.GetProperty("attempts").GetInt64() == 6
                && synthetic.All(id => !summary.GetRawText().Contains(id.ToString(), StringComparison.OrdinalIgnoreCase)),
                "Expected only thresholded per-topic participation counters.");
            await CheckReadingReapprovalAsync(staff, client, db, synthetic);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM hub.playerx_reading_progress WHERE member_id=ANY({synthetic});
                DELETE FROM hub.playerx_members WHERE id=ANY({synthetic});
                """);
        }
    }

    private static async Task CheckReadingReapprovalAsync(PlayerXStaff staff, HttpClient client,
        LefteriaDbContext db, Guid[] synthetic)
    {
        const string topic = "passing_angle";
        static void AssertSwitch(JsonElement board, bool enabled, int revision)
        {
            var row = ReadingTopic(board, topic);
            Check.True(row.GetProperty("revision").GetInt32() == revision &&
                row.GetProperty("enabled").GetBoolean() == enabled && (enabled
                    ? row.GetProperty("learners").GetInt64() == 5 && row.GetProperty("attempts").GetInt64() == 5
                    : row.GetProperty("learners").ValueKind == JsonValueKind.Null &&
                      row.GetProperty("attempts").ValueKind == JsonValueKind.Null),
                "The effective school approval, revision or hidden participation counters diverged.");
        }

        try
        {
            await ToggleReadingAsync(staff.Admin, true, 0, 200, topic);
            await PostAsync(client, AnswerReading, ReadingAnswer(0, topic: topic), 200);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO hub.playerx_reading_progress(member_id,organization_id,topic,version,attempts,last_choice,answered_at)
                  SELECT id,{AcademyOwner},{topic},1,1,'c',clock_timestamp() FROM unnest({synthetic}) AS rows(id)
                """);
            AssertSwitch(await GetAsync(staff.Manager, AcademyReading, 200), true, 1);
            var original = await db.Database.SqlQuery<Guid>($"""
                SELECT actor_id AS "Value" FROM hub.playerx_reading_events
                  WHERE organization_id={AcademyOwner} AND topic={topic} AND revision=1
                """).SingleAsync();
            Check.Equal(1, await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM identity.admin_organization_grants
                  WHERE admin_account_id={original} AND organization_id={AcademyOwner}
                """), "The synthetic approver lacked a current school grant.");
            try
            {
                AssertSwitch(await GetAsync(staff.Manager, AcademyReading, 200), false, 1);
                await OnlyReadingAsync(client, 2); // The other manager's exercise stays visible.
                await CheckSingleGuidedAsync(client, "shoulder_check", 2, "practice");
                await PostAsync(client, AnswerReading, ReadingAnswer(1, topic: topic), 409);
                await ToggleReadingAsync(staff.Manager, true, 0, 409, topic);
                AssertSwitch(await ToggleReadingAsync(staff.Manager, true, 1, 200, topic), true, 2);
                var resumed = (await GetAsync(client, Reading, 200)).GetProperty("lessons").EnumerateArray()
                    .Single(l => l.GetProperty("topic").GetString() == topic);
                Check.True(resumed.GetProperty("revision").GetInt32() == 2 && resumed.GetProperty("attempts").GetInt32() == 1,
                    "Reapproval must restore the same learner's saved response under the new revision.");
                await PostAsync(client, AnswerReading, ReadingAnswer(1, topic: topic), 409);
                AssertSwitch(await ToggleReadingAsync(staff.Manager, false, 2, 200, topic), false, 3);
            }
            finally
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
                      VALUES({original},{AcademyOwner})
                    """);
            }
            AssertSwitch(await GetAsync(staff.Admin, AcademyReading, 200), false, 3);
            await OnlyReadingAsync(client, 2);
            Console.WriteLine("PASS revoked reading approval, hidden counts, reapproval and preserved progress.");
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM hub.playerx_reading_progress WHERE organization_id={AcademyOwner} AND topic={topic};
                DELETE FROM hub.playerx_reading_events WHERE organization_id={AcademyOwner} AND topic={topic};
                DELETE FROM hub.playerx_reading_topics WHERE organization_id={AcademyOwner} AND topic={topic};
                """);
        }
    }

    private async Task CheckReadingFirstTeamAsync(HttpClient client, LefteriaDbContext db,
        string academyPlayer, Func<Task<string>> obtainPlayerX)
    {
        var phone = database.NewPhone();
        var user = await database.SeedIdentityAsync(phone, MobileRole.Player);
        var player = "ci-reading-" + Guid.NewGuid().ToString("N");
        var previous = client.DefaultRequestHeaders.Authorization;
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO club.players(id,organization_id,name,number,position,team_type,is_active,
                  is_archived,is_transferred,has_explicit_picker_fields)
                  VALUES({player},'lefteria_fc','Synthetic First Team',12,'Forward','First Team',true,false,false,true);
                INSERT INTO identity.canonical_contact_bindings(collection,source_id,kind,normalized_phone,player_id,import_digest)
                  SELECT 'players',{player},'player_own',{phone.Digits},{player},import_digest
                    FROM identity.canonical_contact_bindings WHERE player_id={academyPlayer} AND kind='player_own';
                INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
                  VALUES({user},{player},'player_own','player',{phone.Digits},'players',true);
                """);
            await LoginAsync(client, phone, "player");
            client.DefaultRequestHeaders.Authorization = new("Bearer", await obtainPlayerX());
            await OnlyReadingAsync(client, 0, "free_turn");
            await CheckSingleGuidedAsync(client, "free_turn", 0, "new");
            await PostAsync(client, AnswerReading, ReadingAnswer(0, revision: 3), 409);
            await PostAsync(client, AnswerReading, ReadingAnswer(0, "a", topic: "free_turn"), 200);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.players SET is_transferred=true WHERE id={player}");
            await GetAsync(client, Reading, 401);
            await GetAsync(client, GuidedReading, 401);
            await PostAsync(client, AnswerReading, ReadingAnswer(1, "b", topic: "free_turn"), 401);
        }
        finally
        {
            client.DefaultRequestHeaders.Authorization = previous;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM identity.playerx_handoffs WHERE actor={user};
                DELETE FROM identity.playerx_sessions WHERE actor={user};
                DELETE FROM hub.playerx_reading_progress WHERE member_id IN (
                  SELECT id FROM hub.playerx_members WHERE subject_key=hub.playerx_subject('lefteria_fc','first_team_player',{player}));
                DELETE FROM hub.playerx_members WHERE subject_key=hub.playerx_subject('lefteria_fc','first_team_player',{player});
                DELETE FROM identity.mobile_record_links WHERE identity_id={user};
                DELETE FROM identity.canonical_contact_bindings WHERE player_id={player};
                DELETE FROM club.players WHERE id={player};
                """);
            await database.CleanupPlayerXThrottleAsync(user);
        }
    }
}
