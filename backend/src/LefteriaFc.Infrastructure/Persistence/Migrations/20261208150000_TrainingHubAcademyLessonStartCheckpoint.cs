using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208150000_TrainingHubAcademyLessonStartCheckpoint")]
public sealed class TrainingHubAcademyLessonStartCheckpoint : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- A release (including worker releases), ordinary reads and notices are
      -- not learner consent to start. Do not infer or backfill any checkpoint.
      CREATE TABLE hub.training_academy_lesson_starts (
        assignment_id uuid PRIMARY KEY,
        unit_version_id uuid NOT NULL,
        started_at timestamptz NOT NULL CHECK(isfinite(started_at)),
        FOREIGN KEY(assignment_id,unit_version_id)
          REFERENCES hub.training_learner_units(id,unit_version_id) ON DELETE RESTRICT
      );
      ALTER TABLE hub.training_academy_lesson_starts ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_academy_lesson_starts FROM PUBLIC;
      CREATE TRIGGER training_academy_lesson_start_immutable
        BEFORE UPDATE OR DELETE ON hub.training_academy_lesson_starts
        FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_academy_lesson_start_no_truncate
        BEFORE TRUNCATE ON hub.training_academy_lesson_starts
        FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- Private owner-invoked primitive only; no route, role grant or
      -- change to the existing enrollment/delivery commands in this slice.
      CREATE FUNCTION hub.start_training_academy_lesson(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _assignment uuid,_expected_version uuid
      ) RETURNS timestamptz LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $start$
      DECLARE v_owner CONSTANT text:='lefteria_fc_academy';
        v_current jsonb;v_player text;v_birth date;v_today date;v_now timestamptz;v_started timestamptz;
      BEGIN
        IF _role IS DISTINCT FROM 'player' OR _assignment IS NULL OR _expected_version IS NULL
          THEN RAISE EXCEPTION 'training_lesson_start_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);

        -- The normal database delivery gate, without calling the notice
        -- wrappers that surface or consume a learner's pending notice.
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
          WHERE r.singleton AND r.enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_delivery_disabled' USING ERRCODE='55000'; END IF;

        -- The private read acquires the learner transaction lock, rechecks
        -- live enrollment, and verifies the latest attempt and reviewed source.
        -- Its locks remain held through the checkpoint insert.
        v_current:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,
          'read',NULL,NULL,NULL);
        IF v_current->>'status' IS DISTINCT FROM 'released'
          OR (v_current->>'assignment_id')::uuid IS DISTINCT FROM _assignment
          OR (v_current->>'unit_version_id')::uuid IS DISTINCT FROM _expected_version
          OR (v_current->'lesson_completed_at') IS DISTINCT FROM 'null'::jsonb
          THEN RAISE EXCEPTION 'training_lesson_start_denied' USING ERRCODE='42501'; END IF;

        SELECT l.academy_player_id INTO STRICT v_player
          FROM hub.training_learner_units a JOIN hub.training_learners l ON l.id=a.learner_id
          WHERE a.id=_assignment AND a.unit_version_id=_expected_version
            AND l.kind='academy_player' AND l.organization_id=v_owner FOR SHARE OF a,l;

        -- Same private correction/approved placement precedence as the
        -- Academy classifier. No caller-supplied age, profile or clock.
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

        -- Sample once, after all authority locks. A waiter crossing Cyprus
        -- midnight cannot stamp a start for the previous day.
        v_now:=clock_timestamp();
        v_today:=(v_now AT TIME ZONE 'Asia/Nicosia')::date;
        IF _expires<=v_now OR (v_current->>'released_at')::timestamptz>v_now
          OR v_birth IS NULL OR NOT isfinite(v_birth) OR v_birth>v_today
          OR extract(year FROM age(v_today,v_birth)) NOT BETWEEN 6 AND 17
          THEN RAISE EXCEPTION 'training_lesson_start_denied' USING ERRCODE='42501'; END IF;

        -- Retries keep the original timestamp. At/after the cutoff this
        -- command always denies; continuing a started lesson is separate.
        INSERT INTO hub.training_academy_lesson_starts(assignment_id,unit_version_id,started_at)
          VALUES(_assignment,_expected_version,v_now) ON CONFLICT(assignment_id) DO NOTHING;
        SELECT s.started_at INTO STRICT v_started FROM hub.training_academy_lesson_starts s
          WHERE s.assignment_id=_assignment AND s.unit_version_id=_expected_version;
        RETURN v_started;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_lesson_start_denied' USING ERRCODE='42501';
      END $start$;
      REVOKE ALL ON FUNCTION hub.start_training_academy_lesson(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        LOCK TABLE hub.training_academy_lesson_starts IN ACCESS EXCLUSIVE MODE;
        IF EXISTS(SELECT 1 FROM hub.training_academy_lesson_starts)
          THEN RAISE EXCEPTION 'training_academy_lesson_start_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.start_training_academy_lesson(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid);
      DROP TABLE hub.training_academy_lesson_starts;
      """);
}
