using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208235900_TrainingHubAcademyLessonContinuationFinishBoundary")]
public sealed class TrainingHubAcademyLessonContinuationFinishBoundary : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          ALTER TABLE hub.training_delivery_release
            ADD COLUMN academy_lesson_continuation_finish_enabled boolean NOT NULL DEFAULT false;
          """);
        // Preserve the guarded #884 canonical authority, without retaining its outward grant.
        migrationBuilder.Sql(ReadSql.Replace(
                "CREATE OR REPLACE FUNCTION hub.mobile_training_academy_lesson_continue_read(",
                "CREATE FUNCTION hub.read_training_academy_lesson_continuation_private(", StringComparison.Ordinal)
            .Replace("VOLATILE SECURITY DEFINER", "VOLATILE SECURITY INVOKER", StringComparison.Ordinal));
        migrationBuilder.Sql("""
          REVOKE ALL ON FUNCTION hub.read_training_academy_lesson_continuation_private(
            uuid,bigint,uuid,text,text,timestamptz,uuid,uuid) FROM PUBLIC;
          """);
        // Retry stays authorized after the exact receipt makes the outward read terminal.
        migrationBuilder.Sql(FinishSql.Replace("hub.mobile_training_academy_lesson_continue_read(",
            "hub.read_training_academy_lesson_continuation_private(", StringComparison.Ordinal));
        migrationBuilder.Sql(BoundarySql);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          DO $protect$ BEGIN
            LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
            LOCK TABLE hub.training_academy_lesson_finish_receipts IN ACCESS EXCLUSIVE MODE;
            IF EXISTS(SELECT 1 FROM hub.training_delivery_release WHERE academy_lesson_continuation_finish_enabled)
              OR EXISTS(SELECT 1 FROM hub.training_academy_lesson_finish_receipts)
              THEN RAISE EXCEPTION 'training_lesson_finish_boundary_requires_forward_recovery'; END IF;
          END $protect$;
          """);
        migrationBuilder.Sql(ReadSql);
        migrationBuilder.Sql(FinishSql);
        migrationBuilder.Sql("""
          DROP FUNCTION hub.mobile_training_academy_lesson_continue_finish(
            uuid,bigint,uuid,text,text,timestamptz,uuid,uuid);
          DROP FUNCTION hub.read_training_academy_lesson_continuation_private(
            uuid,bigint,uuid,text,text,timestamptz,uuid,uuid);
          ALTER TABLE hub.training_delivery_release DROP COLUMN academy_lesson_continuation_finish_enabled;
          """);
    }

    private const string BoundarySql = """
      -- Keep the function identity and existing granted caller, but never
      -- emit the body once its exact receipt exists, even after disabling finish.
      CREATE OR REPLACE FUNCTION hub.mobile_training_academy_lesson_continue_read(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _assignment uuid,_expected_version uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE v_current jsonb;
      BEGIN
        v_current:=hub.read_training_academy_lesson_continuation_private(_sid,_generation,_identity,
          _phone,_role,_expires,_assignment,_expected_version);
        -- The helper retains the canonical per-learner transaction lock.
        IF EXISTS(SELECT 1 FROM hub.training_academy_lesson_finish_receipts f
              WHERE f.assignment_id=_assignment AND f.unit_version_id=_expected_version)
          OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_lesson_continuation_denied' USING ERRCODE='42501'; END IF;
        RETURN v_current;
      END $read$;

      CREATE FUNCTION hub.mobile_training_academy_lesson_continue_finish(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _assignment uuid,_expected_version uuid
      ) RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $finish$
      BEGIN
        IF _role IS DISTINCT FROM 'player' OR _assignment IS NULL OR _expected_version IS NULL
          THEN RAISE EXCEPTION 'training_lesson_finish_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
            AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.academy_lesson_start_enabled
            AND r.academy_lesson_continuation_finish_enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_lesson_finish_disabled' USING ERRCODE='55000'; END IF;
        PERFORM hub.finish_training_academy_lesson_continuation(
          _sid,_generation,_identity,_phone,_role,_expires,_assignment,_expected_version);
      END $finish$;
      REVOKE ALL ON FUNCTION hub.mobile_training_academy_lesson_continue_finish(
        uuid,bigint,uuid,text,text,timestamptz,uuid,uuid) FROM PUBLIC;
      """;

    private const string ReadSql = """
      CREATE OR REPLACE FUNCTION hub.mobile_training_academy_lesson_continue_read(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _assignment uuid,_expected_version uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $continue$
      DECLARE
        v_owner CONSTANT text:='lefteria_fc_academy';
        v_gate_player text;v_current jsonb;v_lesson jsonb;v_player text;v_birth date;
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
        -- Lock this exact holder before the canonical classifier can
        -- lock any existing profile or approved placement row.
        SELECT c.academy_player_id INTO STRICT v_gate_player
          FROM hub.resolve_training_session_candidate(_sid,_generation,_identity,
            _phone,_role,_expires,v_owner) c WHERE c.kind='academy_player';
        PERFORM hub.lock_training_academy_dob_read(v_gate_player);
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
        IF v_player IS DISTINCT FROM v_gate_player THEN
          RAISE EXCEPTION 'training_lesson_continuation_denied' USING ERRCODE='42501'; END IF;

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
      """;

    private const string FinishSql = """
      CREATE OR REPLACE FUNCTION hub.finish_training_academy_lesson_continuation(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _assignment uuid,_expected_version uuid
      ) RETURNS timestamptz LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $finish$
      DECLARE v_started timestamptz;v_now timestamptz;v_completed timestamptz;
      BEGIN
        IF _role IS DISTINCT FROM 'player' OR _expires IS NULL OR NOT isfinite(_expires)
          OR _assignment IS NULL OR _expected_version IS NULL
          THEN RAISE EXCEPTION 'training_lesson_finish_denied' USING ERRCODE='42501'; END IF;

        -- The canonical continuation authorization checks the exact pair
        -- and retains the learner, review, verified DOB and session locks.
        -- Its lesson body is discarded; this function returns only a receipt
        -- timestamp to the owner, and no existing read behavior changes.
        PERFORM hub.mobile_training_academy_lesson_continue_read(_sid,_generation,_identity,
          _phone,_role,_expires,_assignment,_expected_version);
        SELECT s.started_at INTO STRICT v_started
          FROM hub.training_academy_lesson_starts s
          WHERE s.assignment_id=_assignment AND s.unit_version_id=_expected_version FOR SHARE;
        v_now:=clock_timestamp();
        IF _expires<=v_now OR NOT isfinite(v_started) OR v_started>v_now
          THEN RAISE EXCEPTION 'training_lesson_finish_denied' USING ERRCODE='42501'; END IF;

        -- Repeated authorized calls retain the original completion time.
        INSERT INTO hub.training_academy_lesson_finish_receipts(assignment_id,unit_version_id,completed_at)
          VALUES(_assignment,_expected_version,v_now) ON CONFLICT(assignment_id) DO NOTHING;
        SELECT f.completed_at INTO STRICT v_completed
          FROM hub.training_academy_lesson_finish_receipts f
          WHERE f.assignment_id=_assignment AND f.unit_version_id=_expected_version;
        IF _expires<=clock_timestamp() OR v_completed<v_started OR v_completed>v_now
          THEN RAISE EXCEPTION 'training_lesson_finish_denied' USING ERRCODE='42501'; END IF;
        RETURN v_completed;
      EXCEPTION WHEN insufficient_privilege OR no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_lesson_finish_denied' USING ERRCODE='42501';
      END $finish$;
      """;
}
