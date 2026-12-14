using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task VerifyAcademyQuizNoticeYouthCutoffAsync(
        LefteriaDbContext db,string player,Guid owner,Guid assignment,Guid revision,
        Func<Task<JsonElement>> complete,Func<Task<JsonElement>> authorizedRead,Func<int,Task> ageAssignment)
    {
        const string worker="lefteria_ci_academy_quiz_notice_worker";
        const string signature="hub.process_due_training_academy_quiz_notices(integer)";
        const string inner="hub.prepare_training_academy_youth_quiz_notices(integer)";
        const string table="hub.training_quiz_notice_queue";
        Task<int> Exec(FormattableString sql)=>db.Database.ExecuteSqlInterpolatedAsync(sql);
        Task<int> Birth(DateOnly birth)=>Exec($"""
            UPDATE club.academy_player_private_profiles SET birth_date_override={birth}
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """);
        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT to_jsonb(q)::text AS "Value" FROM hub.training_quiz_notice_queue q
              WHERE q.assignment_id={assignment} AND q.unit_version_id={revision}
            """).SingleAsync();
        Task<DateTimeOffset?> Ready()=>db.Database.SqlQuery<DateTimeOffset?>($"""
            SELECT q.ready_at AS "Value" FROM hub.training_quiz_notice_queue q
              WHERE q.assignment_id={assignment} AND q.unit_version_id={revision}
            """).SingleAsync();
        Task<DateTimeOffset?> Seen()=>db.Database.SqlQuery<DateTimeOffset?>($"""
            SELECT q.surfaced_at AS "Value" FROM hub.training_quiz_notice_queue q
              WHERE q.assignment_id={assignment} AND q.unit_version_id={revision}
            """).SingleAsync();
        Task<int> MarkGate(bool enabled)=>Exec($"""
            UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled={enabled},
              academy_youth_cutoff_approved_by=CASE WHEN {enabled} THEN {owner} ELSE NULL END,
              academy_youth_cutoff_approved_at=CASE WHEN {enabled} THEN clock_timestamp() ELSE NULL END
              WHERE approved_by={owner}
            """);
        async Task<int> RunWorker(bool commit=true)
        {
            await using var connection=new NpgsqlConnection(db.Database.GetConnectionString());
            await connection.OpenAsync();
            await using var tx=await connection.BeginTransactionAsync();
            await using(var role=new NpgsqlCommand("SET LOCAL ROLE lefteria_ci_academy_quiz_notice_worker",connection,tx))
                await role.ExecuteNonQueryAsync();
            await using var run=new NpgsqlCommand("SELECT hub.process_due_training_academy_quiz_notices(1)",connection,tx)
              {CommandTimeout=5};
            var count=(int)(await run.ExecuteScalarAsync())!;
            if(commit)await tx.CommitAsync();
            return count;
        }
        async Task RunWhileLocked(string sql)
        {
            var before=await Snapshot();
            await using var writer=new NpgsqlConnection(db.Database.GetConnectionString());
            await writer.OpenAsync();
            await using var held=await writer.BeginTransactionAsync();
            await using(var lockRow=new NpgsqlCommand(sql,writer,held))
            {
                lockRow.Parameters.AddWithValue("player",player);
                await lockRow.ExecuteNonQueryAsync();
            }
            Check.Equal(0,await RunWorker(),"Guarded quiz worker blocked on or processed a pending DOB operation.");
            Check.Equal(before,await Snapshot(),"A DOB lock advanced a due youth notice.");
            await held.RollbackAsync();
        }

        var original=await db.Database.SqlQuery<DateOnly>($"""
            SELECT birth_date_override AS "Value" FROM club.academy_player_private_profiles
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """).SingleAsync();
        var birthday=(await db.Database.SqlQueryRaw<DateOnly>(
            "SELECT (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AS \"Value\"").SingleAsync()).AddYears(-18);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE ROLE lefteria_ci_academy_quiz_notice_worker NOINHERIT;
            GRANT USAGE ON SCHEMA hub TO lefteria_ci_academy_quiz_notice_worker;
            GRANT EXECUTE ON FUNCTION hub.process_due_training_academy_quiz_notices(integer) TO lefteria_ci_academy_quiz_notice_worker;
            """);
        try
        {
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT (has_function_privilege({worker},{signature},'EXECUTE')
                  AND NOT has_function_privilege({worker},{inner},'EXECUTE')
                  AND NOT has_function_privilege({worker},'hub.prepare_training_quiz_notices(text,integer)','EXECUTE')
                  AND NOT has_function_privilege({worker},'hub.process_due_training_fan_quiz_notices(integer)','EXECUTE')
                  AND NOT has_function_privilege({worker},'hub.admin_training_school_assessment(text,text,text,integer,integer,text,uuid)','EXECUTE')
                  AND NOT has_function_privilege({worker},'hub.training_school_assessment_at(uuid)','EXECUTE')
                  AND NOT has_function_privilege({worker},'hub.pin_training_school_assessment()','EXECUTE')
                  AND NOT has_table_privilege({worker},'hub.training_school_assessment','SELECT,INSERT,UPDATE,DELETE')
                  AND NOT has_table_privilege({worker},'hub.training_school_assessment_events','SELECT,INSERT,UPDATE,DELETE')
                  AND NOT has_any_column_privilege({worker},{table},'SELECT,INSERT,UPDATE,REFERENCES')
                  AND NOT has_table_privilege({worker},{table},'DELETE,TRUNCATE')
                  AND NOT has_function_privilege('lefteria_identity_tests_app',{signature},'EXECUTE')
                  AND NOT has_function_privilege('lefteria_identity_tests_app',{inner},'EXECUTE')) AS "Value"
                """).SingleAsync(),"Academy quiz notice worker exceeded its narrow runtime role.");
            await Birth(birthday.AddDays(1));
            var completed=await complete();
            Check.True(completed.GetProperty("lesson_completed_at").ValueKind==JsonValueKind.String,
                "The tracked Academy fixture did not create an authentic due-notice source.");
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT n.next_check_at=greatest(a.released_at+interval '96 hours',c.completed_at)
                  AND a.school_assessment_hours=96 AND a.school_assessment_band IS NULL
                  AND a.school_assessment_all_revision=0 AND a.school_assessment_band_revision=0 AS "Value"
                FROM hub.training_quiz_notice_queue n
                  JOIN hub.training_learner_units a ON a.id=n.assignment_id AND a.unit_version_id=n.unit_version_id
                  JOIN hub.training_unit_lesson_completions c ON c.assignment_id=a.id AND c.unit_version_id=a.unit_version_id
                  WHERE a.id={assignment} AND a.unit_version_id={revision}
                """).SingleAsync(),"Default assessment timing changed the existing completion queue.");
            // Force an early candidate so the original worker would reschedule,
            // not simply skip on next_check_at.
            await Exec($"""
                UPDATE hub.training_quiz_notice_queue SET next_check_at=clock_timestamp()-interval '1 minute'
                  WHERE assignment_id={assignment} AND unit_version_id={revision}
                """);
            var early=await Snapshot();
            await Birth(birthday);
            await MarkGate(true);
            Check.Equal(0,await RunWorker(),"Birthday candidate incorrectly rescheduled its early marker.");
            Check.Equal(early,await Snapshot(),"Birthday candidate changed the original queue clock.");

            await ageAssignment(98);
            var due=await Snapshot();
            Check.Equal(0,await RunWorker(),"Birthday candidate incorrectly prepared its due marker.");
            Check.Equal(due,await Snapshot(),"Birthday candidate changed due marker evidence.");
            await MarkGate(false);
            Check.Equal(1,await RunWorker(commit:false),"Default-off worker no longer performs its existing due-path behavior.");
            Check.Equal(due,await Snapshot(),"The rollback-only default-off probe changed fixture state.");
            await MarkGate(true);

            await Birth(birthday.AddDays(1));
            await RunWhileLocked("SELECT pg_advisory_xact_lock(hub.training_academy_dob_key(@player))");
            await RunWhileLocked("SELECT 1 FROM club.academy_player_private_profiles WHERE player_id=@player AND organization_id='lefteria_fc_academy' FOR UPDATE");
            Check.Equal(1,await RunWorker(),"A current eligible youth did not get one prepared marker.");
            Check.True(await Ready() is not null && await Seen() is null,"Worker surfaced or failed to prepare the intended marker.");
            Check.Equal(0,await RunWorker(),"Repeated preparation duplicated a ready notice.");
            var visible=await authorizedRead();
            Check.True(visible.GetProperty("quiz_ready_notice").GetBoolean()&&await Seen() is not null,
                "A fresh authorized read did not claim the prepared notice.");
            var seen=await Snapshot();
            await Birth(birthday.AddDays(-1));
            Check.Equal(0,await RunWorker(),"Worker retried a seen legacy notice after cutoff.");
            Check.Equal(seen,await Snapshot(),"Worker altered previously surfaced notice evidence.");
        }
        finally
        {
            await MarkGate(false);
            await Birth(original);
            await using(var cleanup=await db.Database.BeginTransactionAsync())
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE hub.training_unit_lesson_completions DISABLE TRIGGER training_unit_lesson_completion_immutable");
                await Exec($"""
                    DELETE FROM hub.training_quiz_notice_queue WHERE assignment_id={assignment} AND unit_version_id={revision};
                    DELETE FROM hub.training_unit_lesson_completions WHERE assignment_id={assignment} AND unit_version_id={revision};
                    """);
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE hub.training_unit_lesson_completions ENABLE TRIGGER training_unit_lesson_completion_immutable");
                await cleanup.CommitAsync();
            }
            await ageAssignment(48);
            await db.Database.ExecuteSqlRawAsync("""
              REVOKE EXECUTE ON FUNCTION hub.process_due_training_academy_quiz_notices(integer) FROM lefteria_ci_academy_quiz_notice_worker;
              REVOKE USAGE ON SCHEMA hub FROM lefteria_ci_academy_quiz_notice_worker;
              DROP ROLE lefteria_ci_academy_quiz_notice_worker;
              """);
        }
    }
}
