using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204133000_TrainingHubMaterialAcknowledgment")]
public sealed class TrainingHubMaterialAcknowledgment : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- A private optional reading acknowledgment is not a grade, trophy,
      -- proof of comprehension, or device/provider delivery receipt.
      CREATE TABLE hub.training_material_acknowledgments(
        assignment_id uuid NOT NULL,
        unit_version_id uuid NOT NULL,
        revision_id uuid NOT NULL REFERENCES hub.revisions(id) ON DELETE RESTRICT,
        acknowledged_at timestamptz NOT NULL DEFAULT clock_timestamp() CHECK(isfinite(acknowledged_at)),
        PRIMARY KEY(assignment_id,revision_id),
        FOREIGN KEY(assignment_id,unit_version_id)
          REFERENCES hub.training_learner_units(id,unit_version_id) ON DELETE RESTRICT
      );
      ALTER TABLE hub.training_material_acknowledgments ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_material_acknowledgments FROM PUBLIC;

      CREATE FUNCTION hub.training_passing_material_acknowledgment(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_assignment uuid,_unit uuid,_revision uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $ack$
      DECLARE v_material jsonb;v_assignment uuid;v_unit uuid;v_revision uuid;
      BEGIN
        IF _operation IS NULL OR _operation NOT IN ('read','acknowledge')
          OR (_operation='read' AND (_assignment IS NOT NULL OR _unit IS NOT NULL OR _revision IS NOT NULL))
          OR (_operation='acknowledge' AND (_assignment IS NULL OR _unit IS NULL OR _revision IS NULL
            OR _assignment='00000000-0000-0000-0000-000000000000'
            OR _unit='00000000-0000-0000-0000-000000000000'
            OR _revision='00000000-0000-0000-0000-000000000000'))
          THEN RAISE EXCEPTION 'training_material_ack_invalid' USING ERRCODE='22023'; END IF;
        -- Derive the target from current session, recommendation, assignment
        -- and exact approved material. Never authorize a caller-selected row.
        v_material:=hub.read_training_passing_material(_sid,_generation,_identity,_phone,_role,_expires);
        IF _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_material_ack_denied' USING ERRCODE='42501'; END IF;
        IF v_material->>'status' IS DISTINCT FROM 'optional_material' THEN
          IF _operation='acknowledge'
            THEN RAISE EXCEPTION 'training_material_ack_stale' USING ERRCODE='40001'; END IF;
          RETURN '{"status":"no_material"}'::jsonb;
        END IF;
        v_assignment:=(v_material->>'assignment_id')::uuid;
        v_unit:=(v_material->>'unit_version_id')::uuid;
        v_revision:=(v_material->>'revision_id')::uuid;
        IF _operation='acknowledge' THEN
          IF _assignment IS DISTINCT FROM v_assignment OR _unit IS DISTINCT FROM v_unit
            OR _revision IS DISTINCT FROM v_revision
            THEN RAISE EXCEPTION 'training_material_ack_stale' USING ERRCODE='40001'; END IF;
          INSERT INTO hub.training_material_acknowledgments(assignment_id,unit_version_id,revision_id)
            VALUES(v_assignment,v_unit,v_revision) ON CONFLICT(assignment_id,revision_id) DO NOTHING;
        END IF;
        RETURN jsonb_build_object('status','available','assignment_id',v_assignment,
          'unit_version_id',v_unit,'revision_id',v_revision,'acknowledged',EXISTS(
            SELECT 1 FROM hub.training_material_acknowledgments a
            WHERE a.assignment_id=v_assignment AND a.unit_version_id=v_unit AND a.revision_id=v_revision));
      END $ack$;
      REVOKE ALL ON FUNCTION hub.training_passing_material_acknowledgment(
        uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid) FROM PUBLIC;
      -- Owner-only until a reviewed mobile API boundary and grants exist.
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_material_acknowledgments)
          THEN RAISE EXCEPTION 'training_material_ack_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.training_passing_material_acknowledgment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid);
      DROP TABLE hub.training_material_acknowledgments;
      """);
}
