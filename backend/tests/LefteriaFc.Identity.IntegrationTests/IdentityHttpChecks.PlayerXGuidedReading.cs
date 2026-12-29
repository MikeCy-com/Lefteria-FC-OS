using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private const string GuidedReading = Reading + "/guided";

    private static async Task<JsonElement[]> ReadGuidedAsync(HttpClient client, int count)
    {
        using var response = await client.GetAsync(GuidedReading);
        Check.True(response.Headers.CacheControl?.NoStore == true, "Private guidance must never be cacheable.");
        var guided = await ExpectAsync(response, 200);
        var original = await GetAsync(client, Reading, 200);
        var lessons = guided.GetProperty("lessons");
        var plan = guided.GetProperty("plan");
        var tracks = plan.GetProperty("tracks").EnumerateArray().ToArray();
        Check.True(original.EnumerateObject().Single().Name == "lessons" &&
            original.GetProperty("lessons").GetRawText() == lessons.GetRawText() &&
            guided.EnumerateObject().Count() == 2 && plan.EnumerateObject().Single().Name == "tracks" &&
            lessons.GetArrayLength() == count && tracks.Select(t => t.GetProperty("position").GetString())
                .SequenceEqual(["goalkeeper", "defender", "midfielder", "forward"]),
            "Guidance changed the original reading schema, lesson scope or four position tracks.");
        foreach (var track in tracks)
        {
            var steps = track.GetProperty("steps").EnumerateArray().ToArray();
            Check.True(track.EnumerateObject().Count() == 4 && track.GetProperty("title").GetString() is { Length: > 0 }
                && track.GetProperty("focus").GetString() is { Length: > 0 } && steps.Length == count &&
                steps.DistinctBy(s => s.GetProperty("topic").GetString()).Count() == count,
                "A position track lost or duplicated an approved lesson.");
            foreach (var step in steps)
            {
                var lesson = lessons.EnumerateArray().Single(l => l.GetProperty("topic").GetString() ==
                    step.GetProperty("topic").GetString());
                var expected = lesson.GetProperty("review_due").GetBoolean() ? "due" :
                    lesson.GetProperty("attempts").GetInt32() == 0 ? "new" :
                    lesson.GetProperty("last_correct").GetBoolean() ? "practice" : "retry";
                Check.True(step.EnumerateObject().Select(x => x.Name).ToHashSet().SetEquals([
                    "topic", "version", "revision", "attempts", "core", "priority", "reason",
                    "observe", "question", "challenge", "video_prompt"]) &&
                    new[] { "revision", "version", "attempts" }.All(key =>
                        step.GetProperty(key).GetInt64() == lesson.GetProperty(key).GetInt64()) &&
                    new[] { "reason", "observe", "question", "challenge", "video_prompt" }.All(key =>
                        step.GetProperty(key).GetString() is { Length: > 0 and <= 512 } value &&
                        value.Any(ch => ch is >= 'Α' and <= 'ώ')) &&
                    step.GetProperty("priority").GetString() == expected,
                    "A tutoring prompt disclosed extra fields or used the wrong progress or edition.");
            }
        }
        return tracks;
    }

    private static JsonElement GuidedStep(JsonElement track, string topic) =>
        track.GetProperty("steps").EnumerateArray().Single(s => s.GetProperty("topic").GetString() == topic);

    private static async Task CheckSingleGuidedAsync(HttpClient client, string topic, int attempts, string priority)
    {
        var tracks = await ReadGuidedAsync(client, 1);
        Check.True(tracks.All(t => GuidedStep(t, topic).GetProperty("attempts").GetInt32() == attempts &&
            GuidedStep(t, topic).GetProperty("priority").GetString() == priority),
            "The plan retained a hidden lesson or somebody else's progress.");
    }

    private static async Task CheckGuidedAdaptationAsync(HttpClient client, HttpClient manager, LefteriaDbContext db,
        Guid member, JsonElement board)
    {
        await GetAsync(client, GuidedReading + "?position=forward", 400);
        await GetAsync(client, GuidedReading + "?organization_id=lefteria_fc", 400);
        using var request = new HttpRequestMessage(HttpMethod.Get, GuidedReading)
        {
            Content = JsonContent.Create(new { clip = "invalid", attempts = 3 })
        };
        using var rejected = await client.SendAsync(request);
        Check.Equal(HttpStatusCode.BadRequest, rejected.StatusCode, "The plan accepted client context or media.");

        var extra = board.GetProperty("topics").EnumerateArray().Select(t => t.GetProperty("topic").GetString()!)
            .Where(x => x != "shoulder_check").ToArray();
        const string drill = "first_cover";
        try
        {
            foreach (var topic in extra) await ToggleReadingAsync(manager, true, 0, 200, topic);
            // Progress for another edition must not affect priority or reveal a previous response.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO hub.playerx_reading_progress(member_id,organization_id,topic,version,attempts,last_choice,answered_at)
                  VALUES({member},{AcademyOwner},{drill},2,7,'a',clock_timestamp()-interval '10 days')
                """);
            var first = await ReadGuidedAsync(client, 12);
            Check.True(first.Select(t => t.GetProperty("steps")[0].GetProperty("topic").GetString())
                .SequenceEqual(["keeper_exit", "delay_break", "shoulder_check", "return_run"]) &&
                first.All(t => t.GetProperty("steps").EnumerateArray().Count(s => s.GetProperty("core").GetBoolean()) == 4 &&
                    t.GetProperty("steps").EnumerateArray().All(s => s.GetProperty("priority").GetString() == "new")),
                "Different positions need distinct starting points with four core lessons and no prior edition leakage.");
            foreach (var field in new[] { "observe", "question", "video_prompt" })
                Check.Equal(48, first.SelectMany(t => t.GetProperty("steps").EnumerateArray())
                    .DistinctBy(s => s.GetProperty(field).GetString()).Count(),
                    "Each role and situation needs its own observation and question.");

            await PostAsync(client, AnswerReading, ReadingAnswer(0, "a", topic: drill), 200);
            var practice = await ReadGuidedAsync(client, 12);
            foreach (var (before, after) in first.Zip(practice))
            {
                var next = after.GetProperty("steps")[0];
                var transfer = next.GetProperty("topic").GetString()!;
                Check.True(transfer is "delay_break" or "regain_exit" && next.GetProperty("priority").GetString() == "new"
                    && GuidedStep(after, drill).GetProperty("priority").GetString() == "retry"
                    && new[] { "challenge", "reason", "video_prompt" }.All(key =>
                        GuidedStep(before, transfer).GetProperty(key).GetString() != next.GetProperty(key).GetString()),
                    "A missed decision must change the tutoring and first offer an unseen related exercise.");
            }
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.playerx_reading_progress SET answered_at=clock_timestamp()-interval '25 hours'
                  WHERE member_id={member} AND topic={drill} AND version=1
                """);
            var review = await ReadGuidedAsync(client, 12);
            Check.True(review.All(t => t.GetProperty("steps")[0].GetProperty("topic").GetString() == drill &&
                    t.GetProperty("steps")[0].GetProperty("priority").GetString() == "due"),
                "A due review should precede new practice.");
            await ToggleReadingAsync(manager, false, 1, 200, drill);
            var withdrawn = await ReadGuidedAsync(client, 11);
            Check.True(withdrawn.All(t => !t.GetRawText().Contains(drill, StringComparison.Ordinal)) &&
                withdrawn.Zip(first).All(pair => GuidedStep(pair.First, "delay_break").GetRawText() ==
                    GuidedStep(pair.Second, "delay_break").GetRawText()),
                "A withdrawn topic still influenced another exercise.");
            await ToggleReadingAsync(manager, true, 2, 200, drill);
            await PostAsync(client, AnswerReading, ReadingAnswer(1, "b", 3, drill), 200);
            var refreshed = await ReadGuidedAsync(client, 12);
            Check.True(refreshed.All(t => GuidedStep(t, drill).GetProperty("revision").GetInt64() == 3 &&
                GuidedStep(t, drill).GetProperty("priority").GetString() == "practice" &&
                GuidedStep(t, drill).GetProperty("attempts").GetInt32() == 2),
                "Guidance failed to follow reapproval and a later successful answer.");
            Console.WriteLine("PASS PlayerX guided reading, four position tracks, transfer, review and withdrawal.");
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM hub.playerx_reading_progress WHERE member_id={member} AND topic={drill};
                DELETE FROM hub.playerx_reading_events WHERE organization_id={AcademyOwner} AND topic=ANY({extra});
                DELETE FROM hub.playerx_reading_topics WHERE organization_id={AcademyOwner} AND topic=ANY({extra});
                """);
        }
    }
}
