using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task VerifyAcademyLessonFinishReceiptAsync(LefteriaDbContext db,Guid owner,
        Guid session,long generation,Guid identity,string phone,DateTimeOffset expiry,Guid assignment,Guid version)
    {
        const string signature="hub.finish_training_academy_lesson_continuation(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)";
        Check.True(!await db.Database.SqlQuery<bool>($"""
            SELECT (has_function_privilege('lefteria_identity_tests_app',{signature},'EXECUTE')
                OR has_table_privilege('lefteria_identity_tests_app','hub.training_academy_lesson_finish_receipts',
                  'SELECT,INSERT,UPDATE,DELETE,TRUNCATE')) AS "Value"
            """).SingleAsync(),"A restricted role received the unexposed receipt capability.");

        await using var test=await db.Database.BeginTransactionAsync();
        var prepared=await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE hub.training_delivery_release SET auto_academy_release_enabled=true,
              quiz_notices_enabled=true,quiz_reminders_enabled=true WHERE approved_by={owner}
            """);
        Check.Equal(1,prepared,"Only the isolated reviewed delivery row may change for the receipt fixture.");

        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_array(
              (SELECT count(*) FROM hub.training_learner_units x WHERE x.learner_id=a.learner_id),
              (SELECT count(*) FROM hub.training_unit_lesson_completions c WHERE c.assignment_id=a.id),
              (SELECT count(*) FROM hub.training_unit_assessments g WHERE g.assignment_id=a.id),
              (SELECT to_jsonb(n) FROM hub.training_lesson_ready_notices n WHERE n.assignment_id=a.id),
              (SELECT to_jsonb(q) FROM hub.training_quiz_notice_queue q WHERE q.assignment_id=a.id),
              (SELECT to_jsonb(m) FROM hub.training_quiz_reminders m WHERE m.learner_id=a.learner_id AND m.unit_number=a.unit_number),
              (SELECT to_jsonb(d) FROM hub.training_academy_auto_release d WHERE d.learner_id=a.learner_id),
              (SELECT count(*) FROM hub.training_educational_celebration_receipts r WHERE r.learner_id=a.learner_id))::text AS "Value"
            FROM hub.training_learner_units a WHERE a.id={assignment} AND a.unit_version_id={version}
            """).SingleAsync();
        Task<DateTimeOffset> Finish(Guid id,Guid expected,string role="player")=>db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT hub.finish_training_academy_lesson_continuation({session},{generation},{identity},{phone},
                {role},{expiry},{id},{expected}) AS "Value"
            """).SingleAsync();
        async Task Refuse(Func<Task> attempt,string state="42501")
        {
            await test.CreateSavepointAsync("receipt_denial");
            try
            {
                await attempt();
                throw new InvalidOperationException("Inert finish receipt should have refused the action.");
            }
            catch(PostgresException e) when(e.SqlState==state) { }
            catch(InvalidOperationException e) when(e.InnerException is PostgresException pg&&pg.SqlState==state) { }
            finally { await test.RollbackToSavepointAsync("receipt_denial"); }
            await test.ReleaseSavepointAsync("receipt_denial");
        }

        var before=await Snapshot();
        await Refuse(()=>Finish(Guid.NewGuid(),version));
        await Refuse(()=>Finish(assignment,Guid.NewGuid()));
        await Refuse(()=>Finish(assignment,version,"fan"));
        var first=await Finish(assignment,version);
        Check.Equal(first,await Finish(assignment,version),"Authorized retry replaced the earliest receipt.");
        var persisted=await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT f.completed_at AS "Value" FROM hub.training_academy_lesson_finish_receipts f
              JOIN hub.training_academy_lesson_starts s ON s.assignment_id=f.assignment_id AND s.unit_version_id=f.unit_version_id
            WHERE f.assignment_id={assignment} AND f.unit_version_id={version} AND f.completed_at>=s.started_at
            """).SingleAsync();
        Check.Equal(first,persisted,"The owner-only receipt did not record the exact immutable pair.");
        await Refuse(()=>db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE hub.training_academy_lesson_finish_receipts SET completed_at=clock_timestamp()
            WHERE assignment_id={assignment} AND unit_version_id={version}
            """));
        await Refuse(()=>db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM hub.training_academy_lesson_finish_receipts
            WHERE assignment_id={assignment} AND unit_version_id={version}
            """));
        await Refuse(()=>db.Database.ExecuteSqlRawAsync("TRUNCATE hub.training_academy_lesson_finish_receipts"));
        Check.Equal(before,await Snapshot(),"Receipt leaked into youth lessons, assessments, notices, schedules, or awards.");
        await test.RollbackAsync();
    }
}
