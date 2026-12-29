using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class PlayerXAgentChecks
{
    private const string Path = "/api/admin/playerx/agents";
    private const string Academy = "?organization_id=lefteria_fc_academy";
    private const string FirstTeam = "?organization_id=lefteria_fc";
    private const string Settings = Path + "/passing_decisions/settings";
    private const string Run = Path + "/passing_decisions/runs";

    internal static async Task RunAsync(HttpClient manager, HttpClient admin, HttpClient wrongScope, LefteriaDbContext db)
    {
        await PlayerXAgentTimeoutChecks.RunAsync();

        static async Task<JsonElement> Board(HttpResponseMessage response)
        {
            using (response)
            {
                Check.Equal(HttpStatusCode.OK, response.StatusCode, "PlayerX agent board unavailable.");
                Check.True(response.Headers.CacheControl?.NoStore == true, "Agent metadata must be private.");
                var data = await response.Content.ReadFromJsonAsync<JsonElement>();
                Check.True(!data.GetProperty("provider_enabled").GetBoolean(), "Fixture must never use live AI.");
                Check.True(data.EnumerateObject().Count() == 3, "Unexpected service metadata.");
                return data;
            }
        }

        static JsonElement Agent(JsonElement board) =>
            board.GetProperty("agents").EnumerateArray().Single(x => x.GetProperty("agent").GetString() == "passing_decisions");

        static object Config(int revision, bool enabled, int minimum = 10) =>
            new { expected_revision = revision, enabled, age_min = minimum, age_max = 12, language = "el" };

        static async Task Reject(Task<HttpResponseMessage> request, HttpStatusCode expected)
        {
            using var response = await request;
            Check.Equal(expected, response.StatusCode, "Agent scope, parameters or revision guard failed.");
        }

        await Reject(wrongScope.GetAsync(Path + Academy), HttpStatusCode.Forbidden);
        await Reject(wrongScope.PostAsJsonAsync(Settings + Academy, Config(0, true)), HttpStatusCode.Forbidden);
        await Reject(wrongScope.PostAsJsonAsync(Run + Academy, new { expected_revision = 1 }), HttpStatusCode.Forbidden);
        await Reject(manager.GetAsync(Path + Academy + "&organization_id=lefteria_fc"), HttpStatusCode.BadRequest);
        await Reject(wrongScope.PostAsJsonAsync(Settings + FirstTeam, Config(0, true)), HttpStatusCode.UnprocessableEntity);
        await Reject(manager.PostAsJsonAsync(Path + "/support/settings" + Academy, Config(0, true)), HttpStatusCode.UnprocessableEntity);
        await Reject(manager.PostAsJsonAsync(Settings + Academy, Config(0, true, 5)), HttpStatusCode.UnprocessableEntity);

        var first = await Board(await wrongScope.GetAsync(Path + FirstTeam));
        Check.Equal(5, first.GetProperty("agents").GetArrayLength(), "First Team must exclude passing topics.");
        var initial = await Board(await manager.GetAsync(Path + Academy));
        Check.Equal(7, initial.GetProperty("agents").GetArrayLength(), "Academy agent list missing topics.");
        Check.Equal(0, Agent(initial).GetProperty("revision").GetInt32(), "Synthetic agent must start unused.");
        try
        {
            var paused = Agent(await Board(await manager.PostAsJsonAsync(Settings + Academy, Config(0, false))));
            Check.True(!paused.GetProperty("enabled").GetBoolean(), "Agent should remain paused.");
            await Reject(manager.PostAsJsonAsync(Run + Academy, new { expected_revision = 1 }), HttpStatusCode.Conflict);

            var enabled = Agent(await Board(await admin.PostAsJsonAsync(Settings + Academy, Config(1, true))));
            Check.Equal(2, enabled.GetProperty("revision").GetInt32(), "Agent revision didn't advance.");
            await Reject(manager.PostAsJsonAsync(Settings + Academy, Config(1, false)), HttpStatusCode.Conflict);
            var pair = await Task.WhenAll(manager.PostAsJsonAsync(Run + Academy, new { expected_revision = 2 }),
                admin.PostAsJsonAsync(Run + Academy, new { expected_revision = 2 }));
            using var completed = pair[0];
            using var rival = pair[1];
            Check.True(pair.Count(r => r.StatusCode == HttpStatusCode.OK) == 1 &&
                       pair.Count(r => r.StatusCode == HttpStatusCode.Conflict) == 1,
                "Concurrent requests must not create duplicate jobs.");
            await Reject(manager.PostAsJsonAsync(Run + Academy, new { expected_revision = 3 }), HttpStatusCode.Conflict);

            var row = Agent(await Board(await manager.GetAsync(Path + Academy)));
            var run = row.GetProperty("runs").EnumerateArray().Single();
            Check.True(run.GetProperty("status").GetString() == "pending" &&
                       run.GetProperty("draft_id").ValueKind == JsonValueKind.Null &&
                       run.GetProperty("age_min").GetInt32() == 10 && run.GetProperty("age_max").GetInt32() == 12 &&
                       run.GetProperty("language").GetString() == "el" && run.EnumerateObject().Count() == 9,
                "A pending structured brief must not expose learner data or claim publication.");
            var id = run.GetProperty("run_id").GetGuid();
            // The disposable fixture owner models a terminal worker error. No provider request.
            var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.ai_education_briefs SET status='failed',last_error='provider_unavailable'
                WHERE id={id} AND audience='player' AND topic='passing_decisions'
                  AND organization_id='lefteria_fc_academy' AND status='pending' AND content_id IS NULL
                """);
            Check.Equal(1, changed, "Structured job was not queued in the education workflow.");
            var latest = Agent(await Board(await admin.GetAsync(Path + Academy)));
            Check.Equal("failed", latest.GetProperty("runs")[0].GetProperty("status").GetString(),
                "Agent status must follow the actual education job.");
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("""
                WITH deleted AS (
                  DELETE FROM hub.playerx_agent_events
                   WHERE organization_id='lefteria_fc_academy' AND agent='passing_decisions'
                   RETURNING brief_id
                )
                DELETE FROM hub.ai_education_briefs WHERE id IN (SELECT brief_id FROM deleted);
                DELETE FROM hub.playerx_agents WHERE organization_id='lefteria_fc_academy' AND agent='passing_decisions';
                """);
        }
        Console.WriteLine("PASS PlayerX agent permissions, topic and age limits, stale revisions, queue and worker status.");
    }
}
