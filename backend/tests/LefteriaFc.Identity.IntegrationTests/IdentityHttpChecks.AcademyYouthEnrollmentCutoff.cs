using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task VerifyAcademyYouthEnrollmentCutoffAsync(
        LefteriaDbContext db,HttpClient client,string player,Guid owner,Guid identity,string phone,string adminDigest)
    {
        const string endpoint="/api/mobile/hub/training-enrollment";
        Task<int> Exec(FormattableString sql)=>db.Database.ExecuteSqlInterpolatedAsync(sql);
        var original=await db.Database.SqlQuery<DateOnly>($"""
            SELECT birth_date_override AS "Value" FROM club.academy_player_private_profiles
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """).SingleAsync();
        var birthday=(await db.Database.SqlQueryRaw<DateOnly>(
            "SELECT (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AS \"Value\"").SingleAsync()).AddYears(-18);
        var caseId=Guid.NewGuid();
        Task<int> Birth(DateOnly date)=>Exec($"""
            UPDATE club.academy_player_private_profiles SET birth_date_override={date}
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """);
        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_array(
              (SELECT to_jsonb(s) FROM hub.learning_schedules s WHERE s.identity_id={identity}
                 AND s.organization_id='lefteria_fc_academy' AND s.viewer_role='player' AND s.audience='player'),
              (SELECT jsonb_agg(to_jsonb(r)) FROM hub.training_legacy_reviews r WHERE r.source_identity_id={identity}),
              (SELECT count(*) FROM hub.training_learners l WHERE l.organization_id='lefteria_fc_academy' AND l.academy_player_id={player}),
              (SELECT count(*) FROM hub.training_enrollments e JOIN hub.training_learners l ON l.id=e.learner_id
                 WHERE l.organization_id='lefteria_fc_academy' AND l.academy_player_id={player}),
              (SELECT count(*) FROM hub.training_legacy_links t WHERE t.source_identity_id={identity})
            )::text AS "Value"
            """).SingleAsync();
        async Task<JsonElement> Probe(int expected,bool read=false)
        {
            using var request=new HttpRequestMessage(read?HttpMethod.Get:HttpMethod.Post,endpoint+(read?"":"/start"));
            using var response=await client.SendAsync(request);
            Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},"Youth enrollment cutoff did not retain private/no-store.");
            var result=await ExpectAsync(response,expected);
            if(expected!=200)
                Check.True(result.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal)
                    .SequenceEqual(new[]{"code","detail"}),"Refused enrollment disclosed private learner data.");
            return result;
        }
        var originalSnapshot=await Snapshot();
        Check.Equal("[null, null, 0, 0, 0]",originalSnapshot,"Expected a disposable player without earlier enrollment or lesson history.");
        try
        {
            await Birth(birthday);
            await Exec($"""
                INSERT INTO hub.training_delivery_release(singleton,enabled,approved_by,academy_youth_cutoff_enabled,
                  academy_youth_cutoff_approved_by,academy_youth_cutoff_approved_at)
                VALUES(true,true,{owner},true,{owner},clock_timestamp()+interval '1 hour')
                """);
            await Probe(503);
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_approved_at=clock_timestamp()
                  WHERE singleton AND approved_by={owner} AND academy_youth_cutoff_approved_by={owner}
                """);
            await Probe(403);
            await Birth(birthday.AddDays(-1));
            await Probe(403);
            Check.Equal(originalSnapshot,await Snapshot(),"Adult Start created learner or enrollment before cutover.");

            await Exec($"""
                INSERT INTO hub.learning_schedules(identity_id,organization_id,viewer_role,audience,started_at,next_due_at)
                VALUES({identity},'lefteria_fc_academy','player','player',
                  clock_timestamp()-interval '10 days',clock_timestamp()-interval '3 days')
                """);
            await Birth(birthday.AddDays(1));
            Check.Equal("legacy_review_required",(await Probe(200)).GetProperty("status").GetString(),
                "Eligible youth were no longer able to enter the prior legacy review hold.");
            var fingerprint=await db.Database.SqlQuery<string>($"""
                SELECT hub.training_legacy_snapshot({identity},'player')->>'fingerprint' AS "Value"
                """).SingleAsync();
            await Exec($"""
                SELECT hub.admin_review_training_legacy({adminDigest},{identity},'player',{player},{fingerprint},{caseId},true)
                """);
            var reviewed=await Snapshot();
            await Birth(birthday);
            await Probe(403);
            Check.Equal("legacy_review_required",(await Probe(200,read:true)).GetProperty("status").GetString(),
                "Blocking Start changed existing read-only legacy visibility.");
            Check.Equal(reviewed,await Snapshot(),"Age denial changed previously reviewed source clocks or created a legacy link.");

            // Default-off still permits the exact reviewed old Start at the
            // birthday when the season classifier still maps this player to U18.
            await RehearseAcademyLegacyStartAsync(db,identity,phone,owner,enabled:false,delayed:false);
            await Birth(birthday.AddDays(1));
            await RehearseAcademyLegacyStartAsync(db,identity,phone,owner,enabled:true,delayed:false);
            await RehearseAcademyLegacyStartAsync(db,identity,phone,owner,enabled:true,delayed:true);
            Check.Equal(reviewed,await Snapshot(),"Native enrollment rehearsal leaked mutation outside its fixture transaction.");
        }
        finally
        {
            await using var tx=await db.Database.BeginTransactionAsync();
            await Exec($"""
                DELETE FROM hub.training_delivery_release WHERE singleton AND approved_by={owner};
                ALTER TABLE hub.training_legacy_reviews DISABLE TRIGGER training_legacy_review_immutable;
                DELETE FROM hub.training_legacy_reviews WHERE source_identity_id={identity} AND evidence_reference={caseId};
                ALTER TABLE hub.training_legacy_reviews ENABLE TRIGGER training_legacy_review_immutable;
                DELETE FROM hub.learning_schedules WHERE identity_id={identity}
                  AND organization_id='lefteria_fc_academy' AND viewer_role='player' AND audience='player';
                """);
            await Birth(original);
            await tx.CommitAsync();
        }
    }

    private static async Task RehearseAcademyLegacyStartAsync(
        LefteriaDbContext db,Guid identity,string phone,Guid owner,bool enabled,bool delayed)
    {
        await using var tx=await db.Database.BeginTransactionAsync();
        if(!enabled)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=false,
                  academy_youth_cutoff_approved_by=NULL,academy_youth_cutoff_approved_at=NULL
                WHERE singleton AND approved_by={owner}
                """);
        using var session=JsonDocument.Parse(await db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_object('id',device_session_id,'generation',generation,'expiry',expires_at)::text AS "Value"
            FROM identity.training_mobile_sessions WHERE identity_id={identity} AND revoked_at IS NULL
            """).SingleAsync());
        var sid=session.RootElement.GetProperty("id").GetGuid();
        var generation=session.RootElement.GetProperty("generation").GetInt64();
        var expiry=session.RootElement.GetProperty("expiry").GetDateTimeOffset().ToUniversalTime();
        if(delayed)
        {
            // Test-only transactional trigger pauses after enrollment has
            // written and exactly as reconciliation writes the new link.
            // Expiry provides a deterministic trusted-time egress failure
            // without moving the system clock or waiting for actual midnight.
            await db.Database.ExecuteSqlRawAsync("""
                CREATE FUNCTION pg_temp.lefteria_enrollment_egress_fixture() RETURNS trigger LANGUAGE plpgsql
                AS $fixture$ BEGIN
                  PERFORM nextval('pg_temp.lefteria_enrollment_egress_arrival');
                  PERFORM pg_sleep_until(current_setting('lefteria.fixture_enrollment_expiry')::timestamptz+interval '200 ms');
                  RETURN NEW;
                END $fixture$;
                CREATE TEMP SEQUENCE lefteria_enrollment_egress_arrival;
                """);
            // The UUID comes from the guarded disposable fixture, not a request.
            var trigger=$"""
                CREATE TRIGGER lefteria_enrollment_egress_fixture BEFORE INSERT ON hub.training_legacy_links
                  FOR EACH ROW WHEN(NEW.source_identity_id='{identity:D}'::uuid)
                  EXECUTE FUNCTION pg_temp.lefteria_enrollment_egress_fixture()
                """;
            await db.Database.ExecuteSqlRawAsync(trigger);
            expiry=await db.Database.SqlQueryRaw<DateTimeOffset>("""
                SELECT date_trunc('second',clock_timestamp())+interval '5 seconds' AS "Value"
                """).SingleAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE identity.training_mobile_sessions SET expires_at={expiry}
                  WHERE device_session_id={sid} AND identity_id={identity} AND generation={generation};
                SELECT set_config('lefteria.fixture_enrollment_expiry',{expiry.ToString("O")},true);
                """);
        }

        // Use the same runtime role and existing narrow SQL wrapper. A
        // savepoint allows inspecting uncommitted fixture state after denial.
        await tx.CreateSavepointAsync("enrollment_egress");
        await db.Database.ExecuteSqlRawAsync("SET LOCAL ROLE lefteria_identity_tests_app");
        try
        {
            var raw=await db.Database.SqlQuery<string>($"""
                SELECT hub.start_training_enrollment({sid},{generation},{identity},{phone},'player',{expiry})::text AS "Value"
                """).SingleAsync();
            Check.True(!delayed,"An expired request committed its in-flight enrollment result.");
            using var result=JsonDocument.Parse(raw);
            Check.True(result.RootElement.GetProperty("created").GetBoolean()&&
                result.RootElement.GetProperty("status").GetString()=="enrolled","Eligible legacy reconciliation no longer writes an enrollment.");
        }
        catch(PostgresException error) when(delayed&&error.SqlState=="42501") { }
        finally
        {
            if(delayed) await tx.RollbackToSavepointAsync("enrollment_egress");
            await db.Database.ExecuteSqlRawAsync("RESET ROLE");
        }
        if(delayed)
        {
            Check.True(await db.Database.SqlQueryRaw<bool>("""
                SELECT is_called AS "Value" FROM pg_temp.lefteria_enrollment_egress_arrival
                """).SingleAsync(),"Denial happened before the post-insert egress probe.");
            Check.True(!await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT 1 FROM hub.training_legacy_links WHERE source_identity_id={identity}) AS "Value"
                """).SingleAsync(),"Post-expiry rejection left an uncommitted legacy link.");
        }
        await tx.RollbackAsync();
    }
}
