using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202110000_PrivateDrillVideoDelivery")]
public sealed class PrivateDrillVideoDelivery : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION club.list_drill_videos(_digest text,_drill uuid,_version integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $list$
      DECLARE v_role text;v_items jsonb;
      BEGIN
        SELECT actor_role INTO v_role FROM club.require_central_academy_drills(_digest,false);
        PERFORM 1 FROM club.academy_coaching_drills d
          WHERE d.id=_drill AND d.version=_version AND d.organization_id='lefteria_fc_academy'
            AND (v_role='super_admin' OR d.status='approved')
            AND NOT EXISTS(SELECT 1 FROM club.academy_coach_drill_proposals p
              WHERE p.drill_id=d.id AND p.proposal_kind='revision') FOR SHARE OF d;
        IF NOT FOUND THEN RAISE EXCEPTION 'drill_video_unavailable' USING ERRCODE='42501'; END IF;
        SELECT coalesce(jsonb_agg(jsonb_build_object('video_id',j.id,'state',j.state,
          'duration_ms',v.duration_ms,'width',v.width,'height',v.height) ORDER BY j.created_at,j.id),'[]'::jsonb)
          INTO v_items FROM club.academy_drill_video_jobs j
          LEFT JOIN club.academy_drill_video_results v ON v.job_id=j.id
          WHERE j.drill_id=_drill AND j.drill_version=_version
            AND (v_role='super_admin' OR (j.state='ready' AND v.job_id IS NOT NULL));
        RETURN jsonb_build_object('drill_id',_drill,'drill_version',_version,'videos',v_items);
      END $list$;

      CREATE FUNCTION club.read_drill_video(_digest text,_drill uuid,_version integer,_video uuid,_kind text)
      RETURNS bytea LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE v_role text;v_bytes bytea;
      BEGIN
        SELECT actor_role INTO v_role FROM club.require_central_academy_drills(_digest,false);
        IF _kind IS NULL OR _kind NOT IN ('video','thumbnail')
          THEN RAISE EXCEPTION 'drill_video_kind_invalid' USING ERRCODE='22023'; END IF;
        SELECT CASE WHEN _kind='video' THEN v.mp4 ELSE v.thumbnail END INTO v_bytes
          FROM club.academy_drill_video_jobs j
          JOIN club.academy_drill_video_results v ON v.job_id=j.id
          JOIN club.academy_coaching_drills d ON d.id=j.drill_id AND d.version=j.drill_version
          WHERE j.id=_video AND j.drill_id=_drill AND j.drill_version=_version AND j.state='ready'
            AND d.organization_id='lefteria_fc_academy' AND d.status IN ('draft','approved')
            AND (v_role='super_admin' OR d.status='approved')
            AND NOT EXISTS(SELECT 1 FROM club.academy_coach_drill_proposals p
              WHERE p.drill_id=d.id AND p.proposal_kind='revision') FOR SHARE OF d;
        IF NOT FOUND THEN RAISE EXCEPTION 'drill_video_unavailable' USING ERRCODE='42501'; END IF;
        RETURN v_bytes;
      END $read$;
      REVOKE ALL ON FUNCTION club.list_drill_videos(text,uuid,integer),
        club.read_drill_video(text,uuid,integer,uuid,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION club.read_drill_video(text,uuid,integer,uuid,text),club.list_drill_videos(text,uuid,integer);
      """);
}
