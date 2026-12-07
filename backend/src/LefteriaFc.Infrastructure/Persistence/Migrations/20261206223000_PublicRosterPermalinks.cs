using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261206223000_PublicRosterPermalinks")]
public sealed class PublicRosterPermalinks : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- A later snapshot may introduce a raw ID identical to an established
      -- bookmark. Keep the bookmark's owner and publish the new record under
      -- its own name. Its old compound name--ID also remains unambiguous.
      CREATE FUNCTION public_content.reserve_imported_route_id(_kind text,_id text)
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $legacy$
      BEGIN
        IF _id IS NULL OR length(_id)>80 OR _id COLLATE "C" !~ '^[a-z0-9]+(-[a-z0-9]+)*$' THEN RETURN; END IF;
        PERFORM pg_advisory_xact_lock(54958847,hashtext(_kind || ':el'));
        IF NOT EXISTS (SELECT 1 FROM public_content.route_slug_aliases a
            WHERE a.route_kind=_kind AND a.locale='el' AND a.slug=_id) THEN
          PERFORM public_content.reserve_route_legacy_id(_kind,'el',_id);
        END IF;
      END $legacy$;
      REVOKE ALL ON FUNCTION public_content.reserve_imported_route_id(text,text) FROM PUBLIC;
      CREATE FUNCTION public_sections.assign_roster_permalinks(_version integer)
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $assign$
      BEGIN
        -- Reserve all old IDs before assigning the first name in this snapshot.
        PERFORM public_content.reserve_imported_route_id(kind,id)
          FROM public_sections.documents WHERE snapshot_version=_version AND kind IN ('player','staff')
          ORDER BY kind COLLATE "C",id COLLATE "C";
        -- Archived or declared ages are not current publication authority.
        PERFORM public_content.claim_route_slug(kind,organization_id,'el',id,
          CASE WHEN kind='player'
            THEN CASE WHEN organization_id='lefteria_fc_academy' THEN 'akadimia-paiktis' ELSE 'paiktis' END
            ELSE coalesce(nullif(btrim(data_json->>'name'),''),kind) END)
          FROM public_sections.documents WHERE snapshot_version=_version AND kind IN ('player','staff')
          ORDER BY kind COLLATE "C",organization_id COLLATE "C",id COLLATE "C";
      END $assign$;
      REVOKE ALL ON FUNCTION public_sections.assign_roster_permalinks(integer) FROM PUBLIC;
      LOCK TABLE public_sections.current IN SHARE ROW EXCLUSIVE MODE;
      SELECT public_sections.assign_roster_permalinks(snapshot_version) FROM public_sections.current;

      CREATE FUNCTION public_sections.reserve_current_roster_routes() RETURNS trigger
        LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $publish$
        BEGIN
          PERFORM public_sections.assign_roster_permalinks(NEW.snapshot_version);
          RETURN NEW;
        END $publish$;
      REVOKE ALL ON FUNCTION public_sections.reserve_current_roster_routes() FROM PUBLIC;
      CREATE TRIGGER reserve_current_roster_routes AFTER INSERT OR UPDATE OF snapshot_version ON public_sections.current
        FOR EACH ROW EXECUTE FUNCTION public_sections.reserve_current_roster_routes();

      CREATE VIEW public_sections.published_roster_routes WITH (security_barrier=true) AS
        SELECT d.kind,d.organization_id,d.id,max(a.slug) FILTER(WHERE a.is_current AND
            (d.kind='staff' OR (a.basis=CASE WHEN d.organization_id='lefteria_fc_academy'
              THEN 'akadimia-paiktis' ELSE 'paiktis' END
              AND a.slug COLLATE "C" ~ CASE WHEN d.organization_id='lefteria_fc_academy'
                THEN '^akadimia-paiktis(-[2-9]|-[1-9][0-9]+)?$' ELSE '^paiktis(-[2-9]|-[1-9][0-9]+)?$' END))) AS slug,
          coalesce(array_agg(a.slug ORDER BY a.slug) FILTER(WHERE NOT a.is_current AND d.kind='staff'),ARRAY[]::text[]) AS aliases,
          ((CASE WHEN d.kind='player' THEN d.id COLLATE "C" ~ '^(?:[0-9a-f]{24}|[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12})$'
                 ELSE d.id COLLATE "C" ~ '^[A-Za-z0-9][A-Za-z0-9_-]{0,127}$' END)
           AND NOT EXISTS (SELECT 1 FROM public_content.route_slug_aliases r WHERE r.route_kind=d.kind AND r.locale='el'
             AND r.slug=d.id)) AS legacy_available
        FROM public_sections.current c JOIN public_sections.documents d USING(snapshot_version)
        JOIN public_content.route_slug_aliases a ON a.route_kind=d.kind AND a.organization_id=d.organization_id
          AND a.entity_id=d.id AND a.locale='el'
        WHERE c.id='current' AND d.kind IN ('player','staff')
        GROUP BY d.kind,d.organization_id,d.id;
      REVOKE ALL ON public_sections.published_roster_routes FROM PUBLIC;

      CREATE FUNCTION public_content.assign_team_permalinks()
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $teams$
      BEGIN
        PERFORM public_content.reserve_imported_route_id('team',id)
          FROM public_content.documents WHERE kind='team' ORDER BY id COLLATE "C";
        PERFORM public_content.claim_route_slug('team',organization_id,'el',id,coalesce(nullif(btrim(data_json->>'name'),''),'team'))
          FROM public_content.documents WHERE kind='team' ORDER BY organization_id COLLATE "C",id COLLATE "C";
      END $teams$;
      REVOKE ALL ON FUNCTION public_content.assign_team_permalinks() FROM PUBLIC;
      SELECT public_content.assign_team_permalinks();
      -- The import pointer is written after all projected team records exist.
      CREATE FUNCTION public_content.reserve_imported_team_routes() RETURNS trigger
        LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $teams$
        BEGIN PERFORM public_content.assign_team_permalinks(); RETURN NEW; END $teams$;
      REVOKE ALL ON FUNCTION public_content.reserve_imported_team_routes() FROM PUBLIC;
      CREATE CONSTRAINT TRIGGER reserve_imported_team_routes AFTER INSERT ON public_content.import_state
        DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public_content.reserve_imported_team_routes();
      CREATE VIEW public_content.published_team_routes WITH (security_barrier=true) AS
        SELECT d.organization_id,d.id,max(a.slug) FILTER(WHERE a.is_current) AS slug,
          coalesce(array_agg(a.slug ORDER BY a.slug) FILTER(WHERE NOT a.is_current),ARRAY[]::text[]) AS aliases,
          (d.id COLLATE "C" ~ '^[A-Za-z0-9][A-Za-z0-9_-]{0,127}$'
           AND NOT EXISTS (SELECT 1 FROM public_content.route_slug_aliases r WHERE r.route_kind='team' AND r.locale='el'
             AND r.slug=d.id)) AS legacy_available
        FROM public_content.documents d JOIN public_content.route_slug_aliases a ON a.route_kind='team'
          AND a.organization_id=d.organization_id AND a.entity_id=d.id AND a.locale='el'
        WHERE d.kind='team' GROUP BY d.organization_id,d.id;
      REVOKE ALL ON public_content.published_team_routes FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP VIEW public_sections.published_roster_routes;
      DROP VIEW public_content.published_team_routes;
      DROP TRIGGER reserve_imported_team_routes ON public_content.import_state;
      DROP FUNCTION public_content.reserve_imported_team_routes();
      DROP FUNCTION public_content.assign_team_permalinks();
      DROP TRIGGER reserve_current_roster_routes ON public_sections.current;
      DROP FUNCTION public_sections.reserve_current_roster_routes();
      DROP FUNCTION public_sections.assign_roster_permalinks(integer);
      DROP FUNCTION public_content.reserve_imported_route_id(text,text);
      """);
}
