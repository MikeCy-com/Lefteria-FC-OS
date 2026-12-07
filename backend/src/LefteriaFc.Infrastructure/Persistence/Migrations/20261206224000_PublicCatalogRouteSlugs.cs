using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261206224000_PublicCatalogRouteSlugs")]
public sealed class PublicCatalogRouteSlugs : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- These are the same signed documents and approved editorial snapshots used
      -- by the public sections reader. No draft columns are read here.
      CREATE FUNCTION public_content.catalog_route_sources(_org text)
      RETURNS TABLE(kind text, entity_id text, display_name text)
      LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $sources$
        WITH signed AS (
          SELECT d.kind,d.id,d.data_json
          FROM public_sections.current c JOIN public_sections.documents d ON d.snapshot_version=c.snapshot_version
          WHERE c.id='current' AND d.organization_id=_org AND d.kind IN ('partner','sponsor','event','archive')
        ), approved AS (
          SELECT s.kind,s.item_id,s.content->>'name' AS name,s.is_native
          FROM jsonb_to_recordset(public_content.read_published_sponsorship(_org))
            s(kind text,item_id text,content jsonb,is_native boolean)
          WHERE s.content->>'name' IS NOT NULL AND length(trim(s.content->>'name')) BETWEEN 1 AND 160
        )
        SELECT CASE WHEN d.kind='archive' THEN 'season' ELSE d.kind END,d.id,
          coalesce(a.name,d.data_json->>CASE d.kind WHEN 'archive' THEN 'season_name' WHEN 'event' THEN 'title' ELSE 'name' END)
        FROM signed d LEFT JOIN approved a ON a.kind=d.kind AND a.item_id=d.id AND NOT a.is_native
        UNION ALL
        SELECT a.kind,a.item_id,a.name FROM approved a
        WHERE a.is_native AND a.kind IN ('sponsor','partner') AND a.item_id ~ '^cms-[a-f0-9]{32}$'
          AND NOT EXISTS (SELECT 1 FROM signed d WHERE d.kind=a.kind AND d.id=a.item_id)
      $sources$;
      REVOKE ALL ON FUNCTION public_content.catalog_route_sources(text) FROM PUBLIC;

      CREATE FUNCTION public_content.sync_catalog_routes(_org text,_kind text,_id text)
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $sync$
      DECLARE entry record;
      BEGIN
        -- Snapshot activation and editorial publish may occur together.
        PERFORM pg_advisory_xact_lock(54958848,24000);
        -- Keep earlier bare IDs unambiguous. A newly introduced ID may itself
        -- equal an established permanent alias; its old name--ID form still resolves.
        FOR entry IN
          SELECT DISTINCT CASE d.kind WHEN 'archive' THEN 'season' ELSE d.kind END AS kind,d.id
          FROM public_sections.documents d JOIN public_sections.current c ON c.id='current' AND d.snapshot_version<=c.snapshot_version
          WHERE d.kind IN ('partner','sponsor','archive','event') AND (_org IS NULL OR d.organization_id=_org)
            AND (_kind IS NULL OR d.kind=_kind) AND (_id IS NULL OR d.id=_id)
          ORDER BY 1,2
        LOOP
          IF NOT EXISTS (SELECT 1 FROM public_content.route_slug_aliases a WHERE a.route_kind=entry.kind AND a.locale='el' AND a.slug=entry.id) THEN
            PERFORM public_content.reserve_route_legacy_id(entry.kind,'el',entry.id);
          END IF;
        END LOOP;
        -- Partners historically advertised their signed slug. Bind those names
        -- before allocating new display names, including slugs from prior imports.
        FOR entry IN
          SELECT DISTINCT d.snapshot_version,d.organization_id,d.id,d.data_json->>'slug' AS slug
          FROM public_sections.documents d JOIN public_sections.current c ON c.id='current' AND d.snapshot_version<=c.snapshot_version
          WHERE d.kind='partner' AND (_kind IS NULL OR _kind='partner') AND (_org IS NULL OR d.organization_id=_org) AND (_id IS NULL OR _id=d.id)
            AND d.data_json->>'slug' ~ '^[a-z0-9]+(-[a-z0-9]+)*$' AND length(d.data_json->>'slug') <= 80
            AND d.data_json->>'slug' <> d.id AND d.data_json->>'slug' !~ '[a-f0-9]{32}|[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}'
          ORDER BY 1,2,3
        LOOP
          IF NOT EXISTS (SELECT 1 FROM public_content.route_slug_aliases a WHERE a.route_kind='partner' AND a.locale='el'
                         AND a.organization_id=entry.organization_id AND a.entity_id=entry.id AND a.basis=entry.slug) THEN
            PERFORM public_content.claim_route_slug('partner',entry.organization_id,'el',entry.id,entry.slug);
          END IF;
        END LOOP;
        FOR entry IN
          SELECT o.org,s.* FROM (VALUES ('lefteria_fc'),('lefteria_fc_academy')) o(org)
          CROSS JOIN LATERAL public_content.catalog_route_sources(o.org) s
          WHERE (_org IS NULL OR o.org=_org) AND (_kind IS NULL OR s.kind=_kind) AND (_id IS NULL OR s.entity_id=_id)
            AND s.display_name IS NOT NULL
          ORDER BY s.kind,o.org,s.entity_id COLLATE "C"
        LOOP
          PERFORM public_content.claim_route_slug(entry.kind,entry.org,'el',entry.entity_id,
            regexp_replace(entry.display_name,'(cms-)?[a-f0-9]{32}','','gi'));
        END LOOP;
      END $sync$;
      REVOKE ALL ON FUNCTION public_content.sync_catalog_routes(text,text,text) FROM PUBLIC;

      CREATE FUNCTION public_content.catalog_route_publish_trigger()
      RETURNS trigger LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $publish$
      BEGIN
        IF TG_TABLE_SCHEMA='public_sections' THEN
          PERFORM public_content.sync_catalog_routes(NULL,NULL,NULL);
        ELSIF TG_OP='DELETE' THEN
          IF OLD.published_json IS NOT NULL THEN
            PERFORM public_content.sync_catalog_routes(OLD.organization_id,NULL,NULL);
          END IF;
          RETURN OLD;
        ELSIF NEW.published_json IS NOT NULL OR (TG_OP='UPDATE' AND OLD.published_json IS NOT NULL) THEN
          -- The approved feed is bounded across both partner and sponsor kinds.
          -- A new or withdrawn approval can shift another record into its 400 rows.
          IF (TG_OP='INSERT' OR (NEW.published_json IS NULL) <> (OLD.published_json IS NULL))
             AND (SELECT count(*) FROM (SELECT 1 FROM public_content.sponsorship_editorial
                  WHERE organization_id=NEW.organization_id AND published_json IS NOT NULL LIMIT 400) bounded)=400 THEN
            PERFORM public_content.sync_catalog_routes(NEW.organization_id,NULL,NULL);
          ELSE
            PERFORM public_content.sync_catalog_routes(NEW.organization_id,NEW.kind,NEW.item_id);
          END IF;
        END IF;
        RETURN NEW;
      END $publish$;
      REVOKE ALL ON FUNCTION public_content.catalog_route_publish_trigger() FROM PUBLIC;
      CREATE TRIGGER catalog_routes_activated AFTER INSERT OR UPDATE OF snapshot_version ON public_sections.current
        FOR EACH ROW EXECUTE FUNCTION public_content.catalog_route_publish_trigger();
      CREATE TRIGGER catalog_routes_published AFTER INSERT OR UPDATE OF published_json OR DELETE ON public_content.sponsorship_editorial
        FOR EACH ROW EXECUTE FUNCTION public_content.catalog_route_publish_trigger();
      SELECT public_content.sync_catalog_routes(NULL,NULL,NULL);

      CREATE FUNCTION public_content.read_published_catalog_routes(_org text)
      RETURNS jsonb LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $reader$
        SELECT coalesce(jsonb_agg(jsonb_build_object('kind',s.kind,'id',s.entity_id,'slug',r.slug,'aliases',
          ARRAY(SELECT a.slug FROM public_content.route_slug_aliases a WHERE a.route_kind=s.kind AND a.locale='el'
                AND a.organization_id=_org AND a.entity_id=s.entity_id AND NOT a.is_current
                UNION SELECT d.data_json->>'slug' FROM public_sections.documents d JOIN public_sections.current c
                  ON c.id='current' AND d.snapshot_version<=c.snapshot_version
                WHERE s.kind='partner' AND d.kind='partner' AND d.organization_id=_org AND d.id=s.entity_id
                  AND d.data_json->>'slug' IS NOT NULL AND d.data_json->>'slug' NOT IN (r.slug,d.id)
                  AND d.data_json->>'slug' !~ '^cms-[a-f0-9]{32}$'
                  AND NOT EXISTS (SELECT 1 FROM public_content.route_slug_aliases booked
                    WHERE booked.route_kind='partner' AND booked.locale='el' AND booked.slug=d.data_json->>'slug')
                  AND NOT EXISTS (SELECT 1 FROM public_sections.documents other
                    WHERE other.kind='partner' AND other.organization_id=_org AND other.id=d.data_json->>'slug'
                      AND other.id<>s.entity_id AND other.snapshot_version<=c.snapshot_version)
                ORDER BY 1)
          ) ORDER BY s.kind,s.entity_id),'[]'::jsonb)
        FROM public_content.catalog_route_sources(_org) s JOIN public_content.route_slug_aliases r
          ON r.route_kind=s.kind AND r.organization_id=_org AND r.entity_id=s.entity_id AND r.locale='el' AND r.is_current
        WHERE _org IN ('lefteria_fc','lefteria_fc_academy')
      $reader$;
      REVOKE ALL ON FUNCTION public_content.read_published_catalog_routes(text) FROM PUBLIC;
      -- Keep already provisioned installations in step with the fresh role grant script.
      DO $grants$ DECLARE grant_role record; BEGIN
        FOR grant_role IN
          SELECT DISTINCT rolname FROM pg_proc p CROSS JOIN LATERAL aclexplode(p.proacl) acl
            JOIN pg_roles r ON r.oid=acl.grantee
          WHERE p.oid='public_content.read_published_sponsorship(text)'::regprocedure
            AND acl.privilege_type='EXECUTE' AND acl.grantee<>p.proowner
        LOOP
          EXECUTE format('GRANT EXECUTE ON FUNCTION public_content.read_published_catalog_routes(text) TO %I',grant_role.rolname);
        END LOOP;
      END $grants$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION public_content.read_published_catalog_routes(text);
      DROP TRIGGER catalog_routes_activated ON public_sections.current;
      DROP TRIGGER catalog_routes_published ON public_content.sponsorship_editorial;
      DROP FUNCTION public_content.catalog_route_publish_trigger();
      DROP FUNCTION public_content.sync_catalog_routes(text,text,text);
      DROP FUNCTION public_content.catalog_route_sources(text);
      """);
}
