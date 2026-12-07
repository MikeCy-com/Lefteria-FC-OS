using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task RotationClockHttpChecksAsync(CalendarDatabaseFixture input, HttpClient coach,
        HttpClient parent, HttpClient player, HttpClient fan, HttpClient management, string?[] opening)
    {
        string Clock(string suffix) => "/api/mobile/calendar/match/" + input.Id(suffix) + "/rotation-clock";
        var path = Clock("rotation-one");
        Task<JsonElement> Post(object command, int status = 200) =>
            CalendarRequestAsync(coach, HttpMethod.Post, path, command, status);
        var read = new { action = "read" };
        foreach (var denied in new[] {parent, player, fan, management})
            await CalendarRequestAsync(denied, HttpMethod.Post, path, read, 403);
        await CalendarRequestAsync(coach, HttpMethod.Post, Clock("rotation-outside"), read, 403);
        var ready = await Post(read);
        var version = ready.GetProperty("version").GetInt32();
        Check.Equal("ready", ready.GetProperty("status").GetString(), "Missing kickoff preview.");
        Check.Equal(45 * 60, ready.GetProperty("duration_seconds").GetInt32(), "Clock ignored frozen group duration.");
        var periods = ready.GetProperty("periods");
        Check.Equal(1, periods.GetArrayLength(), "Short-handed squad must play together.");
        Check.True(periods[0].GetProperty("on_field").EnumerateArray().Select(id => id.GetString()).SequenceEqual(opening),
            "Kickoff preview disagreed with the confirmed attendance order.");
        await Post(new { action = "start", version = version - 1 }, 409);
        var running = await Post(new { action = "start", version });
        version = running.GetProperty("version").GetInt32();
        Check.Equal("running", running.GetProperty("status").GetString(), "Kickoff failed.");
        await VerifyRotationWatchAsync(input);
        await CalendarRequestAsync(coach, HttpMethod.Post, path.Replace("/rotation-clock", "/workspace"),
            new { action = "confirm_attendance", expected_version = ready.GetProperty("version").GetInt32(),
                squad = (object?)null, statistics = (object?)null, rotation_note = (string?)null,
                review_reason = (string?)null, attendance_ids = new[] {opening[0]} }, 409);
        await Post(new { action = "confirm", version, step = 1 }, 409);
        var paused = await Post(new { action = "pause", version });
        await Post(new { action = "resume", version }, 409);
        version = paused.GetProperty("version").GetInt32();
        var reloaded = await Post(read);
        Check.Equal("paused", reloaded.GetProperty("status").GetString(), "Reload resumed a paused match.");
        Check.Equal(paused.GetProperty("elapsed_seconds").GetInt32(), reloaded.GetProperty("elapsed_seconds").GetInt32(),
            "Paused elapsed time changed.");
        var resumed = await Post(new { action = "resume", version });
        version = resumed.GetProperty("version").GetInt32();
        var finished = await Post(new { action = "finish", version });
        Check.Equal("finished", finished.GetProperty("status").GetString(), "Full time was not recorded.");
        await Post(new { action = "resume", version = finished.GetProperty("version").GetInt32() }, 409);
    }
}
