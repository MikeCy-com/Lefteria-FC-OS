using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202060000_PrivateDrillImageDiscovery")]
public sealed class PrivateDrillImageDiscovery : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION club.list_drill_images(_digest text,_drill uuid,_version integer,_offset integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $list$
      DECLARE v_role text;v_count integer;v_images jsonb;
      BEGIN
        SELECT actor_role INTO v_role FROM club.require_central_academy_drills(_digest,false);
        IF _drill IS NULL OR _drill='00000000-0000-0000-0000-000000000000'::uuid
          OR _version IS NULL OR _version NOT BETWEEN 1 AND 10000
          OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 100000
          THEN RAISE EXCEPTION 'drill_image_list_invalid' USING ERRCODE='22023'; END IF;
        PERFORM 1 FROM club.academy_coaching_drills d
          WHERE d.id=_drill AND d.version=_version AND d.organization_id='lefteria_fc_academy'
            AND (v_role='super_admin' OR d.status='approved')
            AND NOT EXISTS(SELECT 1 FROM club.academy_coach_drill_proposals p
              WHERE p.drill_id=d.id AND p.proposal_kind='revision')
          FOR SHARE OF d;
        IF NOT FOUND THEN RAISE EXCEPTION 'drill_image_unavailable' USING ERRCODE='42501'; END IF;
        -- No bytes, original filenames, actor identifiers or public URLs.
        WITH page AS (
          SELECT id,created_at FROM club.academy_drill_images
            WHERE drill_id=_drill AND drill_version=_version
            ORDER BY created_at,id LIMIT 21 OFFSET _offset
        ), numbered AS (
          SELECT id,row_number() OVER(ORDER BY created_at,id) AS rn FROM page
        )
        SELECT count(*)::integer,coalesce(jsonb_agg(jsonb_build_object('image_id',id) ORDER BY rn)
          FILTER(WHERE rn<=20),'[]'::jsonb) INTO v_count,v_images FROM numbered;
        RETURN jsonb_build_object('drill_id',_drill,'drill_version',_version,'images',v_images,
          'next_offset',CASE WHEN v_count=21 AND _offset<=99980 THEN _offset+20 ELSE NULL END);
      END $list$;
      REVOKE ALL ON FUNCTION club.list_drill_images(text,uuid,integer,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION club.list_drill_images(text,uuid,integer,integer);
      """);
}
