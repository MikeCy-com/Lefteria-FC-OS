using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Retain one private order and visibility snapshot under the existing publisher transaction.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227140000_PreviousWebsiteLayout")]
public sealed class PreviousWebsiteLayout : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE public_content.website_pages
          ADD COLUMN previous_placements jsonb,
          ADD COLUMN previous_layout_at timestamptz,
          ADD CONSTRAINT ck_previous_website_layout CHECK (
            (previous_placements IS NULL) = (previous_layout_at IS NULL)
            AND (previous_placements IS NULL OR
              (jsonb_typeof(previous_placements)='array' AND jsonb_array_length(previous_placements)<=24))
          );

        CREATE FUNCTION public_content.retain_previous_website_layout()
        RETURNS trigger LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp
        AS $previous_layout$
        DECLARE
          placements jsonb;
          snapshot jsonb;
        BEGIN
          -- INSERT privileges cover the table. History can only come from a prior publication.
          IF TG_OP='INSERT' THEN
            NEW.previous_placements := NULL;
            NEW.previous_layout_at := NULL;
            RETURN NEW;
          END IF;
          NEW.previous_placements := OLD.previous_placements;
          NEW.previous_layout_at := OLD.previous_layout_at;
          IF OLD.published_json IS NULL OR OLD.slug NOT LIKE 'canonical-%-sections'
             OR NEW.published_json IS NOT DISTINCT FROM OLD.published_json THEN RETURN NEW; END IF;

          -- An implicit default order is represented by []. Ordinary content changes keep history.
          placements := coalesce(OLD.published_json #> '{native_sections,placements}', '[]'::jsonb);
          IF NEW.published_json IS NOT NULL AND placements =
             coalesce(NEW.published_json #> '{native_sections,placements}', '[]'::jsonb) THEN RETURN NEW; END IF;
          IF jsonb_typeof(placements)<>'array' THEN RETURN NEW; END IF;
          IF jsonb_array_length(placements)>24 THEN RETURN NEW; END IF;

          SELECT coalesce(jsonb_agg(jsonb_build_object('id',p->'id','enabled',p->'enabled') ORDER BY ord),'[]'::jsonb)
            INTO snapshot FROM jsonb_array_elements(placements) WITH ORDINALITY AS item(p,ord)
           WHERE jsonb_typeof(p->'id')='string' AND p->>'id' ~ '^[a-z][a-z0-9-]{0,62}$'
             AND jsonb_typeof(p->'enabled')='boolean';
          IF jsonb_array_length(snapshot)=jsonb_array_length(placements) THEN
            NEW.previous_placements := snapshot;
            NEW.previous_layout_at := OLD.published_at;
          END IF;
          RETURN NEW;
        END $previous_layout$;
        REVOKE ALL ON FUNCTION public_content.retain_previous_website_layout() FROM PUBLIC;
        CREATE TRIGGER retain_previous_website_layout
          BEFORE INSERT OR UPDATE ON public_content.website_pages
          FOR EACH ROW EXECUTE FUNCTION public_content.retain_previous_website_layout();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE public_content.website_pages IN ACCESS EXCLUSIVE MODE;
        DO $previous_layout_recovery$
        BEGIN
          IF EXISTS (SELECT 1 FROM public_content.website_pages WHERE previous_layout_at IS NOT NULL)
          THEN RAISE EXCEPTION 'previous_website_layout_requires_forward_recovery'; END IF;
        END $previous_layout_recovery$;
        DROP TRIGGER retain_previous_website_layout ON public_content.website_pages;
        DROP FUNCTION public_content.retain_previous_website_layout();
        ALTER TABLE public_content.website_pages
          DROP CONSTRAINT ck_previous_website_layout,
          DROP COLUMN previous_placements,
          DROP COLUMN previous_layout_at;
        """);
}
