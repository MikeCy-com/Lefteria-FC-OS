using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208200000_TrainingHubAcademyLessonState")]
public sealed class TrainingHubAcademyLessonState : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION hub.mobile_training_academy_lesson_state(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $state$
      DECLARE
        v_current jsonb;v_status text;v_assignment uuid;v_version uuid;v_started boolean;
      BEGIN
        IF _role IS DISTINCT FROM 'player'
          THEN RAISE EXCEPTION 'training_lesson_state_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);

        -- Match the start boundary's authorization and lock order. No notice
        -- wrapper is invoked, so observing state never claims a notice.
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
            AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.academy_lesson_start_enabled
            AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_lesson_state_disabled' USING ERRCODE='55000'; END IF;

        v_current:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,
          'read',NULL,NULL,NULL);
        v_status:=v_current->>'status';
        IF v_status IN ('not_released','classification_review_required','legacy_transition_required','unit_review_required')
        THEN
          IF v_current IS DISTINCT FROM jsonb_build_object('status',v_status)
            THEN RAISE EXCEPTION 'training_lesson_state_invalid' USING ERRCODE='55000'; END IF;
        ELSIF v_status='released'
        THEN
          IF jsonb_typeof(v_current->'assignment_id') IS DISTINCT FROM 'string'
            OR jsonb_typeof(v_current->'unit_version_id') IS DISTINCT FROM 'string'
            THEN RAISE EXCEPTION 'training_lesson_state_invalid' USING ERRCODE='55000'; END IF;
          v_assignment:=(v_current->>'assignment_id')::uuid;
          v_version:=(v_current->>'unit_version_id')::uuid;
          IF v_assignment='00000000-0000-0000-0000-000000000000'
            OR v_version='00000000-0000-0000-0000-000000000000'
            THEN RAISE EXCEPTION 'training_lesson_state_invalid' USING ERRCODE='55000'; END IF;
          -- The canonical read holds the learner and reviewed-source locks.
          -- A checkpoint is historical evidence, not permission to finish.
          SELECT EXISTS(SELECT 1 FROM hub.training_academy_lesson_starts
            WHERE assignment_id=v_assignment AND unit_version_id=v_version) INTO v_started;
        ELSE
          RAISE EXCEPTION 'training_lesson_state_invalid' USING ERRCODE='55000';
        END IF;

        IF _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_lesson_state_denied' USING ERRCODE='42501'; END IF;
        IF v_status='released' THEN
          RETURN jsonb_build_object('status','released','assignment_id',v_assignment,
            'unit_version_id',v_version,'started',v_started);
        END IF;
        RETURN jsonb_build_object('status','no_current_unit');
      END $state$;
      REVOKE ALL ON FUNCTION hub.mobile_training_academy_lesson_state(uuid,bigint,uuid,text,text,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_academy_lesson_state(uuid,bigint,uuid,text,text,timestamptz);
      """);
}
