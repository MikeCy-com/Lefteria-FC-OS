using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202200000_TrainingHubLearnerUnitRelease")]
public sealed class TrainingHubLearnerUnitRelease : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Immutable server-time release and completion evidence. Do not copy
      -- lesson bodies or quiz answers into a second learning content store.
      CREATE TABLE hub.training_learner_units (
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
        learner_id uuid NOT NULL REFERENCES hub.training_enrollments(learner_id) ON DELETE RESTRICT,
        unit_version_id uuid NOT NULL REFERENCES hub.training_unit_versions(id) ON DELETE RESTRICT,
        unit_number integer NOT NULL CHECK(unit_number BETWEEN 1 AND 520),
        released_at timestamptz NOT NULL CHECK(isfinite(released_at)),
        UNIQUE(learner_id,unit_number),
        UNIQUE(id,unit_version_id)
      );
      CREATE TABLE hub.training_unit_lesson_completions (
        assignment_id uuid PRIMARY KEY,
        unit_version_id uuid NOT NULL,
        completed_at timestamptz NOT NULL CHECK(isfinite(completed_at)),
        FOREIGN KEY(assignment_id,unit_version_id)
          REFERENCES hub.training_learner_units(id,unit_version_id) ON DELETE RESTRICT
      );
      ALTER TABLE hub.training_learner_units ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_unit_lesson_completions ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_learner_units,hub.training_unit_lesson_completions FROM PUBLIC;
      CREATE TRIGGER training_learner_unit_immutable BEFORE UPDATE OR DELETE
        ON hub.training_learner_units FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_unit_lesson_completion_immutable BEFORE UPDATE OR DELETE
        ON hub.training_unit_lesson_completions FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- Initially private to migration-owner integration tests. No HTTP or
      -- runtime grant until quiz/transition authority and DTOs are reviewed.
      CREATE FUNCTION hub.training_learner_unit(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_locale text,_assignment uuid,_expected_version uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $learner$
      DECLARE v_enrollment jsonb;v_learner uuid;v_policy integer;v_band text;v_position text;
        v_assigned hub.training_learner_units%ROWTYPE;v_unit hub.training_unit_versions%ROWTYPE;
        v_lesson hub.training_lesson_band_events%ROWTYPE;v_candidate uuid;v_now timestamptz;
        v_completed timestamptz;v_title text;v_body text;v_legacy jsonb;
      BEGIN
        IF _operation IS NULL OR _operation NOT IN ('read','release','complete')
          OR (_operation='release' AND (_locale IS NULL OR _locale NOT IN ('el','en')))
          OR (_operation<>'release' AND _locale IS NOT NULL)
          OR (_operation='complete' AND (_assignment IS NULL OR _expected_version IS NULL))
          OR (_operation<>'complete' AND (_assignment IS NOT NULL OR _expected_version IS NOT NULL))
        THEN RAISE EXCEPTION 'training_assignment_invalid' USING ERRCODE='22023'; END IF;
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          THEN RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-learner-unit:'||v_learner::text,0));
        -- Recheck after waiting for a competing write.
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          OR (v_enrollment->>'learner_id')::uuid IS DISTINCT FROM v_learner
          THEN RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501'; END IF;
        IF (v_enrollment->>'classification_changed')::boolean IS DISTINCT FROM false
          THEN RETURN jsonb_build_object('status','classification_review_required'); END IF;
        -- Do not start a parallel weekly clock on top of a legacy track.
        -- Even a reviewed link waits for explicit transition implementation.
        v_legacy:=hub.training_legacy_snapshot(_identity,_role);
        IF (v_legacy->>'has_history')::boolean IS DISTINCT FROM false
          OR EXISTS(SELECT 1 FROM hub.training_legacy_links l WHERE l.learner_id=v_learner)
        THEN RETURN jsonb_build_object('status','legacy_transition_required'); END IF;
        v_policy:=(v_enrollment->>'policy_version')::integer;
        v_band:=v_enrollment->>'age_band';v_position:=v_enrollment->>'verified_position';
        SELECT * INTO v_assigned FROM hub.training_learner_units
          WHERE learner_id=v_learner ORDER BY unit_number DESC LIMIT 1;
        IF FOUND THEN
          SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=v_assigned.unit_version_id;
          IF _operation='release' AND _locale<>v_unit.locale
            THEN RAISE EXCEPTION 'training_assignment_locale_conflict' USING ERRCODE='40001'; END IF;
          IF _operation='complete' AND (_assignment<>v_assigned.id OR _expected_version<>v_unit.id)
            THEN RAISE EXCEPTION 'training_assignment_stale' USING ERRCODE='40001'; END IF;
        ELSE
          IF _operation='complete' THEN RAISE EXCEPTION 'training_assignment_stale' USING ERRCODE='40001'; END IF;
          IF _operation='read' THEN RETURN jsonb_build_object('status','not_released'); END IF;
          -- Only Unit 1 is released in this slice. No skip, burst catch-up,
          -- implicit fallback, or next unit until assessed evidence exists.
          PERFORM pg_advisory_xact_lock(hashtextextended('training-unit:'||v_policy||':'||v_band||':'||_locale||':'||v_position||':1',0));
          v_candidate:=hub.current_training_unit_version(v_policy,v_band,_locale,v_position,1);
          IF v_candidate IS NULL THEN RETURN jsonb_build_object('status','no_approved_unit'); END IF;
          SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=v_candidate;
        END IF;
        IF v_unit.policy_version<>v_policy OR v_unit.age_band<>v_band OR v_unit.position<>v_position
          THEN RETURN jsonb_build_object('status','classification_review_required'); END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-unit:'||v_policy||':'||v_band||':'||v_unit.locale||':'||v_position||':'||v_unit.unit_number,0));
        -- Lock the parent source first, then recheck the current decision.
        -- Withdrawal and source replacement stop delivery without deleting evidence.
        PERFORM 1 FROM hub.content WHERE id=v_unit.lesson_content_id FOR SHARE;
        IF hub.current_training_unit_version(v_policy,v_band,v_unit.locale,v_position,v_unit.unit_number)
          IS DISTINCT FROM v_unit.id
          THEN RETURN jsonb_build_object('status','unit_review_required'); END IF;
        SELECT * INTO STRICT v_lesson FROM hub.training_lesson_band_events
          WHERE content_id=v_unit.lesson_content_id AND policy_version=v_policy AND age_band=v_band
            AND locale=v_unit.locale AND decision_version=v_unit.lesson_decision_version;
        SELECT c.title,r.body_text INTO STRICT v_title,v_body FROM hub.content c
          JOIN hub.revisions r ON r.content_id=c.id AND r.id=v_lesson.revision_id
          WHERE c.id=v_lesson.content_id AND c.version=v_lesson.content_version FOR SHARE OF c,r;
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501'; END IF;
        IF v_assigned.id IS NULL THEN
          INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
            VALUES(v_learner,v_unit.id,1,v_now) RETURNING * INTO v_assigned;
        END IF;
        IF _operation='complete' THEN
          INSERT INTO hub.training_unit_lesson_completions(assignment_id,unit_version_id,completed_at)
            VALUES(v_assigned.id,v_unit.id,v_now) ON CONFLICT(assignment_id) DO NOTHING;
        END IF;
        SELECT completed_at INTO v_completed FROM hub.training_unit_lesson_completions
          WHERE assignment_id=v_assigned.id AND unit_version_id=v_unit.id;
        RETURN jsonb_build_object('status','released','assignment_id',v_assigned.id,
          'unit_version_id',v_unit.id,'unit_number',v_assigned.unit_number,'released_at',v_assigned.released_at,
          'locale',v_unit.locale,'objective',v_unit.objective,'estimated_minutes',v_unit.estimated_minutes,
          'lesson',jsonb_build_object('title',v_title,'body',v_body,'revision_id',v_lesson.revision_id),
          'lesson_completed_at',v_completed,'clock',hub.training_unit_clock(v_assigned.released_at,v_completed,NULL,v_now));
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501';
      END $learner$;
      REVOKE ALL ON FUNCTION hub.training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_learner_units) OR EXISTS(SELECT 1 FROM hub.training_unit_lesson_completions)
          THEN RAISE EXCEPTION 'training_assignment_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid);
      DROP TABLE hub.training_unit_lesson_completions;
      DROP TABLE hub.training_learner_units;
      """);
}
