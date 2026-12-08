using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task VerifyAcademyMaterialPushYouthCutoffAsync(LefteriaDbContext db,MobileSession actor,
        string player,Guid owner,DateOnly birthday,Guid assignment,Guid unit,Guid revision)
    {
        FixtureConfiguration.ValidateConnection(db.Database.GetConnectionString(),"lefteria_tests");
        Check.True(player.StartsWith("ci-training-player-",StringComparison.Ordinal)
            && actor.Role==MobileRole.Player && actor.TrainingGeneration>0
            && assignment!=Guid.Empty && unit!=Guid.Empty && revision!=Guid.Empty,
            "Academy material wake acceptance requires a tracked synthetic learner and exact reviewed material.");
        Task<T> Value<T>(FormattableString sql)=>db.Database.SqlQuery<T>(sql).SingleAsync();
        Task<int> Execute(FormattableString sql)=>db.Database.ExecuteSqlInterpolatedAsync(sql);
        Check.True(await Value<bool>($"""
            SELECT current_database()={FixtureConfiguration.ExpectedDatabase} AND host(inet_server_addr())='127.0.0.1'
                AND inet_server_port()={FixtureConfiguration.ExpectedPort} AND current_user='lefteria_tests'
                AND session_user='lefteria_tests' AS "Value"
            """),"Material wake acceptance refused a non-fixture database.");
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        try
        {
            await db.Database.ExecuteSqlRawAsync("""
                SELECT pg_advisory_xact_lock(hashtextextended('training-material-push-scan',0));
                CREATE ROLE lefteria_ci_material_wake_no_provider NOLOGIN NOINHERIT;
                GRANT USAGE ON SCHEMA hub TO lefteria_ci_material_wake_no_provider;
                GRANT EXECUTE ON FUNCTION hub.scan_training_material_push(integer),
                  hub.claim_training_material_push(integer),hub.may_dispatch_training_material_push(uuid,uuid),
                  hub.finish_training_material_push(uuid,uuid,text) TO lefteria_ci_material_wake_no_provider;
                """);
            Check.True(await Value<bool>($"""
                SELECT NOT (
                    has_function_privilege('lefteria_ci_material_wake_no_provider','hub.training_academy_material_push_cutoff_ok(uuid,uuid,bigint)','EXECUTE') OR
                    has_function_privilege('lefteria_ci_material_wake_no_provider','hub.training_material_push_target(text,uuid)','EXECUTE') OR
                    has_function_privilege('lefteria_ci_material_wake_no_provider','hub.enqueue_training_material_push(text,uuid)','EXECUTE') OR
                    has_function_privilege('lefteria_ci_material_wake_no_provider','hub.recheck_training_material_push(uuid,uuid)','EXECUTE') OR
                    has_table_privilege('lefteria_ci_material_wake_no_provider','hub.training_material_push_queue','SELECT') OR
                    has_table_privilege('lefteria_ci_material_wake_no_provider','club.mobile_push_subscriptions','SELECT') OR
                    has_table_privilege('lefteria_ci_material_wake_no_provider','club.academy_player_private_profiles','SELECT') OR
                    has_function_privilege('lefteria_identity_tests_app','hub.may_dispatch_training_material_push(uuid,uuid)','EXECUTE') OR
                    has_function_privilege('lefteria_identity_tests_app','hub.training_academy_material_push_cutoff_ok(uuid,uuid,bigint)','EXECUTE')
                ) AS "Value"
                """),"Restricted proof role can bypass wake wrappers or inspect private data.");
            Check.True(await Value<bool>($"""
                SELECT NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE status='pending')
                   AND NOT EXISTS(SELECT 1 FROM hub.training_material_push_preferences WHERE enabled)
                   AND NOT EXISTS(SELECT 1 FROM hub.training_fan_material_push_devices WHERE endpoint IS NOT NULL)
                   AND NOT (SELECT academy_youth_cutoff_enabled FROM hub.training_delivery_release
                       WHERE singleton AND approved_by={owner}) AS "Value"
                """),"The synthetic wake queue/consent/cutoff was not isolated.");
            // The singleton scanner survives earlier full-suite fixtures, even when
            // this fixture has no pending rows or devices. Reset its cursors only
            // inside this rollback-only transaction and under the scan lock above.
            await db.Database.ExecuteSqlRawAsync("""
                UPDATE hub.training_material_push_scan_state
                SET player_after=NULL,fan_after=NULL,queue_after=NULL,claim_after=NULL WHERE singleton;
                """);
            var endpoint="https://synthetic-material-wake.invalid/"+Guid.NewGuid().ToString("N");
            var hash=Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(endpoint)));
            var sid=actor.DeviceSessionId;
            var generation=actor.TrainingGeneration;
            var id=actor.IdentityId;
            var phone=actor.NormalizedPhone;
            var expiry=actor.ExpiresAt;
            var registered=await Value<bool>($"""
                SELECT (club.save_mobile_push_subscription({id},{phone},'player',{expiry},
                  {hash},{endpoint},repeat('a',90),repeat('b',22))->>'subscribed')::boolean AS "Value"
                """);
            Check.True(registered,"Synthetic wake opt-in fixture lacked an exact owned device.");
            var device=await Value<Guid>($"""
                SELECT id AS "Value" FROM club.mobile_push_subscriptions WHERE endpoint_hash={hash} AND identity_id={id}
                """);
            async Task<T> AsRole<T>(FormattableString sql,bool app=false)
            {
                await db.Database.ExecuteSqlRawAsync(app?"SET LOCAL ROLE lefteria_identity_tests_app":
                    "SET LOCAL ROLE lefteria_ci_material_wake_no_provider");
                try{return await Value<T>(sql);}
                finally{await db.Database.ExecuteSqlRawAsync("RESET ROLE");}
            }
            Task<bool> Consent(bool enabled)=>AsRole<bool>($"""
                SELECT (hub.mobile_training_material_push_preference({sid},{generation},{id},{phone},'player',
                    {expiry},{hash},{enabled})->>'enabled')::boolean AS "Value"
                """,app:true);
            Check.True(await Consent(true),"Restricted mobile fixture could not explicitly opt in.");
            var minute=await Value<int>($"""
                SELECT (extract(hour FROM timezone('UTC',clock_timestamp()))::integer*60+
                    extract(minute FROM timezone('UTC',clock_timestamp()))::integer) AS "Value"
                """);
            Check.True(await AsRole<bool>($"""
                SELECT (hub.mobile_training_material_push_quiet_preference({sid},{generation},{id},{phone},'player',
                  {expiry},{hash},'set','UTC',{(minute+60)%1440},{(minute+120)%1440})->>'configured')::boolean AS "Value"
                """,app:true),"Synthetic quiet window could not open this wake.");
            Task<bool> Scan()=>AsRole<bool>($"""SELECT hub.scan_training_material_push(25) AS "Value" """);
            Task<int> DeviceRows()=>Value<int>($"""
                SELECT count(*)::integer AS "Value" FROM hub.training_material_push_queue WHERE device_id={device}
                """);
            Task<string> QueueProjection()=>AsRole<string>($"""
                SELECT coalesce(jsonb_agg(to_jsonb(c)),'[]'::jsonb)::text AS "Value"
                FROM hub.claim_training_material_push(25) c
                """);
            Check.True(await Scan(),"Default-off synthetic scan did not complete.");
            var queue=await Value<Guid>($"""
                SELECT id AS "Value" FROM hub.training_material_push_queue WHERE device_kind='player' AND device_id={device}
                  AND device_session_id={sid} AND generation={generation}
                  AND assignment_id={assignment} AND unit_version_id={unit} AND revision_id={revision} AND status='pending'
                """);
            using var claims=JsonDocument.Parse(await QueueProjection());
            var rows=claims.RootElement;
            Check.Equal(1,rows.GetArrayLength(),"Default-off eligible synthetic wake did not receive exactly one lease.");
            var lease=rows[0];
            Check.True(lease.EnumerateObject().Select(field=>field.Name).ToHashSet()
                .SetEquals(new[]{"queue_id","lease_token","lease_until"})&&lease.GetProperty("queue_id").GetGuid()==queue,
                "Restricted worker lease included non-opaque fields or another target.");
            var token=lease.GetProperty("lease_token").GetGuid();
            Task<bool> May()=>AsRole<bool>($"""SELECT hub.may_dispatch_training_material_push({queue},{token}) AS "Value" """);
            Task<bool> Finish()=>AsRole<bool>($"""SELECT hub.finish_training_material_push({queue},{token},'complete') AS "Value" """);
            Task<string> Snapshot()=>Value<string>($"""
                SELECT to_jsonb(q)::text AS "Value" FROM hub.training_material_push_queue q WHERE q.id={queue}
                """);
            Task Gate(bool invalid=false)=>Execute($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
                  academy_youth_cutoff_approved_by={owner},
                  academy_youth_cutoff_approved_at=clock_timestamp()+CASE WHEN {invalid}
                    THEN interval '1 day' ELSE interval '0' END WHERE singleton AND approved_by={owner}
                """);
            Check.True(await May(),"Default-off restricted worker preflight changed.");
            var original=await Snapshot();
            await Gate();
            // The canonical correction key is held by a genuinely independent
            // transaction. The cutoff worker cannot block indefinitely or
            // permanently cancel a still-valid preexisting lease on this miss.
            await using(var writer=new NpgsqlConnection(db.Database.GetConnectionString()))
            {
                await writer.OpenAsync();
                await using var editing=await writer.BeginTransactionAsync();
                await using var held=new NpgsqlCommand(
                    "SELECT pg_advisory_xact_lock(hub.training_academy_dob_key(@player))",writer,editing){CommandTimeout=4};
                held.Parameters.AddWithValue("player",player);
                await held.ExecuteNonQueryAsync();
                Check.True(!await May()&&!await Finish(),"DOB writer contention allowed preflight or settlement.");
                Check.Equal(original,await Snapshot(),"DOB writer contention terminally changed a legitimate lease.");
                await editing.RollbackAsync();
            }
            Check.True(await May(),"Under-18 wake did not recover after the canonical writer released.");
            await Gate(invalid:true);
            Check.True(!await May()&&!await Finish(),"Unusable review allowed restricted worker preflight or settlement.");
            Check.Equal(original,await Snapshot(),"Unusable review terminally changed an otherwise valid lease.");
            await Gate();
            await tx.CreateSavepointAsync("valid_lease_completion");
            Check.True(await May()&&await Finish(),"Approved under-18 open wake could not record synthetic settlement.");
            Check.Equal("completed",await Value<string>($"""
                SELECT status AS "Value" FROM hub.training_material_push_queue WHERE id={queue}
                """),"Synthetic youth settlement did not complete its exact lease.");
            await Execute($"DELETE FROM hub.training_material_push_queue WHERE id={queue} AND device_id={device}");
            await db.Database.ExecuteSqlRawAsync("""
                UPDATE hub.training_material_push_scan_state SET player_after=NULL,fan_after=NULL,queue_after=NULL,claim_after=NULL
                WHERE singleton;
                """);
            Check.True(await Scan(),"Approved youth scan did not complete.");
            Check.Equal(1,await DeviceRows(),"Approved under-18 learner could not enqueue a new wake.");
            using(var youthClaims=JsonDocument.Parse(await QueueProjection()))
            {
                Check.Equal(1,youthClaims.RootElement.GetArrayLength(),"Approved under-18 learner could not obtain a new lease.");
                Check.True(youthClaims.RootElement[0].GetProperty("queue_id").GetGuid()!=queue,
                    "Approved youth scan did not lease the new exact synthetic row.");
            }
            await tx.RollbackToSavepointAsync("valid_lease_completion");
            await tx.ReleaseSavepointAsync("valid_lease_completion");

            // Rollback-only DB clock control: delay after the successful
            // queue UPDATE, not before preflight. The elapsed check proves
            // that the post-write trigger actually ran on the exact row.
            await tx.CreateSavepointAsync("late_wake_clock");
            await db.Database.ExecuteSqlRawAsync("""
                CREATE FUNCTION hub.ci_delay_training_material_wake() RETURNS trigger LANGUAGE plpgsql
                  SET search_path=pg_catalog,pg_temp AS $$ BEGIN
                    PERFORM pg_sleep(2.8); RETURN NEW;
                  END $$;
                CREATE TRIGGER ci_delay_training_material_wake
                  AFTER UPDATE ON hub.training_material_push_queue FOR EACH ROW
                  WHEN (OLD.status='pending' AND
                    (NEW.status='completed' OR (NEW.lease_token IS NOT NULL AND NEW.lease_token IS DISTINCT FROM OLD.lease_token)))
                  EXECUTE FUNCTION hub.ci_delay_training_material_wake();
                """);
            await tx.CreateSavepointAsync("late_finish");
            await Execute($"""
                UPDATE hub.training_material_push_queue SET lease_until=clock_timestamp()+interval '2.5 seconds'
                WHERE id={queue} AND lease_token={token}
                """);
            var lateFinish=System.Diagnostics.Stopwatch.StartNew();
            Check.True(!await Finish(),"Settlement reported success after the actual lease expired at its final boundary.");
            Check.True(lateFinish.Elapsed>=TimeSpan.FromSeconds(2.7),"Late-finish clock control did not reach the queue write.");
            Check.True(await Value<bool>($"""
                SELECT status='pending' AND lease_token={token} AND attempt_count=1 AS "Value"
                FROM hub.training_material_push_queue WHERE id={queue}
                """),"Late settlement modified or closed the preexisting lease.");
            await tx.RollbackToSavepointAsync("late_finish");
            await tx.ReleaseSavepointAsync("late_finish");
            await Execute($"""
                UPDATE hub.training_material_push_queue SET lease_until=NULL,lease_token=NULL,
                  expires_at=clock_timestamp()+interval '2.5 seconds'
                  WHERE id={queue}
                """);
            var lateClaim=System.Diagnostics.Stopwatch.StartNew();
            Check.Equal("[]",await QueueProjection(),"Claim returned a wake after the actual queue/lease expired at its final boundary.");
            Check.True(lateClaim.Elapsed>=TimeSpan.FromSeconds(2.7),"Late-claim clock control did not reach the queue write.");
            Check.True(await Value<bool>($"""
                SELECT status='pending' AND lease_token IS NULL AND attempt_count=1 AS "Value"
                FROM hub.training_material_push_queue WHERE id={queue}
                """),"Late claim consumed a new attempt or recorded a new lease.");
            await tx.RollbackToSavepointAsync("late_wake_clock");
            await tx.ReleaseSavepointAsync("late_wake_clock");

            Check.Equal(1,await Execute($"""
                UPDATE club.academy_player_private_profiles SET birth_date_override={birthday}
                WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
                """),"Birthday change did not match exactly one synthetic profile.");
            // Keep the existing lease and exercise settlement before preflight,
            // so that denial does not rely on an earlier cancellation.
            Check.True(!await Finish()&&!await May(),"At eighteen the pre-existing youth wake leaked dispatch or settlement.");
            Check.True(await Value<bool>($"""
                SELECT status='cancelled' AND lease_token IS NULL AND lease_until IS NULL AND next_attempt_at IS NULL
                    AND attempt_count=1 AS "Value" FROM hub.training_material_push_queue WHERE id={queue}
                """),"A true age-out did not terminally close only the existing youth queue row.");
            Check.Equal("[]",await QueueProjection(),"At eighteen an existing wake could obtain another lease.");
            await Execute($"DELETE FROM hub.training_material_push_queue WHERE id={queue} AND device_id={device}");
            await db.Database.ExecuteSqlRawAsync("""
                UPDATE hub.training_material_push_scan_state SET player_after=NULL,fan_after=NULL,queue_after=NULL,claim_after=NULL
                WHERE singleton;
                """);
            Check.True(await Scan(),"Adult-denial scan did not complete its bounded batch.");
            Check.Equal(0,await DeviceRows(),"At eighteen a new youth material wake was enqueued.");
            await Gate(invalid:true);
            Check.True(!await Consent(false),"Adult exact-device opt-out failed with an unusable cutoff review.");
            Check.True(await Value<bool>($"""
                SELECT NOT enabled AS "Value" FROM hub.training_material_push_preferences
                  WHERE subscription_id={device} AND identity_id={id} AND device_session_id={sid} AND generation={generation}
                """),"Adult opt-out did not persist for the owned device.");
        }
        finally{await tx.RollbackAsync();}
    }
}
