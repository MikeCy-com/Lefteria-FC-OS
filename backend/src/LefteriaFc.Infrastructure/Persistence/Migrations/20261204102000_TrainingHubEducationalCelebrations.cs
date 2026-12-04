using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204102000_TrainingHubEducationalCelebrations")]
public sealed class TrainingHubEducationalCelebrations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Acknowledgements are separate from sporting trophies and never
      -- constitute an award. Only current server-verified earned codes
      -- can be acknowledged by their own eligible learner.
      CREATE TABLE hub.training_educational_achievement_seen (
        learner_id uuid NOT NULL REFERENCES hub.training_enrollments(learner_id) ON DELETE RESTRICT,
        catalog_version integer NOT NULL CHECK(catalog_version=1),
        code text NOT NULL CHECK(code IN ('first_lesson','first_assessment','learning_consistency',
          'football_scholar','first_football_iq','football_iq_explorer','football_iq_scholar')),
        seen_at timestamptz NOT NULL DEFAULT clock_timestamp() CHECK(isfinite(seen_at)),
        PRIMARY KEY(learner_id,catalog_version,code)
      );
      ALTER TABLE hub.training_educational_achievement_seen ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON TABLE hub.training_educational_achievement_seen FROM PUBLIC;
      CREATE TRIGGER training_educational_achievement_seen_immutable BEFORE UPDATE OR DELETE
        ON hub.training_educational_achievement_seen FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.training_educational_celebrations(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_code text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $celebrations$
      DECLARE v_badges jsonb;v_enrollment jsonb;v_learner uuid;v_unseen jsonb;
      BEGIN
        IF _operation IS NULL OR _operation NOT IN ('read','ack')
          OR (_operation='read' AND _code IS NOT NULL)
          OR (_operation='ack' AND (_code IS NULL OR _code NOT IN
            ('first_lesson','first_assessment','learning_consistency','football_scholar',
             'first_football_iq','football_iq_explorer','football_iq_scholar')))
          THEN RAISE EXCEPTION 'training_celebration_invalid' USING ERRCODE='22023'; END IF;
        -- Reuse the current release gate, role/session check and evidence
        -- projection. No client-supplied learner, badge progress or grade.
        v_badges:=hub.read_training_educational_achievements(_sid,_generation,_identity,_phone,_role,_expires);
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          THEN RAISE EXCEPTION 'training_celebration_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        IF v_learner IS NULL OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_celebration_denied' USING ERRCODE='42501'; END IF;
        IF _operation='ack' THEN
          IF NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_badges->'items') x
            WHERE x->>'code'=_code AND x->>'earned'='true')
            THEN RAISE EXCEPTION 'training_celebration_not_earned' USING ERRCODE='40001'; END IF;
          INSERT INTO hub.training_educational_achievement_seen(learner_id,catalog_version,code)
            VALUES(v_learner,1,_code) ON CONFLICT(learner_id,catalog_version,code) DO NOTHING;
        END IF;
        SELECT coalesce(jsonb_agg(x.item->>'code' ORDER BY x.ordinality),'[]'::jsonb) INTO v_unseen
          FROM jsonb_array_elements(v_badges->'items') WITH ORDINALITY AS x(item,ordinality)
          WHERE x.item->>'earned'='true' AND NOT EXISTS(
            SELECT 1 FROM hub.training_educational_achievement_seen s WHERE s.learner_id=v_learner
              AND s.catalog_version=1 AND s.code=x.item->>'code');
        IF _expires<=clock_timestamp() THEN RAISE EXCEPTION 'training_celebration_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('status','available','catalog_version',1,'unseen',v_unseen);
      END $celebrations$;
      REVOKE ALL ON FUNCTION hub.training_educational_celebrations(uuid,bigint,uuid,text,text,timestamptz,text,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_educational_achievement_seen)
          THEN RAISE EXCEPTION 'training_celebration_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.training_educational_celebrations(uuid,bigint,uuid,text,text,timestamptz,text,text);
      DROP TABLE hub.training_educational_achievement_seen;
      """);
}
