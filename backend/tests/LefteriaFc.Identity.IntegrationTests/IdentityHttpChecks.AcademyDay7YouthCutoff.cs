using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task VerifyAcademyDay7YouthCutoffAsync(
        LefteriaDbContext db,string player,Guid owner,Guid identity,Guid learner,Guid firstAssignment)
    {
        const string workerRole="lefteria_ci_academy_day7_worker";
        // Same sole callable worker function as the real learning-worker
        // grant script. No session identity, jobs, or application grants.
        await using var test=await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE ROLE lefteria_ci_academy_day7_worker NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;
            GRANT USAGE ON SCHEMA hub TO lefteria_ci_academy_day7_worker;
            GRANT EXECUTE ON FUNCTION hub.process_due_training_academy_auto_release(integer) TO lefteria_ci_academy_day7_worker;
            """);
        var safe=await db.Database.SqlQuery<bool>($"""
            SELECT (has_function_privilege({workerRole},'hub.process_due_training_academy_auto_release(integer)','EXECUTE')
              AND NOT has_function_privilege({workerRole},'hub.process_due_training_fan_auto_release(integer)','EXECUTE')
              AND NOT has_function_privilege({workerRole},'hub.training_academy_auto_birth_is_youth(date,date)','EXECUTE')
              AND NOT has_function_privilege({workerRole},'hub.try_training_academy_auto_birth(text)','EXECUTE')
              AND NOT has_function_privilege({workerRole},'hub.training_academy_youth_cutoff_enabled()','EXECUTE')
              AND NOT has_function_privilege({workerRole},'hub.training_academy_dob_key(text)','EXECUTE')
              AND NOT has_function_privilege({workerRole},'hub.admin_training_school_cadence(text,text,text,integer,integer,integer,text,uuid)','EXECUTE')
              AND NOT has_function_privilege({workerRole},'hub.training_school_assignment_clock(uuid,timestamptz,timestamptz,timestamptz)','EXECUTE')
              AND NOT has_function_privilege({workerRole},'hub.pin_training_school_cadence()','EXECUTE')
              AND NOT has_table_privilege({workerRole},'hub.training_school_cadence','SELECT,INSERT,UPDATE,DELETE')
              AND NOT has_table_privilege({workerRole},'hub.training_school_cadence_events','SELECT,INSERT,UPDATE,DELETE')
              AND NOT has_function_privilege({workerRole},'hub.admin_training_school_assessment(text,text,text,integer,integer,text,uuid)','EXECUTE')
              AND NOT has_function_privilege({workerRole},'hub.pin_training_school_assessment()','EXECUTE')
              AND NOT has_function_privilege({workerRole},'hub.training_school_assessment_at(uuid)','EXECUTE')
              AND NOT has_table_privilege({workerRole},'hub.training_school_assessment','SELECT,INSERT,UPDATE,DELETE')
              AND NOT has_table_privilege({workerRole},'hub.training_school_assessment_events','SELECT,INSERT,UPDATE,DELETE')
              AND NOT has_table_privilege({workerRole},'hub.training_academy_auto_release','SELECT,INSERT,UPDATE,DELETE')
              AND NOT has_any_column_privilege({workerRole},'club.academy_player_private_profiles','SELECT,UPDATE')
              AND NOT has_any_column_privilege({workerRole},'academy_intake.registrations','SELECT,UPDATE')) AS "Value"
            """).SingleAsync();
        Check.True(safe,"The restricted Day 7 role gained helper or raw table authority.");
        Task<int> Exec(FormattableString sql)=>db.Database.ExecuteSqlInterpolatedAsync(sql);
        Task<string> Queue(Guid subject)=>db.Database.SqlQuery<string>($"""
            SELECT to_jsonb(p)::text AS "Value" FROM hub.training_academy_auto_release p WHERE learner_id={subject}
            """).SingleAsync();
        Task<int> Units(Guid subject)=>db.Database.SqlQuery<int>($"""
            SELECT count(*)::integer AS "Value" FROM hub.training_learner_units WHERE learner_id={subject}
            """).SingleAsync();
        async Task<int> Run()
        {
            await db.Database.ExecuteSqlRawAsync("SET LOCAL ROLE lefteria_ci_academy_day7_worker");
            var count=await db.Database.SqlQueryRaw<int>(
                "SELECT hub.process_due_training_academy_auto_release(1) AS \"Value\"").SingleAsync();
            await db.Database.ExecuteSqlRawAsync("RESET ROLE");
            return count;
        }
        var original=await db.Database.SqlQuery<DateOnly>($"""
            SELECT birth_date_override AS "Value" FROM club.academy_player_private_profiles
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """).SingleAsync();
        var birthday=(await db.Database.SqlQueryRaw<DateOnly>(
            "SELECT (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AS \"Value\"").SingleAsync()).AddYears(-18);
        Task<int> Birth(DateOnly date)=>Exec($"""
            UPDATE club.academy_player_private_profiles SET birth_date_override={date}
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """);
        Task<int> MarkDue()=>Exec($"""
            UPDATE hub.training_academy_auto_release SET next_check_at=clock_timestamp()-interval '1 minute'
              WHERE learner_id={learner} AND identity_id={identity} AND enabled
            """);
        Check.Equal(1,await Units(learner),"The Day 7 probe needs the completed synthetic first unit, without a successor.");
        await Birth(birthday);
        Check.Equal(1,await MarkDue(),"Fixture did not find its exact enabled queue.");
        var pastDue=await Queue(learner);
        // Old U10 policy would not authorize an 18-year-old successor, but
        // gate-off still performs the old retry/reschedule on the due row.
        Check.Equal(0,await Run(),"Ineligible old classification unexpectedly created a successor.");
        Check.True(!string.Equals(pastDue,await Queue(learner),StringComparison.Ordinal),
            "Default-off worker no longer performs its existing retry reschedule.");

        await Exec($"""
            UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
              academy_youth_cutoff_approved_by={owner},academy_youth_cutoff_approved_at=clock_timestamp()
              WHERE singleton AND approved_by={owner} AND auto_academy_release_enabled
            """);
        await TestDatabase.VerifyAcademyDay7DownBlockedAsync(db);
        await MarkDue();
        pastDue=await Queue(learner);
        Check.Equal(0,await Run(),"Cutoff allowed a successor on the exact eighteenth birthday.");
        Check.Equal(pastDue,await Queue(learner),"Aged-out Day 7 worker touched the exact due row.");
        Check.Equal(1,await Units(learner),"Aged-out Day 7 created a successor history row.");

        await Birth(original);
        // Open a second real connection holding the official #884 key.
        // On conflict the worker must return before rescheduling anything.
        await using(var correction=database.CreateContext())
        await using(var key=await correction.Database.BeginTransactionAsync())
        {
            await correction.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT pg_advisory_xact_lock(hub.training_academy_dob_key({player}))
                """);
            Check.Equal(0,await Run(),"Day 7 ignored the official conflicting DOB key.");
            Check.Equal(pastDue,await Queue(learner),"Day 7 rescheduled the queue while the DOB key was unavailable.");
            await key.RollbackAsync();
        }

        // Put a second synthetic adult ahead of the eligible row in the same
        // bounded query. It needs no history: safe prefiltering must leave it
        // untouched and must not consume the one available batch slot.
        var precedingAdult="ci-day7-adult-"+Guid.NewGuid().ToString("N");
        var adultLearner=Guid.NewGuid();
        await Exec($"""
            INSERT INTO club.players(id,organization_id,name,number,position,team_type,primary_academy_group_id,
              is_active,is_archived,is_transferred,has_explicit_picker_fields)
              SELECT {precedingAdult},organization_id,'Synthetic due adult',11,position,team_type,
                primary_academy_group_id,true,false,false,true
              FROM club.players WHERE id={player} AND organization_id='lefteria_fc_academy';
            INSERT INTO club.academy_player_private_profiles(player_id,organization_id,birth_date_override,updated_by)
              VALUES({precedingAdult},'lefteria_fc_academy',{birthday},{owner});
            INSERT INTO hub.training_learners(id,organization_id,kind,academy_player_id)
              VALUES({adultLearner},'lefteria_fc_academy','academy_player',{precedingAdult});
            INSERT INTO hub.training_enrollments(learner_id,policy_version,age_band,position)
              SELECT {adultLearner},policy_version,age_band,position FROM hub.training_enrollments WHERE learner_id={learner};
            INSERT INTO hub.training_academy_auto_release(learner_id,identity_id,enabled,changed_at,next_check_at)
              VALUES({adultLearner},{identity},true,clock_timestamp()-interval '1 day',clock_timestamp()-interval '1 hour');
            """);
        var earlierAdult=await Queue(adultLearner);
        Check.Equal(1,await Run(),"An earlier adult due row starved the eligible youth in a one-row batch.");
        Check.Equal(earlierAdult,await Queue(adultLearner),"Bounded worker mutated the earlier adult preference.");
        Check.Equal(0,await Units(adultLearner),"Earlier adult obtained a successor.");
        Check.Equal(2,await Units(learner),"Eligible youth did not receive exactly one successor.");
        Check.True(await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT 1 FROM hub.training_learner_units a
              JOIN hub.training_unit_assessments g ON g.assignment_id=a.id AND g.unit_version_id=a.unit_version_id
              JOIN hub.training_learner_units b ON b.learner_id=a.learner_id AND b.unit_number=a.unit_number+1
              JOIN hub.training_academy_auto_release p ON p.learner_id=b.learner_id
              WHERE a.id={firstAssignment} AND a.learner_id={learner}
                AND p.next_check_at=b.released_at+interval '168 hours') AS "Value"
            """).SingleAsync(),"The checked youth successor lost its actual release anchor or original assessment.");

        await Exec($"""
            UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=false,
              academy_youth_cutoff_approved_by=NULL,academy_youth_cutoff_approved_at=NULL
              WHERE singleton AND approved_by={owner}
            """);
        await TestDatabase.VerifyPreparedPackScalarHoldAsync(db,workerRole,database.Fixture.AppUsername,firstAssignment);
        await TestDatabase.VerifyPackItemEvidenceAsync(db,workerRole,firstAssignment);
        await TestDatabase.VerifyAcademyDay7DownUpAsync(db,workerRole);
        await TestDatabase.VerifySchoolAssessmentDownBlockedAsync(db,owner);
        await test.RollbackAsync();
    }
}

internal sealed partial class TestDatabase
{
    private const string Day7Migration="TrainingHubAcademyDay7YouthCutoff";

    internal static async Task VerifyAcademyDay7DownBlockedAsync(LefteriaDbContext db)
    {
        var transaction=db.Database.CurrentTransaction??throw new InvalidOperationException("Disposable migration transaction required.");
        await transaction.CreateSavepointAsync("day7_down");
        try
        {
            await ExecuteMigrationOperationsAsync(db,Day7Migration,true);
            throw new InvalidOperationException("The enabled youth cutoff was downgraded.");
        }
        catch(PostgresException e) when(e.SqlState=="P0001"&&e.MessageText=="training_academy_day7_cutoff_disable_before_rollback") { }
        finally { await transaction.RollbackToSavepointAsync("day7_down"); }
    }

    internal static async Task VerifyPreparedPackScalarHoldAsync(
        LefteriaDbContext db,string workerRole,string appRole,Guid assignment)
    {
        const string migration="TrainingHubPreparedPackScalarHold";
        const string adminRole="lefteria_admin_auth_tests";
        var transaction=db.Database.CurrentTransaction??throw new InvalidOperationException("Disposable migration transaction required.");
        var version=await db.Database.SqlQuery<Guid>($"""
            SELECT a.unit_version_id AS "Value" FROM hub.training_learner_units a
              JOIN hub.training_unit_delivery_shapes s ON s.unit_version_id=a.unit_version_id
            WHERE a.id={assignment} AND s.delivery_mode='legacy'
            """).SingleAsync();
        async Task<string> Manifest()=>await db.Database.SqlQueryRaw<string>("""
            SELECT jsonb_build_object(
              'routines',(SELECT jsonb_agg(jsonb_build_array(p.oid::regprocedure::text,
                pg_get_functiondef(p.oid),coalesce(p.proacl::text,''),p.proowner::regrole::text) ORDER BY p.oid::regprocedure::text)
                FROM pg_proc p WHERE p.oid IN (
                  'hub.training_scalar_unit_permitted(uuid)'::regprocedure,
                  'hub.guard_training_scalar_lesson_completion()'::regprocedure,
                  'hub.training_record_lesson_ready()'::regprocedure,
                  'hub.training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid)'::regprocedure)),
              'trigger',(SELECT jsonb_agg(jsonb_build_array(t.tgname,t.tgenabled,pg_get_triggerdef(t.oid)) ORDER BY t.tgname)
                FROM pg_trigger t WHERE NOT t.tgisinternal AND
                  t.tgrelid='hub.training_unit_lesson_completions'::regclass)
            )::text AS "Value"
            """).SingleAsync();
        async Task VerifyRestricted()
        {
            foreach(var role in new[]{workerRole,appRole,adminRole})
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT count(*)=2 AND bool_and(NOT has_function_privilege({role},p.oid,'EXECUTE')
                      AND NOT EXISTS(SELECT 1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a WHERE a.grantee=0))
                      AS "Value" FROM pg_proc p WHERE p.oid IN
                      ('hub.training_scalar_unit_permitted(uuid)'::regprocedure,
                       'hub.guard_training_scalar_lesson_completion()'::regprocedure)
                    """).SingleAsync(),$"Scalar pack helper authority widened for {role}.");
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT hub.training_scalar_unit_permitted({version}) AS "Value"
                """).SingleAsync(),"A genuine current legacy assignment was held by the pack guard.");
        }
        await VerifyRestricted();
        var original=await Manifest();
        await transaction.CreateSavepointAsync("pack_scalar_hold_recovery");
        try
        {
            await ExecuteMigrationOperationsAsync(db,migration,true);
            Check.True(await db.Database.SqlQueryRaw<bool>("""
                SELECT to_regprocedure('hub.training_scalar_unit_permitted(uuid)') IS NULL
                  AND to_regprocedure('hub.guard_training_scalar_lesson_completion()') IS NULL
                  AND NOT EXISTS(SELECT 1 FROM pg_trigger WHERE NOT tgisinternal
                    AND tgrelid='hub.training_unit_lesson_completions'::regclass
                    AND tgname='training_00_scalar_lesson_completion_guard')
                  AND strpos(pg_get_functiondef('hub.training_record_lesson_ready()'::regprocedure),'training_scalar_unit_permitted')=0
                  AND strpos(pg_get_functiondef('hub.training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid)'::regprocedure),
                    'training_scalar_unit_permitted')=0 AS "Value"
                """).SingleAsync(),"Empty prepared-pack scalar hold Down left guard objects or routine hooks.");
            await ExecuteMigrationOperationsAsync(db,migration,false);
            Check.Equal(original,await Manifest(),"Reapplied scalar pack hold changed definitions, ownership, ACL or triggers.");
            await VerifyRestricted();
        }
        finally { await transaction.RollbackToSavepointAsync("pack_scalar_hold_recovery"); }
        Check.Equal(original,await Manifest(),"Scalar pack hold recovery did not preserve installed evidence.");
        await VerifyRestricted();
    }

    internal static async Task VerifyPackItemEvidenceAsync(LefteriaDbContext db,string role,Guid assignment)
    {
        const string migration="TrainingHubPackItemEvidence";
        var transaction=db.Database.CurrentTransaction??throw new InvalidOperationException("Disposable migration transaction required.");
        var version=await db.Database.SqlQuery<Guid>($"""
            SELECT a.unit_version_id AS "Value" FROM hub.training_learner_units a
              JOIN hub.training_unit_delivery_shapes s ON s.unit_version_id=a.unit_version_id
            WHERE a.id={assignment} AND s.delivery_mode='legacy'
            """).SingleAsync();
        Check.True(await db.Database.SqlQuery<bool>($"""
            SELECT NOT EXISTS(SELECT 1 FROM hub.training_unit_pack_items WHERE unit_version_id={version})
              AND NOT EXISTS(SELECT 1 FROM hub.training_pack_item_starts)
              AND NOT EXISTS(SELECT 1 FROM hub.training_pack_item_completions) AS "Value"
            """).SingleAsync(),"Real scalar assignment already carried pack membership/evidence.");
        await transaction.CreateSavepointAsync("pack_item_legacy_negative");
        try
        {
            try
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO hub.training_pack_item_starts(assignment_id,unit_version_id,sequence)
                    VALUES({assignment},{version},1)
                    """);
                throw new InvalidOperationException("A legacy assignment accepted a nonexistent pack membership.");
            }
            catch(PostgresException e) when(e.SqlState=="23503" &&
                e.ConstraintName=="training_pack_start_membership_fk") { }
        }
        finally { await transaction.RollbackToSavepointAsync("pack_item_legacy_negative"); }

        async Task<string> Manifest()=>await db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_object(
              'tables',(SELECT jsonb_agg(jsonb_build_array(c.relname,c.relrowsecurity,coalesce(c.relacl::text,'')) ORDER BY c.relname)
                FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname='hub'
                AND c.relname IN ('training_pack_item_starts','training_pack_item_completions')),
              'constraints',(SELECT jsonb_agg(jsonb_build_array(c.conname,pg_get_constraintdef(c.oid)) ORDER BY c.conname)
                FROM pg_constraint c WHERE c.conrelid IN ('hub.training_pack_item_starts'::regclass,'hub.training_pack_item_completions'::regclass)),
              'triggers',(SELECT jsonb_agg(jsonb_build_array(t.tgname,t.tgenabled,pg_get_triggerdef(t.oid)) ORDER BY t.tgname)
                FROM pg_trigger t WHERE NOT t.tgisinternal AND
                t.tgrelid IN ('hub.training_pack_item_starts'::regclass,'hub.training_pack_item_completions'::regclass)),
              'start',pg_get_functiondef('hub.stamp_training_pack_item_start()'::regprocedure),
              'complete',pg_get_functiondef('hub.stamp_training_pack_item_completion()'::regprocedure),
              'acl',(SELECT jsonb_agg(jsonb_build_array(p.proname,coalesce(p.proacl::text,'')) ORDER BY p.proname)
                FROM pg_proc p WHERE p.oid IN ('hub.stamp_training_pack_item_start()'::regprocedure,'hub.stamp_training_pack_item_completion()'::regprocedure))
            )::text AS "Value"
            """).SingleAsync();
        async Task VerifyRestricted()=>Check.True(await db.Database.SqlQuery<bool>($"""
            SELECT (
              SELECT count(*)=2 AND bool_and(c.relrowsecurity
                AND NOT has_table_privilege({role},c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
                AND NOT has_any_column_privilege({role},c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
                AND NOT EXISTS(SELECT 1 FROM aclexplode(coalesce(c.relacl,acldefault('r',c.relowner))) a WHERE a.grantee=0))
              FROM pg_class c WHERE c.oid IN ('hub.training_pack_item_starts'::regclass,'hub.training_pack_item_completions'::regclass)
            ) AND (
              SELECT count(*)=2 AND bool_and(NOT p.prosecdef
                AND NOT has_function_privilege({role},p.oid,'EXECUTE')
                AND NOT EXISTS(SELECT 1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a WHERE a.grantee=0))
              FROM pg_proc p WHERE p.oid IN ('hub.stamp_training_pack_item_start()'::regprocedure,'hub.stamp_training_pack_item_completion()'::regprocedure)
            ) AS "Value"
            """).SingleAsync(),"Pack item evidence widened restricted role or PUBLIC privileges.");
        var original=await Manifest();
        await VerifyRestricted();
        await transaction.CreateSavepointAsync("pack_item_schema_recovery");
        try
        {
            await ExecuteMigrationOperationsAsync(db,migration,true);
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT to_regclass('hub.training_pack_item_starts') IS NULL
                  AND to_regclass('hub.training_pack_item_completions') IS NULL
                  AND to_regprocedure('hub.stamp_training_pack_item_start()') IS NULL
                  AND to_regprocedure('hub.stamp_training_pack_item_completion()') IS NULL AS "Value"
                """).SingleAsync(),"Empty pack evidence Down retained schema objects.");
            await ExecuteMigrationOperationsAsync(db,migration,false);
            Check.Equal(original,await Manifest(),"Reapplied pack evidence changed exact schema, functions or ACLs.");
            await VerifyRestricted();
        }
        finally { await transaction.RollbackToSavepointAsync("pack_item_schema_recovery"); }
        Check.Equal(original,await Manifest(),"Recovery rehearsal failed to preserve installed pack evidence.");
        await VerifyRestricted();
    }

    internal static async Task VerifyAcademyDay7DownUpAsync(LefteriaDbContext db,string role)
    {
        const string signature="hub.process_due_training_academy_auto_release(integer)";
        const string fanWorker="hub.process_due_training_fan_auto_release(integer)";
        const string packHold="TrainingHubPreparedPackWorkerHold";
        Task<string> Body()=>db.Database.SqlQuery<string>($"""
            SELECT pg_get_functiondef({signature}::regprocedure) AS "Value"
            """).SingleAsync();
        const string school="TrainingSchoolReleaseCalendar";
        const string cadence="TrainingSchoolUnitCadence";
        const string assessment="TrainingSchoolAssessmentTiming";
        const string history="TrainingSchoolSettingsHistory";
        const string groupCalendar="TrainingSchoolGroupCalendar";
        const string groupHistory="TrainingSchoolGroupCalendarHistory";
        const string playerTiming="TrainingHubPlayerUnitTiming";
        const string playerHistory="TrainingHubPlayerUnitHistory";
        const string playerCalendar="TrainingSchoolPlayerCalendar";
        const string playerCalendarHistory="TrainingSchoolPlayerCalendarHistory";
        const string passing="hub.training_passing_run(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,uuid)";
        const string recommendation="hub.read_training_passing_recommendation(uuid,bigint,uuid,text,text,timestamptz)";
        const string learnerRead="hub.training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid)";
        const string recovery="hub.recover_training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text)";
        const string reclassified="hub.release_training_reclassified_unit(uuid,bigint,uuid,text,text,timestamptz,text)";
        const string manual="hub.mobile_training_delivery(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb)";
        const string calendar="hub.admin_training_school_calendar(text,text,text,integer,text,timestamptz,text,uuid)";
        const string assessmentFacade="hub.admin_training_school_assessment(text,text,text,integer,integer,text,uuid)";
        const string historyFacade="hub.admin_training_school_settings_history(text,text,text,integer)";
        const string groupFacade="hub.admin_training_school_group_calendar(text,text,text,integer,text,timestamptz,text,uuid)";
        const string groupPredicate="hub.training_school_group_release_permitted(uuid,boolean)";
        const string calendarGuard="hub.enforce_training_school_calendar()";
        const string groupHistoryFacade="hub.admin_training_school_group_calendar_history(text,text,integer)";
        const string playerTimingFacade="hub.read_admin_player_training_unit_timing(text,text,text)";
        const string playerHistoryFacade="hub.read_admin_player_training_unit_history(text,text,text,integer,integer)";
        const string playerCalendarFacade="hub.admin_training_school_player_calendar(text,text,text,integer,text,timestamptz,text,uuid)";
        const string playerCalendarPredicate="hub.training_school_player_release_permitted(uuid,boolean)";
        const string playerCalendarHistoryFacade="hub.admin_training_school_player_calendar_history(text,text,integer)";
        string[] assessmentRoutines=[
            "hub.training_school_assignment_clock(uuid,timestamptz,timestamptz,timestamptz)",
            "hub.training_queue_quiz_notice()",
            "hub.prepare_training_quiz_notices(text,integer)",
            "hub.prepare_training_academy_youth_quiz_notices(integer)",
            "hub.mobile_training_delivery_with_reminders(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb,boolean)"];
        Task<string> Definition(string routine)=>db.Database.SqlQuery<string>($"""
            SELECT pg_get_functiondef({routine}::regprocedure) AS "Value"
            """).SingleAsync();
        Task<string> WorkerAcl(string routine)=>db.Database.SqlQuery<string>($"""
            SELECT coalesce(proacl::text,'') AS "Value" FROM pg_proc WHERE oid={routine}::regprocedure
            """).SingleAsync();
        Task<string> CalendarAcl()=>db.Database.SqlQuery<string>($"""
            SELECT coalesce(proacl::text,'') AS "Value" FROM pg_proc WHERE oid={calendar}::regprocedure
            """).SingleAsync();
        Task<string> AssessmentAcl()=>db.Database.SqlQuery<string>($"""
            SELECT coalesce(proacl::text,'') AS "Value" FROM pg_proc WHERE oid={assessmentFacade}::regprocedure
            """).SingleAsync();
        Task<string> HistoryAcl()=>db.Database.SqlQuery<string>($"""
            SELECT coalesce(proacl::text,'') AS "Value" FROM pg_proc WHERE oid={historyFacade}::regprocedure
            """).SingleAsync();
        Task<string> GroupAcl()=>db.Database.SqlQuery<string>($"""
            SELECT coalesce(proacl::text,'') AS "Value" FROM pg_proc WHERE oid={groupFacade}::regprocedure
            """).SingleAsync();
        Task<string> GroupHistoryAcl()=>db.Database.SqlQuery<string>($"""
            SELECT coalesce(proacl::text,'') AS "Value" FROM pg_proc WHERE oid={groupHistoryFacade}::regprocedure
            """).SingleAsync();
        Task<string> PlayerTimingAcl()=>db.Database.SqlQuery<string>($"""
            SELECT coalesce(proacl::text,'') AS "Value" FROM pg_proc WHERE oid={playerTimingFacade}::regprocedure
            """).SingleAsync();
        Task<string> PlayerHistoryAcl()=>db.Database.SqlQuery<string>($"""
            SELECT coalesce(proacl::text,'') AS "Value" FROM pg_proc WHERE oid={playerHistoryFacade}::regprocedure
            """).SingleAsync();
        Task<string> PlayerCalendarAcl()=>db.Database.SqlQuery<string>($"""
            SELECT coalesce(proacl::text,'') AS "Value" FROM pg_proc WHERE oid={playerCalendarFacade}::regprocedure
            """).SingleAsync();
        Task<string> PlayerCalendarHistoryAcl()=>db.Database.SqlQuery<string>($"""
            SELECT coalesce(proacl::text,'') AS "Value" FROM pg_proc WHERE oid={playerCalendarHistoryFacade}::regprocedure
            """).SingleAsync();
        var transaction=db.Database.CurrentTransaction??throw new InvalidOperationException("Disposable migration transaction required.");
        var finalWorker=await Body();
        var finalFanWorker=await Definition(fanWorker);
        var finalWorkerAcl=await WorkerAcl(signature);
        var finalFanWorkerAcl=await WorkerAcl(fanWorker);
        Check.True(finalWorker.Contains("training_unit_delivery_shapes",StringComparison.Ordinal)
            &&finalFanWorker.Contains("training_unit_delivery_shapes",StringComparison.Ordinal),
            "Prepared-pack hold must guard both scalar release workers.");
        var finalLearner=await Definition(learnerRead);
        var finalRecovery=await Definition(recovery);
        var finalReclassified=await Definition(reclassified);
        var finalPassing=await Definition(passing);
        var finalRecommendation=await Definition(recommendation);
        var finalManual=await Definition(manual);
        var finalAcl=await CalendarAcl();
        var finalAssessmentAcl=await AssessmentAcl();
        var finalHistory=await Definition(historyFacade);
        var finalHistoryAcl=await HistoryAcl();
        var finalGroup=await Definition(groupFacade);
        var finalGroupPredicate=await Definition(groupPredicate);
        var finalGuard=await Definition(calendarGuard);
        var finalGroupAcl=await GroupAcl();
        var finalGroupHistory=await Definition(groupHistoryFacade);
        var finalGroupHistoryAcl=await GroupHistoryAcl();
        var finalPlayerTiming=await Definition(playerTimingFacade);
        var finalPlayerTimingAcl=await PlayerTimingAcl();
        var finalPlayerHistory=await Definition(playerHistoryFacade);
        var finalPlayerHistoryAcl=await PlayerHistoryAcl();
        var finalPlayerCalendar=await Definition(playerCalendarFacade);
        var finalPlayerCalendarPredicate=await Definition(playerCalendarPredicate);
        var finalPlayerCalendarAcl=await PlayerCalendarAcl();
        var finalPlayerCalendarHistory=await Definition(playerCalendarHistoryFacade);
        var finalPlayerCalendarHistoryAcl=await PlayerCalendarHistoryAcl();
        var finalAssessmentBodies=new Dictionary<string,string>();
        foreach(var routine in assessmentRoutines)finalAssessmentBodies.Add(routine,await Definition(routine));
        Check.True(finalWorker.Contains("hub.training_school_release_permitted(v_next.age_band)",StringComparison.Ordinal)
            &&finalWorker.Contains("hub.training_school_player_release_permitted(q.learner_id,true)",StringComparison.Ordinal)
            &&finalGuard.Contains("hub.training_school_player_release_permitted(NEW.learner_id,false)",StringComparison.Ordinal)
            &&finalManual.Contains("P1802",StringComparison.Ordinal),
            "The migrated school calendar must guard both release paths.");
        // The school migration deliberately amends the Day 7 worker. Exercise
        // the overlapping migrations in reverse/forward dependency order,
        // not an old Down/Up over a newer function definition. The real Down
        // also refuses to delete saved calendar history. A savepoint restores
        // exact fixture ACLs, schema and rows after this recovery rehearsal.
        await transaction.CreateSavepointAsync("school_day7_chain");
        try
        {
            // The prepared-pack hold is newer than the Day 7/calendar chain.
            // Remove its exact guard from both workers before the historical
            // bodies are replayed; leave the evidence schema untouched.
            await ExecuteMigrationOperationsAsync(db,packHold,true);
            var prePackWorker=await Body();
            var prePackFanWorker=await Definition(fanWorker);
            Check.True(!prePackWorker.Contains("training_unit_delivery_shapes",StringComparison.Ordinal)
                &&!prePackFanWorker.Contains("training_unit_delivery_shapes",StringComparison.Ordinal),
                "Prepared-pack rollback retained a worker guard.");
            Check.Equal(finalWorkerAcl,await WorkerAcl(signature),"Prepared-pack rollback changed Academy worker privileges.");
            Check.Equal(finalFanWorkerAcl,await WorkerAcl(fanWorker),"Prepared-pack rollback changed Fan worker privileges.");
            await ExecuteMigrationOperationsAsync(db,playerCalendarHistory,true);
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT to_regprocedure({playerCalendarHistoryFacade}) IS NULL AS "Value"
                """).SingleAsync(),"Personal-calendar history rollback retained its read facade.");
            await ExecuteMigrationOperationsAsync(db,playerCalendar,true);
            var prePlayerWorker=await Body();
            var prePlayerGuard=await Definition(calendarGuard);
            Check.True(!prePlayerWorker.Contains("training_school_player_release_permitted",StringComparison.Ordinal)
                &&!prePlayerGuard.Contains("training_school_player_release_permitted",StringComparison.Ordinal)
                &&prePlayerWorker.Contains("training_school_group_release_permitted",StringComparison.Ordinal)
                &&prePlayerGuard.Contains("training_school_group_release_permitted",StringComparison.Ordinal)
                &&await db.Database.SqlQuery<bool>($"""
                    SELECT (to_regprocedure({playerCalendarFacade}) IS NULL AND to_regprocedure({playerCalendarPredicate}) IS NULL
                      AND to_regclass('hub.training_school_player_calendar') IS NULL
                      AND to_regclass('hub.training_school_player_calendar_events') IS NULL) AS "Value"
                    """).SingleAsync(),"Player calendar rollback did not restore the exact prior restriction boundary.");
            await ExecuteMigrationOperationsAsync(db,playerHistory,true);
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT to_regprocedure({playerHistoryFacade}) IS NULL AS "Value"
                """).SingleAsync(),"Player unit history rollback retained its read facade.");
            await ExecuteMigrationOperationsAsync(db,playerTiming,true);
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT to_regprocedure({playerTimingFacade}) IS NULL AS "Value"
                """).SingleAsync(),"Player timing rollback retained its read facade.");
            await ExecuteMigrationOperationsAsync(db,groupHistory,true);
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT to_regprocedure({groupHistoryFacade}) IS NULL AS "Value"
                """).SingleAsync(),"Group history rollback retained its read facade.");
            await ExecuteMigrationOperationsAsync(db,groupCalendar,true);
            var preGroupWorker=await Body();
            Check.True(!preGroupWorker.Contains("training_school_group_release_permitted",StringComparison.Ordinal)
                &&!(await Definition(calendarGuard)).Contains("training_school_group_release_permitted",StringComparison.Ordinal)
                &&await db.Database.SqlQuery<bool>($"""
                    SELECT (to_regprocedure({groupFacade}) IS NULL AND to_regprocedure({groupPredicate}) IS NULL
                      AND to_regclass('hub.training_school_group_calendar') IS NULL
                      AND to_regclass('hub.training_school_group_calendar_events') IS NULL) AS "Value"
                    """).SingleAsync(),"Group calendar rollback retained restrictions or schema.");
            await ExecuteMigrationOperationsAsync(db,history,true);
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT to_regprocedure({historyFacade}) IS NULL AS "Value"
                """).SingleAsync(),"History rollback retained its read facade.");
            await ExecuteMigrationOperationsAsync(db,assessment,true);
            Check.True(await db.Database.SqlQueryRaw<bool>("""
                SELECT (to_regclass('hub.training_school_assessment') IS NULL
                  AND to_regclass('hub.training_school_assessment_events') IS NULL
                  AND to_regprocedure('hub.training_school_assessment_at(uuid)') IS NULL
                  AND NOT EXISTS(SELECT 1 FROM pg_attribute
                    WHERE attrelid='hub.training_learner_units'::regclass AND attname='school_assessment_hours' AND NOT attisdropped)) AS "Value"
                """).SingleAsync(),"Assessment rollback retained prospective settings or timing pins.");
            foreach(var routine in assessmentRoutines)
                Check.True(!(await Definition(routine)).Contains("training_school_assessment_at",StringComparison.Ordinal),
                    "Assessment rollback retained a configured timing helper: "+routine);
            await ExecuteMigrationOperationsAsync(db,cadence,true);
            var calendarWorker=await Body();
            Check.True(!calendarWorker.Contains("school_next_hours",StringComparison.Ordinal)
                &&!(await Definition(learnerRead)).Contains("training_school_assignment_clock",StringComparison.Ordinal)
                &&!(await Definition(recovery)).Contains("training_school_assignment_clock",StringComparison.Ordinal)
                &&!(await Definition(reclassified)).Contains("school_next_hours",StringComparison.Ordinal)
                &&!(await Definition(passing)).Contains("school_practice_hours",StringComparison.Ordinal)
                &&!(await Definition(recommendation)).Contains("school_practice_hours",StringComparison.Ordinal),
                "Cadence rollback retained a configured assignment clock.");
            await ExecuteMigrationOperationsAsync(db,school,true);
            var exact=await Body();
            Check.True(!exact.Contains("training_school_release_permitted",StringComparison.Ordinal)
                &&!(await Definition(manual)).Contains("P1802",StringComparison.Ordinal),
                "School calendar rollback retained a release guard.");
            Check.True(await db.Database.SqlQueryRaw<bool>("""
                SELECT (to_regclass('hub.training_school_calendar') IS NULL
                  AND to_regprocedure('hub.training_school_release_permitted(text)') IS NULL) AS "Value"
                """).SingleAsync(),"School calendar rollback retained new schema.");
            await ExecuteMigrationOperationsAsync(db,Day7Migration,true);
            Check.True(await db.Database.SqlQueryRaw<bool>("""
                SELECT (to_regprocedure('hub.try_training_academy_auto_birth(text)') IS NULL
                  AND to_regprocedure('hub.training_academy_auto_birth_is_youth(date,date)') IS NULL) AS "Value"
                """).SingleAsync(),"Day 7 rollback retained private helper definitions.");
            Check.True(!(await Body()).Contains("training_academy_youth_cutoff_enabled",StringComparison.Ordinal),
                "Day 7 rollback did not restore old worker body.");
            await ExecuteMigrationOperationsAsync(db,Day7Migration,false);
            Check.Equal(exact,await Body(),"Reapplied exact Day 7 migration changed the worker function body.");
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT has_function_privilege({role},{signature},'EXECUTE') AS "Value"
                """).SingleAsync(),"Day 7 Down/Up changed the existing worker grant.");
            await ExecuteMigrationOperationsAsync(db,school,false);
            Check.Equal(calendarWorker,await Body(),"Reapplied school migration changed the pre-cadence worker body.");
            Check.Equal(finalManual,await Definition(manual),"Reapplied school migration changed the manual delivery body.");
            Check.True(await db.Database.SqlQueryRaw<bool>("""
                SELECT count(*)=8 AND bool_and(revision=0 AND mode='normal') AS "Value"
                  FROM hub.training_school_calendar
                """).SingleAsync(),"Reapplied school migration changed default calendar rules.");
            await ExecuteMigrationOperationsAsync(db,cadence,false);
            Check.Equal(preGroupWorker,await Body(),"Reapplied cadence changed the pre-group worker body.");
            Check.Equal(finalLearner,await Definition(learnerRead),"Reapplied cadence changed learner timing.");
            Check.Equal(finalRecovery,await Definition(recovery),"Reapplied cadence changed recovery timing.");
            Check.Equal(finalReclassified,await Definition(reclassified),"Reapplied cadence changed reclassification timing.");
            Check.Equal(finalPassing,await Definition(passing),"Reapplied cadence changed practice run timing.");
            Check.Equal(finalRecommendation,await Definition(recommendation),"Reapplied cadence changed recommendation timing.");
            Check.True(await db.Database.SqlQueryRaw<bool>("""
                SELECT count(*)=8 AND bool_and(revision=0 AND next_days=7 AND practice_hours=48) AS "Value" FROM hub.training_school_cadence
                """).SingleAsync(),"Reapplied cadence changed the default rules.");
            await ExecuteMigrationOperationsAsync(db,assessment,false);
            foreach(var routine in assessmentRoutines)
                Check.Equal(finalAssessmentBodies[routine],await Definition(routine),
                    "Reapplied assessment migration changed the final routine: "+routine);
            Check.True(await db.Database.SqlQueryRaw<bool>("""
                SELECT count(*)=8 AND bool_and(revision=0 AND quiz_hours=96 AND reason IS NULL AND changed_at IS NULL) AS "Value"
                  FROM hub.training_school_assessment
                """).SingleAsync(),"Reapplied assessment migration changed default rules.");
            await ExecuteMigrationOperationsAsync(db,history,false);
            await db.Database.ExecuteSqlRawAsync(PlayerXTimingRecovery.AllFacades());
            Check.Equal(finalHistory,await Definition(historyFacade),"Reapplied history migration changed the read facade.");
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT NOT has_function_privilege({role},{historyFacade},'EXECUTE')
                  AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                    coalesce(p.proacl,acldefault('f',p.proowner))) a
                    WHERE p.oid={historyFacade}::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE') AS "Value"
                """).SingleAsync(),"History reapplication granted worker or public execution.");
            await ExecuteMigrationOperationsAsync(db,groupCalendar,false);
            Check.Equal(prePlayerWorker,await Body(),"Reapplied group calendar changed the pre-player worker body.");
            Check.Equal(prePlayerGuard,await Definition(calendarGuard),"Reapplied group calendar changed the pre-player insertion guard.");
            Check.Equal(finalGroup,await Definition(groupFacade),"Reapplied group calendar changed the admin facade.");
            Check.Equal(finalGroupPredicate,await Definition(groupPredicate),"Reapplied group calendar changed its private predicate.");
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT NOT has_function_privilege({role},{groupFacade},'EXECUTE')
                  AND NOT has_function_privilege({role},{groupPredicate},'EXECUTE')
                  AND NOT EXISTS(SELECT 1 FROM hub.training_school_group_calendar)
                  AND NOT EXISTS(SELECT 1 FROM hub.training_school_group_calendar_events)
                  AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                    coalesce(p.proacl,acldefault('f',p.proowner))) a
                    WHERE p.oid IN ({groupFacade}::regprocedure,{groupPredicate}::regprocedure)
                      AND a.grantee=0 AND a.privilege_type='EXECUTE') AS "Value"
                """).SingleAsync(),"Group reapplication seeded decisions or granted worker/public access.");
            await ExecuteMigrationOperationsAsync(db,groupHistory,false);
            Check.Equal(finalGroupHistory,await Definition(groupHistoryFacade),"Reapplied group history changed the read facade.");
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT NOT has_function_privilege({role},{groupHistoryFacade},'EXECUTE')
                  AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                    coalesce(p.proacl,acldefault('f',p.proowner))) a
                    WHERE p.oid={groupHistoryFacade}::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE') AS "Value"
                """).SingleAsync(),"Group history reapplication granted worker or public execution.");
            await ExecuteMigrationOperationsAsync(db,playerTiming,false);
            Check.Equal(finalPlayerTiming,await Definition(playerTimingFacade),"Reapplied player timing changed the read facade.");
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT NOT has_function_privilege({role},{playerTimingFacade},'EXECUTE')
                  AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                    coalesce(p.proacl,acldefault('f',p.proowner))) a
                    WHERE p.oid={playerTimingFacade}::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE') AS "Value"
                """).SingleAsync(),"Player timing reapplication granted worker or public execution.");
            await ExecuteMigrationOperationsAsync(db,playerHistory,false);
            Check.Equal(finalPlayerHistory,await Definition(playerHistoryFacade),"Reapplied player unit history changed the read facade.");
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT NOT has_function_privilege({role},{playerHistoryFacade},'EXECUTE')
                  AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                    coalesce(p.proacl,acldefault('f',p.proowner))) a
                    WHERE p.oid={playerHistoryFacade}::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE') AS "Value"
                """).SingleAsync(),"Player unit history reapplication granted worker or public execution.");
            await ExecuteMigrationOperationsAsync(db,playerCalendar,false);
            Check.Equal(prePackWorker,await Body(),"Reapplied player calendar changed the pre-pack worker body.");
            Check.Equal(finalGuard,await Definition(calendarGuard),"Reapplied player calendar changed the final insertion guard.");
            Check.Equal(finalPlayerCalendar,await Definition(playerCalendarFacade),"Reapplied player calendar changed its admin facade.");
            Check.Equal(finalPlayerCalendarPredicate,await Definition(playerCalendarPredicate),"Reapplied player calendar changed its private predicate.");
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT NOT has_function_privilege({role},{playerCalendarFacade},'EXECUTE')
                  AND NOT has_function_privilege({role},{playerCalendarPredicate},'EXECUTE')
                  AND NOT EXISTS(SELECT 1 FROM hub.training_school_player_calendar)
                  AND NOT EXISTS(SELECT 1 FROM hub.training_school_player_calendar_events)
                  AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                    coalesce(p.proacl,acldefault('f',p.proowner))) a
                    WHERE p.oid IN ({playerCalendarFacade}::regprocedure,{playerCalendarPredicate}::regprocedure)
                      AND a.grantee=0 AND a.privilege_type='EXECUTE') AS "Value"
                """).SingleAsync(),"Player calendar reapplication seeded decisions or granted worker/public access.");
            await ExecuteMigrationOperationsAsync(db,playerCalendarHistory,false);
            Check.Equal(finalPlayerCalendarHistory,await Definition(playerCalendarHistoryFacade),
                "Reapplied personal-calendar history changed its read facade.");
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT NOT has_function_privilege({role},{playerCalendarHistoryFacade},'EXECUTE')
                  AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                    coalesce(p.proacl,acldefault('f',p.proowner))) a
                    WHERE p.oid={playerCalendarHistoryFacade}::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE') AS "Value"
                """).SingleAsync(),"Personal-calendar history reapplication granted worker or public execution.");
            Check.Equal(prePackWorker,await Body(),"Historical chain replay changed the pre-pack Academy worker.");
            Check.Equal(prePackFanWorker,await Definition(fanWorker),"Historical chain replay changed the pre-pack Fan worker.");
            await ExecuteMigrationOperationsAsync(db,packHold,false);
            Check.Equal(finalWorker,await Body(),"Reapplied prepared-pack hold changed the Academy worker body.");
            Check.Equal(finalFanWorker,await Definition(fanWorker),"Reapplied prepared-pack hold changed the Fan worker body.");
            Check.Equal(finalWorkerAcl,await WorkerAcl(signature),"Prepared-pack reapplication changed Academy worker privileges.");
            Check.Equal(finalFanWorkerAcl,await WorkerAcl(fanWorker),"Prepared-pack reapplication changed Fan worker privileges.");
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT NOT has_table_privilege({role},'hub.training_unit_delivery_shapes','SELECT,INSERT,UPDATE,DELETE')
                  AND NOT has_any_column_privilege({role},'hub.training_unit_delivery_shapes','SELECT,INSERT,UPDATE,REFERENCES')
                  AND NOT has_function_privilege({role},{fanWorker},'EXECUTE') AS "Value"
                """).SingleAsync(),"Prepared-pack reapplication granted additional worker authority.");
        }
        finally { await transaction.RollbackToSavepointAsync("school_day7_chain"); }
        Check.Equal(finalPlayerCalendarHistory,await Definition(playerCalendarHistoryFacade),
            "Recovery rehearsal failed to preserve installed personal-calendar history.");
        Check.Equal(finalPlayerCalendarHistoryAcl,await PlayerCalendarHistoryAcl(),
            "Recovery rehearsal changed installed personal-calendar history privileges.");
        Check.Equal(finalPlayerCalendar,await Definition(playerCalendarFacade),"Recovery rehearsal failed to preserve installed player calendar facade.");
        Check.Equal(finalPlayerCalendarPredicate,await Definition(playerCalendarPredicate),"Recovery rehearsal failed to preserve the player predicate.");
        Check.Equal(finalPlayerCalendarAcl,await PlayerCalendarAcl(),"Recovery rehearsal changed installed player calendar privileges.");
        Check.Equal(finalPlayerHistory,await Definition(playerHistoryFacade),"Recovery rehearsal failed to preserve installed player unit history reader.");
        Check.Equal(finalPlayerHistoryAcl,await PlayerHistoryAcl(),"Recovery rehearsal changed installed player unit history privileges.");
        Check.Equal(finalPlayerTiming,await Definition(playerTimingFacade),"Recovery rehearsal failed to preserve installed player timing reader.");
        Check.Equal(finalPlayerTimingAcl,await PlayerTimingAcl(),"Recovery rehearsal changed installed player timing privileges.");
        Check.Equal(finalWorker,await Body(),"Recovery rehearsal failed to preserve the installed worker.");
        Check.Equal(finalFanWorker,await Definition(fanWorker),"Recovery rehearsal failed to preserve the installed Fan worker.");
        Check.Equal(finalWorkerAcl,await WorkerAcl(signature),"Recovery rehearsal changed installed Academy worker privileges.");
        Check.Equal(finalFanWorkerAcl,await WorkerAcl(fanWorker),"Recovery rehearsal changed installed Fan worker privileges.");
        Check.Equal(finalManual,await Definition(manual),"Recovery rehearsal failed to preserve manual delivery.");
        Check.Equal(finalPassing,await Definition(passing),"Recovery rehearsal failed to preserve practice run timing.");
        Check.Equal(finalRecommendation,await Definition(recommendation),"Recovery rehearsal failed to preserve recommendation timing.");
        Check.Equal(finalAcl,await CalendarAcl(),"Recovery rehearsal changed the installed calendar privileges.");
        Check.Equal(finalAssessmentAcl,await AssessmentAcl(),"Recovery rehearsal changed installed assessment privileges.");
        Check.Equal(finalHistory,await Definition(historyFacade),"Recovery rehearsal failed to preserve installed history reader.");
        Check.Equal(finalHistoryAcl,await HistoryAcl(),"Recovery rehearsal changed installed history privileges.");
        Check.Equal(finalGroup,await Definition(groupFacade),"Recovery rehearsal failed to preserve the installed group facade.");
        Check.Equal(finalGroupPredicate,await Definition(groupPredicate),"Recovery rehearsal failed to preserve the group predicate.");
        Check.Equal(finalGuard,await Definition(calendarGuard),"Recovery rehearsal failed to preserve the insertion guard.");
        Check.Equal(finalGroupAcl,await GroupAcl(),"Recovery rehearsal changed installed group-calendar privileges.");
        Check.Equal(finalGroupHistory,await Definition(groupHistoryFacade),"Recovery rehearsal failed to preserve the group history reader.");
        Check.Equal(finalGroupHistoryAcl,await GroupHistoryAcl(),"Recovery rehearsal changed installed group-history privileges.");
        foreach(var routine in assessmentRoutines)
            Check.Equal(finalAssessmentBodies[routine],await Definition(routine),
                "Recovery rehearsal failed to preserve installed assessment timing: "+routine);
    }

    internal static async Task VerifySchoolAssessmentDownBlockedAsync(LefteriaDbContext db,Guid owner)
    {
        var transaction=db.Database.CurrentTransaction??throw new InvalidOperationException("Disposable migration transaction required.");
        await transaction.CreateSavepointAsync("school_assessment_history_guard");
        try
        {
            // Use this tracked fixture's real scoped admin facade. A saved
            // decision must prevent removal even before a learner receives it.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT hub.admin_training_school_assessment(
                  (SELECT token_digest FROM identity.admin_sessions WHERE admin_account_id={owner}
                    AND revoked_at IS NULL AND expires_at>clock_timestamp() ORDER BY created_at DESC LIMIT 1),
                  'save','all',0,120,'Synthetic assessment recovery proof',{Guid.NewGuid()})
                """);
            try
            {
                await ExecuteMigrationOperationsAsync(db,"TrainingSchoolAssessmentTiming",true);
                throw new InvalidOperationException("Saved assessment decision history was discarded by rollback.");
            }
            catch(PostgresException e) when(e.SqlState=="P0001"&&e.MessageText=="training_school_assessment_history_requires_forward_recovery") { }
        }
        finally { await transaction.RollbackToSavepointAsync("school_assessment_history_guard"); }
    }
}
