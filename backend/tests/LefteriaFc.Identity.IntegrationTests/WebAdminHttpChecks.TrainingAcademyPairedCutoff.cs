using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    // Called after the private publication and independent learner release
    // are both recorded, before the existing withdrawal/disable checks.
    private async Task VerifyPairedAcademyCutoffWebAdminAsync(WebAdminDatabaseFixture.Account actor,
        WebAdminDatabaseFixture.Account manager, WebAdminDatabaseFixture.Account otherOrganization,
        string digest, Guid adultReleaseApproval, Guid prepareApproval, Guid cutoffApproval)
    {
        const string endpoint = "/api/admin/hub/training-academy-paired-cutoff";
        const string inspect = """{"operation":"inspect"}""";
        const string adminFlag = "TrainingHub:AcademyPairedCutoffAdminEnabled";
        const string prepareFlag = "TrainingHub:AcademyContinuationPrepareEnabled";
        const string activateFlag = "TrainingHub:AcademyPairedCutoffEnableEnabled";
        using var onHost = factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                [adminFlag] = "true", [prepareFlag] = "true", [activateFlag] = "true"
            })));
        using var readHost = factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                [adminFlag] = "true", [prepareFlag] = "TRUE", [activateFlag] = "TRUE"
            })));
        HttpClient Make(HttpClient client)
        {
            var number = ++clientSequence;
            Require(number <= 250, "The guarded WebAdmin client range is exhausted.");
            database.TrackClient(number);
            client.DefaultRequestHeaders.Add("X-WebAdmin-Test-Client", number.ToString(System.Globalization.CultureInfo.InvariantCulture));
            client.Timeout = TimeSpan.FromSeconds(20);
            return client;
        }
        using var on = Make(onHost.CreateClient(new() { BaseAddress = new Uri(WebAdminApplicationFactory.Origin), AllowAutoRedirect = false, HandleCookies = false }));
        using var read = Make(readHost.CreateClient(new() { BaseAddress = new Uri(WebAdminApplicationFactory.Origin), AllowAutoRedirect = false, HandleCookies = false }));
        using var dark = Client();
        var onLogin = await LoginAsync(on, actor);
        var readLogin = await LoginAsync(read, actor);
        var darkLogin = await LoginAsync(dark, actor);
        var managerLogin = await LoginAsync(on, manager);
        var otherLogin = await LoginAsync(on, otherOrganization);

        string Activate(int seq, Guid adultReference, Guid cutoffReference, string targetDigest) => JsonSerializer.Serialize(new
        {
            operation = "activate", publication_sequence = 1, learner_release_sequence = seq, revision = 1,
            digest = targetDigest, learner_release_approval_reference = adultReference,
            cutoff_decision_reference = cutoffReference, attested = true
        });
        var prepared = JsonSerializer.Serialize(new { operation = "prepare", approval_reference = prepareApproval, attested = true });
        var activate = Activate(1, adultReleaseApproval, cutoffApproval, digest);

        async Task<(int Code, JsonElement Value)> Call(HttpClient client, string? cookie, string body,
            int[] codes, string path = endpoint, bool noOrigin = false)
        {
            using var request = Mutation(path, new StringContent(body, Encoding.UTF8, "application/json"));
            if (cookie is not null) request.Headers.Add("Cookie", cookie);
            if (noOrigin) request.Headers.Remove("Origin");
            using var response = await client.SendAsync(request);
            var code = (int)response.StatusCode;
            Require(codes.Contains(code), $"Paired cutover test expected {string.Join("/", codes)}, got {code}.");
            Require(response.Headers.CacheControl is { NoStore: true }, "The paired cutover response must not be cached.");
            var value = await ExpectJsonAsync(response, code);
            var text = value.GetRawText();
            foreach (var unavailable in new[] { digest, prepareApproval.ToString(), cutoffApproval.ToString(), adultReleaseApproval.ToString(), "actor_session_id", "accessible_text" })
                Require(!text.Contains(unavailable, StringComparison.Ordinal), "Paired cutover leaked private metadata.");
            return (code, value);
        }
        static void Metadata(JsonElement value, string state, bool both, bool cutoff)
        {
            Require(value.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(new[] { "continuation_finish_enabled", "lesson_start_enabled", "status", "youth_cutoff_enabled" }),
                "Preparation status has extra fields or lost a field.");
            Require(value.GetProperty("status").GetString() == state &&
                value.GetProperty("lesson_start_enabled").GetBoolean() == both &&
                value.GetProperty("continuation_finish_enabled").GetBoolean() == both &&
                value.GetProperty("youth_cutoff_enabled").GetBoolean() == cutoff, "Unexpected preparation or cutoff state.");
        }
        await Call(dark, darkLogin.Cookie, inspect, [503]);
        await Call(on, null, inspect, [401]);
        await Call(on, managerLogin.Cookie, inspect, [403]);
        await Call(on, otherLogin.Cookie, inspect, [403]);
        await Call(on, onLogin.Cookie, inspect, [403], noOrigin: true);
        await Call(on, onLogin.Cookie, inspect, [422], endpoint + "?scope=lefteria_fc");
        await Call(on, onLogin.Cookie, """{"operation":"inspect","operation":"inspect"}""", [422]);
        await Call(on, onLogin.Cookie, activate.Replace("\"attested\":true", "\"attested\":false", StringComparison.Ordinal), [422]);
        await Call(on, onLogin.Cookie, Activate(1, adultReleaseApproval, adultReleaseApproval, digest), [422]);

        await database.SeedPairedAcademyDeliveryBaseAsync(actor);
        // Caller records the seed as owned before invoking any subsequent work.
        try
        {
            Metadata((await Call(read, readLogin.Cookie, inspect, [200])).Value, "unprepared", false, false);
            await Call(read, readLogin.Cookie, prepared, [503]);
            await Call(read, readLogin.Cookie, activate, [503]);
            await Call(on, onLogin.Cookie, activate, [409]);
            Metadata((await Call(on, onLogin.Cookie, prepared, [200])).Value, "prepared", true, false);
            await Call(on, onLogin.Cookie, prepared, [409]);
            await Call(on, onLogin.Cookie, Activate(2, adultReleaseApproval, cutoffApproval, digest), [409]);
            await Call(on, onLogin.Cookie, Activate(1, Guid.NewGuid(), cutoffApproval, digest), [409]);
            await Call(on, onLogin.Cookie, Activate(1, adultReleaseApproval, cutoffApproval, new string('0', 64)), [409]);
            var race = await Task.WhenAll(Call(on, onLogin.Cookie, activate, [200, 409]), Call(on, onLogin.Cookie, activate, [200, 409]));
            Require(race.Select(x => x.Code).Order().SequenceEqual(new[] { 200, 409 }), "Paired cutoff allowed a stale or duplicate activation.");
            var accepted = race.Single(x => x.Code == 200).Value;
            Require(accepted.EnumerateObject().Count() == 2 && accepted.GetProperty("status").GetString() == "enabled"
                && accepted.GetProperty("recorded").GetBoolean(), "Unexpected paired evidence summary.");
            Metadata((await Call(read, readLogin.Cookie, inspect, [200])).Value, "prepared", true, true);
            await database.VerifyPairedAcademyDecisionAsync(actor, prepareApproval, cutoffApproval);
        }
        catch
        {
            await database.CleanupPairedAcademyDeliveryBaseAsync(actor, prepareApproval, cutoffApproval);
            throw;
        }
    }
}

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task SeedPairedAcademyDeliveryBaseAsync(Account actor)
    {
        RequireOwned(actor);
        await using var connection = await OwnerAsync();
        await using var q = new NpgsqlCommand("""
          INSERT INTO hub.training_delivery_release(singleton,approved_by,enabled)
          SELECT true,@actor,true
          WHERE NOT EXISTS(SELECT 1 FROM hub.training_delivery_release)
            AND NOT EXISTS(SELECT 1 FROM hub.training_academy_continuation_preparation_events)
            AND NOT EXISTS(SELECT 1 FROM hub.training_academy_youth_cutoff_decision)
            AND NOT EXISTS(SELECT 1 FROM hub.training_academy_paired_cutoff_events);
          """, connection);
        q.Parameters.AddWithValue("actor", actor.Id);
        Check.Equal(1, await q.ExecuteNonQueryAsync(), "Paired cutover requires an empty, isolated delivery fixture.");
    }

    public async Task VerifyPairedAcademyDecisionAsync(Account actor, Guid prepareApproval, Guid cutoffApproval)
    {
        RequireOwned(actor);
        await using var connection = await OwnerAsync();
        await using var q = new NpgsqlCommand("""
          SELECT EXISTS(
            SELECT 1 FROM hub.training_delivery_release r
            JOIN hub.training_academy_continuation_preparation_events p ON p.singleton=r.singleton
            JOIN hub.training_academy_youth_cutoff_decision d ON d.singleton=r.singleton
            JOIN hub.training_academy_paired_cutoff_events j ON j.singleton=d.singleton
            WHERE r.singleton AND j.adult_release_sequence=1 AND r.approved_by=@actor AND r.enabled
              AND r.academy_lesson_start_enabled AND r.academy_lesson_continuation_finish_enabled
              AND r.academy_youth_cutoff_enabled AND r.academy_youth_cutoff_approved_by=@actor
              AND r.academy_youth_cutoff_approved_at=d.occurred_at
              AND p.base_approved_by=r.approved_by AND p.base_approved_at=r.approved_at
              AND p.approval_reference=@prep AND d.decision_reference=@cutoff
            );
          """, connection);
        q.Parameters.AddWithValue("actor", actor.Id);
        q.Parameters.AddWithValue("prep", prepareApproval);
        q.Parameters.AddWithValue("cutoff", cutoffApproval);
        Check.True(await q.ExecuteScalarAsync() is true, "The synthetic Academy cutoff and its evidence diverged.");
    }
    // This fixture owner may only remove its synthetic linked evidence. The
    // product operators have no such reversal or access to these tables.
    public async Task CleanupPairedAcademyDeliveryBaseAsync(Account actor, Guid prepareApproval, Guid cutoffApproval)
    {
        RequireOwned(actor);
        await using var connection = await OwnerAsync();
        await using var tx = await connection.BeginTransactionAsync();
        await using (var guard = new NpgsqlCommand("""
          SELECT EXISTS(SELECT 1 FROM hub.training_delivery_release WHERE singleton AND approved_by=@actor)
            AND NOT EXISTS(SELECT 1 FROM hub.training_academy_continuation_preparation_events
              WHERE actor_id<>@actor OR approval_reference<>@prep)
            AND NOT EXISTS(SELECT 1 FROM hub.training_academy_youth_cutoff_decision
              WHERE actor_id<>@actor OR decision_reference<>@cutoff);
          """, connection, tx))
        {
            guard.Parameters.AddWithValue("actor", actor.Id);
            guard.Parameters.AddWithValue("prep", prepareApproval);
            guard.Parameters.AddWithValue("cutoff", cutoffApproval);
            Check.True(await guard.ExecuteScalarAsync() is true, "Unrelated delivery or cutoff evidence blocks this fixture cleanup.");
        }
        await using var q = new NpgsqlCommand("""
          ALTER TABLE hub.training_academy_paired_cutoff_events DISABLE TRIGGER training_academy_paired_cutoff_event_immutable;
          DELETE FROM hub.training_academy_paired_cutoff_events j
            USING hub.training_academy_youth_cutoff_decision d
            WHERE j.singleton=d.singleton AND d.actor_id=@actor AND d.decision_reference=@cutoff;
          ALTER TABLE hub.training_academy_paired_cutoff_events ENABLE TRIGGER training_academy_paired_cutoff_event_immutable;
          ALTER TABLE hub.training_academy_youth_cutoff_decision DISABLE TRIGGER training_academy_youth_cutoff_decision_immutable;
          DELETE FROM hub.training_academy_youth_cutoff_decision WHERE actor_id=@actor AND decision_reference=@cutoff;
          ALTER TABLE hub.training_academy_youth_cutoff_decision ENABLE TRIGGER training_academy_youth_cutoff_decision_immutable;
          ALTER TABLE hub.training_academy_continuation_preparation_events DISABLE TRIGGER training_academy_continuation_preparation_immutable;
          DELETE FROM hub.training_academy_continuation_preparation_events WHERE actor_id=@actor AND approval_reference=@prep;
          ALTER TABLE hub.training_academy_continuation_preparation_events ENABLE TRIGGER training_academy_continuation_preparation_immutable;
          DELETE FROM hub.training_delivery_release WHERE singleton AND approved_by=@actor;
          """, connection, tx);
        q.Parameters.AddWithValue("actor", actor.Id);
        q.Parameters.AddWithValue("prep", prepareApproval);
        q.Parameters.AddWithValue("cutoff", cutoffApproval);
        await q.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }
}
