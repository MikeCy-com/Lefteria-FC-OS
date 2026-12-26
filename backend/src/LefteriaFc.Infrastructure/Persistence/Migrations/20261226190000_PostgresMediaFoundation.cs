using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>
/// PostgreSQL-native image bytes and metadata. No runtime access is granted.
/// Only reviewed, owner-specific authorized wrappers may use the internal
/// staging and tombstone operations in subsequent slices.
/// </summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261226190000_PostgresMediaFoundation")]
public sealed class PostgresMediaFoundation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE SCHEMA media;
        REVOKE ALL ON SCHEMA media FROM PUBLIC;

        CREATE TABLE media.organization_usage (
          organization_id varchar(32) PRIMARY KEY REFERENCES club.organizations(id) ON DELETE RESTRICT,
          stored_bytes bigint NOT NULL DEFAULT 0,
          max_bytes bigint NOT NULL DEFAULT 2147483648,
          CONSTRAINT ck_media_usage CHECK (stored_bytes >= 0 AND max_bytes > 0 AND stored_bytes <= max_bytes)
        );

        CREATE TABLE media.assets (
          id uuid PRIMARY KEY,
          organization_id varchar(32) NOT NULL REFERENCES club.organizations(id) ON DELETE RESTRICT,
          owner_kind varchar(32) NOT NULL,
          owner_id varchar(128) NOT NULL,
          visibility varchar(16) NOT NULL DEFAULT 'draft',
          lifecycle varchar(16) NOT NULL DEFAULT 'pending',
          alt_text varchar(500),
          original_filename varchar(255),
          created_by_admin_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          idempotency_key uuid NOT NULL,
          version bigint NOT NULL DEFAULT 1,
          created_at timestamptz NOT NULL DEFAULT statement_timestamp(),
          updated_at timestamptz NOT NULL DEFAULT statement_timestamp(),
          published_at timestamptz,
          deleted_at timestamptz,
          CONSTRAINT uq_media_asset_idempotency UNIQUE(organization_id,idempotency_key),
          CONSTRAINT ck_media_asset_owner CHECK (
            owner_kind IN ('club','news','sponsor','partner','team','academy_group','pos_product','event','gallery','website_page','training_editorial')
            AND length(btrim(owner_id)) BETWEEN 1 AND 128 AND owner_id=btrim(owner_id)),
          CONSTRAINT ck_media_asset_scope CHECK (organization_id IN ('lefteria_fc','lefteria_fc_academy')),
          CONSTRAINT ck_media_asset_visibility CHECK (visibility IN ('draft','private','quarantined','public')),
          CONSTRAINT ck_media_asset_lifecycle CHECK (lifecycle IN ('pending','ready','published','rejected','tombstoned')),
          CONSTRAINT ck_media_asset_publication CHECK (
            (lifecycle='published')=(published_at IS NOT NULL)
            AND (lifecycle='tombstoned')=(deleted_at IS NOT NULL)
            AND (lifecycle<>'published' OR visibility='public')
            AND (visibility<>'public' OR lifecycle='published')
            AND (lifecycle<>'rejected' OR visibility='quarantined')
            AND (owner_kind<>'training_editorial' OR visibility='quarantined')),
          CONSTRAINT ck_media_asset_version CHECK (version BETWEEN 1 AND 2147483647),
          CONSTRAINT ck_media_asset_alt CHECK (alt_text IS NULL OR (length(alt_text)<=500 AND alt_text !~ '[[:cntrl:]]')),
          CONSTRAINT ck_media_asset_filename CHECK (
            original_filename IS NULL OR (length(original_filename)<=255 AND original_filename !~ '[[:cntrl:]]'))
        );

        -- Payload is TOAST-backed bytea in the same row as its immutable
        -- variant metadata. There is no metadata-only object or external key.
        -- Listing projections MUST select metadata columns, never SELECT *.
        CREATE TABLE media.asset_objects (
          id uuid PRIMARY KEY,
          asset_id uuid NOT NULL REFERENCES media.assets(id) ON DELETE RESTRICT,
          variant varchar(12) NOT NULL,
          content_type varchar(32) NOT NULL,
          width integer NOT NULL,
          height integer NOT NULL,
          payload bytea NOT NULL,
          byte_count bigint GENERATED ALWAYS AS (octet_length(payload)::bigint) STORED,
          sha256 varchar(64) GENERATED ALWAYS AS (encode(pg_catalog.sha256(payload),'hex')) STORED,
          created_at timestamptz NOT NULL DEFAULT statement_timestamp(),
          CONSTRAINT uq_media_asset_variant UNIQUE(asset_id,variant),
          CONSTRAINT ck_media_object_variant CHECK (variant IN ('original','small','medium','large')),
          CONSTRAINT ck_media_object_size CHECK (octet_length(payload) BETWEEN 1 AND 10485760),
          CONSTRAINT ck_media_object_dimensions CHECK (
            width BETWEEN 1 AND 8192 AND height BETWEEN 1 AND 8192 AND width::bigint*height<=16000000),
          -- Basic storage-level container markers are defense in depth, NOT
          -- image decoding or sanitization. The upload slice must fully decode
          -- and re-encode bounded raster inputs before invoking this operation.
          CONSTRAINT ck_media_object_type CHECK (
            (content_type='image/jpeg' AND substring(payload from 1 for 2)=decode('ffd8','hex')
              AND substring(payload from greatest(1,octet_length(payload)-1) for 2)=decode('ffd9','hex'))
            OR (content_type='image/png' AND substring(payload from 1 for 8)=decode('89504e470d0a1a0a','hex')
              AND substring(payload from greatest(1,octet_length(payload)-11) for 12)=decode('0000000049454e44ae426082','hex'))
            OR (content_type='image/webp' AND substring(payload from 1 for 4)=decode('52494646','hex')
              AND substring(payload from 9 for 4)=decode('57454250','hex')))
        );

        CREATE INDEX ix_media_assets_owner ON media.assets(organization_id,owner_kind,owner_id,created_at DESC,id);
        CREATE INDEX ix_media_assets_lifecycle ON media.assets(lifecycle,updated_at,id)
          WHERE lifecycle IN ('pending','tombstoned');

        -- Owner-only staging primitive. No HTTP endpoint and no mobile/admin
        -- runtime EXECUTE grant. Future per-domain wrappers MUST revalidate the
        -- live session, capability, exact record, location and publication state.
        CREATE FUNCTION media.stage_asset(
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

        -- The first slice can delete only an exact unpublished asset owned by
        -- the initiating actor. Published removal remains a future domain
        -- operation. Tombstones retain idempotency and prevent resurrection.
        CREATE FUNCTION media.tombstone_asset(_org text,_kind text,_owner text,_actor uuid,_asset uuid,_expected bigint)
        RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $fn$
        DECLARE existing media.assets%ROWTYPE; removed bigint;
        BEGIN
          IF _expected IS NULL OR _expected NOT BETWEEN 1 AND 2147483646
          THEN RAISE EXCEPTION 'media_invalid_version' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g
            ON g.admin_account_id=a.id WHERE a.id=_actor AND a.is_active
              AND NOT a.invite_pending AND g.organization_id=_org FOR SHARE OF a,g;
          IF NOT FOUND THEN RAISE EXCEPTION 'media_scope_denied' USING ERRCODE='42501'; END IF;
          PERFORM 1 FROM media.organization_usage u WHERE u.organization_id=_org FOR UPDATE;
          SELECT * INTO existing FROM media.assets a WHERE a.id=_asset AND a.organization_id=_org
            AND a.owner_kind=_kind AND a.owner_id=_owner AND a.created_by_admin_id=_actor FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'media_scope_denied' USING ERRCODE='42501'; END IF;
          IF existing.lifecycle='tombstoned' AND existing.version=_expected+1 THEN RETURN true; END IF;
          IF existing.lifecycle<>'ready' OR existing.version<>_expected OR existing.visibility='public'
          THEN RAISE EXCEPTION 'media_version_conflict' USING ERRCODE='23505'; END IF;
          WITH removed_objects AS (
            DELETE FROM media.asset_objects o WHERE o.asset_id=_asset RETURNING o.byte_count
          ) SELECT coalesce(sum(byte_count),0)::bigint INTO removed FROM removed_objects;
          IF removed<=0 THEN RAISE EXCEPTION 'media_missing_payload' USING ERRCODE='23514'; END IF;
          UPDATE media.organization_usage u SET stored_bytes=u.stored_bytes-removed WHERE u.organization_id=_org;
          IF NOT FOUND THEN RAISE EXCEPTION 'media_missing_usage' USING ERRCODE='23514'; END IF;
          UPDATE media.assets a SET lifecycle='tombstoned',deleted_at=statement_timestamp(),
            updated_at=statement_timestamp(),version=version+1 WHERE a.id=_asset;
          RETURN true;
        END $fn$;

        ALTER TABLE media.organization_usage ENABLE ROW LEVEL SECURITY;
        ALTER TABLE media.assets ENABLE ROW LEVEL SECURITY;
        ALTER TABLE media.asset_objects ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON ALL TABLES IN SCHEMA media FROM PUBLIC;
        REVOKE ALL ON ALL SEQUENCES IN SCHEMA media FROM PUBLIC;
        REVOKE ALL ON ALL FUNCTIONS IN SCHEMA media FROM PUBLIC;
        COMMENT ON SCHEMA media IS 'Private PostgreSQL image bytes and metadata. No runtime access until owner-specific reviewed wrappers.';
        COMMENT ON TABLE media.asset_objects IS 'Bounded raster bytes with database-generated size and SHA-256. Never include payload in list projections.';
        COMMENT ON TABLE media.organization_usage IS 'Transactional per-organization usage. Initial 2 GiB ceiling is provisional pending operator capacity verification.';
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- Serialize against staging/tombstone in their lock order: usage, assets,
        -- then objects. This prevents a downgrade deadlock with an in-flight writer.
        LOCK TABLE media.organization_usage, media.assets, media.asset_objects IN ACCESS EXCLUSIVE MODE;
        DO $guard$ BEGIN
          IF EXISTS (SELECT 1 FROM media.assets) OR EXISTS (SELECT 1 FROM media.asset_objects)
            OR EXISTS (SELECT 1 FROM media.organization_usage WHERE stored_bytes<>0)
          THEN RAISE EXCEPTION 'Preserve media assets, payloads and tombstones; use audited forward recovery.'; END IF;
        END $guard$;
        DROP FUNCTION media.tombstone_asset(text,text,text,uuid,uuid,bigint);
        DROP FUNCTION media.stage_asset(text,text,text,uuid,uuid,text,text,text,text[],text[],integer[],integer[],bytea[]);
        DROP TABLE media.asset_objects;
        DROP TABLE media.assets;
        DROP TABLE media.organization_usage;
        DROP SCHEMA media;
        """);
}
