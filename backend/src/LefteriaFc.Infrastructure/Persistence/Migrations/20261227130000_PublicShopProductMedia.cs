using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Image-only editorial overrides for current public merchandise.
/// Private POS product records, source prices, stock and checkout are untouched.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227130000_PublicShopProductMedia")]
public sealed class PublicShopProductMedia : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE media.assets DROP CONSTRAINT ck_media_asset_owner;
        ALTER TABLE media.assets ADD CONSTRAINT ck_media_asset_owner CHECK (
          owner_kind IN ('club','news','sponsor','partner','team','academy_group','pos_product','shop_product','event','gallery','website_page','training_editorial')
          AND length(btrim(owner_id)) BETWEEN 1 AND 128 AND owner_id=btrim(owner_id));

        CREATE OR REPLACE FUNCTION media.stage_asset(
          _org text,_kind text,_owner text,_actor uuid,_request uuid,_visibility text,
          _alt text,_filename text,_variants text[],_types text[],_widths integer[],_heights integer[],_payloads bytea[]
        ) RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $fn$
        DECLARE
          n integer; i integer; total bigint:=0; v_asset_id uuid; existing media.assets%ROWTYPE;
        BEGIN
          IF _org IS NULL OR _org NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _kind IS NULL OR _kind NOT IN ('club','news','sponsor','partner','team','academy_group','pos_product','shop_product','event','gallery','website_page','training_editorial')
            OR _owner IS NULL OR length(_owner) NOT BETWEEN 1 AND 128 OR _owner<>btrim(_owner)
            OR _actor IS NULL OR _request IS NULL
            OR (_kind='training_editorial' AND _visibility IS DISTINCT FROM 'quarantined')
            OR (_kind<>'training_editorial' AND _visibility IS DISTINCT FROM 'draft')
            OR (_alt IS NOT NULL AND (length(_alt)>500 OR _alt ~ '[[:cntrl:]]'))
            OR (_filename IS NOT NULL AND (length(_filename)>255 OR _filename ~ '[[:cntrl:]]'))
          THEN RAISE EXCEPTION 'media_invalid_metadata' USING ERRCODE='22023'; END IF;

          n:=cardinality(_variants);
          IF n IS NULL OR n NOT BETWEEN 1 AND 4
            OR cardinality(_types) IS DISTINCT FROM n OR cardinality(_widths) IS DISTINCT FROM n
            OR cardinality(_heights) IS DISTINCT FROM n OR cardinality(_payloads) IS DISTINCT FROM n
            OR array_ndims(_variants) IS DISTINCT FROM 1 OR array_lower(_variants,1) IS DISTINCT FROM 1
            OR array_ndims(_types) IS DISTINCT FROM 1 OR array_lower(_types,1) IS DISTINCT FROM 1
            OR array_ndims(_widths) IS DISTINCT FROM 1 OR array_lower(_widths,1) IS DISTINCT FROM 1
            OR array_ndims(_heights) IS DISTINCT FROM 1 OR array_lower(_heights,1) IS DISTINCT FROM 1
            OR array_ndims(_payloads) IS DISTINCT FROM 1 OR array_lower(_payloads,1) IS DISTINCT FROM 1
            OR array_position(_variants,'original') IS NULL
            OR (SELECT count(DISTINCT v) FROM unnest(_variants) AS t(v))<>n
          THEN RAISE EXCEPTION 'media_invalid_variants' USING ERRCODE='22023'; END IF;

          FOR i IN 1..n LOOP
            IF _variants[i] IS NULL OR _variants[i] NOT IN ('original','small','medium','large')
              OR _types[i] IS NULL OR _types[i] NOT IN ('image/jpeg','image/png','image/webp')
              OR _widths[i] IS NULL OR _widths[i] NOT BETWEEN 1 AND 8192
              OR _heights[i] IS NULL OR _heights[i] NOT BETWEEN 1 AND 8192
              OR _widths[i]::bigint*_heights[i]>16000000
              OR _payloads[i] IS NULL OR octet_length(_payloads[i]) NOT BETWEEN 1 AND 10485760
            THEN RAISE EXCEPTION 'media_invalid_variant' USING ERRCODE='22023'; END IF;
            total:=total+octet_length(_payloads[i]);
          END LOOP;
          IF total>20971520 THEN RAISE EXCEPTION 'media_asset_too_large' USING ERRCODE='22023'; END IF;

          -- Defense in depth: the trusted caller supplies the actor only after
          -- its owner-specific authorization. Revocation/disable is rechecked.
          PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g
            ON g.admin_account_id=a.id WHERE a.id=_actor AND a.is_active
              AND NOT a.invite_pending AND g.organization_id=_org FOR SHARE OF a,g;
          IF NOT FOUND THEN RAISE EXCEPTION 'media_scope_denied' USING ERRCODE='42501'; END IF;

          -- The usage row serializes quota and replay operations within the
          -- organization. No sum-then-write quota race is possible.
          INSERT INTO media.organization_usage(organization_id) VALUES(_org) ON CONFLICT DO NOTHING;
          PERFORM 1 FROM media.organization_usage u WHERE u.organization_id=_org FOR UPDATE;

          SELECT * INTO existing FROM media.assets a WHERE a.organization_id=_org AND a.idempotency_key=_request;
          IF FOUND THEN
            IF existing.created_by_admin_id<>_actor OR existing.owner_kind<>_kind OR existing.owner_id<>_owner
            THEN RAISE EXCEPTION 'media_scope_denied' USING ERRCODE='42501'; END IF;
            IF existing.lifecycle<>'ready' OR existing.visibility<>_visibility
              OR existing.alt_text IS DISTINCT FROM _alt OR existing.original_filename IS DISTINCT FROM _filename
              OR (SELECT count(*) FROM media.asset_objects o WHERE o.asset_id=existing.id)<>n
            THEN RAISE EXCEPTION 'media_idempotency_conflict' USING ERRCODE='23505'; END IF;
            FOR i IN 1..n LOOP
              IF NOT EXISTS(SELECT 1 FROM media.asset_objects o WHERE o.asset_id=existing.id
                AND o.variant=_variants[i] AND o.content_type=_types[i]
                AND o.width=_widths[i] AND o.height=_heights[i] AND o.payload=_payloads[i])
              THEN RAISE EXCEPTION 'media_idempotency_conflict' USING ERRCODE='23505'; END IF;
            END LOOP;
            RETURN existing.id;
          END IF;

          UPDATE media.organization_usage u SET stored_bytes=u.stored_bytes+total
            WHERE u.organization_id=_org AND total<=u.max_bytes-u.stored_bytes;
          IF NOT FOUND THEN RAISE EXCEPTION 'media_quota_exceeded' USING ERRCODE='54000'; END IF;

          v_asset_id:=gen_random_uuid();
          INSERT INTO media.assets(id,organization_id,owner_kind,owner_id,visibility,lifecycle,
            alt_text,original_filename,created_by_admin_id,idempotency_key)
          VALUES(v_asset_id,_org,_kind,_owner,_visibility,'pending',_alt,_filename,_actor,_request);
          FOR i IN 1..n LOOP
            INSERT INTO media.asset_objects(id,asset_id,variant,content_type,width,height,payload)
            VALUES(gen_random_uuid(),v_asset_id,_variants[i],_types[i],_widths[i],_heights[i],_payloads[i]);
          END LOOP;
          UPDATE media.assets a SET lifecycle='ready' WHERE a.id=v_asset_id;
          RETURN v_asset_id;
        END $fn$;
        REVOKE ALL ON FUNCTION media.stage_asset(text,text,text,uuid,uuid,text,text,text,text[],text[],integer[],integer[],bytea[]) FROM PUBLIC;

        -- Keep the current signed product snapshot immutable. NULL asset and
        -- variant restore the original imported image, not a new product.
        CREATE TABLE media.shop_product_images (
          organization_id varchar(32) NOT NULL REFERENCES club.organizations(id) ON DELETE RESTRICT,
          product_id varchar(128) COLLATE "C" NOT NULL,
          asset_id uuid,
          variant varchar(12),
          version bigint NOT NULL CHECK(version BETWEEN 1 AND 9007199254740991),
          updated_at timestamptz NOT NULL DEFAULT statement_timestamp(),
          PRIMARY KEY(organization_id,product_id),
          FOREIGN KEY(asset_id,variant) REFERENCES media.asset_objects(asset_id,variant) ON DELETE RESTRICT,
          CHECK(organization_id IN ('lefteria_fc','lefteria_fc_academy')),
          CHECK(length(btrim(product_id)) BETWEEN 1 AND 128 AND product_id=btrim(product_id)),
          CHECK((asset_id IS NULL)=(variant IS NULL))
        );
        ALTER TABLE media.shop_product_images ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON TABLE media.shop_product_images FROM PUBLIC;

        CREATE FUNCTION media.shop_product_exists(_org text,_id text)
        RETURNS boolean LANGUAGE sql STABLE SECURITY INVOKER
        SET search_path=pg_catalog,pg_temp AS $target$
          SELECT _org IN ('lefteria_fc','lefteria_fc_academy')
            AND media.sponsorship_sections_ready()
            AND EXISTS(SELECT 1 FROM public_sections.current c JOIN public_sections.documents d
              ON d.snapshot_version=c.snapshot_version
              WHERE c.id='current' AND d.kind='product' AND d.organization_id=_org AND d.id=_id);
        $target$;
        REVOKE ALL ON FUNCTION media.shop_product_exists(text,text) FROM PUBLIC;

        -- Internal helper. Runtime roles may never invoke it directly or
        -- supply an actor/role rather than the current authenticated digest.
        CREATE FUNCTION media.lock_shop_product_authority(_digest text,_org text)
        RETURNS TABLE(actor_id uuid,session_id uuid)
        LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $auth$
        BEGIN
          IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
            OR _org IS NULL OR _org NOT IN ('lefteria_fc','lefteria_fc_academy')
          THEN RAISE EXCEPTION 'media_shop_invalid_scope' USING ERRCODE='22023'; END IF;
          PERFORM identity.lock_admin_club_authority(_digest,_org);
          RETURN QUERY SELECT a.id,s.id FROM identity.admin_sessions s
            JOIN identity.admin_accounts a ON a.id=s.admin_account_id
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_org
            WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
              AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
              AND a.role IN ('manager','super_admin')
            FOR SHARE OF s,a,g;
          IF NOT FOUND THEN RAISE EXCEPTION 'media_shop_authority_denied' USING ERRCODE='42501'; END IF;
        END $auth$;
        REVOKE ALL ON FUNCTION media.lock_shop_product_authority(text,text) FROM PUBLIC;

        CREATE FUNCTION media.stage_shop_product_asset(
          _digest text,_org text,_id text,_request uuid,_alt text,
          _variants text[],_types text[],_widths integer[],_heights integer[],_payloads bytea[]
        ) RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $stage$
        DECLARE v_actor uuid; v_session uuid; v_asset uuid;
        BEGIN
          IF _id IS NULL OR length(_id) NOT BETWEEN 1 AND 128 OR _id<>btrim(_id)
            OR _id ~ '[[:cntrl:]]' OR _request IS NULL OR _alt IS NULL OR btrim(_alt)=''
            OR length(_alt)>500 OR _alt ~ '[[:cntrl:]]'
          THEN RAISE EXCEPTION 'media_shop_upload_invalid' USING ERRCODE='22023'; END IF;
          SELECT actor_id,session_id INTO STRICT v_actor,v_session FROM media.lock_shop_product_authority(_digest,_org);
          PERFORM 1 FROM public_sections.current WHERE id='current' FOR SHARE;
          IF NOT media.sponsorship_sections_ready()
          THEN RAISE EXCEPTION 'media_shop_source_unavailable' USING ERRCODE='55000'; END IF;
          IF NOT media.shop_product_exists(_org,_id)
          THEN RAISE EXCEPTION 'media_shop_product_not_found' USING ERRCODE='23503'; END IF;
          v_asset:=media.stage_asset(_org,'shop_product',_id,v_actor,_request,'draft',
            _alt,NULL,_variants,_types,_widths,_heights,_payloads);
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
            action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,
            'admin.shop.product.media_upload','succeeded',_org,'public_catalog');
          RETURN v_asset;
        END $stage$;
        REVOKE ALL ON FUNCTION media.stage_shop_product_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]) FROM PUBLIC;

        CREATE FUNCTION media.read_admin_shop_product_asset(_digest text,_asset uuid,_variant text)
        RETURNS TABLE(content_type text,payload bytea,width integer,height integer,sha256 text)
        LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE v_org text;
        BEGIN
          IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$' OR _asset IS NULL
            OR _variant IS NULL OR _variant NOT IN ('original','large','medium','small') THEN RETURN; END IF;
          SELECT a.organization_id INTO v_org FROM media.assets a
            WHERE a.id=_asset AND a.owner_kind='shop_product' AND a.lifecycle IN ('ready','published');
          IF NOT FOUND THEN RETURN; END IF;
          PERFORM 1 FROM media.lock_shop_product_authority(_digest,v_org);
          RETURN QUERY SELECT o.content_type::text,o.payload,o.width,o.height,o.sha256::text
            FROM media.assets a JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=_variant
            WHERE a.id=_asset AND a.organization_id=v_org AND a.owner_kind='shop_product'
              AND ((a.lifecycle='ready' AND a.visibility='draft') OR (a.lifecycle='published' AND a.visibility='public'))
              AND media.shop_product_exists(a.organization_id,a.owner_id);
        END $read$;
        REVOKE ALL ON FUNCTION media.read_admin_shop_product_asset(text,uuid,text) FROM PUBLIC;

        CREATE FUNCTION media.read_published_shop_product_images(_org text)
        RETURNS TABLE(product_id text,image_url text)
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $projection$
          SELECT p.product_id::text,'/api/media/'||a.id::text||'/'||p.variant
          FROM media.shop_product_images p
          JOIN media.assets a ON a.id=p.asset_id AND a.organization_id=p.organization_id
            AND a.owner_kind='shop_product' AND a.owner_id=p.product_id
          JOIN media.asset_objects o ON o.asset_id=p.asset_id AND o.variant=p.variant
          WHERE p.organization_id=_org AND a.lifecycle='published' AND a.visibility='public'
            AND media.shop_product_exists(p.organization_id,p.product_id);
        $projection$;
        REVOKE ALL ON FUNCTION media.read_published_shop_product_images(text) FROM PUBLIC;

        CREATE FUNCTION media.read_published_shop_product_asset(_asset uuid,_variant text)
        RETURNS TABLE(content_type text,payload bytea,width integer,height integer,sha256 text)
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $public$
          SELECT o.content_type::text,o.payload,o.width,o.height,o.sha256::text
          FROM media.shop_product_images p
          JOIN media.assets a ON a.id=p.asset_id AND a.organization_id=p.organization_id
            AND a.owner_kind='shop_product' AND a.owner_id=p.product_id
          JOIN media.asset_objects o ON o.asset_id=p.asset_id AND o.variant=p.variant
          WHERE p.asset_id=_asset AND p.variant=_variant AND a.lifecycle='published' AND a.visibility='public'
            AND media.shop_product_exists(p.organization_id,p.product_id);
        $public$;
        REVOKE ALL ON FUNCTION media.read_published_shop_product_asset(uuid,text) FROM PUBLIC;

        CREATE FUNCTION media.read_admin_shop_product_images(_digest text,_org text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $list$
        DECLARE v_snapshot integer;
        BEGIN
          PERFORM 1 FROM media.lock_shop_product_authority(_digest,_org);
          SELECT snapshot_version INTO v_snapshot FROM public_sections.current WHERE id='current' FOR SHARE;
          IF NOT media.sponsorship_sections_ready()
          THEN RAISE EXCEPTION 'media_shop_source_unavailable' USING ERRCODE='55000'; END IF;
          IF (SELECT count(*) FROM public_sections.documents d WHERE d.snapshot_version=v_snapshot
            AND d.kind='product' AND d.organization_id=_org)>500
          THEN RAISE EXCEPTION 'media_shop_catalog_too_large' USING ERRCODE='54000'; END IF;
          RETURN jsonb_build_object('organization_id',_org,'products',COALESCE((
            SELECT jsonb_agg(jsonb_build_object('id',d.id,'name',d.data_json->>'name',
              'imported_image_url',d.data_json->>'image_url',
              'image_url',COALESCE(v.image_url,d.data_json->>'image_url'),
              'has_override',v.image_url IS NOT NULL,'version',COALESCE(p.version,0))
              ORDER BY d.display_order,d.id)
            FROM public_sections.documents d
            LEFT JOIN media.shop_product_images p ON p.organization_id=d.organization_id AND p.product_id=d.id
            LEFT JOIN media.read_published_shop_product_images(_org) v ON v.product_id=d.id
            WHERE d.snapshot_version=v_snapshot AND d.kind='product' AND d.organization_id=_org),'[]'::jsonb));
        END $list$;
        REVOKE ALL ON FUNCTION media.read_admin_shop_product_images(text,text) FROM PUBLIC;

        CREATE FUNCTION media.save_shop_product_image(_digest text,_org text,_id text,_expected bigint,_asset uuid,_variant text)
        RETURNS bigint LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $save$
        DECLARE v_actor uuid; v_session uuid; v_version bigint; v_next bigint;
        BEGIN
          IF _id IS NULL OR length(_id) NOT BETWEEN 1 AND 128 OR _id<>btrim(_id) OR _id ~ '[[:cntrl:]]'
            OR _expected IS NULL OR _expected<0 OR _expected>=9007199254740991
            OR (_asset IS NULL)<>(_variant IS NULL)
            OR (_variant IS NOT NULL AND _variant NOT IN ('original','large','medium','small'))
          THEN RAISE EXCEPTION 'media_shop_reference_invalid' USING ERRCODE='22023'; END IF;
          SELECT actor_id,session_id INTO STRICT v_actor,v_session FROM media.lock_shop_product_authority(_digest,_org);
          PERFORM 1 FROM public_sections.current WHERE id='current' FOR SHARE;
          IF NOT media.sponsorship_sections_ready()
          THEN RAISE EXCEPTION 'media_shop_source_unavailable' USING ERRCODE='55000'; END IF;
          IF NOT media.shop_product_exists(_org,_id)
          THEN RAISE EXCEPTION 'media_shop_product_not_found' USING ERRCODE='23503'; END IF;
          SELECT version INTO v_version FROM media.shop_product_images
            WHERE organization_id=_org AND product_id=_id FOR UPDATE;
          IF COALESCE(v_version,0)<>_expected
          THEN RAISE EXCEPTION 'media_shop_version_conflict' USING ERRCODE='P0001'; END IF;
          IF _asset IS NOT NULL THEN
            PERFORM 1 FROM media.assets a JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=_variant
              WHERE a.id=_asset AND a.organization_id=_org AND a.owner_kind='shop_product' AND a.owner_id=_id
                AND ((a.lifecycle='ready' AND a.visibility='draft') OR (a.lifecycle='published' AND a.visibility='public'))
              FOR UPDATE OF a FOR SHARE OF o;
            IF NOT FOUND THEN RAISE EXCEPTION 'media_shop_reference_invalid'
              USING ERRCODE='23514',CONSTRAINT='ck_shop_product_media_reference'; END IF;
          END IF;

          INSERT INTO media.shop_product_images(organization_id,product_id,asset_id,variant,version)
            VALUES(_org,_id,_asset,_variant,1)
            ON CONFLICT(organization_id,product_id) DO UPDATE SET asset_id=excluded.asset_id,
              variant=excluded.variant,version=shop_product_images.version+1,updated_at=clock_timestamp()
            WHERE shop_product_images.version=_expected
            RETURNING version INTO v_next;
          IF v_next IS NULL THEN RAISE EXCEPTION 'media_shop_version_conflict' USING ERRCODE='P0001'; END IF;

          UPDATE media.assets a SET lifecycle='ready',visibility='draft',published_at=NULL,
              updated_at=clock_timestamp(),version=version+1
            WHERE a.organization_id=_org AND a.owner_kind='shop_product' AND a.owner_id=_id
              AND a.lifecycle='published' AND a.id IS DISTINCT FROM _asset;
          UPDATE media.assets a SET lifecycle='published',visibility='public',published_at=clock_timestamp(),
              updated_at=clock_timestamp(),version=version+1
            WHERE a.id=_asset AND a.organization_id=_org AND a.owner_kind='shop_product' AND a.owner_id=_id
              AND a.lifecycle='ready' AND a.visibility='draft';
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
            action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,
            'admin.shop.product.image_save','succeeded',_org,'public_catalog');
          RETURN v_next;
        END $save$;
        REVOKE ALL ON FUNCTION media.save_shop_product_image(text,text,text,bigint,uuid,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE media.shop_product_images,media.assets IN ACCESS EXCLUSIVE MODE;
        DO $guard$ BEGIN
          IF EXISTS (SELECT 1 FROM media.shop_product_images)
            OR EXISTS (SELECT 1 FROM media.assets WHERE owner_kind='shop_product')
          THEN RAISE EXCEPTION 'Preserve shop product media using audited forward recovery.'; END IF;
        END $guard$;
        DROP FUNCTION media.save_shop_product_image(text,text,text,bigint,uuid,text);
        DROP FUNCTION media.read_admin_shop_product_images(text,text);
        DROP FUNCTION media.read_published_shop_product_asset(uuid,text);
        DROP FUNCTION media.read_published_shop_product_images(text);
        DROP FUNCTION media.read_admin_shop_product_asset(text,uuid,text);
        DROP FUNCTION media.stage_shop_product_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]);
        DROP FUNCTION media.lock_shop_product_authority(text,text);
        DROP FUNCTION media.shop_product_exists(text,text);
        DROP TABLE media.shop_product_images;
        CREATE OR REPLACE FUNCTION media.stage_asset(
          _org text,_kind text,_owner text,_actor uuid,_request uuid,_visibility text,
          _alt text,_filename text,_variants text[],_types text[],_widths integer[],_heights integer[],_payloads bytea[]
        ) RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $fn$
        DECLARE
          n integer; i integer; total bigint:=0; v_asset_id uuid; existing media.assets%ROWTYPE;
        BEGIN
          IF _org IS NULL OR _org NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _kind IS NULL OR _kind NOT IN ('club','news','sponsor','partner','team','academy_group','pos_product','event','gallery','website_page','training_editorial')
            OR _owner IS NULL OR length(_owner) NOT BETWEEN 1 AND 128 OR _owner<>btrim(_owner)
            OR _actor IS NULL OR _request IS NULL
            OR (_kind='training_editorial' AND _visibility IS DISTINCT FROM 'quarantined')
            OR (_kind<>'training_editorial' AND _visibility IS DISTINCT FROM 'draft')
            OR (_alt IS NOT NULL AND (length(_alt)>500 OR _alt ~ '[[:cntrl:]]'))
            OR (_filename IS NOT NULL AND (length(_filename)>255 OR _filename ~ '[[:cntrl:]]'))
          THEN RAISE EXCEPTION 'media_invalid_metadata' USING ERRCODE='22023'; END IF;

          n:=cardinality(_variants);
          IF n IS NULL OR n NOT BETWEEN 1 AND 4
            OR cardinality(_types) IS DISTINCT FROM n OR cardinality(_widths) IS DISTINCT FROM n
            OR cardinality(_heights) IS DISTINCT FROM n OR cardinality(_payloads) IS DISTINCT FROM n
            OR array_ndims(_variants) IS DISTINCT FROM 1 OR array_lower(_variants,1) IS DISTINCT FROM 1
            OR array_ndims(_types) IS DISTINCT FROM 1 OR array_lower(_types,1) IS DISTINCT FROM 1
            OR array_ndims(_widths) IS DISTINCT FROM 1 OR array_lower(_widths,1) IS DISTINCT FROM 1
            OR array_ndims(_heights) IS DISTINCT FROM 1 OR array_lower(_heights,1) IS DISTINCT FROM 1
            OR array_ndims(_payloads) IS DISTINCT FROM 1 OR array_lower(_payloads,1) IS DISTINCT FROM 1
            OR array_position(_variants,'original') IS NULL
            OR (SELECT count(DISTINCT v) FROM unnest(_variants) AS t(v))<>n
          THEN RAISE EXCEPTION 'media_invalid_variants' USING ERRCODE='22023'; END IF;

          FOR i IN 1..n LOOP
            IF _variants[i] IS NULL OR _variants[i] NOT IN ('original','small','medium','large')
              OR _types[i] IS NULL OR _types[i] NOT IN ('image/jpeg','image/png','image/webp')
              OR _widths[i] IS NULL OR _widths[i] NOT BETWEEN 1 AND 8192
              OR _heights[i] IS NULL OR _heights[i] NOT BETWEEN 1 AND 8192
              OR _widths[i]::bigint*_heights[i]>16000000
              OR _payloads[i] IS NULL OR octet_length(_payloads[i]) NOT BETWEEN 1 AND 10485760
            THEN RAISE EXCEPTION 'media_invalid_variant' USING ERRCODE='22023'; END IF;
            total:=total+octet_length(_payloads[i]);
          END LOOP;
          IF total>20971520 THEN RAISE EXCEPTION 'media_asset_too_large' USING ERRCODE='22023'; END IF;

          -- Defense in depth: the trusted caller supplies the actor only after
          -- its owner-specific authorization. Revocation/disable is rechecked.
          PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g
            ON g.admin_account_id=a.id WHERE a.id=_actor AND a.is_active
              AND NOT a.invite_pending AND g.organization_id=_org FOR SHARE OF a,g;
          IF NOT FOUND THEN RAISE EXCEPTION 'media_scope_denied' USING ERRCODE='42501'; END IF;

          -- The usage row serializes quota and replay operations within the
          -- organization. No sum-then-write quota race is possible.
          INSERT INTO media.organization_usage(organization_id) VALUES(_org) ON CONFLICT DO NOTHING;
          PERFORM 1 FROM media.organization_usage u WHERE u.organization_id=_org FOR UPDATE;

          SELECT * INTO existing FROM media.assets a WHERE a.organization_id=_org AND a.idempotency_key=_request;
          IF FOUND THEN
            IF existing.created_by_admin_id<>_actor OR existing.owner_kind<>_kind OR existing.owner_id<>_owner
            THEN RAISE EXCEPTION 'media_scope_denied' USING ERRCODE='42501'; END IF;
            IF existing.lifecycle<>'ready' OR existing.visibility<>_visibility
              OR existing.alt_text IS DISTINCT FROM _alt OR existing.original_filename IS DISTINCT FROM _filename
              OR (SELECT count(*) FROM media.asset_objects o WHERE o.asset_id=existing.id)<>n
            THEN RAISE EXCEPTION 'media_idempotency_conflict' USING ERRCODE='23505'; END IF;
            FOR i IN 1..n LOOP
              IF NOT EXISTS(SELECT 1 FROM media.asset_objects o WHERE o.asset_id=existing.id
                AND o.variant=_variants[i] AND o.content_type=_types[i]
                AND o.width=_widths[i] AND o.height=_heights[i] AND o.payload=_payloads[i])
              THEN RAISE EXCEPTION 'media_idempotency_conflict' USING ERRCODE='23505'; END IF;
            END LOOP;
            RETURN existing.id;
          END IF;

          UPDATE media.organization_usage u SET stored_bytes=u.stored_bytes+total
            WHERE u.organization_id=_org AND total<=u.max_bytes-u.stored_bytes;
          IF NOT FOUND THEN RAISE EXCEPTION 'media_quota_exceeded' USING ERRCODE='54000'; END IF;

          v_asset_id:=gen_random_uuid();
          INSERT INTO media.assets(id,organization_id,owner_kind,owner_id,visibility,lifecycle,
            alt_text,original_filename,created_by_admin_id,idempotency_key)
          VALUES(v_asset_id,_org,_kind,_owner,_visibility,'pending',_alt,_filename,_actor,_request);
          FOR i IN 1..n LOOP
            INSERT INTO media.asset_objects(id,asset_id,variant,content_type,width,height,payload)
            VALUES(gen_random_uuid(),v_asset_id,_variants[i],_types[i],_widths[i],_heights[i],_payloads[i]);
          END LOOP;
          UPDATE media.assets a SET lifecycle='ready' WHERE a.id=v_asset_id;
          RETURN v_asset_id;
        END $fn$;
        REVOKE ALL ON FUNCTION media.stage_asset(text,text,text,uuid,uuid,text,text,text,text[],text[],integer[],integer[],bytea[]) FROM PUBLIC;
        ALTER TABLE media.assets DROP CONSTRAINT ck_media_asset_owner;
        ALTER TABLE media.assets ADD CONSTRAINT ck_media_asset_owner CHECK (
          owner_kind IN ('club','news','sponsor','partner','team','academy_group','pos_product','event','gallery','website_page','training_editorial')
          AND length(btrim(owner_id)) BETWEEN 1 AND 128 AND owner_id=btrim(owner_id));
        """);
}
