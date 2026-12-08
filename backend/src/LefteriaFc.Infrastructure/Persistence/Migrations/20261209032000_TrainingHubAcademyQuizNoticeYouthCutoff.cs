using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209032000_TrainingHubAcademyQuizNoticeYouthCutoff")]
public sealed class TrainingHubAcademyQuizNoticeYouthCutoff : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- The private worker can only prepare pending Academy Day 4 markers.
      -- Bound waits in the existing editorial fingerprint routine too.
      CREATE FUNCTION hub.prepare_training_academy_youth_quiz_notices(_limit integer)
      RETURNS integer LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp SET lock_timeout='25ms' AS $guarded$
      DECLARE q record;v_count integer:=0;v_now timestamptz;v_check_today date;
        v_birth date;v_ready boolean;
      BEGIN
        IF current_setting('transaction_isolation')<>'read committed' THEN RETURN 0; END IF;
        v_check_today:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        FOR q IN
          SELECT n.assignment_id,n.learner_id,n.unit_number,a.attempt,a.released_at,c.completed_at,
            v.id AS version_id,v.policy_version,v.age_band,v.position,v.locale,v.lesson_content_id,
            l.academy_player_id
          FROM hub.training_quiz_notice_queue n
            JOIN hub.training_learners l ON l.id=n.learner_id AND l.kind='academy_player'
              AND l.organization_id='lefteria_fc_academy'
            JOIN club.players p ON p.id=l.academy_player_id AND p.organization_id=l.organization_id
              AND p.team_type='Academy' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
            JOIN hub.training_learner_units a ON a.id=n.assignment_id AND a.unit_version_id=n.unit_version_id
              AND a.learner_id=n.learner_id AND a.unit_number=n.unit_number
            JOIN hub.training_unit_lesson_completions c ON c.assignment_id=a.id AND c.unit_version_id=a.unit_version_id
            JOIN hub.training_unit_versions v ON v.id=a.unit_version_id
          WHERE n.ready_at IS NULL AND n.next_check_at<=clock_timestamp()
            AND NOT EXISTS(SELECT 1 FROM hub.training_quiz_notice_queue prior
              WHERE prior.learner_id=l.id AND prior.unit_number=a.unit_number AND prior.surfaced_at IS NOT NULL)
            AND NOT EXISTS(SELECT 1 FROM hub.training_learner_units newer WHERE newer.learner_id=l.id
              AND (newer.unit_number,newer.attempt)>(a.unit_number,a.attempt))
            AND NOT EXISTS(SELECT 1 FROM hub.training_unit_assessments g WHERE g.assignment_id=a.id)
            -- An advisory-only, read-only prefilter keeps permanently aged
            -- out due rows from occupying every capped batch. Never rely on
            -- this snapshot for authority or mutate the rows that it skips.
            AND EXISTS (
              SELECT 1 FROM (SELECT coalesce(
                (SELECT x.birth_date_override FROM club.academy_player_private_profiles x
                  WHERE x.player_id=l.academy_player_id AND x.organization_id='lefteria_fc_academy'),
                (SELECT min(r.applicant_birth_date) FROM academy_intake.registration_placements z
                  JOIN academy_intake.registrations r ON r.id=z.registration_id
                    AND r.organization_id=z.organization_id AND r.onboarded_player_id=z.player_id AND r.status='approved'
                  WHERE z.player_id=l.academy_player_id AND z.organization_id='lefteria_fc_academy' HAVING count(*)=1)
              ) AS dob) hint WHERE hub.training_academy_auto_birth_is_youth(hint.dob,v_check_today)
            )
          ORDER BY n.next_check_at,n.assignment_id LIMIT _limit FOR UPDATE OF n SKIP LOCKED
        LOOP
          BEGIN
            IF NOT pg_try_advisory_xact_lock(hashtextextended('training-learner-unit:'||q.learner_id::text,0))
              THEN CONTINUE; END IF;
            IF NOT pg_try_advisory_xact_lock(hashtextextended('training-unit:'||q.policy_version||':'||q.age_band||':'||
              q.locale||':'||q.position||':'||q.unit_number,0)) THEN CONTINUE; END IF;

            -- #884's correction key and tuple locks are nonblocking. Acquire
            -- them before the full canonical roster/territory/age-band check.
            v_birth:=hub.try_training_academy_auto_birth(q.academy_player_id);
            IF NOT hub.training_academy_auto_birth_is_youth(v_birth,(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date)
              THEN CONTINUE; END IF;
            IF hub.training_auto_academy_authority(q.academy_player_id,q.policy_version,q.age_band,q.position) IS NULL
              THEN CONTINUE; END IF;

            IF EXISTS(SELECT 1 FROM hub.training_learner_units newer WHERE newer.learner_id=q.learner_id
                AND (newer.unit_number,newer.attempt)>(q.unit_number,q.attempt))
              OR EXISTS(SELECT 1 FROM hub.training_unit_assessments g WHERE g.assignment_id=q.assignment_id)
              OR EXISTS(SELECT 1 FROM hub.training_quiz_notice_queue prior WHERE prior.learner_id=q.learner_id
                AND prior.unit_number=q.unit_number AND prior.surfaced_at IS NOT NULL)
            THEN CONTINUE; END IF;
            PERFORM 1 FROM hub.content WHERE id=q.lesson_content_id AND organization_id='lefteria_fc_academy' FOR SHARE NOWAIT;
            v_ready:=FOUND AND hub.current_training_unit_version(q.policy_version,q.age_band,q.locale,q.position,q.unit_number)
               IS NOT DISTINCT FROM q.version_id;
            v_now:=clock_timestamp();
            IF NOT hub.training_academy_auto_birth_is_youth(v_birth,(v_now AT TIME ZONE 'Asia/Nicosia')::date)
              THEN CONTINUE; END IF;
            v_ready:=v_ready AND v_now>=greatest(q.released_at+interval '96 hours',q.completed_at);
            IF v_ready THEN
              UPDATE hub.training_quiz_notice_queue SET ready_at=v_now WHERE assignment_id=q.assignment_id;
            ELSE
              UPDATE hub.training_quiz_notice_queue SET next_check_at=v_now+interval '15 minutes'
                WHERE assignment_id=q.assignment_id;
            END IF;
            -- If the cutoff crossed during a write, roll back this row's
            -- tentative readiness or reschedule and do not count it.
            IF NOT hub.training_academy_auto_birth_is_youth(v_birth,(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date)
              THEN RAISE SQLSTATE 'P1832'; END IF;
            IF v_ready THEN v_count:=v_count+1; END IF;
          EXCEPTION WHEN lock_not_available OR SQLSTATE 'P1832' THEN CONTINUE;
          END;
        END LOOP;
        RETURN v_count;
      END $guarded$;
      REVOKE ALL ON FUNCTION hub.prepare_training_academy_youth_quiz_notices(integer) FROM PUBLIC;

      CREATE OR REPLACE FUNCTION hub.process_due_training_academy_quiz_notices(_limit integer)
      RETURNS integer LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp
      AS $academy$
      BEGIN
        IF _limit IS NULL OR _limit NOT BETWEEN 1 AND 50
          THEN RAISE EXCEPTION 'training_notice_batch_invalid' USING ERRCODE='22023'; END IF;
        IF NOT hub.training_quiz_notice_gate() THEN RETURN 0; END IF;
        IF NOT hub.training_academy_youth_cutoff_enabled() THEN
          RETURN hub.prepare_training_quiz_notices('academy_player',_limit); END IF;
        RETURN hub.prepare_training_academy_youth_quiz_notices(_limit);
      END $academy$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
      DO $protect$ BEGIN
        IF EXISTS (SELECT 1 FROM hub.training_delivery_release WHERE academy_youth_cutoff_enabled)
          THEN RAISE EXCEPTION 'training_academy_quiz_notice_cutoff_disable_before_rollback'; END IF;
      END $protect$;
      CREATE OR REPLACE FUNCTION hub.process_due_training_academy_quiz_notices(_limit integer)
      RETURNS integer LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp
      AS $academy$ SELECT hub.prepare_training_quiz_notices('academy_player',_limit) $academy$;
      DROP FUNCTION hub.prepare_training_academy_youth_quiz_notices(integer);
      """);
}
