using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227150000_ScheduledWebsiteHeroAvailability")]
public sealed class ScheduledWebsiteHeroAvailability : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- Both public readers consult the same approved snapshot at request time.
        -- The helper needs no table access, session privilege or runtime grant.
        CREATE FUNCTION public_content.website_page_image_visible(_org text, _slug text, _page jsonb)
        RETURNS boolean LANGUAGE plpgsql STABLE SECURITY INVOKER
        SET search_path=pg_catalog,pg_temp AS $visibility$
        DECLARE
          schedule jsonb := _page->'hero_window';
          starts text := schedule->>'starts_on';
          ends text := schedule->>'ends_on';
          today date := (statement_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        BEGIN
          IF _slug NOT IN ('homepage-hero-first-team','homepage-hero-academy') THEN
            RETURN true;
          END IF;
          IF (_org, _slug) NOT IN (('lefteria_fc','homepage-hero-first-team'),
                                    ('lefteria_fc_academy','homepage-hero-academy'))
             OR jsonb_typeof(schedule) IS DISTINCT FROM 'object'
             OR jsonb_typeof(_page->'blocks') IS DISTINCT FROM 'array'
             OR _page#>>'{blocks,0,type}' IS DISTINCT FROM 'heading'
             OR _page#>>'{blocks,1,type}' IS DISTINCT FROM 'paragraph'
             OR _page#>>'{blocks,2,type}' IS DISTINCT FROM 'image'
             OR starts IS NULL OR ends IS NULL
             OR starts !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
             OR ends !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
             OR NOT pg_input_is_valid(starts,'date') OR NOT pg_input_is_valid(ends,'date')
          THEN RETURN false; END IF;
          RETURN jsonb_array_length(_page->'blocks')=3
            AND starts::date > DATE '0001-01-01' AND today BETWEEN starts::date AND ends::date;
        END $visibility$;
        REVOKE ALL ON FUNCTION public_content.website_page_image_visible(text,text,jsonb) FROM PUBLIC;

        -- CREATE OR REPLACE retains the two existing execution grants. Do not
        -- change publication history, private draft access or media ownership.
        CREATE OR REPLACE FUNCTION public_content.read_published_website_pages(_org text, _slug text DEFAULT NULL)
        RETURNS jsonb LANGUAGE sql STABLE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp
        AS $website_pages_public$
          SELECT coalesce(jsonb_agg(jsonb_build_object(
            'organization_id',p.organization_id,'slug',p.slug,
            'page',CASE WHEN public_content.website_page_image_visible(p.organization_id,p.slug,p.published_json) THEN p.published_json
              ELSE jsonb_set(p.published_json - 'hero_window','{blocks}',
                jsonb_build_array(p.published_json#>'{blocks,0}',p.published_json#>'{blocks,1}')) END,
            'published_at',p.published_at
          ) ORDER BY p.slug),'[]'::jsonb)
          FROM (
            SELECT organization_id,slug,published_json,published_at
              FROM public_content.website_pages
             WHERE organization_id=_org AND published_json IS NOT NULL
               AND (_slug IS NULL OR slug=_slug)
               AND _org IN ('lefteria_fc','lefteria_fc_academy')
             ORDER BY slug LIMIT 100
          ) p;
        $website_pages_public$;

        CREATE OR REPLACE FUNCTION media.read_public_asset(_asset uuid,_variant text)
        RETURNS TABLE(content_type text,payload bytea,width integer,height integer,sha256 text)
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $public_read$
          SELECT o.content_type::text,o.payload,o.width,o.height,o.sha256::text
          FROM media.assets a
          JOIN public_content.website_pages p ON p.organization_id=a.organization_id AND p.slug=a.owner_id
          JOIN media.asset_objects o ON o.asset_id=a.id AND o.variant=_variant
          WHERE a.id=_asset AND a.owner_kind='website_page' AND a.lifecycle='published'
            AND a.visibility='public' AND _variant IN ('original','large','medium','small')
            AND p.published_json IS NOT NULL
            AND public_content.website_page_image_visible(p.organization_id,p.slug,p.published_json)
            AND EXISTS (
              SELECT 1 FROM jsonb_array_elements(
                CASE WHEN jsonb_typeof(p.published_json->'blocks')='array'
                  THEN p.published_json->'blocks' ELSE '[]'::jsonb END
              ) AS block WHERE block->>'type'='image' AND block->>'url'='/api/media/'||a.id::text||'/'||_variant
            );
        $public_read$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- Reverting the old public reader could disclose future or expired files.
        LOCK TABLE public_content.website_pages IN ACCESS EXCLUSIVE MODE;
        DO $guard$ BEGIN
          IF EXISTS (SELECT 1 FROM public_content.website_pages
            WHERE slug IN ('homepage-hero-academy','homepage-hero-first-team')
              AND (draft_json->>'hero_window' IS NOT NULL OR published_json->>'hero_window' IS NOT NULL
                OR draft_json#>'{blocks,2}' IS NOT NULL OR published_json#>'{blocks,2}' IS NOT NULL))
          THEN RAISE EXCEPTION 'scheduled_website_hero_requires_forward_recovery'; END IF;
        END $guard$;
        CREATE OR REPLACE FUNCTION public_content.read_published_website_pages(_org text, _slug text DEFAULT NULL)
        RETURNS jsonb LANGUAGE sql STABLE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp
        AS $website_pages_public$
          SELECT coalesce(jsonb_agg(jsonb_build_object(
            'organization_id',p.organization_id,'slug',p.slug,
            'page',p.published_json,'published_at',p.published_at
          ) ORDER BY p.slug),'[]'::jsonb)
          FROM (
            SELECT organization_id,slug,published_json,published_at
              FROM public_content.website_pages
             WHERE organization_id=_org AND published_json IS NOT NULL
               AND (_slug IS NULL OR slug=_slug)
               AND _org IN ('lefteria_fc','lefteria_fc_academy')
             ORDER BY slug LIMIT 100
          ) p;
        $website_pages_public$;

        CREATE OR REPLACE FUNCTION media.read_public_asset(_asset uuid,_variant text)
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
        DROP FUNCTION public_content.website_page_image_visible(text,text,jsonb);
        """);
}
