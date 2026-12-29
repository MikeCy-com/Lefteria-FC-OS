using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Private Academy group photographs. An uploaded group photo is not
/// the public profile banner; group publicity is not evidence of photo consent.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227140000_AcademyGroupPrivateMedia")]
public sealed class AcademyGroupPrivateMedia : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE media.assets ADD CONSTRAINT ck_media_academy_group_private
          CHECK(owner_kind<>'academy_group' OR
            (organization_id='lefteria_fc_academy' AND visibility<>'public'));

        CREATE TABLE media.academy_group_photos (
          organization_id varchar(32) NOT NULL CHECK(organization_id='lefteria_fc_academy'),
          group_id varchar(128) COLLATE "C" NOT NULL,
          asset_id uuid,
          variant varchar(12),
          revision bigint NOT NULL CHECK(revision BETWEEN 1 AND 9007199254740991),
          updated_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
          PRIMARY KEY(organization_id,group_id),
          FOREIGN KEY(organization_id,group_id)
            REFERENCES club.academy_groups(organization_id,id) ON DELETE RESTRICT,
          FOREIGN KEY(asset_id,variant)
            REFERENCES media.asset_objects(asset_id,variant) ON DELETE RESTRICT,
          CHECK((asset_id IS NULL)=(variant IS NULL))
        );
        ALTER TABLE media.academy_group_photos ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON TABLE media.academy_group_photos FROM PUBLIC;

        -- The exact existing group editor authority is the single source of
        -- truth for city/location scope, active session and manager role.
        CREATE FUNCTION media.require_academy_group_photo_scope(
          _digest text,_group text,_write boolean
        ) RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY INVOKER
        SET search_path=pg_catalog,pg_temp AS $scope$
        DECLARE v_actor uuid;
        BEGIN
          v_actor:=club.authorize_admin_academy_profile(_digest);
          PERFORM club.require_admin_group_profile_scope(
            _digest,'lefteria_fc_academy',_group,_write);
          RETURN v_actor;
        END $scope$;
        REVOKE ALL ON FUNCTION media.require_academy_group_photo_scope(text,text,boolean) FROM PUBLIC;

        CREATE FUNCTION media.stage_academy_group_photo(
          _digest text,_group text,_request uuid,_alt text,
          _variants text[],_types text[],_widths integer[],_heights integer[],_payloads bytea[]
        ) RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $stage$
        DECLARE v_actor uuid; v_asset uuid;
        BEGIN
          IF _group IS NULL OR _group !~ '^[A-Za-z0-9_-]{1,128}$'
            OR _request IS NULL OR _alt IS NULL OR btrim(_alt)=''
            OR length(_alt)>500 OR _alt ~ '[[:cntrl:]]'
          THEN RAISE EXCEPTION 'academy_group_photo_invalid' USING ERRCODE='22023'; END IF;
          v_actor:=media.require_academy_group_photo_scope(_digest,_group,true);
          v_asset:=media.stage_asset('lefteria_fc_academy','academy_group',_group,
            v_actor,_request,'draft',_alt,NULL,_variants,_types,_widths,_heights,_payloads);
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,
            action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,
            'admin.academy.group.media_upload','succeeded','lefteria_fc_academy','private_group_photo');
          RETURN v_asset;
        END $stage$;
        REVOKE ALL ON FUNCTION media.stage_academy_group_photo(text,text,uuid,text,text[],text[],integer[],integer[],bytea[]) FROM PUBLIC;

        CREATE FUNCTION media.read_admin_academy_group_photo(_digest text,_group text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE v_row media.academy_group_photos%ROWTYPE;
        BEGIN
          PERFORM media.require_academy_group_photo_scope(_digest,_group,false);
          SELECT * INTO v_row FROM media.academy_group_photos p
            WHERE p.organization_id='lefteria_fc_academy' AND p.group_id=_group;
          RETURN jsonb_build_object('organization_id','lefteria_fc_academy',
            'group_id',_group,'revision',coalesce(v_row.revision,0),
            'asset_id',v_row.asset_id,'variant',v_row.variant);
        END $read$;
        REVOKE ALL ON FUNCTION media.read_admin_academy_group_photo(text,text) FROM PUBLIC;

        -- Draft previews belong to the staging actor. A saved photo is
        -- available only while it is the current exact group/variant selection.
        -- Nothing here authorizes parents, children, fans or anonymous callers.
        CREATE FUNCTION media.read_admin_academy_group_photo_asset(
          _digest text,_asset uuid,_variant text
        ) RETURNS TABLE(content_type text,payload bytea,width integer,height integer,sha256 text)
        LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $preview$
        DECLARE v_group text; v_actor uuid;
        BEGIN
          IF _asset IS NULL OR _variant IS NULL
            OR _variant NOT IN ('original','small','medium','large') THEN RETURN; END IF;
          SELECT a.owner_id INTO v_group FROM media.assets a
            WHERE a.id=_asset AND a.organization_id='lefteria_fc_academy'
              AND a.owner_kind='academy_group' AND a.lifecycle='ready';
          IF NOT FOUND THEN RETURN; END IF;
          v_actor:=media.require_academy_group_photo_scope(_digest,v_group,false);
          RETURN QUERY SELECT o.content_type::text,o.payload,o.width,o.height,o.sha256::text
            FROM media.assets a JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=_variant
            WHERE a.id=_asset AND a.organization_id='lefteria_fc_academy'
              AND a.owner_kind='academy_group' AND a.owner_id=v_group AND a.lifecycle='ready'
              AND ((a.visibility='draft' AND a.created_by_admin_id=v_actor)
                OR (a.visibility='private' AND EXISTS(
                  SELECT 1 FROM media.academy_group_photos p
                  WHERE p.organization_id=a.organization_id AND p.group_id=a.owner_id
                    AND p.asset_id=a.id AND p.variant=o.variant)));
        END $preview$;
        REVOKE ALL ON FUNCTION media.read_admin_academy_group_photo_asset(text,uuid,text) FROM PUBLIC;

        CREATE FUNCTION media.save_academy_group_photo(
          _digest text,_group text,_expected bigint,_asset uuid,_variant text
        ) RETURNS bigint LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $save$
        DECLARE v_actor uuid; v_revision bigint;
        BEGIN
          IF _expected IS NULL OR _expected<0 OR _expected>=9007199254740991
            OR (_asset IS NULL)<>(_variant IS NULL)
            OR (_variant IS NOT NULL AND _variant NOT IN ('original','small','medium','large'))
          THEN RAISE EXCEPTION 'academy_group_photo_invalid' USING ERRCODE='22023'; END IF;
          v_actor:=media.require_academy_group_photo_scope(_digest,_group,true);
          IF _asset IS NOT NULL THEN
            PERFORM 1 FROM media.assets a
              JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=_variant
              WHERE a.id=_asset AND a.organization_id='lefteria_fc_academy'
                AND a.owner_kind='academy_group' AND a.owner_id=_group
                AND a.lifecycle='ready' AND a.visibility='draft'
                AND a.created_by_admin_id=v_actor
              FOR UPDATE OF a;
            IF NOT FOUND THEN
              RAISE EXCEPTION 'academy_group_photo_reference_invalid' USING ERRCODE='23514';
            END IF;
          END IF;

          -- Insert/update compare-and-swap is atomic, including the first
          -- photo. Concurrent requests cannot silently replace one another.
          IF _expected=0 THEN
            INSERT INTO media.academy_group_photos(organization_id,group_id,asset_id,variant,revision,updated_by)
            VALUES('lefteria_fc_academy',_group,_asset,_variant,1,v_actor)
            ON CONFLICT(organization_id,group_id) DO NOTHING
            RETURNING revision INTO v_revision;
          ELSE
            UPDATE media.academy_group_photos p SET asset_id=_asset,variant=_variant,
              revision=p.revision+1,updated_by=v_actor,updated_at=clock_timestamp()
              WHERE p.organization_id='lefteria_fc_academy' AND p.group_id=_group
                AND p.revision=_expected
              RETURNING p.revision INTO v_revision;
          END IF;
          IF v_revision IS NULL THEN
            RAISE EXCEPTION 'academy_group_photo_revision_conflict' USING ERRCODE='23505';
          END IF;
          IF _asset IS NOT NULL THEN
            UPDATE media.assets a SET visibility='private',version=a.version+1,updated_at=clock_timestamp()
              WHERE a.id=_asset;
          END IF;
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,
            action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,
            'admin.academy.group.media_save','succeeded','lefteria_fc_academy','private_group_photo');
          RETURN v_revision;
        END $save$;
        REVOKE ALL ON FUNCTION media.save_academy_group_photo(text,text,bigint,uuid,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- Block staging and selection changes until the downgrade commits.
        LOCK TABLE media.assets,media.academy_group_photos IN ACCESS EXCLUSIVE MODE;
        DO $guard$
        BEGIN
          IF EXISTS(SELECT 1 FROM media.academy_group_photos)
            OR EXISTS(SELECT 1 FROM media.assets WHERE owner_kind='academy_group')
          THEN RAISE EXCEPTION 'academy_group_photo_downgrade_would_lose_data'; END IF;
        END $guard$;
        DROP FUNCTION media.save_academy_group_photo(text,text,bigint,uuid,text);
        DROP FUNCTION media.read_admin_academy_group_photo_asset(text,uuid,text);
        DROP FUNCTION media.read_admin_academy_group_photo(text,text);
        DROP FUNCTION media.stage_academy_group_photo(text,text,uuid,text,text[],text[],integer[],integer[],bytea[]);
        DROP FUNCTION media.require_academy_group_photo_scope(text,text,boolean);
        DROP TABLE media.academy_group_photos;
        ALTER TABLE media.assets DROP CONSTRAINT ck_media_academy_group_private;
        """);
}
