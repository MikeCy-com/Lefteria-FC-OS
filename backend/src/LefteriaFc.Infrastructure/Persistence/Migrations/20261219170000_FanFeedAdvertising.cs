using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Explicit, reviewed fan-feed placement of current public club creative.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261219170000_FanFeedAdvertising")]
public sealed partial class FanFeedAdvertising : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Schema);
        migrationBuilder.Sql(Sources);
        migrationBuilder.Sql(Administration);
        migrationBuilder.Sql(Delivery);
        migrationBuilder.Sql("""
          DO $revoke$ DECLARE item record; BEGIN
            FOR item IN SELECT p.oid::regprocedure signature FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
              WHERE (n.nspname='marketing' AND p.proname LIKE 'fan_ad_%') OR
                (n.nspname='club' AND p.proname IN ('fan_ad_feed','fan_ad_image'))
            LOOP EXECUTE 'REVOKE ALL ON FUNCTION '||item.signature||' FROM PUBLIC'; END LOOP;
          END $revoke$;
          """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        RAISE EXCEPTION 'fan_advertising_requires_forward_recovery_preserve_publication_and_audit';
      END $protect$;
      """);

    private const string Schema = """
      CREATE FUNCTION marketing.fan_ad_valid_draft(_draft jsonb) RETURNS boolean
      LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE starts timestamptz;ends timestamptz;
      BEGIN
        IF _draft IS NULL OR jsonb_typeof(_draft)<>'object' THEN RETURN false; END IF;
        IF (SELECT count(*) FROM jsonb_object_keys(_draft))<>6 OR
          NOT (_draft ?& ARRAY['source_kind','source_id','starts_at','ends_at','every_n','priority']) OR
          jsonb_typeof(_draft->'source_kind')<>'string' OR (_draft->>'source_kind') NOT IN ('sponsor','product','reel') OR
          jsonb_typeof(_draft->'source_id')<>'string' OR length(_draft->>'source_id') NOT BETWEEN 1 AND 128 OR
          (_draft->>'source_id')~'[[:cntrl:]]' OR
          jsonb_typeof(_draft->'starts_at')<>'string' OR jsonb_typeof(_draft->'ends_at')<>'string' OR
          (_draft->>'starts_at')!~'^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}([.][0-9]{1,7})?(Z|[+]00:00)$' OR
          (_draft->>'ends_at')!~'^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}([.][0-9]{1,7})?(Z|[+]00:00)$' OR
          jsonb_typeof(_draft->'every_n')<>'number' OR (_draft->>'every_n')!~'^[0-9]{1,2}$' OR
          (_draft->>'every_n')::integer NOT BETWEEN 3 AND 20 OR
          jsonb_typeof(_draft->'priority')<>'number' OR (_draft->>'priority')!~'^[0-9]{1,3}$' OR
          (_draft->>'priority')::integer NOT BETWEEN 0 AND 100
          THEN RETURN false; END IF;
        starts:=(_draft->>'starts_at')::timestamptz;ends:=(_draft->>'ends_at')::timestamptz;
        RETURN coalesce(starts>=TIMESTAMPTZ '2000-01-01 00:00:00+00' AND
          ends<TIMESTAMPTZ '2101-01-01 00:00:00+00' AND ends>starts AND ends-starts<=interval '366 days',false);
      EXCEPTION WHEN invalid_text_representation OR invalid_datetime_format OR datetime_field_overflow OR numeric_value_out_of_range
        THEN RETURN false;
      END $f$;
      CREATE TABLE marketing.fan_ad_placements(
        id uuid PRIMARY KEY,organization_id text NOT NULL REFERENCES club.organizations(id) ON DELETE RESTRICT,
        revision integer NOT NULL DEFAULT 1 CHECK(revision>0),
        draft jsonb NOT NULL CHECK(marketing.fan_ad_valid_draft(draft)),
        published jsonb CHECK(published IS NULL OR marketing.fan_ad_valid_draft(published)),
        published_revision integer,published_at timestamptz,updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        draft_image bytea CHECK(draft_image IS NULL OR octet_length(draft_image) BETWEEN 4 AND 1048576),
        published_image bytea CHECK(published_image IS NULL OR octet_length(published_image) BETWEEN 4 AND 1048576),
        CONSTRAINT fan_ad_publication CHECK(
          published IS NULL AND published_revision IS NULL AND published_at IS NULL AND published_image IS NULL OR
          published IS NOT NULL AND published_revision BETWEEN 1 AND revision AND published_at IS NOT NULL));
      CREATE INDEX fan_ad_owner_updated ON marketing.fan_ad_placements(organization_id,updated_at DESC,id);
      CREATE INDEX fan_ad_published ON marketing.fan_ad_placements(organization_id,id) WHERE published IS NOT NULL;
      ALTER TABLE marketing.fan_ad_placements ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON marketing.fan_ad_placements FROM PUBLIC;
      """;

    private const string Sources = """
      -- Safe projection from current public authorities only. An imported sponsor
      -- needs its explicit approved editorial snapshot; withdrawal does not fall
      -- back to an old imported campaign. Product sources are the public catalogue,
      -- not private POS price/cost/inventory rows or private campaign plans.
      CREATE FUNCTION marketing.fan_ad_source(_owner text,_kind text,_id text) RETURNS jsonb
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT jsonb_build_object('source_kind',_kind,'source_id',_id,'organization_id',_owner,
          'title',left(src.title,300),'summary',left(src.summary,12000),'image_url',src.image_url,
          'website',src.website,'price_eur',src.price_eur,'provider',src.provider,'media_url',src.media_url)
        FROM (
          SELECT p.published_json->>'name' title,p.published_json->>'description' summary,
            p.published_json->>'image_url' image_url,p.published_json->>'website_url' website,
            NULL::numeric price_eur,NULL::text provider,NULL::text media_url
          FROM public_content.sponsorship_editorial p
          WHERE _kind='sponsor' AND p.organization_id=_owner AND p.kind='sponsor' AND p.item_id=_id AND p.published_json IS NOT NULL
            AND (NOT p.is_native AND public_content.current_sponsorship_exists(_owner,'sponsor',_id) OR
              p.is_native AND p.item_id~'^cms-[a-f0-9]{32}$' AND NOT public_content.current_sponsorship_exists(_owner,'sponsor',_id))
          UNION ALL
          SELECT d.data_json->>'name',d.data_json->>'description',d.data_json->>'image_url',NULL,
            (d.data_json->>'price')::numeric,NULL,NULL
          FROM public_sections.documents d JOIN public_sections.current c ON c.snapshot_version=d.snapshot_version
          WHERE _kind='product' AND c.id='current' AND d.organization_id=_owner AND d.kind='product' AND d.id=_id
            AND d.data_json->'in_stock'='true'::jsonb
          UNION ALL
          SELECT r.published->>'title',r.published->>'caption',NULL,NULL,NULL,
            r.published->>'provider',r.published->>'media_url'
          FROM club.official_fan_reels r WHERE _kind='reel' AND r.organization_id=_owner AND r.id::text=_id AND r.published IS NOT NULL
        ) src WHERE _owner IN ('lefteria_fc','lefteria_fc_academy') AND length(src.title)>0
        LIMIT 1;
      $f$;
      CREATE FUNCTION marketing.fan_ad_admin_card(_row marketing.fan_ad_placements) RETURNS jsonb
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT jsonb_build_object('id',_row.id,'organization_id',_row.organization_id,'revision',_row.revision,
          'draft',_row.draft,'published',_row.published,'published_revision',_row.published_revision,
          'published_at',_row.published_at,'updated_at',_row.updated_at,
          'draft_has_image',_row.draft_image IS NOT NULL,'published_has_image',_row.published_image IS NOT NULL,
          'draft_creative',marketing.fan_ad_source(_row.organization_id,_row.draft->>'source_kind',_row.draft->>'source_id'),
          'published_creative',CASE WHEN _row.published IS NOT NULL THEN marketing.fan_ad_source(
            _row.organization_id,_row.published->>'source_kind',_row.published->>'source_id') END);
      $f$;
      """;
}
