using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209014500_TrainingHubAcademyDay7YouthCutoff")]
public sealed class TrainingHubAcademyDay7YouthCutoff : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
      CREATE FUNCTION hub.training_academy_auto_birth_is_youth(_birth date,_today date)
      RETURNS boolean LANGUAGE sql IMMUTABLE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $age$
        SELECT CASE WHEN _birth IS NULL OR NOT isfinite(_birth) OR _birth>_today
            OR _birth<(_today-interval '19 years')::date THEN false
          ELSE coalesce(extract(year FROM age(_today::timestamp,_birth::timestamp)) BETWEEN 6 AND 17,false) END
      $age$;
      CREATE FUNCTION hub.try_training_academy_auto_birth(_player text)
      RETURNS date LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $dob$
      DECLARE v_birth date;
      BEGIN
        IF _player IS NULL OR _player='' OR current_setting('transaction_isolation')<>'read committed'
          OR NOT pg_try_advisory_xact_lock_shared(hub.training_academy_dob_key(_player))
          THEN RETURN NULL; END IF;
        SELECT x.birth_date_override INTO v_birth
          FROM club.academy_player_private_profiles x
          WHERE x.player_id=_player AND x.organization_id='lefteria_fc_academy' FOR SHARE NOWAIT;
        IF v_birth IS NULL THEN
          SELECT r.applicant_birth_date INTO STRICT v_birth
            FROM academy_intake.registration_placements z
            JOIN academy_intake.registrations r ON r.id=z.registration_id
              AND r.organization_id=z.organization_id AND r.onboarded_player_id=z.player_id AND r.status='approved'
            WHERE z.player_id=_player AND z.organization_id='lefteria_fc_academy'
            FOR SHARE OF z,r NOWAIT;
        END IF;
        RETURN v_birth;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN RETURN NULL;
      END $dob$;
      REVOKE ALL ON FUNCTION hub.training_academy_auto_birth_is_youth(date,date),
        hub.try_training_academy_auto_birth(text) FROM PUBLIC;
    """);
        migrationBuilder.Sql(WorkerWithCutoff);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
          DO $protect$ BEGIN
            IF EXISTS (SELECT 1 FROM hub.training_delivery_release WHERE academy_youth_cutoff_enabled)
              THEN RAISE EXCEPTION 'training_academy_day7_cutoff_disable_before_rollback';
            END IF;
          END $protect$;
          """);
        migrationBuilder.Sql(OriginalWorker);
        migrationBuilder.Sql("""
          DROP FUNCTION hub.try_training_academy_auto_birth(text);
          DROP FUNCTION hub.training_academy_auto_birth_is_youth(date,date);
          """);
    }

    // Both bodies are pinned migration SQL. Replacing the existing function
    // preserves its exact identity, restricted worker ACL and dependencies.
    private const string WorkerWithCutoff = """
      CREATE OR REPLACE FUNCTION hub.process_due_training_academy_auto_release(_limit integer)
      RETURNS integer LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $worker$
      DECLARE q record;v_count integer:=0;v_now timestamptz;v_id uuid;v_clock jsonb;v_lesson timestamptz;v_grade timestamptz;
        v_cutoff boolean;v_scan_today date;v_birth date;v_issued boolean;
        v_previous hub.training_learner_units%ROWTYPE;v_unit hub.training_unit_versions%ROWTYPE;v_next hub.training_unit_versions%ROWTYPE;
      BEGIN
        IF _limit IS NULL OR _limit NOT BETWEEN 1 AND 50
          THEN RAISE EXCEPTION 'training_auto_release_batch_invalid' USING ERRCODE='22023'; END IF;
        IF NOT hub.training_academy_auto_release_gate() THEN RETURN 0; END IF;
        v_cutoff:=hub.training_academy_youth_cutoff_enabled();
        IF v_cutoff AND current_setting('transaction_isolation')<>'read committed' THEN RETURN 0; END IF;
        v_scan_today:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        FOR q IN
          SELECT p.learner_id,p.identity_id,l.academy_player_id
          FROM hub.training_academy_auto_release p JOIN hub.training_learners l ON l.id=p.learner_id
          WHERE p.enabled AND p.next_check_at<=clock_timestamp()
            AND l.organization_id='lefteria_fc_academy' AND l.kind='academy_player'
          -- Read-only prefilter, not authority. Leave aged-out preferences
          -- intact without letting their due rows fill every bounded batch.
            AND CASE WHEN NOT v_cutoff THEN true ELSE EXISTS (
              SELECT 1 FROM (SELECT coalesce(
                (SELECT x.birth_date_override FROM club.academy_player_private_profiles x
                  WHERE x.player_id=l.academy_player_id AND x.organization_id='lefteria_fc_academy'),
                (SELECT min(r.applicant_birth_date) FROM academy_intake.registration_placements z
                  JOIN academy_intake.registrations r ON r.id=z.registration_id
                    AND r.organization_id=z.organization_id AND r.onboarded_player_id=z.player_id AND r.status='approved'
                  WHERE z.player_id=l.academy_player_id AND z.organization_id='lefteria_fc_academy'
                  HAVING count(*)=1)) AS birth) estimate
              WHERE hub.training_academy_auto_birth_is_youth(estimate.birth,v_scan_today)
            ) END
          ORDER BY p.next_check_at,p.learner_id LIMIT _limit FOR UPDATE OF p SKIP LOCKED
        LOOP
          BEGIN
            -- Skip conflicting readers and writes rather than reorder waits.
            -- Manual advancement and worker issuance serialize on the same learner lock.
            IF NOT pg_try_advisory_xact_lock(hashtextextended('training-learner-unit:'||q.learner_id::text,0))
              THEN CONTINUE; END IF;
            IF NOT pg_try_advisory_xact_lock(hashtextextended('training-academy-legacy-source:'||q.identity_id::text,0))
              THEN CONTINUE; END IF;
            IF v_cutoff THEN
              -- Never wait for the DOB key while holding queue/learner/legacy
              -- locks. All DOB/approved placement tuple reads are NOWAIT.
              v_birth:=hub.try_training_academy_auto_birth(q.academy_player_id);
              v_now:=clock_timestamp();
              IF NOT hub.training_academy_auto_birth_is_youth(v_birth,(v_now AT TIME ZONE 'Asia/Nicosia')::date)
                THEN CONTINUE; END IF;
            ELSE
              v_now:=clock_timestamp();
            END IF;
            UPDATE hub.training_academy_auto_release SET next_check_at=v_now+interval '15 minutes'
              WHERE learner_id=q.learner_id;
            v_issued:=false;
            <<decision>>
            BEGIN
              SELECT * INTO v_previous FROM hub.training_learner_units WHERE learner_id=q.learner_id
                ORDER BY unit_number DESC,attempt DESC LIMIT 1;
              IF NOT FOUND OR v_previous.unit_number>=520 THEN EXIT decision; END IF;
              PERFORM 1 FROM hub.training_enrollments e WHERE e.learner_id=q.learner_id FOR SHARE NOWAIT;
              IF NOT FOUND THEN EXIT decision; END IF;
              SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=v_previous.unit_version_id;
              v_now:=clock_timestamp();
              IF v_now<v_previous.released_at+interval '168 hours' THEN
                IF v_cutoff AND NOT hub.training_academy_auto_birth_is_youth(v_birth,(v_now AT TIME ZONE 'Asia/Nicosia')::date)
                  THEN RAISE SQLSTATE 'P1801'; END IF;
                UPDATE hub.training_academy_auto_release SET next_check_at=v_previous.released_at+interval '168 hours'
                  WHERE learner_id=q.learner_id;
                EXIT decision;
              END IF;
              SELECT c.completed_at,g.submitted_at INTO v_lesson,v_grade
                FROM hub.training_unit_lesson_completions c JOIN hub.training_unit_assessments g USING (assignment_id,unit_version_id)
                WHERE c.assignment_id=v_previous.id AND c.unit_version_id=v_unit.id;
              IF NOT FOUND THEN EXIT decision; END IF;
              v_clock:=hub.training_unit_clock(v_previous.released_at,v_lesson,v_grade,v_now);
              IF (v_clock->>'next_ready')::boolean IS DISTINCT FROM true
                THEN EXIT decision; END IF;
              IF hub.training_auto_academy_authority(q.academy_player_id,v_unit.policy_version,v_unit.age_band,
                  v_unit.position) IS DISTINCT FROM q.identity_id
                OR NOT hub.training_academy_auto_legacy_clear(q.learner_id,q.identity_id)
                THEN EXIT decision; END IF;
              IF NOT pg_try_advisory_xact_lock(hashtextextended('training-unit:'||v_unit.policy_version||':'||v_unit.age_band||
                  ':'||v_unit.locale||':'||v_unit.position||':'||v_unit.unit_number,0))
                THEN EXIT decision; END IF;
              PERFORM 1 FROM hub.content WHERE id=v_unit.lesson_content_id FOR SHARE NOWAIT;
              IF hub.current_training_unit_version(v_unit.policy_version,v_unit.age_band,v_unit.locale,v_unit.position,
                   v_unit.unit_number) IS DISTINCT FROM v_unit.id THEN EXIT decision; END IF;
              IF NOT pg_try_advisory_xact_lock(hashtextextended('training-unit:'||v_unit.policy_version||':'||v_unit.age_band||
                  ':'||v_unit.locale||':'||v_unit.position||':'||(v_unit.unit_number+1),0))
                THEN EXIT decision; END IF;
              v_id:=hub.current_training_unit_version(v_unit.policy_version,v_unit.age_band,v_unit.locale,v_unit.position,v_unit.unit_number+1);
              IF v_id IS NULL THEN EXIT decision; END IF;
              SELECT * INTO STRICT v_next FROM hub.training_unit_versions WHERE id=v_id;
              PERFORM 1 FROM hub.content WHERE id=v_next.lesson_content_id FOR SHARE NOWAIT;
              IF hub.current_training_unit_version(v_unit.policy_version,v_unit.age_band,v_unit.locale,v_unit.position,
                  v_unit.unit_number+1) IS DISTINCT FROM v_id THEN EXIT decision; END IF;

              -- Check authority including current clock-based expiry at commit.
              IF hub.training_auto_academy_authority(q.academy_player_id,v_unit.policy_version,v_unit.age_band,
                  v_unit.position) IS DISTINCT FROM q.identity_id THEN EXIT decision; END IF;
              v_now:=clock_timestamp();
              IF v_cutoff AND NOT hub.training_academy_auto_birth_is_youth(v_birth,(v_now AT TIME ZONE 'Asia/Nicosia')::date)
                THEN RAISE SQLSTATE 'P1801'; END IF;
              INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
                VALUES(q.learner_id,v_id,v_unit.unit_number+1,v_now);
              UPDATE hub.training_academy_auto_release SET next_check_at=v_now+interval '168 hours'
                WHERE learner_id=q.learner_id;
              v_issued:=true;
            END decision;

            -- No normal row exit bypasses this fresh-clock check after the
            -- first reschedule. The enclosing exception block rolls back
            -- all mutations if this row crosses the cutoff while processing.
            IF v_cutoff AND NOT hub.training_academy_auto_birth_is_youth(v_birth,(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date)
              THEN RAISE SQLSTATE 'P1801'; END IF;
            IF v_issued THEN v_count:=v_count+1; END IF;
          EXCEPTION WHEN lock_not_available OR SQLSTATE 'P1801' THEN
            CONTINUE;
          END;
        END LOOP;
        RETURN v_count;
      END $worker$;
    """;

    private const string OriginalWorker = """
      CREATE OR REPLACE FUNCTION hub.process_due_training_academy_auto_release(_limit integer)
      RETURNS integer LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $worker$
      DECLARE q record;v_count integer:=0;v_now timestamptz;v_id uuid;v_clock jsonb;v_lesson timestamptz;v_grade timestamptz;
        v_previous hub.training_learner_units%ROWTYPE;v_unit hub.training_unit_versions%ROWTYPE;v_next hub.training_unit_versions%ROWTYPE;
      BEGIN
        IF _limit IS NULL OR _limit NOT BETWEEN 1 AND 50
          THEN RAISE EXCEPTION 'training_auto_release_batch_invalid' USING ERRCODE='22023'; END IF;
        IF NOT hub.training_academy_auto_release_gate() THEN RETURN 0; END IF;
        FOR q IN
          SELECT p.learner_id,p.identity_id,l.academy_player_id
          FROM hub.training_academy_auto_release p JOIN hub.training_learners l ON l.id=p.learner_id
          WHERE p.enabled AND p.next_check_at<=clock_timestamp()
            AND l.organization_id='lefteria_fc_academy' AND l.kind='academy_player'
          ORDER BY p.next_check_at,p.learner_id LIMIT _limit FOR UPDATE OF p SKIP LOCKED
        LOOP
          BEGIN
            -- Skip conflicting readers and writes rather than reorder waits.
            -- Manual advancement and worker issuance serialize on the same learner lock.
            IF NOT pg_try_advisory_xact_lock(hashtextextended('training-learner-unit:'||q.learner_id::text,0))
              THEN CONTINUE; END IF;
            IF NOT pg_try_advisory_xact_lock(hashtextextended('training-academy-legacy-source:'||q.identity_id::text,0))
              THEN CONTINUE; END IF;
            UPDATE hub.training_academy_auto_release SET next_check_at=clock_timestamp()+interval '15 minutes'
              WHERE learner_id=q.learner_id;
            SELECT * INTO v_previous FROM hub.training_learner_units WHERE learner_id=q.learner_id
              ORDER BY unit_number DESC,attempt DESC LIMIT 1;
            IF NOT FOUND OR v_previous.unit_number>=520 THEN CONTINUE; END IF;
            PERFORM 1 FROM hub.training_enrollments e WHERE e.learner_id=q.learner_id FOR SHARE NOWAIT;
            IF NOT FOUND THEN CONTINUE; END IF;
            SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=v_previous.unit_version_id;
            v_now:=clock_timestamp();
            IF v_now<v_previous.released_at+interval '168 hours' THEN
              UPDATE hub.training_academy_auto_release SET next_check_at=v_previous.released_at+interval '168 hours'
                WHERE learner_id=q.learner_id;
              CONTINUE;
            END IF;
            SELECT c.completed_at,g.submitted_at INTO v_lesson,v_grade
              FROM hub.training_unit_lesson_completions c JOIN hub.training_unit_assessments g USING (assignment_id,unit_version_id)
              WHERE c.assignment_id=v_previous.id AND c.unit_version_id=v_unit.id;
            IF NOT FOUND THEN CONTINUE; END IF;
            v_clock:=hub.training_unit_clock(v_previous.released_at,v_lesson,v_grade,v_now);
            IF (v_clock->>'next_ready')::boolean IS DISTINCT FROM true
              THEN CONTINUE; END IF;
            IF hub.training_auto_academy_authority(q.academy_player_id,v_unit.policy_version,v_unit.age_band,
                v_unit.position) IS DISTINCT FROM q.identity_id
              OR NOT hub.training_academy_auto_legacy_clear(q.learner_id,q.identity_id)
              THEN CONTINUE; END IF;
            IF NOT pg_try_advisory_xact_lock(hashtextextended('training-unit:'||v_unit.policy_version||':'||v_unit.age_band||
                ':'||v_unit.locale||':'||v_unit.position||':'||v_unit.unit_number,0))
              THEN CONTINUE; END IF;
            PERFORM 1 FROM hub.content WHERE id=v_unit.lesson_content_id FOR SHARE NOWAIT;
            IF hub.current_training_unit_version(v_unit.policy_version,v_unit.age_band,v_unit.locale,v_unit.position,
                 v_unit.unit_number) IS DISTINCT FROM v_unit.id THEN CONTINUE; END IF;
            IF NOT pg_try_advisory_xact_lock(hashtextextended('training-unit:'||v_unit.policy_version||':'||v_unit.age_band||
                ':'||v_unit.locale||':'||v_unit.position||':'||(v_unit.unit_number+1),0))
              THEN CONTINUE; END IF;
            v_id:=hub.current_training_unit_version(v_unit.policy_version,v_unit.age_band,v_unit.locale,v_unit.position,v_unit.unit_number+1);
            IF v_id IS NULL THEN CONTINUE; END IF;
            SELECT * INTO STRICT v_next FROM hub.training_unit_versions WHERE id=v_id;
            PERFORM 1 FROM hub.content WHERE id=v_next.lesson_content_id FOR SHARE NOWAIT;
            IF hub.current_training_unit_version(v_unit.policy_version,v_unit.age_band,v_unit.locale,v_unit.position,
                v_unit.unit_number+1) IS DISTINCT FROM v_id THEN CONTINUE; END IF;

            -- Check authority including current clock-based expiry at commit.
            IF hub.training_auto_academy_authority(q.academy_player_id,v_unit.policy_version,v_unit.age_band,
                v_unit.position) IS DISTINCT FROM q.identity_id THEN CONTINUE; END IF;
            v_now:=clock_timestamp();
            INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
              VALUES(q.learner_id,v_id,v_unit.unit_number+1,v_now);
            UPDATE hub.training_academy_auto_release SET next_check_at=v_now+interval '168 hours'
              WHERE learner_id=q.learner_id;
            v_count:=v_count+1;
          EXCEPTION WHEN lock_not_available THEN
            CONTINUE;
          END;
        END LOOP;
        RETURN v_count;
      END $worker$;
    """;
}
