using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261224030000_TrainingHubPackItemEvidence")]
public sealed class TrainingHubPackItemEvidence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Private ordinary pack item evidence. Existing scalar delivery shape
      -- guard remains in force. No prepared pack can be assigned in this slice.
      CREATE TABLE hub.training_pack_item_starts (
        assignment_id uuid NOT NULL,
        unit_version_id uuid NOT NULL,
        sequence integer NOT NULL,
        started_at timestamptz NOT NULL CHECK(isfinite(started_at)),
        PRIMARY KEY(assignment_id,unit_version_id,sequence),
        FOREIGN KEY(assignment_id,unit_version_id)
          REFERENCES hub.training_learner_units(id,unit_version_id) ON DELETE RESTRICT,
        CONSTRAINT training_pack_start_membership_fk FOREIGN KEY(unit_version_id,sequence)
          REFERENCES hub.training_unit_pack_items(unit_version_id,sequence) ON DELETE RESTRICT
      );
      CREATE TABLE hub.training_pack_item_completions (
        assignment_id uuid NOT NULL,
        unit_version_id uuid NOT NULL,
        sequence integer NOT NULL,
        completed_at timestamptz NOT NULL CHECK(isfinite(completed_at)),
        PRIMARY KEY(assignment_id,unit_version_id,sequence),
        FOREIGN KEY(assignment_id,unit_version_id,sequence)
          REFERENCES hub.training_pack_item_starts(assignment_id,unit_version_id,sequence) ON DELETE RESTRICT
      );
      ALTER TABLE hub.training_pack_item_starts ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_pack_item_completions ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_pack_item_starts,hub.training_pack_item_completions FROM PUBLIC;

      -- Neither trigger accepts a supplied timestamp. The future reviewed
      -- writer will supply keys only, after its own learner lock/recheck.
      CREATE FUNCTION hub.stamp_training_pack_item_start()
      RETURNS trigger LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $start$
      DECLARE v_release timestamptz;
      BEGIN
        IF NEW.started_at IS NOT NULL THEN
          RAISE EXCEPTION 'training_pack_start_time_server_only' USING ERRCODE='22023'; END IF;
        SELECT released_at INTO v_release FROM hub.training_learner_units
          WHERE id=NEW.assignment_id AND unit_version_id=NEW.unit_version_id;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'training_pack_start_assignment_missing' USING ERRCODE='23503'; END IF;
        NEW.started_at:=clock_timestamp();
        IF NOT isfinite(NEW.started_at) OR NEW.started_at<v_release THEN
          RAISE EXCEPTION 'training_pack_start_before_release' USING ERRCODE='22023'; END IF;
        RETURN NEW;
      END $start$;
      CREATE FUNCTION hub.stamp_training_pack_item_completion()
      RETURNS trigger LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $completion$
      DECLARE v_started timestamptz;
      BEGIN
        IF NEW.completed_at IS NOT NULL THEN
          RAISE EXCEPTION 'training_pack_completion_time_server_only' USING ERRCODE='22023'; END IF;
        SELECT started_at INTO v_started FROM hub.training_pack_item_starts
          WHERE assignment_id=NEW.assignment_id AND unit_version_id=NEW.unit_version_id AND sequence=NEW.sequence;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'training_pack_completion_start_missing' USING ERRCODE='23503'; END IF;
        NEW.completed_at:=clock_timestamp();
        IF NOT isfinite(NEW.completed_at) OR NEW.completed_at<v_started THEN
          RAISE EXCEPTION 'training_pack_completion_before_start' USING ERRCODE='22023'; END IF;
        RETURN NEW;
      END $completion$;
      REVOKE ALL ON FUNCTION hub.stamp_training_pack_item_start(),hub.stamp_training_pack_item_completion() FROM PUBLIC;
      CREATE TRIGGER training_pack_item_start_stamp BEFORE INSERT ON hub.training_pack_item_starts
        FOR EACH ROW EXECUTE FUNCTION hub.stamp_training_pack_item_start();
      CREATE TRIGGER training_pack_item_completion_stamp BEFORE INSERT ON hub.training_pack_item_completions
        FOR EACH ROW EXECUTE FUNCTION hub.stamp_training_pack_item_completion();
      CREATE TRIGGER training_pack_item_start_immutable BEFORE UPDATE OR DELETE ON hub.training_pack_item_starts
        FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_pack_item_completion_immutable BEFORE UPDATE OR DELETE ON hub.training_pack_item_completions
        FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_pack_item_start_no_truncate BEFORE TRUNCATE ON hub.training_pack_item_starts
        FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_pack_item_completion_no_truncate BEFORE TRUNCATE ON hub.training_pack_item_completions
        FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      LOCK TABLE hub.training_pack_item_starts,hub.training_pack_item_completions IN ACCESS EXCLUSIVE MODE;
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_pack_item_starts)
          OR EXISTS(SELECT 1 FROM hub.training_pack_item_completions)
          THEN RAISE EXCEPTION 'Preserve pack item evidence using forward recovery.' USING ERRCODE='55000'; END IF;
      END $guard$;
      DROP TABLE hub.training_pack_item_completions;
      DROP TABLE hub.training_pack_item_starts;
      DROP FUNCTION hub.stamp_training_pack_item_completion();
      DROP FUNCTION hub.stamp_training_pack_item_start();
      """);
}
