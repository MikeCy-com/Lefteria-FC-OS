using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202061000_TrainingHubAcademyEnrollment")]
public sealed class TrainingHubAcademyEnrollment : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Read legacy clocks only for the current authenticated identity and
      -- exact organization/audience. No completion or score is copied:
      -- historical identity-to-roster provenance has not been verified.
      CREATE FUNCTION hub.inspect_training_academy_legacy(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_owner text
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $legacy$
      DECLARE v_player text;v_lesson_start timestamptz;v_lesson_due timestamptz;
        v_quiz_start timestamptz;v_quiz_count bigint;v_lesson_count bigint;
      BEGIN
        SELECT DISTINCT a.player_id INTO STRICT v_player
          FROM hub.resolve_training_academy_scopes(_sid,_generation,_identity,
            _phone,_role,_expires,_owner) a;
        SELECT s.started_at,s.next_due_at INTO v_lesson_start,v_lesson_due
          FROM hub.learning_schedules s
          WHERE s.identity_id=_identity AND s.organization_id=_owner
            AND s.viewer_role='player' AND s.audience='player' FOR SHARE;
        SELECT t.started_at INTO v_quiz_start FROM hub.player_quiz_tracks t
          WHERE t.identity_id=_identity AND t.organization_id=_owner FOR SHARE;
        SELECT count(*) INTO v_quiz_count FROM hub.player_quiz_attempts a
          WHERE a.identity_id=_identity AND a.organization_id=_owner;
        SELECT count(*) INTO v_lesson_count FROM hub.education_completions c
          WHERE c.identity_id=_identity AND c.organization_id=_owner
            AND c.viewer_role='player' AND c.audience='player';
        RETURN jsonb_build_object(
          'review_required',v_lesson_start IS NOT NULL OR v_quiz_start IS NOT NULL
            OR v_quiz_count>0 OR v_lesson_count>0,
          'lesson_started_at',v_lesson_start,'lesson_next_due_at',v_lesson_due,
          'quiz_started_at',v_quiz_start,'quiz_attempt_count',v_quiz_count,
          'lesson_completion_count',v_lesson_count);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_enrollment_denied' USING ERRCODE='42501';
      END $legacy$;

      -- Explicit Start command. It accepts no claimed player, policy,
      -- band, position, clock or subscription identifier from the caller.
      -- Only the internal transaction can create a persistent learner.
      CREATE FUNCTION hub.start_training_academy_enrollment(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_owner text
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $enroll$
      DECLARE v_player text;v_policy integer;v_band text;v_position text;
        v_learner uuid;v_enrollment hub.training_enrollments%ROWTYPE;
        v_legacy jsonb;v_created boolean:=false;
      BEGIN
        SELECT a.player_id,a.policy_version,a.age_band,a.verified_position
          INTO STRICT v_player,v_policy,v_band,v_position
          FROM hub.resolve_training_academy_classification(_sid,_generation,_identity,
            _phone,_role,_expires,_owner) a;
        -- A transaction-scoped lock serializes Start across device sessions.
        -- Do not upgrade the shared canonical roster lock to FOR UPDATE:
        -- concurrent classification readers could otherwise deadlock.
        PERFORM pg_advisory_xact_lock(hashtextextended('training-academy:'||v_player,0));
        SELECT l.id INTO v_learner FROM hub.training_learners l
          WHERE l.organization_id=_owner AND l.kind='academy_player'
            AND l.academy_player_id=v_player FOR SHARE;
        IF v_learner IS NOT NULL THEN
          SELECT e.* INTO v_enrollment FROM hub.training_enrollments e
            WHERE e.learner_id=v_learner FOR SHARE;
          IF FOUND THEN
            -- Do not rewrite the original classification or Start timestamp.
            -- The curriculum orchestrator will apply approved transitions
            -- prospectively at the next unit boundary.
            RETURN jsonb_build_object('status','enrolled','created',false,
              'learner_id',v_learner,'started_at',v_enrollment.started_at,
              'policy_version',v_enrollment.policy_version,'age_band',v_enrollment.age_band,
              'verified_position',v_enrollment.position,
              'classification_changed',v_enrollment.policy_version<>v_policy
                OR v_enrollment.age_band<>v_band OR v_enrollment.position<>v_position);
          END IF;
        END IF;
        v_legacy:=hub.inspect_training_academy_legacy(_sid,_generation,_identity,
          _phone,_role,_expires,_owner);
        IF (v_legacy->>'review_required')::boolean THEN
          -- Ambiguous legacy history continues in its existing workflow.
          -- Do not reset either clock, create enrollment, or send notices.
          RETURN jsonb_build_object('status','legacy_review_required','created',false);
        END IF;
        IF v_learner IS NULL THEN
          INSERT INTO hub.training_learners(id,organization_id,kind,academy_player_id)
            VALUES(gen_random_uuid(),_owner,'academy_player',v_player)
            ON CONFLICT(organization_id,academy_player_id) DO NOTHING;
          SELECT l.id INTO STRICT v_learner FROM hub.training_learners l
            WHERE l.organization_id=_owner AND l.kind='academy_player'
              AND l.academy_player_id=v_player;
        END IF;
        INSERT INTO hub.training_enrollments(learner_id,policy_version,age_band,position)
          VALUES(v_learner,v_policy,v_band,v_position)
          ON CONFLICT(learner_id) DO NOTHING;
        v_created:=FOUND;
        SELECT e.* INTO STRICT v_enrollment FROM hub.training_enrollments e
          WHERE e.learner_id=v_learner;
        RETURN jsonb_build_object('status','enrolled','created',v_created,
          'learner_id',v_learner,'started_at',v_enrollment.started_at,
          'policy_version',v_enrollment.policy_version,'age_band',v_enrollment.age_band,
          'verified_position',v_enrollment.position,'classification_changed',false);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_enrollment_denied' USING ERRCODE='42501';
      END $enroll$;
      REVOKE ALL ON FUNCTION
        hub.inspect_training_academy_legacy(uuid,bigint,uuid,text,text,timestamptz,text),
        hub.start_training_academy_enrollment(uuid,bigint,uuid,text,text,timestamptz,text)
        FROM PUBLIC;
      -- No fan onboarding, external side effects or public execution grant.
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION hub.start_training_academy_enrollment(uuid,bigint,uuid,text,text,timestamptz,text);
      DROP FUNCTION hub.inspect_training_academy_legacy(uuid,bigint,uuid,text,text,timestamptz,text);
      """);
}
