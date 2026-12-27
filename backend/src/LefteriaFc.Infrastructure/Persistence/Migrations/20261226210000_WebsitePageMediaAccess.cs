using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261226210000_WebsitePageMediaAccess")]
public sealed class WebsitePageMediaAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE FUNCTION media.stage_website_page_asset(
          _digest text,_org text,_slug text,_request uuid,_alt text,
          _variants text[],_types text[],_widths integer[],_heights integer[],_payloads bytea[]
        ) RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $stage$
        DECLARE v_actor uuid; v_session uuid; v_role text; v_asset uuid;
        BEGIN
          IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
            OR _org IS NULL OR _org NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _slug IS NULL OR length(_slug)>80 OR _slug !~ '^[a-z0-9]+(-[a-z0-9]+)*$'
            OR _request IS NULL OR (_alt IS NOT NULL AND (length(_alt)>500 OR _alt ~ '[[:cntrl:]]'))
          THEN RAISE EXCEPTION 'media_invalid_website_page_upload' USING ERRCODE='22023'; END IF;

          PERFORM identity.lock_admin_club_authority(_digest,_org);
          SELECT a.id,s.id,a.role INTO v_actor,v_session,v_role
            FROM identity.admin_sessions s
            JOIN identity.admin_accounts a ON a.id=s.admin_account_id
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_org
            WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
              AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
            FOR SHARE OF s,a,g;
          IF NOT FOUND OR v_role NOT IN ('super_admin','manager','editor')
          THEN RAISE EXCEPTION 'media_website_page_write_denied' USING ERRCODE='42501'; END IF;

          PERFORM 1 FROM public_content.website_pages WHERE organization_id=_org AND slug=_slug FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'media_website_page_not_found' USING ERRCODE='23503'; END IF;

          v_asset:=media.stage_asset(_org,'website_page',_slug,v_actor,_request,'draft',
            _alt,NULL,_variants,_types,_widths,_heights,_payloads);

          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
            action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,
            'admin.website_page.media_upload','succeeded',_org,'website_page_media');
          RETURN v_asset;
        END $stage$;
        REVOKE ALL ON FUNCTION media.stage_website_page_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]) FROM PUBLIC;

        CREATE FUNCTION media.read_admin_website_page_asset(_digest text,_asset uuid,_variant text)
        RETURNS TABLE(content_type text,payload bytea,width integer,height integer,sha256 text)
        LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $admin_read$
        DECLARE v_org text; v_role text;
        BEGIN
          IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$' OR _asset IS NULL
            OR _variant IS NULL OR _variant NOT IN ('original','large','medium','small') THEN RETURN; END IF;
          SELECT a.organization_id INTO v_org FROM media.assets a
            WHERE a.id=_asset AND a.owner_kind='website_page' AND a.lifecycle IN ('ready','published');
          IF NOT FOUND THEN RETURN; END IF;
          PERFORM identity.lock_admin_club_authority(_digest,v_org);
          SELECT a.role INTO v_role
            FROM identity.admin_sessions s
            JOIN identity.admin_accounts a ON a.id=s.admin_account_id
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_org
            WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
              AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
            FOR SHARE OF s,a,g;
          IF NOT FOUND OR v_role NOT IN ('super_admin','manager','editor')
          THEN RAISE EXCEPTION 'media_website_page_read_denied' USING ERRCODE='42501'; END IF;
          RETURN QUERY
            SELECT o.content_type::text,o.payload,o.width,o.height,o.sha256::text
            FROM media.assets a
            JOIN public_content.website_pages p ON p.organization_id=a.organization_id AND p.slug=a.owner_id
            JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=_variant
            WHERE a.id=_asset AND a.owner_kind='website_page'
              AND a.lifecycle IN ('ready','published') AND a.visibility IN ('draft','public');
        END $admin_read$;
        REVOKE ALL ON FUNCTION media.read_admin_website_page_asset(text,uuid,text) FROM PUBLIC;

        CREATE FUNCTION media.read_public_asset(_asset uuid,_variant text)
        RETURNS TABLE(content_type text,payload bytea,width integer,height integer,sha256 text)
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $public_read$
          SELECT o.content_type::text,o.payload,o.width,o.height,o.sha256::text
          FROM media.assets a
          JOIN public_content.website_pages p ON p.organization_id=a.organization_id AND p.slug=a.owner_id
          JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=_variant
          WHERE a.id=_asset AND a.owner_kind='website_page' AND a.lifecycle='published'
            AND a.visibility='public' AND _variant IN ('original','large','medium','small')
            AND p.published_json IS NOT NULL
            AND EXISTS (
              SELECT 1 FROM jsonb_array_elements(
                CASE WHEN jsonb_typeof(p.published_json->'blocks')='array'
                  THEN p.published_json->'blocks' ELSE '[]'::jsonb END
              ) AS block WHERE block->>'type'='image' AND block->>'url'='/api/media/'||a.id::text||'/'||_variant
            );
        $public_read$;
        REVOKE ALL ON FUNCTION media.read_public_asset(uuid,text) FROM PUBLIC;

        -- Validate managed references before either snapshot can be committed.
        CREATE FUNCTION media.validate_website_page_references()
        RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $validate$
        DECLARE snapshot jsonb; block jsonb; ref text; parts text[];
        BEGIN
          FOREACH snapshot IN ARRAY ARRAY[NEW.draft_json,NEW.published_json] LOOP
            IF snapshot IS NULL THEN CONTINUE; END IF;
            FOR block IN SELECT value FROM jsonb_array_elements(
              CASE WHEN jsonb_typeof(snapshot->'blocks')='array'
                   THEN snapshot->'blocks' ELSE '[]'::jsonb END)
            LOOP
              ref:=block->>'url';
              IF ref IS NULL OR ref !~* '^(/|https://[^/]+/)api/media([/?#]|$)' THEN CONTINUE; END IF;
              parts:=regexp_match(ref,
                '^/api/media/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})/(original|large|medium|small)$');
              IF parts IS NULL OR block->>'type' IS DISTINCT FROM 'image' THEN
                RAISE EXCEPTION 'media_website_page_reference_invalid'
                  USING ERRCODE='23514',CONSTRAINT='ck_website_page_media_reference';
              END IF;
              PERFORM 1 FROM media.assets a
                JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=parts[2]
                WHERE a.id=parts[1]::uuid AND a.organization_id=NEW.organization_id
                  AND a.owner_kind='website_page' AND a.owner_id=NEW.slug
                  AND ((a.lifecycle='ready' AND a.visibility='draft')
                    OR (a.lifecycle='published' AND a.visibility='public'))
                FOR SHARE OF a,o;
              IF NOT FOUND THEN
                RAISE EXCEPTION 'media_website_page_reference_invalid'
                  USING ERRCODE='23514',CONSTRAINT='ck_website_page_media_reference';
              END IF;
            END LOOP;
          END LOOP;
          RETURN NEW;
        END $validate$;
        REVOKE ALL ON FUNCTION media.validate_website_page_references() FROM PUBLIC;
        CREATE TRIGGER website_page_media_validate
          BEFORE INSERT OR UPDATE OF draft_json,published_json ON public_content.website_pages
          FOR EACH ROW EXECUTE FUNCTION media.validate_website_page_references();

        CREATE FUNCTION media.sync_website_page_assets()
        RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $sync$
        BEGIN
          UPDATE media.assets a
             SET lifecycle='ready',visibility='draft',published_at=NULL,
                 updated_at=clock_timestamp(),version=version+1
           WHERE a.organization_id=NEW.organization_id AND a.owner_kind='website_page'
             AND a.owner_id=NEW.slug AND a.lifecycle='published'
             AND (NEW.published_json IS NULL OR NOT EXISTS (
               SELECT 1 FROM jsonb_array_elements(
                 CASE WHEN jsonb_typeof(NEW.published_json->'blocks')='array'
                   THEN NEW.published_json->'blocks' ELSE '[]'::jsonb END
               ) AS block WHERE block->>'type'='image' AND block->>'url' IN (
                 '/api/media/'||a.id::text||'/original','/api/media/'||a.id::text||'/large',
                 '/api/media/'||a.id::text||'/medium','/api/media/'||a.id::text||'/small')));
          IF NEW.published_json IS NOT NULL THEN
            UPDATE media.assets a
               SET lifecycle='published',visibility='public',
                   published_at=coalesce(a.published_at,clock_timestamp()),
                   updated_at=clock_timestamp(),version=version+1
             WHERE a.organization_id=NEW.organization_id AND a.owner_kind='website_page'
               AND a.owner_id=NEW.slug AND a.lifecycle='ready'
               AND EXISTS (
                 SELECT 1 FROM jsonb_array_elements(
                   CASE WHEN jsonb_typeof(NEW.published_json->'blocks')='array'
                     THEN NEW.published_json->'blocks' ELSE '[]'::jsonb END
                 ) AS block WHERE block->>'type'='image' AND block->>'url' IN (
                   '/api/media/'||a.id::text||'/original','/api/media/'||a.id::text||'/large',
                   '/api/media/'||a.id::text||'/medium','/api/media/'||a.id::text||'/small'));
          END IF;
          RETURN NEW;
        END $sync$;
        REVOKE ALL ON FUNCTION media.sync_website_page_assets() FROM PUBLIC;
        CREATE TRIGGER website_page_media_sync
          AFTER INSERT OR UPDATE OF published_json ON public_content.website_pages
          FOR EACH ROW EXECUTE FUNCTION media.sync_website_page_assets();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE public_content.website_pages,media.assets IN ACCESS EXCLUSIVE MODE;
        DO $guard$ BEGIN
          IF EXISTS (SELECT 1 FROM media.assets WHERE owner_kind='website_page')
          THEN RAISE EXCEPTION 'Preserve website-page media assets and lifecycle using audited forward recovery.'; END IF;
        END $guard$;
        DROP TRIGGER website_page_media_sync ON public_content.website_pages;
        DROP TRIGGER website_page_media_validate ON public_content.website_pages;
        DROP FUNCTION media.validate_website_page_references();
        DROP FUNCTION media.sync_website_page_assets();
        DROP FUNCTION media.read_public_asset(uuid,text);
        DROP FUNCTION media.read_admin_website_page_asset(text,uuid,text);
        DROP FUNCTION media.stage_website_page_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]);
        """);
}
