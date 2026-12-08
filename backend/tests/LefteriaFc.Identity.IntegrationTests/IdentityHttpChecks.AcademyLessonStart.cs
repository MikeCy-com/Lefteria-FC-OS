using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task VerifyAcademyLessonStartCheckpointAsync(
        LefteriaDbContext db,string player,Guid owner,Guid identity,string phone,
        Guid assignment,Guid revision,HttpClient client,IConfiguration configuration,Func<Task> revoke)
    {
        using var session=JsonDocument.Parse(await db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_object('id',device_session_id,'generation',generation,'expiry',expires_at)::text AS "Value"
            FROM identity.training_mobile_sessions WHERE identity_id={identity} AND revoked_at IS NULL
            """).SingleAsync());
        var sid=session.RootElement.GetProperty("id").GetGuid();
        var generation=session.RootElement.GetProperty("generation").GetInt64();
        var expiry=session.RootElement.GetProperty("expiry").GetDateTimeOffset().ToUniversalTime();
        Task<DateTimeOffset> Begin(Guid id,Guid version,string role="player")=>db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT hub.start_training_academy_lesson({sid},{generation},{identity},{phone},{role},{expiry},{id},{version}) AS "Value"
            """).SingleAsync();
        Task<int> Count()=>db.Database.SqlQuery<int>($"""
            SELECT count(*)::integer AS "Value" FROM hub.training_academy_lesson_starts WHERE assignment_id={assignment}
            """).SingleAsync();
        var day=await db.Database.SqlQueryRaw<DateOnly>(
            "SELECT (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AS \"Value\"").SingleAsync();
        // Keep this matrix portable across leap days and month ends: the fixture
        // controls only the civil DOB, not the database clock.
        var birthdayBirth=day.AddYears(-18);
        await VerifyAcademyLegacyScheduleCutoffAsync(db,client,player,owner,identity,phone,birthdayBirth);
        await VerifyPrivateAcademyAdultEligibilityAsync(db,player,owner,identity,phone,sid,generation,expiry,day);
        await VerifyAcademyAdultPathwayHttpAsync(db,client,configuration,player,owner,birthdayBirth,birthdayBirth.AddDays(1),sid,identity,generation);
        await VerifyAcademyLegacyClassroomCutoffAsync(db,client,player,owner,identity,phone,birthdayBirth);
        await VerifyAcademyLegacyQuizCutoffAsync(db,client,player,owner,identity,phone,birthdayBirth);
        Check.Equal(0,await Count(),"HTTP release or background reads inferred a lesson start.");
        const string signature="hub.start_training_academy_lesson(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)";
        Check.True(!await db.Database.SqlQuery<bool>($"""
            SELECT (has_function_privilege('lefteria_identity_tests_app',{signature},'EXECUTE')
                OR has_table_privilege('lefteria_identity_tests_app','hub.training_academy_lesson_starts','SELECT,INSERT,UPDATE,DELETE,TRUNCATE')) AS "Value"
            """).SingleAsync(),"The restricted app unexpectedly received checkpoint privilege.");
        static async Task Denied(Func<Task<DateTimeOffset>> begin,string state="42501")
        {
            try { await begin(); }
            catch(PostgresException e) when(e.SqlState==state) { return; }
            catch(InvalidOperationException e) when(e.InnerException is PostgresException pg&&pg.SqlState==state) { return; }
            throw new InvalidOperationException("Checkpoint operation should have been denied.");
        }
        foreach(var days in new[]{0,1})
        {
            var birth=birthdayBirth.AddDays(-days);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE club.academy_player_private_profiles SET birth_date_override={birth}
                WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
                """);
            var stillCurrent=await db.Database.SqlQuery<Guid>($"""
                SELECT (hub.training_learner_unit({sid},{generation},{identity},{phone},'player',{expiry},
                  'read',NULL,NULL,NULL)->>'assignment_id')::uuid AS "Value"
                """).SingleAsync();
            Check.Equal(assignment,stillCurrent,"Age probe failed current-unit authority before checking the start boundary.");
            await Denied(()=>Begin(assignment,revision));
            Check.Equal(0,await Count(),"On/after-birthday denial wrote evidence.");
        }
        var youngerBirth=birthdayBirth.AddDays(1);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE club.academy_player_private_profiles SET birth_date_override={youngerBirth}
            WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE hub.training_delivery_release SET enabled=false WHERE approved_by={owner}");
        await Denied(()=>Begin(assignment,revision),"55000");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE hub.training_delivery_release SET enabled=true WHERE approved_by={owner}");
        await Denied(()=>Begin(assignment,revision,"fan"));
        await Denied(()=>Begin(Guid.NewGuid(),revision));
        await Denied(()=>Begin(assignment,Guid.NewGuid()));
        Check.Equal(0,await Count(),"Failed exactness or role check wrote evidence.");
        await using(var rehearsal=await db.Database.BeginTransactionAsync())
        {
            var earliest=await Begin(assignment,revision);
            var retry=await Begin(assignment,revision);
            Check.Equal(earliest,retry,"Checkpoint retry rewrote the first timestamp.");
            Check.Equal(day,await db.Database.SqlQuery<DateOnly>($"""
                SELECT (started_at AT TIME ZONE 'Asia/Nicosia')::date AS "Value"
                FROM hub.training_academy_lesson_starts WHERE assignment_id={assignment} AND unit_version_id={revision}
                """).SingleAsync(),"Stored timestamp does not use the test database's local day.");
            Check.Equal(1,await Count(),"Authorized explicit start must record exactly one immutable checkpoint.");
            await rehearsal.CreateSavepointAsync("immutable_checkpoint");
            await Denied(async ()=>{
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE hub.training_academy_lesson_starts SET started_at=clock_timestamp() WHERE assignment_id={assignment}");
                return earliest;
            });
            await rehearsal.RollbackToSavepointAsync("immutable_checkpoint");
            Check.Equal(earliest,await Begin(assignment,revision),"Rejected evidence mutation changed the timestamp.");

            var maturity=day.AddYears(-18);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE club.academy_player_private_profiles SET birth_date_override={maturity}
                WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
                """);
            await rehearsal.CreateSavepointAsync("birthday_existing_start");
            await Denied(()=>Begin(assignment,revision));
            await rehearsal.RollbackToSavepointAsync("birthday_existing_start");
            Check.Equal(1,await Count(),"Birthday denial rewrote existing evidence.");
            await rehearsal.RollbackAsync();
        }
        Check.Equal(0,await Count(),"Synthetic rehearsal changed persistent checkpoint state.");
        try
        {
            await VerifyAcademyLessonStartHttpAsync(db,client,configuration,player,owner,assignment,revision,
                birthdayBirth,youngerBirth,Count,revoke,
                ()=>VerifyAcademyLessonFinishReceiptAsync(db,owner,sid,generation,identity,phone,expiry,assignment,revision));
            await Denied(()=>Begin(assignment,revision));
        }
        finally
        {
            // HTTP uses a separate restricted connection and commits. Clean up
            // only this fixture's exact assignment before the common cleanup.
            await using var cleanup=await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                ALTER TABLE hub.training_academy_lesson_finish_receipts DISABLE TRIGGER training_academy_lesson_finish_receipt_immutable;
                DELETE FROM hub.training_academy_lesson_finish_receipts s
                  USING hub.training_learner_units a,hub.training_learners l
                  WHERE s.assignment_id={assignment} AND s.unit_version_id={revision}
                    AND a.id=s.assignment_id AND a.unit_version_id=s.unit_version_id AND l.id=a.learner_id
                    AND l.organization_id='lefteria_fc_academy' AND l.kind='academy_player' AND l.academy_player_id={player};
                ALTER TABLE hub.training_academy_lesson_finish_receipts ENABLE TRIGGER training_academy_lesson_finish_receipt_immutable;
                """);
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE hub.training_academy_lesson_starts DISABLE TRIGGER training_academy_lesson_start_immutable");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM hub.training_academy_lesson_starts s
                USING hub.training_learner_units a,hub.training_learners l
                WHERE s.assignment_id={assignment} AND s.unit_version_id={revision}
                  AND a.id=s.assignment_id AND a.unit_version_id=s.unit_version_id AND l.id=a.learner_id
                  AND l.organization_id='lefteria_fc_academy' AND l.kind='academy_player' AND l.academy_player_id={player}
                """);
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE hub.training_academy_lesson_starts ENABLE TRIGGER training_academy_lesson_start_immutable");
            await cleanup.CommitAsync();
        }
    }
}
