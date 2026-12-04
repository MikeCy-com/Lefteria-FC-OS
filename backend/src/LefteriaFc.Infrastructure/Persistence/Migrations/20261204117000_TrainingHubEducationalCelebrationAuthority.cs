using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204117000_TrainingHubEducationalCelebrationAuthority")]
public sealed class TrainingHubEducationalCelebrationAuthority : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Acknowledgment is not award evidence. It is an independent, durable
      -- per-learner receipt; never use sporting trophy or local storage keys.
      CREATE TABLE hub.training_educational_celebration_receipts (
        learner_id uuid NOT NULL REFERENCES hub.training_learners(id) ON DELETE RESTRICT,
        catalog_version integer NOT NULL CHECK(catalog_version=1),
        code text NOT NULL CHECK(code IN ('first_lesson','first_assessment','learning_consistency',
          'football_scholar','first_football_iq','football_iq_explorer','football_iq_scholar')),
        acknowledged_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY(learner_id,catalog_version,code)
      );
      ALTER TABLE hub.training_educational_celebration_receipts ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_educational_celebration_receipts FROM PUBLIC;

      CREATE FUNCTION hub.training_educational_celebrations(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_operation text,_code text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $celebration$
      DECLARE v_awards jsonb;v_enrollment jsonb;v_learner uuid;v_pending jsonb;
      BEGIN
        -- All authorization and evidence are checked against the exact
        -- session and current enrollment, not against a submitted learner ID.
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS NULL OR _role NOT IN ('player','fan')
          THEN RAISE EXCEPTION 'training_celebration_denied' USING ERRCODE='42501'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('read','acknowledge')
          OR (_operation='read' AND _code IS NOT NULL)
          OR (_operation='acknowledge' AND (_code IS NULL OR _code NOT IN
            ('first_lesson','first_assessment','learning_consistency','football_scholar',
             'first_football_iq','football_iq_explorer','football_iq_scholar')))
          THEN RAISE EXCEPTION 'training_celebration_invalid' USING ERRCODE='22023'; END IF;
        v_awards:=hub.read_training_educational_achievements(_sid,_generation,_identity,_phone,_role,_expires);
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          THEN RAISE EXCEPTION 'training_celebration_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        IF v_learner IS NULL OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_celebration_denied' USING ERRCODE='42501'; END IF;
        IF _operation='acknowledge' THEN
          IF NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_awards->'items') i
            WHERE i->>'code'=_code AND i->'earned'='true'::jsonb)
            THEN RAISE EXCEPTION 'training_celebration_denied' USING ERRCODE='42501'; END IF;
          -- Atomic and idempotent even when two devices acknowledge
          -- simultaneously; the original receipt time is preserved.
          INSERT INTO hub.training_educational_celebration_receipts(learner_id,catalog_version,code)
            VALUES(v_learner,1,_code) ON CONFLICT(learner_id,catalog_version,code) DO NOTHING;
        END IF;
        SELECT coalesce(jsonb_agg(i.item->>'code' ORDER BY i.sequence),'[]'::jsonb)
          INTO v_pending FROM jsonb_array_elements(v_awards->'items') WITH ORDINALITY AS i(item,sequence)
          WHERE i.item->'earned'='true'::jsonb AND NOT EXISTS(
            SELECT 1 FROM hub.training_educational_celebration_receipts r
              WHERE r.learner_id=v_learner AND r.catalog_version=1 AND r.code=i.item->>'code');
        IF _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_celebration_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('status','available','catalog_version',1,'pending',v_pending);
      END $celebration$;
      REVOKE ALL ON FUNCTION hub.training_educational_celebrations(uuid,bigint,uuid,text,text,timestamptz,text,text)
        FROM PUBLIC;
      -- No runtime grant or HTTP route in this authority migration.
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_educational_celebration_receipts)
          THEN RAISE EXCEPTION 'training_celebration_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.training_educational_celebrations(uuid,bigint,uuid,text,text,timestamptz,text,text);
      DROP TABLE hub.training_educational_celebration_receipts;
      """);
}
