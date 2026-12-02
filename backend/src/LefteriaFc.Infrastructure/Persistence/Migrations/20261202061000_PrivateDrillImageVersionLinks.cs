using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202061000_PrivateDrillImageVersionLinks")]
public sealed class PrivateDrillImageVersionLinks : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- The original upload remains immutable; links bind the same bytes to
      -- exact successive versions of the SAME drill. No cross-drill reuse.
      ALTER TABLE club.academy_drill_images ADD CONSTRAINT academy_drill_images_id_drill_unique UNIQUE(id,drill_id);
      CREATE TABLE club.academy_drill_image_versions (
        drill_id uuid NOT NULL,
        drill_version integer NOT NULL,
        image_id uuid NOT NULL,
        PRIMARY KEY(drill_id,drill_version,image_id),
        FOREIGN KEY(drill_id,drill_version) REFERENCES club.academy_coaching_drill_versions(drill_id,version) ON DELETE RESTRICT,
        FOREIGN KEY(image_id,drill_id) REFERENCES club.academy_drill_images(id,drill_id) ON DELETE CASCADE
      );
      CREATE INDEX academy_drill_image_versions_image ON club.academy_drill_image_versions(image_id,drill_id);
      ALTER TABLE club.academy_drill_image_versions ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.academy_drill_image_versions FROM PUBLIC;
      -- Backfill exact existing upload versions, without silently reviving
      -- historical images that were already inaccessible before this release.
      INSERT INTO club.academy_drill_image_versions(drill_id,drill_version,image_id)
        SELECT drill_id,drill_version,id FROM club.academy_drill_images;
      CREATE FUNCTION club.link_new_drill_image() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $link$
      BEGIN
        INSERT INTO club.academy_drill_image_versions(drill_id,drill_version,image_id)
          VALUES(NEW.drill_id,NEW.drill_version,NEW.id);
        RETURN NEW;
      END $link$;
      CREATE FUNCTION club.carry_drill_image_versions() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $carry$
      BEGIN
        IF NEW.version>1 THEN
          -- Version writes hold the current drill row lock; image uploads
          -- acquire a SHARE lock on that same row before they can insert.
          INSERT INTO club.academy_drill_image_versions(drill_id,drill_version,image_id)
            SELECT NEW.drill_id,NEW.version,image_id FROM club.academy_drill_image_versions
            WHERE drill_id=NEW.drill_id AND drill_version=NEW.version-1;
        END IF;
        RETURN NEW;
      END $carry$;
      REVOKE ALL ON FUNCTION club.link_new_drill_image(),club.carry_drill_image_versions() FROM PUBLIC;
      CREATE TRIGGER link_new_drill_image AFTER INSERT ON club.academy_drill_images
        FOR EACH ROW EXECUTE FUNCTION club.link_new_drill_image();
      CREATE TRIGGER carry_drill_image_versions AFTER INSERT ON club.academy_coaching_drill_versions
        FOR EACH ROW EXECUTE FUNCTION club.carry_drill_image_versions();

      CREATE OR REPLACE FUNCTION club.read_drill_image(_digest text,_drill uuid,_version integer,_image uuid)
      RETURNS bytea LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE v_role text;v_jpeg bytea;
      BEGIN
        SELECT actor_role INTO v_role FROM club.require_central_academy_drills(_digest,false);
        IF _drill IS NULL OR _image IS NULL OR _version IS NULL OR _version NOT BETWEEN 1 AND 10000
          THEN RAISE EXCEPTION 'drill_image_invalid' USING ERRCODE='22023'; END IF;
        SELECT i.jpeg INTO v_jpeg FROM club.academy_drill_image_versions l
          JOIN club.academy_drill_images i ON i.id=l.image_id AND i.drill_id=l.drill_id
          JOIN club.academy_coaching_drills d ON d.id=l.drill_id AND d.version=l.drill_version
          WHERE l.image_id=_image AND l.drill_id=_drill AND l.drill_version=_version
            AND d.organization_id='lefteria_fc_academy'
            AND (v_role='super_admin' OR d.status='approved')
            AND NOT EXISTS(SELECT 1 FROM club.academy_coach_drill_proposals p
              WHERE p.drill_id=d.id AND p.proposal_kind='revision')
          FOR SHARE OF d;
        -- Uniform denial for absent, stale, mismatched and hidden images.
        IF NOT FOUND THEN RAISE EXCEPTION 'drill_image_unavailable' USING ERRCODE='42501'; END IF;
        RETURN v_jpeg;
      END $read$;

      CREATE OR REPLACE FUNCTION club.list_drill_images(_digest text,_drill uuid,_version integer,_offset integer)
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
          SELECT i.id,i.created_at FROM club.academy_drill_image_versions l
            JOIN club.academy_drill_images i ON i.id=l.image_id AND i.drill_id=l.drill_id
            WHERE l.drill_id=_drill AND l.drill_version=_version
            ORDER BY i.created_at,i.id LIMIT 21 OFFSET _offset
        ), numbered AS (
          SELECT id,row_number() OVER(ORDER BY created_at,id) AS rn FROM page
        )
        SELECT count(*)::integer,coalesce(jsonb_agg(jsonb_build_object('image_id',id) ORDER BY rn)
          FILTER(WHERE rn<=20),'[]'::jsonb) INTO v_count,v_images FROM numbered;
        RETURN jsonb_build_object('drill_id',_drill,'drill_version',_version,'images',v_images,
          'next_offset',CASE WHEN v_count=21 AND _offset<=99980 THEN _offset+20 ELSE NULL END);
      END $list$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Refuse a destructive rollback once any inherited links exist.
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM club.academy_drill_image_versions l
          JOIN club.academy_drill_images i ON i.id=l.image_id AND i.drill_id=l.drill_id
          WHERE l.drill_version<>i.drill_version)
          THEN RAISE EXCEPTION 'drill_image_version_history_requires_forward_recovery'; END IF;
      END $protect$;
      CREATE OR REPLACE FUNCTION club.read_drill_image(_digest text,_drill uuid,_version integer,_image uuid)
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

      CREATE OR REPLACE FUNCTION club.list_drill_images(_digest text,_drill uuid,_version integer,_offset integer)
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
      DROP TRIGGER carry_drill_image_versions ON club.academy_coaching_drill_versions;
      DROP TRIGGER link_new_drill_image ON club.academy_drill_images;
      DROP FUNCTION club.carry_drill_image_versions(),club.link_new_drill_image();
      DROP TABLE club.academy_drill_image_versions;
      ALTER TABLE club.academy_drill_images DROP CONSTRAINT academy_drill_images_id_drill_unique;
      """);
}
