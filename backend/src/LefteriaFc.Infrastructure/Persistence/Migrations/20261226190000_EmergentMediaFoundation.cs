using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261226190000_EmergentMediaFoundation")]
public sealed class EmergentMediaFoundation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE SCHEMA IF NOT EXISTS media;
        REVOKE ALL ON SCHEMA media FROM PUBLIC;

        CREATE TABLE media.assets (
          id uuid PRIMARY KEY,
          organization_id varchar(32) NOT NULL REFERENCES club.organizations(id) ON DELETE RESTRICT,
          owner_kind varchar(32) NOT NULL,
          owner_id varchar(128) NOT NULL,
          visibility varchar(16) NOT NULL,
          lifecycle varchar(16) NOT NULL,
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

        CREATE TABLE media.asset_objects (
          id uuid PRIMARY KEY,
          asset_id uuid NOT NULL REFERENCES media.assets(id) ON DELETE RESTRICT,
          variant varchar(12) NOT NULL,
          storage_backend varchar(16) NOT NULL DEFAULT 'emergent',
          storage_key varchar(512) NOT NULL UNIQUE,
          content_type varchar(32) NOT NULL,
          byte_count bigint NOT NULL,
          width integer NOT NULL,
          height integer NOT NULL,
          sha256 varchar(64) NOT NULL,
          created_at timestamptz NOT NULL DEFAULT statement_timestamp(),
          deleted_at timestamptz,
          CONSTRAINT uq_media_asset_variant UNIQUE(asset_id,variant),
          CONSTRAINT ck_media_object_variant CHECK (variant IN ('original','small','medium','large')),
          CONSTRAINT ck_media_object_backend CHECK (storage_backend='emergent'),
          CONSTRAINT ck_media_object_key CHECK (
            storage_key ~ '^lefteria-fc-os/uploads/(lefteria_fc|lefteria_fc_academy)/[a-z_]{1,32}/[0-9a-f]{32}/(original|small|medium|large)\.(jpg|png|webp)$'),
          CONSTRAINT ck_media_object_type CHECK (
            (content_type='image/jpeg' AND storage_key ~ '\.jpg$') OR
            (content_type='image/png' AND storage_key ~ '\.png$') OR
            (content_type='image/webp' AND storage_key ~ '\.webp$')),
          CONSTRAINT ck_media_object_size CHECK (byte_count BETWEEN 1 AND 20971520),
          CONSTRAINT ck_media_object_dimensions CHECK (width BETWEEN 1 AND 8192 AND height BETWEEN 1 AND 8192),
          CONSTRAINT ck_media_object_sha CHECK (sha256 ~ '^[0-9a-f]{64}$')
        );

        CREATE INDEX ix_media_assets_owner ON media.assets(organization_id,owner_kind,owner_id,created_at DESC,id);
        CREATE INDEX ix_media_assets_lifecycle ON media.assets(lifecycle,updated_at,id)
          WHERE lifecycle IN ('pending','tombstoned');
        CREATE INDEX ix_media_objects_asset ON media.asset_objects(asset_id,variant);

        ALTER TABLE media.assets ENABLE ROW LEVEL SECURITY;
        ALTER TABLE media.asset_objects ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON ALL TABLES IN SCHEMA media FROM PUBLIC;
        REVOKE ALL ON ALL SEQUENCES IN SCHEMA media FROM PUBLIC;
        COMMENT ON SCHEMA media IS 'Private media registry. No direct mobile or web-admin runtime grants; access only through reviewed owner-scoped functions.';
        COMMENT ON TABLE media.assets IS 'Logical owner-scoped image asset and publication lifecycle. Original filenames are private metadata.';
        COMMENT ON TABLE media.asset_objects IS 'Sanitized image variants stored in Emergent Object Storage. Provider keys are server-only.';
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE media.asset_objects;
        DROP TABLE media.assets;
        DROP SCHEMA media;
        """);
}
