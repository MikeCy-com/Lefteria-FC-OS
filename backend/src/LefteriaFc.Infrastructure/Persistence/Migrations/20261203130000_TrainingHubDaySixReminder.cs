using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203130000_TrainingHubDaySixReminder")]
public sealed class TrainingHubDaySixReminder : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      ALTER TABLE hub.training_delivery_release ADD COLUMN quiz_reminders_enabled boolean NOT NULL DEFAULT false;
      CREATE TABLE hub.training_quiz_reminder_preferences (
        learner_id uuid PRIMARY KEY REFERENCES hub.training_learners(id) ON DELETE RESTRICT,
        enabled boolean NOT NULL,
        changed_at timestamptz NOT NULL CHECK(isfinite(changed_at))
      );
      CREATE TABLE hub.training_quiz_reminders (
        learner_id uuid NOT NULL REFERENCES hub.training_quiz_reminder_preferences(learner_id) ON DELETE RESTRICT,
        unit_number integer NOT NULL CHECK(unit_number BETWEEN 1 AND 520),
        assignment_id uuid NOT NULL,
        unit_version_id uuid NOT NULL,
        surfaced_at timestamptz NOT NULL CHECK(isfinite(surfaced_at)),
        PRIMARY KEY(learner_id,unit_number),
        FOREIGN KEY(assignment_id,unit_version_id)
          REFERENCES hub.training_learner_units(id,unit_version_id) ON DELETE RESTRICT
      );
      CREATE INDEX training_quiz_reminders_exact_assignment ON hub.training_quiz_reminders(assignment_id,unit_version_id);
      CREATE TRIGGER training_quiz_reminder_immutable BEFORE UPDATE OR DELETE
        ON hub.training_quiz_reminders FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      ALTER TABLE hub.training_quiz_reminder_preferences ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_quiz_reminders ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_quiz_reminder_preferences,hub.training_quiz_reminders FROM PUBLIC;

      CREATE FUNCTION hub.mobile_training_delivery_with_reminders(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_locale text,_assignment uuid,_version uuid,_answers jsonb,_enabled boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $reminder$
      DECLARE v_page jsonb;v_enrollment jsonb;v_learner uuid;v_assignment uuid;v_version uuid;
        v_unit integer;v_preference boolean:=false;v_show boolean:=false;v_now timestamptz;
      BEGIN
        IF (_operation='set_reminders' AND
            (_enabled IS NULL OR _locale IS NOT NULL OR _assignment IS NOT NULL OR _version IS NOT NULL OR _answers IS NOT NULL))
           OR (_operation IS DISTINCT FROM 'set_reminders' AND _enabled IS NOT NULL)
          THEN RAISE EXCEPTION 'training_reminder_invalid' USING ERRCODE='22023'; END IF;
        v_page:=hub.mobile_training_delivery_with_quiz_notice(_sid,_generation,_identity,_phone,_role,_expires,
          CASE WHEN _operation='set_reminders' THEN 'read' ELSE _operation END,_locale,_assignment,_version,_answers);
        IF _operation IN ('assessment','submit') THEN RETURN v_page; END IF;
        -- The base facade validates the session and locks the approved release
        -- and its reviewers; prefer a separate opt-in for this in-app feature.
        IF NOT EXISTS(SELECT 1 FROM hub.training_delivery_release r WHERE r.singleton AND r.quiz_reminders_enabled) THEN
          IF _operation='set_reminders' THEN RAISE EXCEPTION 'training_reminders_disabled' USING ERRCODE='55000'; END IF;
          RETURN v_page;
        END IF;
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled' THEN
          IF _operation='set_reminders' THEN RAISE EXCEPTION 'training_reminder_denied' USING ERRCODE='42501'; END IF;
          RETURN v_page;
        END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-learner-unit:'||v_learner::text,0));
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_reminder_denied' USING ERRCODE='42501'; END IF;
        IF _operation='set_reminders' THEN
          INSERT INTO hub.training_quiz_reminder_preferences AS p(learner_id,enabled,changed_at)
            VALUES(v_learner,_enabled,v_now) ON CONFLICT(learner_id) DO UPDATE
            SET enabled=EXCLUDED.enabled,changed_at=EXCLUDED.changed_at WHERE p.enabled IS DISTINCT FROM EXCLUDED.enabled;
        END IF;
        SELECT p.enabled INTO v_preference FROM hub.training_quiz_reminder_preferences p WHERE p.learner_id=v_learner;
        v_page:=v_page||jsonb_build_object('quiz_reminders_enabled',coalesce(v_preference,false));
        IF v_page->>'status' IS DISTINCT FROM 'released' THEN RETURN v_page; END IF;
        -- In-app only, so no worker wakes an inactive learner or contacts a
        -- provider. The same fresh authorized read that verifies assignment,
        -- current material and assessment also creates the single notice.
        IF v_preference IS TRUE AND v_page->'assessment'='null'::jsonb
            AND v_now >= (v_page->>'released_at')::timestamptz+interval '144 hours' THEN
          v_assignment:=(v_page->>'assignment_id')::uuid;
          v_version:=(v_page->>'unit_version_id')::uuid;
          v_unit:=(v_page->>'unit_number')::integer;
          INSERT INTO hub.training_quiz_reminders(learner_id,unit_number,assignment_id,unit_version_id,surfaced_at)
            SELECT a.learner_id,a.unit_number,a.id,a.unit_version_id,v_now FROM hub.training_learner_units a
              WHERE a.id=v_assignment AND a.unit_version_id=v_version
                AND a.learner_id=v_learner AND a.unit_number=v_unit
            ON CONFLICT(learner_id,unit_number) DO NOTHING;
          v_show:=EXISTS(SELECT 1 FROM hub.training_quiz_reminders n WHERE n.learner_id=v_learner
            AND n.unit_number=v_unit AND n.assignment_id=v_assignment AND n.unit_version_id=v_version);
        END IF;
        RETURN v_page||jsonb_build_object('quiz_reminder',v_show);
      END $reminder$;
      REVOKE ALL ON FUNCTION hub.mobile_training_delivery_with_reminders(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb,boolean)
        FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_quiz_reminders) OR EXISTS(SELECT 1 FROM hub.training_quiz_reminder_preferences)
          THEN RAISE EXCEPTION 'training_quiz_reminder_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.mobile_training_delivery_with_reminders(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb,boolean);
      DROP TABLE hub.training_quiz_reminders,hub.training_quiz_reminder_preferences;
      ALTER TABLE hub.training_delivery_release DROP COLUMN quiz_reminders_enabled;
      """);
}
