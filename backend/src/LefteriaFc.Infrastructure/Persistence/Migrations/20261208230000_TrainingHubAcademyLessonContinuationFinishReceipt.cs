using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208230000_TrainingHubAcademyLessonContinuationFinishReceipt")]
public sealed class TrainingHubAcademyLessonContinuationFinishReceipt : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- This evidence is not an ordinary youth completion. Keeping it
      -- separate prevents any quiz, lesson advance, notice or award effects.
      CREATE TABLE hub.training_academy_lesson_finish_receipts (
        assignment_id uuid PRIMARY KEY
          REFERENCES hub.training_academy_lesson_starts(assignment_id) ON DELETE RESTRICT,
        unit_version_id uuid NOT NULL,
        completed_at timestamptz NOT NULL CHECK(isfinite(completed_at)),
        FOREIGN KEY(assignment_id,unit_version_id)
          REFERENCES hub.training_learner_units(id,unit_version_id) ON DELETE RESTRICT
      );
      ALTER TABLE hub.training_academy_lesson_finish_receipts ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_academy_lesson_finish_receipts FROM PUBLIC;
      CREATE TRIGGER training_academy_lesson_finish_receipt_immutable
        BEFORE UPDATE OR DELETE ON hub.training_academy_lesson_finish_receipts
        FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_academy_lesson_finish_receipt_no_truncate
        BEFORE TRUNCATE ON hub.training_academy_lesson_finish_receipts
        FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.finish_training_academy_lesson_continuation(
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
      REVOKE ALL ON FUNCTION hub.finish_training_academy_lesson_continuation(
        uuid,bigint,uuid,text,text,timestamptz,uuid,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        LOCK TABLE hub.training_academy_lesson_finish_receipts IN ACCESS EXCLUSIVE MODE;
        IF EXISTS(SELECT 1 FROM hub.training_academy_lesson_finish_receipts)
          THEN RAISE EXCEPTION 'training_academy_lesson_finish_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.finish_training_academy_lesson_continuation(
        uuid,bigint,uuid,text,text,timestamptz,uuid,uuid);
      DROP TABLE hub.training_academy_lesson_finish_receipts;
      """);
}
