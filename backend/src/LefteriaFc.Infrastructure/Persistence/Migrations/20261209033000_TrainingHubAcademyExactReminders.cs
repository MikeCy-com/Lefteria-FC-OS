using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209033000_TrainingHubAcademyExactReminders")]
public sealed class TrainingHubAcademyExactReminders : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      ALTER TABLE hub.training_delivery_release
        ADD COLUMN academy_exact_reminders_enabled boolean NOT NULL DEFAULT false;

      -- Additive. Existing young clients keep their older v3 contract. The
      -- exact lane must not fall back to a general notice read on preflight.
      CREATE FUNCTION hub.mobile_training_academy_lesson_reminders_exact(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_assignment uuid,_version uuid,_enabled boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $exact$
      DECLARE
        v_owner CONSTANT text:='lefteria_fc_academy';
        v_current jsonb;v_reply jsonb;v_player text;v_birth date;
        v_started timestamptz;v_released timestamptz;v_now timestamptz;v_start_day date;
      BEGIN
        IF _operation IS NULL OR _operation NOT IN('read','set_reminders')
          OR _assignment IS NULL OR _assignment='00000000-0000-0000-0000-000000000000'
          OR _version IS NULL OR _version='00000000-0000-0000-0000-000000000000'
          OR (_operation='set_reminders') IS DISTINCT FROM (_enabled IS NOT NULL)
          THEN RAISE EXCEPTION 'training_exact_reminder_invalid' USING ERRCODE='22023'; END IF;
        IF _role IS DISTINCT FROM 'player' OR current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'training_exact_reminder_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
          WHERE r.singleton AND r.enabled AND r.academy_exact_reminders_enabled AND r.academy_lesson_start_enabled
            AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_exact_reminder_disabled' USING ERRCODE='55000'; END IF;

        -- Shared #884 DOB gate precedes all canonical classifier/date
        -- tuple locks. The private (no-notice) read then acquires the same
        -- per-learner lock and current unit/review authority as normal v3.
        PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
        v_current:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,
          'read',NULL,NULL,NULL);
        IF v_current->>'status' IS DISTINCT FROM 'released'
          OR (v_current->>'assignment_id')::uuid IS DISTINCT FROM _assignment
          OR (v_current->>'unit_version_id')::uuid IS DISTINCT FROM _version
          THEN RAISE EXCEPTION 'training_exact_reminder_denied' USING ERRCODE='42501'; END IF;

        SELECT l.academy_player_id,a.released_at,s.started_at INTO STRICT v_player,v_released,v_started
          FROM hub.training_learner_units a
          JOIN hub.training_learners l ON l.id=a.learner_id
          JOIN hub.training_academy_lesson_starts s ON s.assignment_id=a.id AND s.unit_version_id=a.unit_version_id
          WHERE a.id=_assignment AND a.unit_version_id=_version
            AND l.organization_id=v_owner AND l.kind='academy_player' FOR SHARE OF a,l,s;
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
        v_now:=clock_timestamp();
        v_start_day:=(v_started AT TIME ZONE 'Asia/Nicosia')::date;
        IF _expires<=v_now OR NOT isfinite(v_released) OR NOT isfinite(v_started)
          OR v_started<v_released OR v_started>v_now OR v_birth IS NULL OR NOT isfinite(v_birth)
          OR v_birth>v_start_day OR extract(year FROM age(v_start_day,v_birth)) NOT BETWEEN 6 AND 17
          THEN RAISE EXCEPTION 'training_exact_reminder_denied' USING ERRCODE='42501'; END IF;

        -- Only now may v3 claim notices or change a preference. Its
        -- existing unbound internal arguments are safe within these locks.
        v_reply:=hub.mobile_training_delivery_with_reminders(_sid,_generation,_identity,_phone,_role,_expires,
          _operation,NULL,NULL,NULL,NULL,_enabled);
        IF v_reply->>'status' IS DISTINCT FROM 'released'
          OR (v_reply->>'assignment_id')::uuid IS DISTINCT FROM _assignment
          OR (v_reply->>'unit_version_id')::uuid IS DISTINCT FROM _version
          THEN RAISE EXCEPTION 'training_exact_reminder_denied' USING ERRCODE='42501'; END IF;
        PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
        RETURN v_reply;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_exact_reminder_denied' USING ERRCODE='42501';
      END $exact$;

      -- An existing, exactly scoped Academy learner can inspect or disable
      -- this one setting without asking for a lesson or valid current review.
      -- No start evidence is inferred; adults can never enable from here.
      CREATE FUNCTION hub.mobile_training_academy_reminder_preference(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,_operation text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $preference$
      DECLARE v_owner CONSTANT text:='lefteria_fc_academy';
        v_player text;v_learner uuid;v_enabled boolean;v_now timestamptz;
      BEGIN
        IF _operation IS NULL OR _operation NOT IN('read','disable')
          THEN RAISE EXCEPTION 'training_exact_reminder_invalid' USING ERRCODE='22023'; END IF;
        IF _role IS DISTINCT FROM 'player' OR current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'training_exact_reminder_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        PERFORM 1 FROM hub.training_delivery_release r
          WHERE r.singleton AND r.academy_exact_reminders_enabled FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_exact_reminder_disabled' USING ERRCODE='55000'; END IF;
        SELECT DISTINCT s.player_id INTO STRICT v_player
          FROM hub.resolve_training_academy_scopes(_sid,_generation,_identity,_phone,_role,_expires,v_owner) s;
        SELECT l.id INTO STRICT v_learner FROM hub.training_learners l
          JOIN hub.training_enrollments e ON e.learner_id=l.id
          WHERE l.organization_id=v_owner AND l.kind='academy_player' AND l.academy_player_id=v_player;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-learner-unit:'||v_learner::text,0));
        PERFORM 1 FROM hub.training_learners l JOIN hub.training_enrollments e ON e.learner_id=l.id
          WHERE l.id=v_learner AND l.organization_id=v_owner AND l.kind='academy_player'
            AND l.academy_player_id=v_player FOR SHARE OF l,e;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_exact_reminder_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_exact_reminder_denied' USING ERRCODE='42501'; END IF;
        IF _operation='disable' THEN
          UPDATE hub.training_quiz_reminder_preferences p SET enabled=false,changed_at=v_now
            WHERE p.learner_id=v_learner AND p.enabled;
          v_enabled:=false;
        ELSE
          SELECT p.enabled INTO v_enabled FROM hub.training_quiz_reminder_preferences p WHERE p.learner_id=v_learner;
        END IF;
        IF _expires<=clock_timestamp() THEN RAISE EXCEPTION 'training_exact_reminder_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('enabled',coalesce(v_enabled,false));
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_exact_reminder_denied' USING ERRCODE='42501';
      END $preference$;

      REVOKE ALL ON FUNCTION
        hub.mobile_training_academy_lesson_reminders_exact(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,boolean),
        hub.mobile_training_academy_reminder_preference(uuid,bigint,uuid,text,text,timestamptz,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_delivery_release WHERE academy_exact_reminders_enabled)
          THEN RAISE EXCEPTION 'training_exact_reminders_disable_before_rollback'; END IF;
      END $protect$;
      DROP FUNCTION hub.mobile_training_academy_lesson_reminders_exact(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,boolean);
      DROP FUNCTION hub.mobile_training_academy_reminder_preference(uuid,bigint,uuid,text,text,timestamptz,text);
      ALTER TABLE hub.training_delivery_release DROP COLUMN academy_exact_reminders_enabled;
      """);
}
