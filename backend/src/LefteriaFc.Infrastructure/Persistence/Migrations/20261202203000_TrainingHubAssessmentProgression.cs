using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202203000_TrainingHubAssessmentProgression")]
public sealed class TrainingHubAssessmentProgression : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- One immutable assessed submission per assignment. Keep only the
      -- aggregate result and a canonical retry digest, not raw answer choices.
      CREATE TABLE hub.training_unit_assessments (
        assignment_id uuid PRIMARY KEY,
        unit_version_id uuid NOT NULL,
        score integer NOT NULL CHECK(score BETWEEN 0 AND 20),
        total integer NOT NULL CHECK(total BETWEEN 3 AND 20 AND score<=total),
        submitted_at timestamptz NOT NULL CHECK(isfinite(submitted_at)),
        answer_digest text NOT NULL CHECK(answer_digest ~ '^[0-9a-f]{64}$'),
        FOREIGN KEY(assignment_id,unit_version_id)
          REFERENCES hub.training_learner_units(id,unit_version_id) ON DELETE RESTRICT,
        FOREIGN KEY(assignment_id)
          REFERENCES hub.training_unit_lesson_completions(assignment_id) ON DELETE RESTRICT
      );
      ALTER TABLE hub.training_unit_assessments ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_unit_assessments FROM PUBLIC;
      CREATE TRIGGER training_unit_assessment_immutable BEFORE UPDATE OR DELETE
        ON hub.training_unit_assessments FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE OR REPLACE FUNCTION hub.training_learner_unit(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_locale text,_assignment uuid,_expected_version uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $learner$
      DECLARE v_enrollment jsonb;v_learner uuid;v_policy integer;v_band text;v_position text;
        v_assigned hub.training_learner_units%ROWTYPE;v_unit hub.training_unit_versions%ROWTYPE;
        v_lesson hub.training_lesson_band_events%ROWTYPE;v_candidate uuid;v_now timestamptz;
        v_completed timestamptz;v_title text;v_body text;v_legacy jsonb;
        v_assessed hub.training_unit_assessments%ROWTYPE;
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
        SELECT * INTO v_assessed FROM hub.training_unit_assessments WHERE assignment_id=v_assigned.id;
        RETURN jsonb_build_object('status','released','assignment_id',v_assigned.id,
          'unit_version_id',v_unit.id,'unit_number',v_assigned.unit_number,'released_at',v_assigned.released_at,
          'locale',v_unit.locale,'objective',v_unit.objective,'estimated_minutes',v_unit.estimated_minutes,
          'lesson',jsonb_build_object('title',v_title,'body',v_body,'revision_id',v_lesson.revision_id),
          'lesson_completed_at',v_completed,'assessment',CASE WHEN v_assessed.assignment_id IS NULL THEN NULL
            ELSE jsonb_build_object('score',v_assessed.score,'total',v_assessed.total,'submitted_at',v_assessed.submitted_at) END,
          'clock',hub.training_unit_clock(v_assigned.released_at,v_completed,v_assessed.submitted_at,v_now));
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501';
      END $learner$;

      -- Reuse the same live subject, assignment and source locks as lesson
      -- delivery. Before D4 AND lesson completion, return no question data.
      CREATE FUNCTION hub.training_unit_assessment(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_assignment uuid,_expected_version uuid,_answers jsonb
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $assessment$
      DECLARE v_page jsonb;v_unit hub.training_unit_versions%ROWTYPE;v_previous hub.training_unit_assessments%ROWTYPE;
        v_questions jsonb;v_item jsonb;v_question uuid;v_seen uuid[]:=ARRAY[]::uuid[];
        v_choice integer;v_correct integer;v_score integer:=0;v_total integer;
        v_digest text;v_now timestamptz;
      BEGIN
        IF _operation IS NULL OR _operation NOT IN ('read','submit')
          OR _assignment IS NULL OR _expected_version IS NULL
          OR (_operation='read' AND _answers IS NOT NULL)
          OR (_operation='submit' AND jsonb_typeof(_answers) IS DISTINCT FROM 'array')
        THEN RAISE EXCEPTION 'training_assessment_invalid' USING ERRCODE='22023'; END IF;
        IF _operation='submit' AND jsonb_array_length(_answers) NOT BETWEEN 3 AND 20
          THEN RAISE EXCEPTION 'training_assessment_invalid' USING ERRCODE='22023'; END IF;
        v_page:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,'read',NULL,NULL,NULL);
        IF v_page->>'status' IS DISTINCT FROM 'released'
          THEN RETURN jsonb_build_object('status',v_page->>'status'); END IF;
        IF (v_page->>'assignment_id')::uuid IS DISTINCT FROM _assignment
          OR (v_page->>'unit_version_id')::uuid IS DISTINCT FROM _expected_version
          THEN RAISE EXCEPTION 'training_assessment_stale' USING ERRCODE='40001'; END IF;
        SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=_expected_version;
        SELECT * INTO v_previous FROM hub.training_unit_assessments WHERE assignment_id=_assignment;
        IF v_previous.assignment_id IS NULL AND (v_page->'clock'->>'quiz_ready')::boolean IS DISTINCT FROM true
          THEN RETURN jsonb_build_object('status','locked'); END IF;
        IF _operation='read' THEN
          IF v_previous.assignment_id IS NOT NULL THEN
            RETURN jsonb_build_object('status','assessed','assignment_id',_assignment,'unit_version_id',_expected_version,
              'score',v_previous.score,'total',v_previous.total,'submitted_at',v_previous.submitted_at);
          END IF;
          SELECT jsonb_agg(jsonb_build_object('id',q.id,'sequence',q.sequence,'prompt',q.prompt,'choices',q.choices)
            ORDER BY q.sequence) INTO v_questions FROM hub.player_quiz_questions q WHERE q.quiz_id=v_unit.quiz_id;
          RETURN jsonb_build_object('status','ready','assignment_id',_assignment,'unit_version_id',_expected_version,
            'questions',v_questions);
        END IF;
        SELECT count(*)::integer INTO v_total FROM hub.player_quiz_questions WHERE quiz_id=v_unit.quiz_id;
        IF jsonb_array_length(_answers)<>v_total THEN RAISE EXCEPTION 'training_assessment_incomplete' USING ERRCODE='22023'; END IF;
        FOR v_item IN SELECT value FROM jsonb_array_elements(_answers) LOOP
          IF jsonb_typeof(v_item)<>'object' THEN RAISE EXCEPTION 'training_assessment_invalid' USING ERRCODE='22023'; END IF;
          IF (SELECT count(*) FROM jsonb_object_keys(v_item))<>2
            OR jsonb_typeof(v_item->'question_id') IS DISTINCT FROM 'string'
            OR jsonb_typeof(v_item->'selected_index') IS DISTINCT FROM 'number'
            OR (v_item->>'question_id') !~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$'
            OR (v_item->>'selected_index') !~ '^[0-3]$'
          THEN RAISE EXCEPTION 'training_assessment_invalid' USING ERRCODE='22023'; END IF;
          v_question:=(v_item->>'question_id')::uuid;v_choice:=(v_item->>'selected_index')::integer;
          IF v_question=ANY(v_seen) THEN RAISE EXCEPTION 'training_assessment_duplicate' USING ERRCODE='22023'; END IF;
          v_seen:=array_append(v_seen,v_question);
          SELECT correct_index INTO v_correct FROM hub.player_quiz_questions
            WHERE quiz_id=v_unit.quiz_id AND id=v_question;
          IF NOT FOUND THEN RAISE EXCEPTION 'training_assessment_foreign_question' USING ERRCODE='22023'; END IF;
          IF v_choice=v_correct THEN v_score:=v_score+1; END IF;
        END LOOP;
        SELECT encode(sha256(convert_to(jsonb_agg(jsonb_build_array((a->>'question_id')::uuid,
          (a->>'selected_index')::integer) ORDER BY (a->>'question_id')::uuid)::text,'UTF8')),'hex')
          INTO v_digest FROM jsonb_array_elements(_answers) a;
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_assessment_denied' USING ERRCODE='42501'; END IF;
        IF v_previous.assignment_id IS NOT NULL THEN
          IF v_previous.answer_digest<>v_digest THEN RAISE EXCEPTION 'training_assessment_already_submitted' USING ERRCODE='40001'; END IF;
        ELSE
          INSERT INTO hub.training_unit_assessments(assignment_id,unit_version_id,score,total,submitted_at,answer_digest)
            VALUES(_assignment,_expected_version,v_score,v_total,v_now,v_digest) RETURNING * INTO v_previous;
        END IF;
        RETURN jsonb_build_object('status','assessed','assignment_id',_assignment,'unit_version_id',_expected_version,
          'score',v_previous.score,'total',v_previous.total,'submitted_at',v_previous.submitted_at);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_assessment_denied' USING ERRCODE='42501';
      END $assessment$;
      REVOKE ALL ON FUNCTION hub.training_unit_assessment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,jsonb) FROM PUBLIC;

      -- Advance exactly one unit on an explicit authenticated action, only
      -- after D7 plus an assessed submission. Low scores do not block access.
      -- No backdated releases, automatic catch-up, language/position fallback.
      CREATE FUNCTION hub.advance_training_unit(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _assignment uuid,_expected_version uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $advance$
      DECLARE v_page jsonb;v_previous hub.training_learner_units%ROWTYPE;v_current hub.training_learner_units%ROWTYPE;
        v_unit hub.training_unit_versions%ROWTYPE;v_next hub.training_unit_versions%ROWTYPE;v_id uuid;v_now timestamptz;
      BEGIN
        IF _assignment IS NULL OR _expected_version IS NULL
          THEN RAISE EXCEPTION 'training_advance_invalid' USING ERRCODE='22023'; END IF;
        v_page:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,'read',NULL,NULL,NULL);
        IF v_page->>'status' IS DISTINCT FROM 'released'
          THEN RETURN jsonb_build_object('status',v_page->>'status'); END IF;
        SELECT * INTO STRICT v_current FROM hub.training_learner_units WHERE id=(v_page->>'assignment_id')::uuid;
        SELECT * INTO v_previous FROM hub.training_learner_units
          WHERE id=_assignment AND learner_id=v_current.learner_id AND unit_version_id=_expected_version;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_advance_stale' USING ERRCODE='40001'; END IF;
        IF v_previous.id<>v_current.id THEN
          -- A lost response may retry the immediately previous transition.
          IF v_current.unit_number=v_previous.unit_number+1 THEN RETURN v_page; END IF;
          RAISE EXCEPTION 'training_advance_stale' USING ERRCODE='40001';
        END IF;
        IF (v_page->'clock'->>'next_ready')::boolean IS DISTINCT FROM true
          THEN RETURN jsonb_build_object('status','locked'); END IF;
        SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=_expected_version;
        IF v_unit.unit_number>=520 THEN RETURN jsonb_build_object('status','no_approved_next_unit'); END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-unit:'||v_unit.policy_version||':'||v_unit.age_band||':'||
          v_unit.locale||':'||v_unit.position||':'||(v_unit.unit_number+1),0));
        v_id:=hub.current_training_unit_version(v_unit.policy_version,v_unit.age_band,v_unit.locale,v_unit.position,v_unit.unit_number+1);
        IF v_id IS NULL THEN RETURN jsonb_build_object('status','no_approved_next_unit'); END IF;
        SELECT * INTO STRICT v_next FROM hub.training_unit_versions WHERE id=v_id;
        PERFORM 1 FROM hub.content WHERE id=v_next.lesson_content_id FOR SHARE;
        IF hub.current_training_unit_version(v_unit.policy_version,v_unit.age_band,v_unit.locale,v_unit.position,v_unit.unit_number+1)
          IS DISTINCT FROM v_id THEN RETURN jsonb_build_object('status','no_approved_next_unit'); END IF;
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_advance_denied' USING ERRCODE='42501'; END IF;
        INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
          VALUES(v_current.learner_id,v_id,v_current.unit_number+1,v_now);
        v_page:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,'read',NULL,NULL,NULL);
        IF v_page->>'status' IS DISTINCT FROM 'released'
          THEN RAISE EXCEPTION 'training_advance_changed' USING ERRCODE='40001'; END IF;
        RETURN v_page;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_advance_denied' USING ERRCODE='42501';
      END $advance$;
      REVOKE ALL ON FUNCTION hub.advance_training_unit(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_unit_assessments)
          OR EXISTS(SELECT 1 FROM hub.training_learner_units WHERE unit_number>1)
          THEN RAISE EXCEPTION 'training_assessment_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.advance_training_unit(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid);
      DROP FUNCTION hub.training_unit_assessment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,jsonb);
      CREATE OR REPLACE FUNCTION hub.training_learner_unit(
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

      DROP TABLE hub.training_unit_assessments;
      """);
}
