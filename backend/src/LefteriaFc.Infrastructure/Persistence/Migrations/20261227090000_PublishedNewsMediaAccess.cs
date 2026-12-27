using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Published article image ownership and explicit edit lifecycle.
/// Keep new reader/staging functions inaccessible to runtime roles until wired.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227090000_PublishedNewsMediaAccess")]
public sealed class PublishedNewsMediaAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- Imported IDs may already occupy all 128 characters. A bounded,
        -- domain-separated key preserves identity without truncation or
        -- collision with private news draft owners.
        CREATE FUNCTION media.news_article_owner_key(_id text)
        RETURNS text LANGUAGE sql IMMUTABLE STRICT SECURITY INVOKER
        SET search_path=pg_catalog,pg_temp AS $key$
          SELECT 'article:'||encode(sha256(convert_to(_id,'UTF8')),'hex');
        $key$;
        REVOKE ALL ON FUNCTION media.news_article_owner_key(text) FROM PUBLIC;

        CREATE FUNCTION media.stage_news_article_asset(
          _digest text,_org text,_article text,_request uuid,_alt text,
          _variants text[],_types text[],_widths integer[],_heights integer[],_payloads bytea[]
        ) RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $stage$
        DECLARE v_actor uuid; v_session uuid; v_role text; v_asset uuid;
        BEGIN
          IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
            OR _org IS NULL OR _org NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _article IS NULL OR length(_article) NOT BETWEEN 1 AND 128
            OR btrim(_article)='' OR _article ~ '[[:cntrl:]]'
            OR _request IS NULL OR _alt IS NULL OR btrim(_alt)=''
            OR length(_alt)>500 OR _alt ~ '[[:cntrl:]]'
          THEN RAISE EXCEPTION 'media_invalid_news_article_upload' USING ERRCODE='22023'; END IF;

          PERFORM identity.lock_admin_club_authority(_digest,_org);
          SELECT a.id,s.id,a.role INTO v_actor,v_session,v_role
            FROM identity.admin_sessions s
            JOIN identity.admin_accounts a ON a.id=s.admin_account_id
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_org
            WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
              AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
            FOR SHARE OF s,a,g;
          IF NOT FOUND OR v_role NOT IN ('super_admin','manager','editor','marketing')
          THEN RAISE EXCEPTION 'media_news_article_write_denied' USING ERRCODE='42501'; END IF;

          IF NOT EXISTS(SELECT 1 FROM public_content.import_state s
            WHERE s.id='initial' AND s.documents_count=(SELECT count(*) FROM public_content.documents))
          THEN RAISE EXCEPTION 'media_news_article_unavailable' USING ERRCODE='55000'; END IF;

          PERFORM 1 FROM public_content.documents d
            WHERE d.kind='news' AND d.organization_id=_org AND d.id=_article
              AND EXISTS(SELECT 1 FROM public_content.published_news_routes r
                WHERE r.organization_id=d.organization_id AND r.article_id=d.id AND r.alias=r.canonical_slug)
            FOR SHARE OF d;
          IF NOT FOUND THEN RAISE EXCEPTION 'media_news_article_not_found' USING ERRCODE='23503'; END IF;

          v_asset:=media.stage_asset(_org,'news',media.news_article_owner_key(_article),v_actor,_request,'draft',
            _alt,NULL,_variants,_types,_widths,_heights,_payloads);
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
            action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,
            'admin.news_article.media_upload','succeeded',_org,'published_article');
          RETURN v_asset;
        END $stage$;
        REVOKE ALL ON FUNCTION media.stage_news_article_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]) FROM PUBLIC;

        CREATE FUNCTION media.read_admin_news_article_asset(_digest text,_asset uuid,_variant text)
        RETURNS TABLE(content_type text,payload bytea,width integer,height integer,sha256 text)
        LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE v_org text; v_role text;
        BEGIN
          IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$' OR _asset IS NULL
            OR _variant IS NULL OR _variant NOT IN ('original','large','medium','small') THEN RETURN; END IF;
          SELECT a.organization_id INTO v_org FROM media.assets a
            JOIN public_content.documents d ON d.kind='news' AND d.organization_id=a.organization_id
              AND a.owner_id=media.news_article_owner_key(d.id)
            WHERE a.id=_asset AND a.owner_kind='news' AND a.lifecycle IN ('ready','published');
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
          THEN RAISE EXCEPTION 'media_news_article_read_denied' USING ERRCODE='42501'; END IF;
          RETURN QUERY
            SELECT o.content_type::text,o.payload,o.width,o.height,o.sha256::text
            FROM media.assets a
            JOIN public_content.documents d ON d.kind='news' AND d.organization_id=a.organization_id
              AND a.owner_id=media.news_article_owner_key(d.id)
            JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=_variant
            WHERE a.id=_asset AND a.organization_id=v_org AND a.owner_kind='news'
              AND ((a.lifecycle='ready' AND a.visibility='draft') OR (a.lifecycle='published' AND a.visibility='public'))
              AND EXISTS(SELECT 1 FROM public_content.published_news_routes r
                WHERE r.organization_id=d.organization_id AND r.article_id=d.id AND r.alias=r.canonical_slug);
        END $read$;
        REVOKE ALL ON FUNCTION media.read_admin_news_article_asset(text,uuid,text) FROM PUBLIC;

        -- The public projection is intentionally separate from the private
        -- readers. Only an actual saved public article edit can activate bytes.
        -- Never trust the image reference in an imported source or private draft.
        CREATE FUNCTION media.read_published_news_asset(_asset uuid,_variant text)
        RETURNS TABLE(content_type text,payload bytea,width integer,height integer,sha256 text)
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $public$
          SELECT o.content_type::text,o.payload,o.width,o.height,o.sha256::text
          FROM media.assets a
          JOIN public_content.edits e ON e.kind='news' AND e.organization_id=a.organization_id
            AND e.data_json->>'image_url'='/api/media/'||a.id::text||'/'||_variant
            AND a.owner_id=media.news_article_owner_key(e.id)
          JOIN public_content.documents d ON d.kind=e.kind AND d.organization_id=e.organization_id AND d.id=e.id
          JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=_variant
          WHERE a.id=_asset AND a.owner_kind='news' AND a.lifecycle='published' AND a.visibility='public'
            AND _variant IN ('original','large','medium','small')
            AND EXISTS(SELECT 1 FROM public_content.import_state s
              WHERE s.id='initial' AND s.documents_count=(SELECT count(*) FROM public_content.documents))
            AND EXISTS(SELECT 1 FROM public_content.published_news_routes r
              WHERE r.organization_id=d.organization_id AND r.article_id=d.id AND r.alias=r.canonical_slug);
        $public$;
        REVOKE ALL ON FUNCTION media.read_published_news_asset(uuid,text) FROM PUBLIC;

        CREATE FUNCTION media.validate_news_article_media_reference()
        RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $validate$
        DECLARE ref text; parts text[];
        BEGIN
          IF NEW.kind<>'news' THEN RETURN NEW; END IF;
          ref:=NEW.data_json->>'image_url';
          IF ref IS NULL OR ref !~* '^(/|https://[^/]+/)api/media([/?#]|$)' THEN RETURN NEW; END IF;
          parts:=regexp_match(ref,
            '^/api/media/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})/(original|large|medium|small)$');
          IF parts IS NULL OR ref<>'/api/media/'||parts[1]||'/'||parts[2] THEN
            RAISE EXCEPTION 'media_news_article_reference_invalid'
              USING ERRCODE='23514',CONSTRAINT='ck_news_article_media_reference';
          END IF;
          PERFORM 1 FROM media.assets a
            JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=parts[2]
            WHERE a.id=parts[1]::uuid AND a.organization_id=NEW.organization_id
              AND a.owner_kind='news' AND a.owner_id=media.news_article_owner_key(NEW.id)
              AND ((a.lifecycle='ready' AND a.visibility='draft') OR (a.lifecycle='published' AND a.visibility='public'))
            FOR SHARE OF a,o;
          IF NOT FOUND THEN
            RAISE EXCEPTION 'media_news_article_reference_invalid'
              USING ERRCODE='23514',CONSTRAINT='ck_news_article_media_reference';
          END IF;
          RETURN NEW;
        END $validate$;
        REVOKE ALL ON FUNCTION media.validate_news_article_media_reference() FROM PUBLIC;
        CREATE TRIGGER news_article_media_validate
          BEFORE INSERT OR UPDATE OF data_json ON public_content.edits
          FOR EACH ROW EXECUTE FUNCTION media.validate_news_article_media_reference();

        CREATE FUNCTION media.sync_news_article_assets()
        RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $sync$
        DECLARE v_org text; v_owner text; v_ref text;
        BEGIN
          IF TG_OP='DELETE' THEN
            IF OLD.kind<>'news' THEN RETURN OLD; END IF;
            v_org:=OLD.organization_id; v_owner:=media.news_article_owner_key(OLD.id); v_ref:=NULL;
          ELSE
            IF NEW.kind<>'news' THEN RETURN NEW; END IF;
            v_org:=NEW.organization_id; v_owner:=media.news_article_owner_key(NEW.id);
            v_ref:=NEW.data_json->>'image_url';
          END IF;
          UPDATE media.assets a SET lifecycle='ready',visibility='draft',published_at=NULL,
              updated_at=clock_timestamp(),version=version+1
            WHERE a.organization_id=v_org AND a.owner_kind='news' AND a.owner_id=v_owner
              AND a.lifecycle='published'
              AND (v_ref IS NULL OR NOT EXISTS(SELECT 1 FROM media.asset_objects o
                WHERE o.asset_id=a.id AND v_ref='/api/media/'||a.id::text||'/'||o.variant));
          UPDATE media.assets a SET lifecycle='published',visibility='public',published_at=clock_timestamp(),
              updated_at=clock_timestamp(),version=version+1
            WHERE a.organization_id=v_org AND a.owner_kind='news' AND a.owner_id=v_owner
              AND a.lifecycle='ready' AND a.visibility='draft'
              AND EXISTS(SELECT 1 FROM media.asset_objects o
                WHERE o.asset_id=a.id AND v_ref='/api/media/'||a.id::text||'/'||o.variant);
          IF TG_OP='DELETE' THEN RETURN OLD; END IF;
          RETURN NEW;
        END $sync$;
        REVOKE ALL ON FUNCTION media.sync_news_article_assets() FROM PUBLIC;
        CREATE TRIGGER news_article_media_sync
          AFTER INSERT OR UPDATE OF data_json OR DELETE ON public_content.edits
          FOR EACH ROW EXECUTE FUNCTION media.sync_news_article_assets();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE public_content.edits,media.assets IN ACCESS EXCLUSIVE MODE;
        DO $guard$ BEGIN
          IF EXISTS (SELECT 1 FROM media.assets WHERE owner_kind='news' AND owner_id LIKE 'article:%')
          THEN RAISE EXCEPTION 'Preserve published news media using audited forward recovery.'; END IF;
        END $guard$;
        DROP TRIGGER news_article_media_sync ON public_content.edits;
        DROP TRIGGER news_article_media_validate ON public_content.edits;
        DROP FUNCTION media.sync_news_article_assets();
        DROP FUNCTION media.validate_news_article_media_reference();
        DROP FUNCTION media.read_published_news_asset(uuid,text);
        DROP FUNCTION media.read_admin_news_article_asset(text,uuid,text);
        DROP FUNCTION media.stage_news_article_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]);
        DROP FUNCTION media.news_article_owner_key(text);
        """);
}
