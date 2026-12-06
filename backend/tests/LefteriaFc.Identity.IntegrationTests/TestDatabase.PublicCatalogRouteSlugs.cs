using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class TestDatabase
{
    public async Task AssertPublicCatalogRoutePublicationAsync()
    {
        await using var context = CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();
        await context.Database.ExecuteSqlRawAsync("""
            DO $checks$
            DECLARE
              org text := 'lefteria_fc';
              item text := 'cms-' || replace(gen_random_uuid()::text,'-','');
              projected jsonb;
            BEGIN
              INSERT INTO public_content.sponsorship_editorial(organization_id,kind,item_id,draft_json,is_native)
                VALUES(org,'partner',item,jsonb_build_object('name','Private catalog draft'),true);
              IF EXISTS(SELECT 1 FROM jsonb_array_elements(public_content.read_published_catalog_routes(org)) r WHERE r->>'id'=item)
                THEN RAISE EXCEPTION 'Catalog draft received a public route'; END IF;
              UPDATE public_content.sponsorship_editorial SET published_json=jsonb_build_object('name','Verified Match Partner'),
                published_at=clock_timestamp() WHERE organization_id=org AND kind='partner' AND item_id=item;
              SELECT r INTO projected FROM jsonb_array_elements(public_content.read_published_catalog_routes(org)) r WHERE r->>'id'=item;
              IF projected->>'slug' IS DISTINCT FROM 'verified-match-partner' THEN RAISE EXCEPTION 'Missing approved partner route'; END IF;
              UPDATE public_content.sponsorship_editorial SET draft_json=jsonb_build_object('name','Private draft rename')
                WHERE organization_id=org AND kind='partner' AND item_id=item;
              UPDATE public_content.sponsorship_editorial SET published_json=jsonb_build_object('name','Next Match Partner')
                WHERE organization_id=org AND kind='partner' AND item_id=item;
              SELECT r INTO projected FROM jsonb_array_elements(public_content.read_published_catalog_routes(org)) r WHERE r->>'id'=item;
              IF projected->>'slug' IS DISTINCT FROM 'next-match-partner' OR NOT (projected->'aliases' ? 'verified-match-partner')
                OR projected->'aliases' ? 'private-draft-rename' THEN RAISE EXCEPTION 'Catalog rename lost its publication boundary'; END IF;
              IF EXISTS(SELECT 1 FROM jsonb_array_elements(public_content.read_published_catalog_routes('lefteria_fc_academy')) r WHERE r->>'id'=item)
                THEN RAISE EXCEPTION 'Published catalog route appeared in another owner'; END IF;
              UPDATE public_content.sponsorship_editorial SET published_json=NULL,published_at=NULL
                WHERE organization_id=org AND kind='partner' AND item_id=item;
              IF EXISTS(SELECT 1 FROM jsonb_array_elements(public_content.read_published_catalog_routes(org)) r WHERE r->>'id'=item)
                THEN RAISE EXCEPTION 'Withdrawn catalog route appeared in anonymous results'; END IF;
            END $checks$;
            """);
        await transaction.RollbackAsync();
    }
}
