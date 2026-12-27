using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Owner-specific sponsor and partner media with independent
/// private draft and approved-public snapshot lifecycles.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227100000_SponsorshipMediaAccess")]
public sealed class SponsorshipMediaAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- Match the public sections repository readiness boundary.
        CREATE FUNCTION media.sponsorship_sections_ready()
        RETURNS boolean LANGUAGE sql STABLE SECURITY INVOKER
        SET search_path=pg_catalog,pg_temp AS $ready$
          SELECT EXISTS(
            SELECT 1 FROM public_sections.current c
            JOIN public_sections.snapshots s ON s.version=c.snapshot_version
            JOIN public_content.import_state i ON i.digest=s.base_public_digest
            WHERE c.id='current'
              AND s.documents_count=(SELECT count(*) FROM public_sections.documents d
                WHERE d.snapshot_version=s.version));
        $ready$;
        REVOKE ALL ON FUNCTION media.sponsorship_sections_ready() FROM PUBLIC;

        -- The kind and organization are independent components of the owner
        -- key. Imported identities need to remain current. Native entries
        -- must already exist and cannot shadow an imported identity.
        CREATE FUNCTION media.sponsorship_media_target(_org text,_kind text,_id text)
        RETURNS boolean LANGUAGE sql STABLE SECURITY INVOKER
        SET search_path=pg_catalog,pg_temp AS $target$
          SELECT _org IN ('lefteria_fc','lefteria_fc_academy')
            AND _kind IN ('sponsor','partner')
            AND CASE WHEN EXISTS(SELECT 1 FROM public_content.sponsorship_editorial e
              WHERE e.organization_id=_org AND e.kind=_kind AND e.item_id=_id AND e.is_native)
              THEN NOT public_content.current_sponsorship_exists(_org,_kind,_id)
              ELSE public_content.current_sponsorship_exists(_org,_kind,_id) END;
        $target$;
        REVOKE ALL ON FUNCTION media.sponsorship_media_target(text,text,text) FROM PUBLIC;

        CREATE FUNCTION media.stage_sponsorship_asset(
          _digest text,_org text,_kind text,_id text,_request uuid,_alt text,
          _variants text[],_types text[],_widths integer[],_heights integer[],_payloads bytea[]
        ) RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $stage$
        DECLARE v_actor uuid; v_session uuid; v_role text; v_asset uuid;
        BEGIN
          IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
            OR _org IS NULL OR _org NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _kind IS NULL OR _kind NOT IN ('sponsor','partner')
            OR _id IS NULL OR length(_id) NOT BETWEEN 1 AND 128
            OR _id<>btrim(_id) OR btrim(_id)='' OR _id ~ '[[:cntrl:]]'
            OR _request IS NULL OR _alt IS NULL OR btrim(_alt)=''
            OR length(_alt)>500 OR _alt ~ '[[:cntrl:]]'
          THEN RAISE EXCEPTION 'media_invalid_sponsorship_upload' USING ERRCODE='22023'; END IF;

          PERFORM identity.lock_admin_club_authority(_digest,_org);
          SELECT a.id,s.id,a.role INTO v_actor,v_session,v_role
            FROM identity.admin_sessions s
            JOIN identity.admin_accounts a ON a.id=s.admin_account_id
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_org
            WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
              AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
            FOR SHARE OF s,a,g;
          IF NOT FOUND OR v_role NOT IN ('super_admin','manager','editor','marketing')
          THEN RAISE EXCEPTION 'media_sponsorship_write_denied' USING ERRCODE='42501'; END IF;

          -- Lock the source pointer before checking the current identity.
          PERFORM 1 FROM public_sections.current WHERE id='current' FOR SHARE;
          IF NOT media.sponsorship_sections_ready()
          THEN RAISE EXCEPTION 'media_sponsorship_unavailable' USING ERRCODE='55000'; END IF;
          PERFORM 1 FROM public_content.sponsorship_editorial
            WHERE organization_id=_org AND kind=_kind AND item_id=_id FOR SHARE;
          IF NOT media.sponsorship_media_target(_org,_kind,_id)
          THEN RAISE EXCEPTION 'media_sponsorship_not_found' USING ERRCODE='23503'; END IF;

          v_asset:=media.stage_asset(_org,_kind,_id,v_actor,_request,'draft',
            _alt,NULL,_variants,_types,_widths,_heights,_payloads);
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
            action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,
            'admin.sponsorship.media_upload','succeeded',_org,'sponsorship_editorial');
          RETURN v_asset;
        END $stage$;
        REVOKE ALL ON FUNCTION media.stage_sponsorship_asset(text,text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]) FROM PUBLIC;

        CREATE FUNCTION media.read_admin_sponsorship_asset(_digest text,_asset uuid,_variant text)
        RETURNS TABLE(content_type text,payload bytea,width integer,height integer,sha256 text)
        LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE v_org text; v_role text;
        BEGIN
          IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$' OR _asset IS NULL
            OR _variant IS NULL OR _variant NOT IN ('original','large','medium','small') THEN RETURN; END IF;
          SELECT a.organization_id INTO v_org FROM media.assets a
            WHERE a.id=_asset AND a.owner_kind IN ('sponsor','partner') AND a.lifecycle IN ('ready','published');
          IF NOT FOUND THEN RETURN; END IF;
          PERFORM identity.lock_admin_club_authority(_digest,v_org);
          SELECT a.role INTO v_role
            FROM identity.admin_sessions s
            JOIN identity.admin_accounts a ON a.id=s.admin_account_id
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_org
            WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
              AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
            FOR SHARE OF s,a,g;
          IF NOT FOUND OR v_role NOT IN ('super_admin','manager','editor','marketing')
          THEN RAISE EXCEPTION 'media_sponsorship_read_denied' USING ERRCODE='42501'; END IF;
          RETURN QUERY
            SELECT o.content_type::text,o.payload,o.width,o.height,o.sha256::text
            FROM media.assets a JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=_variant
            WHERE a.id=_asset AND a.organization_id=v_org AND a.owner_kind IN ('sponsor','partner')
              AND ((a.lifecycle='ready' AND a.visibility='draft') OR (a.lifecycle='published' AND a.visibility='public'))
              AND media.sponsorship_media_target(a.organization_id,a.owner_kind,a.owner_id);
        END $read$;
        REVOKE ALL ON FUNCTION media.read_admin_sponsorship_asset(text,uuid,text) FROM PUBLIC;

        CREATE FUNCTION media.read_published_sponsorship_asset(_asset uuid,_variant text)
        RETURNS TABLE(content_type text,payload bytea,width integer,height integer,sha256 text)
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $public$
          SELECT o.content_type::text,o.payload,o.width,o.height,o.sha256::text
          FROM media.assets a
          JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=_variant
          WHERE a.id=_asset AND a.owner_kind IN ('sponsor','partner')
            AND a.lifecycle='published' AND a.visibility='public'
            AND _variant IN ('original','large','medium','small')
            AND media.sponsorship_sections_ready()
            AND media.sponsorship_media_target(a.organization_id,a.owner_kind,a.owner_id)
            -- Reuse the exact bounded approved projection, not the draft row.
            AND EXISTS(SELECT 1 FROM jsonb_array_elements(
              public_content.read_published_sponsorship(a.organization_id)) p
              WHERE p->>'kind'=a.owner_kind AND p->>'item_id'=a.owner_id
                AND p->'content'->>'image_url'='/api/media/'||a.id::text||'/'||_variant);
        $public$;
        REVOKE ALL ON FUNCTION media.read_published_sponsorship_asset(uuid,text) FROM PUBLIC;

        CREATE FUNCTION media.validate_sponsorship_media_reference()
        RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $validate$
        DECLARE snapshot jsonb; ref text; parts text[];
        BEGIN
          FOREACH snapshot IN ARRAY ARRAY[NEW.draft_json,NEW.published_json] LOOP
            IF snapshot IS NULL THEN CONTINUE; END IF;
            ref:=snapshot->>'image_url';
            IF ref IS NULL OR ref !~* '^(/|https://[^/]+/)api/media([/?#]|$)' THEN CONTINUE; END IF;
            parts:=regexp_match(ref,
              '^/api/media/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})/(original|large|medium|small)$');
            IF parts IS NULL OR ref<>'/api/media/'||parts[1]||'/'||parts[2] THEN
              RAISE EXCEPTION 'media_sponsorship_reference_invalid'
                USING ERRCODE='23514',CONSTRAINT='ck_sponsorship_media_reference';
            END IF;
            PERFORM 1 FROM media.assets a
              JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=parts[2]
              WHERE a.id=parts[1]::uuid AND a.organization_id=NEW.organization_id
                AND a.owner_kind=NEW.kind AND a.owner_id=NEW.item_id
                AND ((a.lifecycle='ready' AND a.visibility='draft') OR (a.lifecycle='published' AND a.visibility='public'))
              FOR SHARE OF a,o;
            IF NOT FOUND THEN
              RAISE EXCEPTION 'media_sponsorship_reference_invalid'
                USING ERRCODE='23514',CONSTRAINT='ck_sponsorship_media_reference';
            END IF;
          END LOOP;
          RETURN NEW;
        END $validate$;
        REVOKE ALL ON FUNCTION media.validate_sponsorship_media_reference() FROM PUBLIC;
        CREATE TRIGGER sponsorship_media_validate
          BEFORE INSERT OR UPDATE OF draft_json,published_json ON public_content.sponsorship_editorial
          FOR EACH ROW EXECUTE FUNCTION media.validate_sponsorship_media_reference();

        CREATE FUNCTION media.sync_sponsorship_assets()
        RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $sync$
        DECLARE v_org text; v_kind text; v_id text; v_ref text;
        BEGIN
          IF TG_OP='DELETE' THEN
            v_org:=OLD.organization_id; v_kind:=OLD.kind; v_id:=OLD.item_id; v_ref:=NULL;
          ELSE
            v_org:=NEW.organization_id; v_kind:=NEW.kind; v_id:=NEW.item_id;
            v_ref:=NEW.published_json->>'image_url';
          END IF;
          UPDATE media.assets a SET lifecycle='ready',visibility='draft',published_at=NULL,
              updated_at=clock_timestamp(),version=version+1
            WHERE a.organization_id=v_org AND a.owner_kind=v_kind AND a.owner_id=v_id
              AND a.lifecycle='published'
              AND (v_ref IS NULL OR NOT EXISTS(SELECT 1 FROM media.asset_objects o
                WHERE o.asset_id=a.id AND v_ref='/api/media/'||a.id::text||'/'||o.variant));
          UPDATE media.assets a SET lifecycle='published',visibility='public',published_at=clock_timestamp(),
              updated_at=clock_timestamp(),version=version+1
            WHERE a.organization_id=v_org AND a.owner_kind=v_kind AND a.owner_id=v_id
              AND a.lifecycle='ready' AND a.visibility='draft'
              AND EXISTS(SELECT 1 FROM media.asset_objects o
                WHERE o.asset_id=a.id AND v_ref='/api/media/'||a.id::text||'/'||o.variant);
          IF TG_OP='DELETE' THEN RETURN OLD; END IF;
          RETURN NEW;
        END $sync$;
        REVOKE ALL ON FUNCTION media.sync_sponsorship_assets() FROM PUBLIC;
        CREATE TRIGGER sponsorship_media_sync
          AFTER INSERT OR UPDATE OF published_json OR DELETE ON public_content.sponsorship_editorial
          FOR EACH ROW EXECUTE FUNCTION media.sync_sponsorship_assets();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE public_content.sponsorship_editorial,media.assets IN ACCESS EXCLUSIVE MODE;
        DO $guard$ BEGIN
          IF EXISTS (SELECT 1 FROM media.assets WHERE owner_kind IN ('sponsor','partner'))
          THEN RAISE EXCEPTION 'Preserve sponsorship media using audited forward recovery.'; END IF;
        END $guard$;
        DROP TRIGGER sponsorship_media_sync ON public_content.sponsorship_editorial;
        DROP TRIGGER sponsorship_media_validate ON public_content.sponsorship_editorial;
        DROP FUNCTION media.sync_sponsorship_assets();
        DROP FUNCTION media.validate_sponsorship_media_reference();
        DROP FUNCTION media.read_published_sponsorship_asset(uuid,text);
        DROP FUNCTION media.read_admin_sponsorship_asset(text,uuid,text);
        DROP FUNCTION media.stage_sponsorship_asset(text,text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]);
        DROP FUNCTION media.sponsorship_media_target(text,text,text);
        DROP FUNCTION media.sponsorship_sections_ready();
        """);
}
