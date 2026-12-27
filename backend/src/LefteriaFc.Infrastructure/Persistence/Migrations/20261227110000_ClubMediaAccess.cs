using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Separate club crest and stadium image ownership. Private upload
/// is not a public club profile edit. Runtime grants are a separate step.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227110000_ClubMediaAccess")]
public sealed class ClubMediaAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE FUNCTION media.club_image_owner_key(_id text,_slot text)
        RETURNS text LANGUAGE sql IMMUTABLE STRICT SECURITY INVOKER
        SET search_path=pg_catalog,pg_temp AS $key$
          SELECT _slot||':'||encode(sha256(convert_to(_id,'UTF8')),'hex');
        $key$;
        REVOKE ALL ON FUNCTION media.club_image_owner_key(text,text) FROM PUBLIC;

        CREATE FUNCTION media.club_image_source_ready(_org text)
        RETURNS boolean LANGUAGE sql STABLE SECURITY INVOKER
        SET search_path=pg_catalog,pg_temp AS $ready$
          SELECT _org IN ('lefteria_fc','lefteria_fc_academy')
            AND EXISTS(SELECT 1 FROM public_content.import_state s
              WHERE s.id='initial' AND s.documents_count=(SELECT count(*) FROM public_content.documents))
            AND (SELECT count(*) FROM public_content.documents d
              WHERE d.kind='club' AND d.organization_id=_org)=1;
        $ready$;
        REVOKE ALL ON FUNCTION media.club_image_source_ready(text) FROM PUBLIC;

        CREATE FUNCTION media.stage_club_image_asset(
          _digest text,_org text,_slot text,_request uuid,_alt text,
          _variants text[],_types text[],_widths integer[],_heights integer[],_payloads bytea[]
        ) RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $stage$
        DECLARE v_actor uuid; v_session uuid; v_role text; v_asset uuid; v_club text;
        BEGIN
          IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
            OR _org IS NULL OR _org NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _slot IS NULL OR _slot NOT IN ('logo','stadium')
            OR _request IS NULL OR _alt IS NULL OR btrim(_alt)=''
            OR length(_alt)>500 OR _alt ~ '[[:cntrl:]]'
          THEN RAISE EXCEPTION 'media_invalid_club_upload' USING ERRCODE='22023'; END IF;

          PERFORM identity.lock_admin_club_authority(_digest,_org);
          SELECT a.id,s.id,a.role INTO v_actor,v_session,v_role
            FROM identity.admin_sessions s
            JOIN identity.admin_accounts a ON a.id=s.admin_account_id
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_org
            WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
              AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
            FOR SHARE OF s,a,g;
          -- Match the existing settings:write capability; news/marketing
          -- rights alone do not authorize a change to the club identity.
          IF NOT FOUND OR v_role NOT IN ('super_admin','manager')
          THEN RAISE EXCEPTION 'media_club_write_denied' USING ERRCODE='42501'; END IF;
          IF NOT media.club_image_source_ready(_org)
          THEN RAISE EXCEPTION 'media_club_unavailable' USING ERRCODE='55000'; END IF;
          SELECT d.id INTO v_club FROM public_content.documents d
            WHERE d.kind='club' AND d.organization_id=_org FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'media_club_not_found' USING ERRCODE='23503'; END IF;

          v_asset:=media.stage_asset(_org,'club',media.club_image_owner_key(v_club,_slot),v_actor,_request,'draft',
            _alt,NULL,_variants,_types,_widths,_heights,_payloads);
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
            action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,
            'admin.club.media_upload','succeeded',_org,'public_profile');
          RETURN v_asset;
        END $stage$;
        REVOKE ALL ON FUNCTION media.stage_club_image_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]) FROM PUBLIC;

        CREATE FUNCTION media.read_admin_club_image_asset(_digest text,_asset uuid,_variant text)
        RETURNS TABLE(content_type text,payload bytea,width integer,height integer,sha256 text)
        LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE v_org text; v_role text;
        BEGIN
          IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$' OR _asset IS NULL
            OR _variant IS NULL OR _variant NOT IN ('original','large','medium','small') THEN RETURN; END IF;
          SELECT a.organization_id INTO v_org FROM media.assets a
            WHERE a.id=_asset AND a.owner_kind='club' AND a.lifecycle IN ('ready','published');
          IF NOT FOUND THEN RETURN; END IF;
          PERFORM identity.lock_admin_club_authority(_digest,v_org);
          SELECT a.role INTO v_role
            FROM identity.admin_sessions s
            JOIN identity.admin_accounts a ON a.id=s.admin_account_id
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_org
            WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
              AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
            FOR SHARE OF s,a,g;
          IF NOT FOUND OR v_role NOT IN ('super_admin','manager')
          THEN RAISE EXCEPTION 'media_club_read_denied' USING ERRCODE='42501'; END IF;
          RETURN QUERY
            SELECT o.content_type::text,o.payload,o.width,o.height,o.sha256::text
            FROM media.assets a
            JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=_variant
            JOIN public_content.documents d ON d.kind='club' AND d.organization_id=a.organization_id
              AND a.owner_id IN (media.club_image_owner_key(d.id,'logo'),media.club_image_owner_key(d.id,'stadium'))
            WHERE a.id=_asset AND a.organization_id=v_org AND a.owner_kind='club'
              AND ((a.lifecycle='ready' AND a.visibility='draft') OR (a.lifecycle='published' AND a.visibility='public'))
              AND media.club_image_source_ready(v_org);
        END $read$;
        REVOKE ALL ON FUNCTION media.read_admin_club_image_asset(text,uuid,text) FROM PUBLIC;

        CREATE FUNCTION media.read_published_club_image_asset(_asset uuid,_variant text)
        RETURNS TABLE(content_type text,payload bytea,width integer,height integer,sha256 text)
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $public$
          SELECT o.content_type::text,o.payload,o.width,o.height,o.sha256::text
          FROM media.assets a
          JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=_variant
          JOIN public_content.edits e ON e.kind='club' AND e.organization_id=a.organization_id
          JOIN public_content.documents d ON d.kind=e.kind AND d.organization_id=e.organization_id AND d.id=e.id
          WHERE a.id=_asset AND a.owner_kind='club' AND a.lifecycle='published' AND a.visibility='public'
            AND _variant IN ('original','large','medium','small')
            AND media.club_image_source_ready(a.organization_id)
            AND ((a.owner_id=media.club_image_owner_key(e.id,'logo')
                  AND e.data_json->>'logo_url'='/api/media/'||a.id::text||'/'||_variant)
              OR (a.owner_id=media.club_image_owner_key(e.id,'stadium')
                  AND e.data_json->>'stadium_image_url'='/api/media/'||a.id::text||'/'||_variant));
        $public$;
        REVOKE ALL ON FUNCTION media.read_published_club_image_asset(uuid,text) FROM PUBLIC;

        CREATE FUNCTION media.validate_club_image_references()
        RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $validate$
        DECLARE slot text; ref text; parts text[];
        BEGIN
          IF NEW.kind<>'club' THEN RETURN NEW; END IF;
          FOREACH slot IN ARRAY ARRAY['logo','stadium'] LOOP
            ref:=NEW.data_json->>(CASE WHEN slot='logo' THEN 'logo_url' ELSE 'stadium_image_url' END);
            IF ref IS NULL OR ref !~* '^(/|https://[^/]+/)api/media([/?#]|$)' THEN CONTINUE; END IF;
            parts:=regexp_match(ref,
              '^/api/media/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})/(original|large|medium|small)$');
            IF parts IS NULL OR ref<>'/api/media/'||parts[1]||'/'||parts[2] THEN
              RAISE EXCEPTION 'media_club_reference_invalid'
                USING ERRCODE='23514',CONSTRAINT='ck_club_media_reference';
            END IF;
            PERFORM 1 FROM media.assets a JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=parts[2]
              WHERE a.id=parts[1]::uuid AND a.organization_id=NEW.organization_id AND a.owner_kind='club'
                AND a.owner_id=media.club_image_owner_key(NEW.id,slot)
                AND ((a.lifecycle='ready' AND a.visibility='draft') OR (a.lifecycle='published' AND a.visibility='public'))
              FOR SHARE OF a,o;
            IF NOT FOUND THEN
              RAISE EXCEPTION 'media_club_reference_invalid'
                USING ERRCODE='23514',CONSTRAINT='ck_club_media_reference';
            END IF;
          END LOOP;
          RETURN NEW;
        END $validate$;
        REVOKE ALL ON FUNCTION media.validate_club_image_references() FROM PUBLIC;
        CREATE TRIGGER club_image_validate BEFORE INSERT OR UPDATE OF data_json ON public_content.edits
          FOR EACH ROW EXECUTE FUNCTION media.validate_club_image_references();

        CREATE FUNCTION media.sync_club_image_assets()
        RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $sync$
        DECLARE v_org text; v_id text; v_json jsonb; slot text; v_owner text; v_ref text;
        BEGIN
          IF TG_OP='DELETE' THEN
            IF OLD.kind<>'club' THEN RETURN OLD; END IF;
            v_org:=OLD.organization_id; v_id:=OLD.id; v_json:=NULL;
          ELSE
            IF NEW.kind<>'club' THEN RETURN NEW; END IF;
            v_org:=NEW.organization_id; v_id:=NEW.id; v_json:=NEW.data_json;
          END IF;
          FOREACH slot IN ARRAY ARRAY['logo','stadium'] LOOP
            v_owner:=media.club_image_owner_key(v_id,slot);
            v_ref:=v_json->>(CASE WHEN slot='logo' THEN 'logo_url' ELSE 'stadium_image_url' END);
            UPDATE media.assets a SET lifecycle='ready',visibility='draft',published_at=NULL,
                updated_at=clock_timestamp(),version=version+1
              WHERE a.organization_id=v_org AND a.owner_kind='club' AND a.owner_id=v_owner
                AND a.lifecycle='published'
                AND (v_ref IS NULL OR NOT EXISTS(SELECT 1 FROM media.asset_objects o
                  WHERE o.asset_id=a.id AND v_ref='/api/media/'||a.id::text||'/'||o.variant));
            UPDATE media.assets a SET lifecycle='published',visibility='public',published_at=clock_timestamp(),
                updated_at=clock_timestamp(),version=version+1
              WHERE a.organization_id=v_org AND a.owner_kind='club' AND a.owner_id=v_owner
                AND a.lifecycle='ready' AND a.visibility='draft'
                AND EXISTS(SELECT 1 FROM media.asset_objects o
                  WHERE o.asset_id=a.id AND v_ref='/api/media/'||a.id::text||'/'||o.variant);
          END LOOP;
          IF TG_OP='DELETE' THEN RETURN OLD; END IF;
          RETURN NEW;
        END $sync$;
        REVOKE ALL ON FUNCTION media.sync_club_image_assets() FROM PUBLIC;
        CREATE TRIGGER club_image_sync AFTER INSERT OR UPDATE OF data_json OR DELETE ON public_content.edits
          FOR EACH ROW EXECUTE FUNCTION media.sync_club_image_assets();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE public_content.edits,media.assets IN ACCESS EXCLUSIVE MODE;
        DO $guard$ BEGIN
          IF EXISTS (SELECT 1 FROM media.assets WHERE owner_kind='club')
          THEN RAISE EXCEPTION 'Preserve club image assets using audited forward recovery.'; END IF;
        END $guard$;
        DROP TRIGGER club_image_sync ON public_content.edits;
        DROP TRIGGER club_image_validate ON public_content.edits;
        DROP FUNCTION media.sync_club_image_assets();
        DROP FUNCTION media.validate_club_image_references();
        DROP FUNCTION media.read_published_club_image_asset(uuid,text);
        DROP FUNCTION media.read_admin_club_image_asset(text,uuid,text);
        DROP FUNCTION media.stage_club_image_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]);
        DROP FUNCTION media.club_image_source_ready(text);
        DROP FUNCTION media.club_image_owner_key(text,text);
        """);
}
