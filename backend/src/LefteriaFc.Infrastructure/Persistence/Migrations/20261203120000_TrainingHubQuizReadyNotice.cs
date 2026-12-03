using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203120000_TrainingHubQuizReadyNotice")]
public sealed class TrainingHubQuizReadyNotice : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      ALTER TABLE hub.training_delivery_release ADD COLUMN quiz_notices_enabled boolean NOT NULL DEFAULT false;
      CREATE TABLE hub.training_quiz_notice_queue (
        assignment_id uuid PRIMARY KEY REFERENCES hub.training_unit_lesson_completions(assignment_id) ON DELETE RESTRICT,
        unit_version_id uuid NOT NULL,
        learner_id uuid NOT NULL REFERENCES hub.training_learners(id) ON DELETE RESTRICT,
        unit_number integer NOT NULL CHECK(unit_number BETWEEN 1 AND 520),
        next_check_at timestamptz NOT NULL CHECK(isfinite(next_check_at)),
        ready_at timestamptz CHECK(isfinite(ready_at)),
        surfaced_at timestamptz CHECK(surfaced_at IS NULL OR (isfinite(surfaced_at) AND ready_at IS NOT NULL AND surfaced_at>=ready_at)),
        FOREIGN KEY(assignment_id,unit_version_id)
          REFERENCES hub.training_learner_units(id,unit_version_id) ON DELETE RESTRICT
      );
      CREATE INDEX training_quiz_notice_due ON hub.training_quiz_notice_queue(next_check_at,assignment_id)
        WHERE ready_at IS NULL;
      CREATE UNIQUE INDEX training_quiz_notice_once_per_week ON hub.training_quiz_notice_queue(learner_id,unit_number)
        WHERE surfaced_at IS NOT NULL;
      ALTER TABLE hub.training_quiz_notice_queue ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_quiz_notice_queue FROM PUBLIC;

      CREATE FUNCTION hub.training_quiz_notice_gate()
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $gate$
      BEGIN
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
            AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.quiz_notices_enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        RETURN FOUND;
      END $gate$;

      -- Completion is written only after the learner, exact lesson, and
      -- private delivery authority have all been rechecked. This queues no
      -- recipient details or provider payload, only a clock candidate.
      CREATE FUNCTION hub.training_queue_quiz_notice()
      RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $queue$
      BEGIN
        IF hub.training_quiz_notice_gate() THEN
          INSERT INTO hub.training_quiz_notice_queue(assignment_id,unit_version_id,learner_id,unit_number,next_check_at)
            SELECT a.id,a.unit_version_id,a.learner_id,a.unit_number,
              greatest(a.released_at+interval '96 hours',NEW.completed_at)
            FROM hub.training_learner_units a
              WHERE a.id=NEW.assignment_id AND a.unit_version_id=NEW.unit_version_id
            ON CONFLICT(assignment_id) DO NOTHING;
        END IF;
        RETURN NEW;
      END $queue$;
      CREATE TRIGGER training_quiz_notice_on_completion AFTER INSERT ON hub.training_unit_lesson_completions
        FOR EACH ROW EXECUTE FUNCTION hub.training_queue_quiz_notice();

      -- A role worker can only prepare an invisible readiness marker. It
      -- has no credentials with which to read or deliver a learner's notice.
      -- The actual in-app delivery uses the fresh session-authorized facade.
      CREATE FUNCTION hub.prepare_training_quiz_notices(_kind text,_limit integer)
      RETURNS integer LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $prepare$
      DECLARE q record;v_count integer:=0;v_now timestamptz;
      BEGIN
        IF _kind NOT IN ('academy_player','fan_player') OR _kind IS NULL OR _limit IS NULL OR _limit NOT BETWEEN 1 AND 50
          THEN RAISE EXCEPTION 'training_notice_batch_invalid' USING ERRCODE='22023'; END IF;
        IF NOT hub.training_quiz_notice_gate() THEN RETURN 0; END IF;
        FOR q IN
          SELECT n.assignment_id,n.learner_id,n.unit_number,a.attempt,a.released_at,c.completed_at,
            v.id AS version_id,v.policy_version,v.age_band,v.position,v.locale,v.lesson_content_id
          FROM hub.training_quiz_notice_queue n
            JOIN hub.training_learners l ON l.id=n.learner_id AND l.kind=_kind
              AND l.organization_id='lefteria_fc_academy'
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
          ORDER BY n.next_check_at,n.assignment_id LIMIT _limit FOR UPDATE OF n SKIP LOCKED
        LOOP
          -- A completion/assessment and a worker never wait on each other.
          IF NOT pg_try_advisory_xact_lock(hashtextextended('training-learner-unit:'||q.learner_id::text,0))
            THEN CONTINUE; END IF;
          IF NOT pg_try_advisory_xact_lock(hashtextextended('training-unit:'||q.policy_version||':'||q.age_band||':'||
            q.locale||':'||q.position||':'||q.unit_number,0)) THEN CONTINUE; END IF;
          v_now:=clock_timestamp();
          IF EXISTS(SELECT 1 FROM hub.training_learner_units newer WHERE newer.learner_id=q.learner_id
              AND (newer.unit_number,newer.attempt)>(q.unit_number,q.attempt))
            OR EXISTS(SELECT 1 FROM hub.training_unit_assessments g WHERE g.assignment_id=q.assignment_id)
            OR EXISTS(SELECT 1 FROM hub.training_quiz_notice_queue prior WHERE prior.learner_id=q.learner_id
              AND prior.unit_number=q.unit_number AND prior.surfaced_at IS NOT NULL)
          THEN CONTINUE; END IF;
          IF v_now<greatest(q.released_at+interval '96 hours',q.completed_at)
            OR hub.current_training_unit_version(q.policy_version,q.age_band,q.locale,q.position,q.unit_number)
               IS DISTINCT FROM q.version_id
          THEN
            UPDATE hub.training_quiz_notice_queue SET next_check_at=v_now+interval '15 minutes'
              WHERE assignment_id=q.assignment_id;
            CONTINUE;
          END IF;
          UPDATE hub.training_quiz_notice_queue SET ready_at=v_now WHERE assignment_id=q.assignment_id;
          v_count:=v_count+1;
        END LOOP;
        RETURN v_count;
      END $prepare$;

      CREATE FUNCTION hub.process_due_training_academy_quiz_notices(_limit integer)
      RETURNS integer LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp
      AS $academy$ SELECT hub.prepare_training_quiz_notices('academy_player',_limit) $academy$;
      CREATE FUNCTION hub.process_due_training_fan_quiz_notices(_limit integer)
      RETURNS integer LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp
      AS $fan$ SELECT hub.prepare_training_quiz_notices('fan_player',_limit) $fan$;

      CREATE FUNCTION hub.mobile_training_delivery_with_quiz_notice(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_locale text,_assignment uuid,_version uuid,_answers jsonb
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $notice$
      DECLARE v_page jsonb;v_show boolean:=false;
      BEGIN
        v_page:=hub.mobile_training_delivery_with_notice(
          _sid,_generation,_identity,_phone,_role,_expires,_operation,_locale,_assignment,_version,_answers);
        IF v_page->>'status' IS DISTINCT FROM 'released' THEN RETURN v_page; END IF;
        IF (v_page->'clock'->>'quiz_ready')::boolean IS TRUE AND hub.training_quiz_notice_gate() THEN
          -- The core delivery call holds the per-learner lock. Consume the
          -- per-week slot only when a ready notice is actually surfaced by
          -- this fresh authorized read, not while the worker prepares it.
          SELECT n.surfaced_at IS NOT NULL INTO v_show FROM hub.training_quiz_notice_queue n
            WHERE n.assignment_id=(v_page->>'assignment_id')::uuid
              AND n.unit_version_id=(v_page->>'unit_version_id')::uuid AND n.ready_at<=clock_timestamp();
          IF v_show IS FALSE THEN
            UPDATE hub.training_quiz_notice_queue n SET surfaced_at=clock_timestamp()
              WHERE n.assignment_id=(v_page->>'assignment_id')::uuid AND n.unit_version_id=(v_page->>'unit_version_id')::uuid
                AND n.surfaced_at IS NULL AND n.ready_at<=clock_timestamp()
                AND NOT EXISTS(SELECT 1 FROM hub.training_quiz_notice_queue prior
                  WHERE prior.learner_id=n.learner_id AND prior.unit_number=n.unit_number AND prior.surfaced_at IS NOT NULL)
              RETURNING true INTO v_show;
          END IF;
        END IF;
        RETURN v_page||jsonb_build_object('quiz_ready_notice',coalesce(v_show,false));
      END $notice$;

      REVOKE ALL ON FUNCTION hub.training_quiz_notice_gate(),hub.training_queue_quiz_notice(),
        hub.prepare_training_quiz_notices(text,integer),hub.process_due_training_academy_quiz_notices(integer),
        hub.process_due_training_fan_quiz_notices(integer),
        hub.mobile_training_delivery_with_quiz_notice(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_quiz_notice_queue)
          THEN RAISE EXCEPTION 'training_quiz_notice_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP TRIGGER training_quiz_notice_on_completion ON hub.training_unit_lesson_completions;
      DROP FUNCTION hub.mobile_training_delivery_with_quiz_notice(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb),
        hub.process_due_training_academy_quiz_notices(integer),hub.process_due_training_fan_quiz_notices(integer);
      DROP FUNCTION hub.prepare_training_quiz_notices(text,integer),hub.training_queue_quiz_notice(),hub.training_quiz_notice_gate();
      DROP TABLE hub.training_quiz_notice_queue;
      ALTER TABLE hub.training_delivery_release DROP COLUMN quiz_notices_enabled;
      """);
}
