using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209023500_TrainingHubAcademyLessonContinuationState")]
public sealed class TrainingHubAcademyLessonContinuationState : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION hub.mobile_training_academy_lesson_continue_state(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $state$
      DECLARE
        v_owner CONSTANT text:='lefteria_fc_academy';
        v_player text;v_assignment uuid;v_version uuid;v_can_continue boolean:=false;
      BEGIN
        IF _role IS DISTINCT FROM 'player' OR current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'training_lesson_continuation_state_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);

        -- Match #885's current release/finish review. No status is offered
        -- if the exact existing finish route is not authorized by its gate.
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
          WHERE r.singleton AND r.enabled AND r.academy_lesson_start_enabled
            AND r.academy_lesson_continuation_finish_enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND OR NOT hub.training_academy_youth_cutoff_enabled()
          THEN RAISE EXCEPTION 'training_lesson_continuation_state_denied' USING ERRCODE='42501'; END IF;

        -- The Academy-only candidate is read before canonical tuple locks.
        -- #884's shared DOB key and scoped adult authority stay through reply.
        SELECT c.academy_player_id INTO STRICT v_player
          FROM hub.resolve_training_session_candidate(_sid,_generation,_identity,_phone,_role,_expires,v_owner) c
          WHERE c.kind='academy_player';
        PERFORM hub.lock_training_academy_dob_read(v_player);
        PERFORM hub.assert_training_academy_adult(_sid,_generation,_identity,_phone,_role,_expires);

        -- A candidate is not permission. Only the exact private #885 check
        -- can prove the unit is still current, reviewed, incomplete and
        -- genuinely started under 18; the body never leaves this function.
        SELECT a.id,a.unit_version_id INTO v_assignment,v_version
          FROM hub.training_learners l JOIN hub.training_learner_units a ON a.learner_id=l.id
          WHERE l.organization_id=v_owner AND l.kind='academy_player' AND l.academy_player_id=v_player
          ORDER BY a.unit_number DESC,a.attempt DESC LIMIT 1;
        IF FOUND THEN
          BEGIN
            PERFORM hub.read_training_academy_lesson_continuation_private(
              _sid,_generation,_identity,_phone,_role,_expires,v_assignment,v_version);
            -- The canonical learner/review locks still held by #885 serialize
            -- this test against a real finish for the exact revision.
            v_can_continue:=NOT EXISTS(SELECT 1 FROM hub.training_academy_lesson_finish_receipts f
              WHERE f.assignment_id=v_assignment AND f.unit_version_id=v_version);
          EXCEPTION WHEN insufficient_privilege THEN
            v_can_continue:=false;
          END;
        END IF;

        -- Missing work and a terminal receipt are intentionally identical.
        -- A denied private candidate never hides expired/revoked holder scope.
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        PERFORM hub.assert_training_academy_adult(_sid,_generation,_identity,_phone,_role,_expires);
        IF _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_lesson_continuation_state_denied' USING ERRCODE='42501'; END IF;
        IF v_can_continue
          THEN RETURN jsonb_build_object('status','can_continue',
            'assignment_id',v_assignment,'unit_version_id',v_version); END IF;
        RETURN jsonb_build_object('status','no_continuation');
      EXCEPTION WHEN insufficient_privilege OR no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_lesson_continuation_state_denied' USING ERRCODE='42501';
      END $state$;
      REVOKE ALL ON FUNCTION hub.mobile_training_academy_lesson_continue_state(
        uuid,bigint,uuid,text,text,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_academy_lesson_continue_state(uuid,bigint,uuid,text,text,timestamptz);
      """);
}
