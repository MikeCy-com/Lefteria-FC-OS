using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Owner-specific, unpublished news media. No runtime grants or
/// public publication path are introduced by this migration.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227003000_NewsDraftMediaAccess")]
public sealed class NewsDraftMediaAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE FUNCTION media.stage_news_draft_asset(
          _digest text,_org text,_draft text,_request uuid,_alt text,
          _variants text[],_types text[],_widths integer[],_heights integer[],_payloads bytea[]
        ) RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $stage$
        DECLARE v_actor uuid; v_session uuid; v_role text; v_asset uuid;
        BEGIN
          IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
            OR _org IS NULL OR _org NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _draft IS NULL OR _draft !~ '^draft_[0-9a-f]{32}$'
            OR _request IS NULL OR _alt IS NULL OR btrim(_alt)=''
            OR length(_alt)>500 OR _alt ~ '[[:cntrl:]]'
          THEN RAISE EXCEPTION 'media_invalid_news_draft_upload' USING ERRCODE='22023'; END IF;

          PERFORM identity.lock_admin_club_authority(_digest,_org);
          SELECT a.id,s.id,a.role INTO v_actor,v_session,v_role
            FROM identity.admin_sessions s
            JOIN identity.admin_accounts a ON a.id=s.admin_account_id
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_org
            WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
              AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
            FOR SHARE OF s,a,g;
          IF NOT FOUND OR v_role NOT IN ('super_admin','manager','editor','marketing')
          THEN RAISE EXCEPTION 'media_news_draft_write_denied' USING ERRCODE='42501'; END IF;

          PERFORM 1 FROM public_content.news_drafts WHERE organization_id=_org AND id=_draft FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'media_news_draft_not_found' USING ERRCODE='23503'; END IF;

          -- A distinct owner prefix cannot collide with a published article ID.
          v_asset:=media.stage_asset(_org,'news','draft:'||_draft,v_actor,_request,'draft',
            _alt,NULL,_variants,_types,_widths,_heights,_payloads);
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
            action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,
            'admin.news_draft.media_upload','succeeded',_org,'unpublished_news');
          RETURN v_asset;
        END $stage$;
        REVOKE ALL ON FUNCTION media.stage_news_draft_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]) FROM PUBLIC;

        CREATE FUNCTION media.read_admin_news_draft_asset(_digest text,_asset uuid,_variant text)
        RETURNS TABLE(content_type text,payload bytea,width integer,height integer,sha256 text)
        LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE v_org text; v_role text;
        BEGIN
          IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$' OR _asset IS NULL
            OR _variant IS NULL OR _variant NOT IN ('original','large','medium','small') THEN RETURN; END IF;
          SELECT a.organization_id INTO v_org FROM media.assets a
            JOIN public_content.news_drafts d ON d.organization_id=a.organization_id AND a.owner_id='draft:'||d.id
            WHERE a.id=_asset AND a.owner_kind='news' AND a.lifecycle='ready' AND a.visibility='draft';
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
          THEN RAISE EXCEPTION 'media_news_draft_read_denied' USING ERRCODE='42501'; END IF;
          RETURN QUERY
            SELECT o.content_type::text,o.payload,o.width,o.height,o.sha256::text
            FROM media.assets a
            JOIN public_content.news_drafts d ON d.organization_id=a.organization_id AND a.owner_id='draft:'||d.id
            JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=_variant
            WHERE a.id=_asset AND a.organization_id=v_org AND a.owner_kind='news'
              AND a.lifecycle='ready' AND a.visibility='draft';
        END $read$;
        REVOKE ALL ON FUNCTION media.read_admin_news_draft_asset(text,uuid,text) FROM PUBLIC;

        CREATE FUNCTION media.validate_news_draft_media_reference()
        RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $validate$
        DECLARE ref text; parts text[];
        BEGIN
          ref:=NEW.data_json->>'image_url';
          IF ref IS NULL OR ref !~* '^(/|https://[^/]+/)api/media([/?#]|$)' THEN RETURN NEW; END IF;
          parts:=regexp_match(ref,
            '^/api/media/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})/(original|large|medium|small)$');
          IF parts IS NULL THEN
            RAISE EXCEPTION 'media_news_draft_reference_invalid'
              USING ERRCODE='23514',CONSTRAINT='ck_news_draft_media_reference';
          END IF;
          PERFORM 1 FROM media.assets a
            JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=parts[2]
            WHERE a.id=parts[1]::uuid AND a.organization_id=NEW.organization_id
              AND a.owner_kind='news' AND a.owner_id='draft:'||NEW.id
              AND a.lifecycle='ready' AND a.visibility='draft'
            FOR SHARE OF a,o;
          IF NOT FOUND THEN
            RAISE EXCEPTION 'media_news_draft_reference_invalid'
              USING ERRCODE='23514',CONSTRAINT='ck_news_draft_media_reference';
          END IF;
          RETURN NEW;
        END $validate$;
        REVOKE ALL ON FUNCTION media.validate_news_draft_media_reference() FROM PUBLIC;
        CREATE TRIGGER news_draft_media_validate
          BEFORE INSERT OR UPDATE OF data_json ON public_content.news_drafts
          FOR EACH ROW EXECUTE FUNCTION media.validate_news_draft_media_reference();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE public_content.news_drafts,media.assets IN ACCESS EXCLUSIVE MODE;
        DO $guard$ BEGIN
          IF EXISTS (SELECT 1 FROM media.assets WHERE owner_kind='news' AND owner_id LIKE 'draft:%')
          THEN RAISE EXCEPTION 'Preserve private news draft media using audited forward recovery.'; END IF;
        END $guard$;
        DROP TRIGGER news_draft_media_validate ON public_content.news_drafts;
        DROP FUNCTION media.validate_news_draft_media_reference();
        DROP FUNCTION media.read_admin_news_draft_asset(text,uuid,text);
        DROP FUNCTION media.stage_news_draft_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]);
        """);
}
