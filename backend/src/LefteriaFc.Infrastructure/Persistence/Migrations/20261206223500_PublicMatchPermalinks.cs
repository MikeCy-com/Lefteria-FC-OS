using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261206223500_PublicMatchPermalinks")]
public sealed class PublicMatchPermalinks : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Only the existing public projections can supply a match identity.
      -- The native reader applies all current match and team visibility gates.
      CREATE VIEW public_content.match_route_sources WITH (security_barrier=true) AS
        SELECT DISTINCT ON (organization_id,id) organization_id,id,fixture
        FROM (
          SELECT d.organization_id,d.id,d.data_json AS fixture,1 AS priority
            FROM public_content.documents d WHERE d.kind='fixture'
          UNION ALL
          SELECT d.organization_id,d.id,d.data_json,2
            FROM public_sections.current c JOIN public_sections.documents d USING(snapshot_version)
            WHERE c.id='current' AND d.kind='fixture'
          UNION ALL
          SELECT org.id,n.fixture->>'id',n.fixture,3
            FROM (VALUES('lefteria_fc'),('lefteria_fc_academy')) org(id)
            CROSS JOIN LATERAL jsonb_array_elements(public_content.read_native_match_fixtures(org.id)) n(fixture)
        ) sources WHERE fixture->>'organization_id'=organization_id
          AND jsonb_typeof(fixture->'home_team')='string' AND btrim(fixture->>'home_team')<>''
          AND jsonb_typeof(fixture->'away_team')='string' AND btrim(fixture->>'away_team')<>''
          AND fixture->>'match_date' ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
        ORDER BY organization_id,id,priority;
      REVOKE ALL ON public_content.match_route_sources FROM PUBLIC;

      CREATE FUNCTION public_content.claim_match_permalink(_org text,_id text,_fixture jsonb)
      RETURNS text LANGUAGE sql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $claim$
        SELECT public_content.claim_route_slug('match',_org,'el',_id,
          concat_ws('-',_fixture->>'match_date',_fixture->>'home_team','vs',_fixture->>'away_team'));
      $claim$;
      REVOKE ALL ON FUNCTION public_content.claim_match_permalink(text,text,jsonb) FROM PUBLIC;
      CREATE FUNCTION public_content.assign_published_match_routes()
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $assign$
      BEGIN
        PERFORM public_content.reserve_imported_route_id('match',id)
          FROM public_content.match_route_sources ORDER BY id COLLATE "C";
        PERFORM public_content.claim_match_permalink(organization_id,id,fixture)
          FROM public_content.match_route_sources ORDER BY organization_id COLLATE "C",id COLLATE "C";
      END $assign$;
      REVOKE ALL ON FUNCTION public_content.assign_published_match_routes() FROM PUBLIC;
      SELECT public_content.assign_published_match_routes();

      CREATE FUNCTION public_content.reserve_imported_fixture_routes() RETURNS trigger
        LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $import$
        BEGIN PERFORM public_content.assign_published_match_routes(); RETURN NEW; END $import$;
      REVOKE ALL ON FUNCTION public_content.reserve_imported_fixture_routes() FROM PUBLIC;
      CREATE CONSTRAINT TRIGGER reserve_imported_fixture_routes AFTER INSERT ON public_content.import_state
        DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public_content.reserve_imported_fixture_routes();
      CREATE TRIGGER reserve_section_fixture_routes AFTER INSERT OR UPDATE OF snapshot_version ON public_sections.current
        FOR EACH ROW EXECUTE FUNCTION public_content.reserve_imported_fixture_routes();

      CREATE FUNCTION club.reserve_published_fixture_route() RETURNS trigger
        LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $native$
      DECLARE owner text; identifier text;
      BEGIN
        IF NEW.status IN ('PrivatePending','PrivateResult') THEN RETURN NEW; END IF;
        IF TG_OP='UPDATE' AND OLD.status NOT IN ('PrivatePending','PrivateResult') AND
          OLD.fixture IS NOT DISTINCT FROM NEW.fixture THEN RETURN NEW; END IF;
        SELECT d.organization_id INTO STRICT owner FROM club.football_match_drafts d WHERE d.id=NEW.draft_id;
        IF (NEW.fixture->>'organization_id') IS DISTINCT FROM owner
          OR jsonb_typeof(NEW.fixture->'home_team') IS DISTINCT FROM 'string' OR btrim(NEW.fixture->>'home_team')=''
          OR jsonb_typeof(NEW.fixture->'away_team') IS DISTINCT FROM 'string' OR btrim(NEW.fixture->>'away_team')=''
          OR coalesce(NEW.fixture->>'match_date','') !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
        THEN RETURN NEW; END IF;
        identifier:=NEW.fixture->>'id';
        PERFORM public_content.reserve_imported_route_id('match',identifier);
        PERFORM public_content.claim_match_permalink(owner,identifier,NEW.fixture);
        RETURN NEW;
      END $native$;
      REVOKE ALL ON FUNCTION club.reserve_published_fixture_route() FROM PUBLIC;
      CREATE TRIGGER reserve_published_fixture_route AFTER INSERT OR UPDATE OF fixture,status ON club.football_match_publications
        FOR EACH ROW EXECUTE FUNCTION club.reserve_published_fixture_route();

      CREATE VIEW public_content.published_match_routes WITH (security_barrier=true) AS
        SELECT m.organization_id,m.id,max(a.slug) FILTER(WHERE a.is_current) AS slug,
          coalesce(array_agg(a.slug ORDER BY a.slug) FILTER(WHERE NOT a.is_current),ARRAY[]::text[]) AS aliases
        FROM public_content.match_route_sources m JOIN public_content.route_slug_aliases a ON a.route_kind='match'
          AND a.organization_id=m.organization_id AND a.entity_id=m.id AND a.locale='el'
        GROUP BY m.organization_id,m.id;
      REVOKE ALL ON public_content.published_match_routes FROM PUBLIC;
      """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP VIEW public_content.published_match_routes;
      DROP TRIGGER reserve_published_fixture_route ON club.football_match_publications;
      DROP FUNCTION club.reserve_published_fixture_route();
      DROP TRIGGER reserve_imported_fixture_routes ON public_content.import_state;
      DROP TRIGGER reserve_section_fixture_routes ON public_sections.current;
      DROP FUNCTION public_content.reserve_imported_fixture_routes();
      DROP FUNCTION public_content.assign_published_match_routes();
      DROP FUNCTION public_content.claim_match_permalink(text,text,jsonb);
      DROP VIEW public_content.match_route_sources;
      """);
}
