using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208210000_TrainingHubAcademyLessonContinuationRead")]
public sealed class TrainingHubAcademyLessonContinuationRead : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION hub.mobile_training_academy_lesson_continue_read(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _assignment uuid,_expected_version uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $continue$
      DECLARE
        v_owner CONSTANT text:='lefteria_fc_academy';
        v_current jsonb;v_lesson jsonb;v_player text;v_birth date;
        v_released timestamptz;v_started timestamptz;v_now timestamptz;v_today date;v_start_day date;
      BEGIN
        IF _role IS DISTINCT FROM 'player' OR _assignment IS NULL OR _expected_version IS NULL
          THEN RAISE EXCEPTION 'training_lesson_continuation_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);

        -- Match the start boundary's authorization and lock order. This
        -- function never calls the notice or completion facades.
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
          WHERE r.singleton AND r.enabled AND r.academy_lesson_start_enabled
            AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_lesson_continuation_disabled' USING ERRCODE='55000'; END IF;

        -- The canonical private read serializes the learner and rechecks
        -- current enrollment, editorial authority, and exact current unit.
        v_current:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,
          'read',NULL,NULL,NULL);
        IF v_current->>'status' IS DISTINCT FROM 'released'
          OR (v_current->>'assignment_id')::uuid IS DISTINCT FROM _assignment
          OR (v_current->>'unit_version_id')::uuid IS DISTINCT FROM _expected_version
          OR (v_current->'lesson_completed_at') IS DISTINCT FROM 'null'::jsonb
          THEN RAISE EXCEPTION 'training_lesson_continuation_denied' USING ERRCODE='42501'; END IF;

        SELECT l.academy_player_id,a.released_at,s.started_at INTO STRICT v_player,v_released,v_started
          FROM hub.training_learner_units a
          JOIN hub.training_learners l ON l.id=a.learner_id
          JOIN hub.training_academy_lesson_starts s ON s.assignment_id=a.id AND s.unit_version_id=a.unit_version_id
          WHERE a.id=_assignment AND a.unit_version_id=_expected_version
            AND l.kind='academy_player' AND l.organization_id=v_owner FOR SHARE OF a,l,s;

        -- Same verified holder, correction precedence and locks as start.
        SELECT p.birth_date_override INTO v_birth
          FROM club.academy_player_private_profiles p
          WHERE p.player_id=v_player AND p.organization_id=v_owner FOR SHARE;
        IF v_birth IS NULL THEN
          SELECT r.applicant_birth_date INTO STRICT v_birth
            FROM academy_intake.registration_placements p
            JOIN academy_intake.registrations r ON r.id=p.registration_id AND r.organization_id=p.organization_id
              AND r.onboarded_player_id=p.player_id AND r.status='approved'
            WHERE p.player_id=v_player AND p.organization_id=v_owner FOR SHARE OF p,r;
        END IF;

        -- One trusted post-lock clock. A later DOB correction cannot turn
        -- a checkpoint made on/after the corrected birthday into youth evidence.
        v_now:=clock_timestamp();
        v_today:=(v_now AT TIME ZONE 'Asia/Nicosia')::date;
        v_start_day:=(v_started AT TIME ZONE 'Asia/Nicosia')::date;
        IF _expires<=v_now OR NOT isfinite(v_released) OR NOT isfinite(v_started)
          OR v_started<v_released OR v_started>v_now
          OR v_birth IS NULL OR NOT isfinite(v_birth) OR v_birth>v_start_day
          OR extract(year FROM age(v_start_day,v_birth)) NOT BETWEEN 6 AND 17
          OR extract(year FROM age(v_today,v_birth))<18
          THEN RAISE EXCEPTION 'training_lesson_continuation_denied' USING ERRCODE='42501'; END IF;

        v_lesson:=v_current->'lesson';
        IF jsonb_typeof(v_lesson->'title') IS DISTINCT FROM 'string'
          OR jsonb_typeof(v_lesson->'body') IS DISTINCT FROM 'string'
          OR jsonb_typeof(v_lesson->'revision_id') IS DISTINCT FROM 'string'
          OR (v_lesson->>'revision_id')::uuid='00000000-0000-0000-0000-000000000000'
          THEN RAISE EXCEPTION 'training_lesson_continuation_invalid' USING ERRCODE='55000'; END IF;
        RETURN jsonb_build_object('assignment_id',_assignment,'unit_version_id',_expected_version,
          'lesson',jsonb_build_object('title',v_lesson->>'title','body',v_lesson->>'body',
            'revision_id',v_lesson->>'revision_id'));
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_lesson_continuation_denied' USING ERRCODE='42501';
      END $continue$;
      REVOKE ALL ON FUNCTION hub.mobile_training_academy_lesson_continue_read(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_academy_lesson_continue_read(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid);
      """);
}
