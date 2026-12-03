using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203163000_TrainingHubPassingMaterial")]
public sealed class TrainingHubPassingMaterial : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Owner-only optional supplemental reading. Reuse the current private
      -- recommendation; no supplied focus, learner, age or content selector.
      CREATE FUNCTION hub.read_training_passing_material(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $material$
      DECLARE v_rec jsonb;v_unit hub.training_unit_versions%ROWTYPE;v_item record;
      BEGIN
        v_rec:=hub.read_training_passing_recommendation(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_rec->>'status' IS DISTINCT FROM 'optional_practice' THEN
          RETURN jsonb_build_object('status','no_material','policy_version',1);
        END IF;
        SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=(v_rec->>'unit_version_id')::uuid;
        -- Provenance is the completed generic AI brief, not guessed from
        -- title, body, raw performance or untrusted client text.
        SELECT c.id AS content_id,r.id AS revision_id,c.title,r.body_text AS body
        INTO v_item
        FROM hub.current_training_lesson_bands(v_unit.policy_version,v_unit.age_band) e
        JOIN hub.content c ON c.id=e.content_id
        JOIN hub.revisions r ON r.id=e.revision_id AND r.content_id=c.id
        JOIN hub.ai_education_briefs b ON b.content_id=c.id
        WHERE e.locale=v_unit.locale AND e.topic='passing'
          AND b.organization_id='lefteria_fc_academy' AND b.audience='player'
          AND b.status='completed' AND b.completed_at<=clock_timestamp()
          AND b.language=v_unit.locale AND b.topic=v_rec->>'focus'
          AND c.kind='article' AND c.provenance='ai' AND NOT c.audience_parent
          AND c.age_min=b.age_min AND c.age_max=b.age_max
          AND length(c.title) BETWEEN 8 AND 180 AND length(r.body_text) BETWEEN 80 AND 6000
          -- Supplemental reading must not reveal future or current weekly
          -- lesson content out of order, even under another unit version.
          AND NOT EXISTS(SELECT 1 FROM hub.training_unit_versions u WHERE u.lesson_content_id=c.id)
          AND NOT EXISTS(SELECT 1 FROM hub.media_assets m WHERE m.revision_id=r.id)
        ORDER BY b.completed_at DESC,c.id,b.id LIMIT 1
        FOR SHARE OF b,c,r;
        IF _expires<=clock_timestamp() THEN RAISE EXCEPTION 'training_material_denied' USING ERRCODE='42501'; END IF;
        IF NOT FOUND THEN RETURN jsonb_build_object('status','no_material','policy_version',1); END IF;
        RETURN jsonb_build_object('status','optional_material','policy_version',1,
          'focus',v_rec->>'focus','assignment_id',v_rec->'assignment_id',
          'unit_version_id',v_rec->'unit_version_id','scenario_version_id',v_rec->'scenario_version_id',
          'content_id',v_item.content_id,'revision_id',v_item.revision_id,'title',v_item.title,'body',v_item.body);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_material_denied' USING ERRCODE='42501';
      END $material$;
      REVOKE ALL ON FUNCTION hub.read_training_passing_material(uuid,bigint,uuid,text,text,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.read_training_passing_material(uuid,bigint,uuid,text,text,timestamptz);
      """);
}
