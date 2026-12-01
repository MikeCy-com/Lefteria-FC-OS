using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261201231000_PrivateDrillImageAuthority")]
public sealed class PrivateDrillImageAuthority : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Preflight before decoding a request. The write repeats the check in
      -- its own transaction; neither a client version nor preflight is a grant.
      CREATE FUNCTION club.authorize_drill_image_upload(_digest text,_drill uuid,_version integer)
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $authorize$
      BEGIN
        PERFORM club.require_central_academy_drills(_digest,true);
        IF _drill IS NULL OR _drill='00000000-0000-0000-0000-000000000000'::uuid
          OR _version IS NULL OR _version NOT BETWEEN 1 AND 10000
          THEN RAISE EXCEPTION 'drill_image_target_invalid' USING ERRCODE='22023'; END IF;
        -- Lock the current record against concurrent revisions and lifecycle changes.
        PERFORM 1 FROM club.academy_coaching_drills d
          JOIN club.academy_coaching_drill_versions v ON v.drill_id=d.id AND v.version=d.version
          WHERE d.id=_drill AND d.organization_id='lefteria_fc_academy'
            AND d.version=_version AND d.status IN ('draft','approved')
            AND NOT EXISTS(SELECT 1 FROM club.academy_coach_drill_proposals p
              WHERE p.drill_id=d.id AND p.proposal_kind='revision')
          FOR SHARE OF d;
        IF NOT FOUND THEN RAISE EXCEPTION 'drill_image_version_conflict' USING ERRCODE='23505'; END IF;
      END $authorize$;

      CREATE FUNCTION club.write_drill_image(_digest text,_drill uuid,_version integer,_image uuid,_jpeg bytea)
      RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $write$
      DECLARE v_actor uuid;v_session uuid;
      BEGIN
        SELECT actor_id,session_id INTO v_actor,v_session FROM club.require_central_academy_drills(_digest,true);
        PERFORM club.authorize_drill_image_upload(_digest,_drill,_version);
        IF _image IS NULL OR _image='00000000-0000-0000-0000-000000000000'::uuid
          OR _jpeg IS NULL OR octet_length(_jpeg) NOT BETWEEN 4 AND 1048576
          THEN RAISE EXCEPTION 'drill_image_invalid' USING ERRCODE='22023'; END IF;
        -- This is only a defensive envelope check; the API must decode and
        -- re-encode JPEG using DrillImagePreparation before calling this function.
        IF substring(_jpeg FROM 1 FOR 2)<>decode('ffd8','hex')
          OR substring(_jpeg FROM octet_length(_jpeg)-1 FOR 2)<>decode('ffd9','hex')
          THEN RAISE EXCEPTION 'drill_image_not_jpeg' USING ERRCODE='22023'; END IF;
        INSERT INTO club.academy_drill_images(id,drill_id,drill_version,actor_id,jpeg)
          VALUES(_image,_drill,_version,v_actor,_jpeg);
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,'admin.drill.image.upload','succeeded',
            'lefteria_fc_academy','private_versioned_drill_image');
        RETURN _image;
      END $write$;

      CREATE FUNCTION club.read_drill_image(_digest text,_drill uuid,_version integer,_image uuid)
      RETURNS bytea LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE v_role text;v_jpeg bytea;
      BEGIN
        SELECT actor_role INTO v_role FROM club.require_central_academy_drills(_digest,false);
        IF _drill IS NULL OR _image IS NULL OR _version IS NULL OR _version NOT BETWEEN 1 AND 10000
          THEN RAISE EXCEPTION 'drill_image_invalid' USING ERRCODE='22023'; END IF;
        SELECT i.jpeg INTO v_jpeg FROM club.academy_drill_images i
          JOIN club.academy_coaching_drills d ON d.id=i.drill_id AND d.version=i.drill_version
          WHERE i.id=_image AND i.drill_id=_drill AND i.drill_version=_version
            AND d.organization_id='lefteria_fc_academy'
            AND (v_role='super_admin' OR d.status='approved')
            AND NOT EXISTS(SELECT 1 FROM club.academy_coach_drill_proposals p
              WHERE p.drill_id=d.id AND p.proposal_kind='revision')
          FOR SHARE OF d;
        -- Uniform denial for absent, stale, mismatched and hidden images.
        IF NOT FOUND THEN RAISE EXCEPTION 'drill_image_unavailable' USING ERRCODE='42501'; END IF;
        RETURN v_jpeg;
      END $read$;

      REVOKE ALL ON FUNCTION club.authorize_drill_image_upload(text,uuid,integer),
        club.write_drill_image(text,uuid,integer,uuid,bytea),
        club.read_drill_image(text,uuid,integer,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION club.read_drill_image(text,uuid,integer,uuid);
      DROP FUNCTION club.write_drill_image(text,uuid,integer,uuid,bytea);
      DROP FUNCTION club.authorize_drill_image_upload(text,uuid,integer);
      -- The private image table and immutable version history remain intact.
      """);
}
