using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261206223500_PublicMatchPermalinks")]
public sealed class PublicMatchPermalinks : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Identity lookup never reads either full website/sections projection.
      -- The partial native index and existing imported/snapshot keys bound it
      -- to the raw candidate, historical compound suffix, or one registry owner.
      CREATE INDEX ix_public_match_fixture_id ON club.football_match_publications ((fixture->>'id'))
        WHERE status IN ('Scheduled','Completed','Cancelled');

      CREATE VIEW public_content.match_route_sources AS
        SELECT d.organization_id,d.id,d.data_json AS fixture,1 AS priority
          FROM public_content.documents d WHERE d.kind='fixture'
        UNION ALL
        SELECT d.organization_id,p.fixture->>'id',p.fixture||jsonb_build_object(
               'status',p.status,'home_score',p.home_score,'away_score',p.away_score),2
          FROM club.football_match_publications p JOIN club.football_match_drafts d ON d.id=p.draft_id
          WHERE p.status IN ('Scheduled','Completed','Cancelled') AND club.match_fixture_visible(d)
        UNION ALL
        SELECT d.organization_id,d.id,d.data_json,3
          FROM public_sections.current c JOIN public_sections.documents d USING(snapshot_version)
          WHERE c.id='current' AND d.kind='fixture';
      REVOKE ALL ON public_content.match_route_sources FROM PUBLIC;

      CREATE VIEW public_content.authoritative_match_routes AS
        SELECT DISTINCT ON (organization_id,id) organization_id,id,fixture
          FROM public_content.match_route_sources
        WHERE organization_id IN ('lefteria_fc','lefteria_fc_academy')
          AND fixture->>'organization_id'=organization_id AND fixture->>'id'=id
          AND jsonb_typeof(fixture->'home_team')='string' AND btrim(fixture->>'home_team')<>''
          AND jsonb_typeof(fixture->'away_team')='string' AND btrim(fixture->>'away_team')<>''
          AND fixture->>'match_date' ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
        ORDER BY organization_id,id,priority;
      REVOKE ALL ON public_content.authoritative_match_routes FROM PUBLIC;

      CREATE FUNCTION public_content.lookup_published_match_routes(_selector text,_raw_ids text[])
      RETURNS TABLE(organization_id text,id text,fixture text,slug text,registered boolean)
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $lookup$
        WITH reserved AS MATERIALIZED (
          SELECT a.organization_id,a.entity_id
          FROM public_content.route_slug_aliases a
          WHERE a.route_kind='match' AND a.locale='el' AND a.slug=_selector
        ), targets AS (
          SELECT x.organization_id,x.entity_id AS id,true AS registered FROM reserved x
          UNION ALL
          -- An unscoped legacy bookmark cannot move to another edition
          -- after one of two historical owners stops publishing the ID.
          SELECT scope.id,raw_id,false FROM unnest(_raw_ids) raw_id
            CROSS JOIN (VALUES('lefteria_fc'),('lefteria_fc_academy')) scope(id)
          WHERE NOT EXISTS (SELECT 1 FROM reserved)
            AND (SELECT count(*) FROM (VALUES('lefteria_fc'),('lefteria_fc_academy')) owner(id)
                 WHERE EXISTS (SELECT 1 FROM public_content.route_slug_aliases h
                     WHERE h.route_kind='match' AND h.organization_id=owner.id
                       AND h.locale='el' AND h.entity_id=raw_id))<=1
        )
        SELECT c.organization_id,c.id,c.fixture::text,a.slug,t.registered
          FROM targets t CROSS JOIN LATERAL (
            SELECT r.organization_id,r.id,r.fixture FROM public_content.authoritative_match_routes r
            WHERE r.organization_id=t.organization_id AND r.id=t.id
            OFFSET 0
          ) c
          JOIN public_content.route_slug_aliases a ON a.route_kind='match' AND a.locale='el'
            AND a.organization_id=c.organization_id AND a.entity_id=c.id AND a.is_current
          WHERE length(_selector) BETWEEN 1 AND 400 AND cardinality(_raw_ids) BETWEEN 0 AND 2
          ORDER BY c.organization_id,c.id LIMIT 5;
      $lookup$;
      REVOKE ALL ON FUNCTION public_content.lookup_published_match_routes(text,text[]) FROM PUBLIC;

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
          FROM public_content.authoritative_match_routes ORDER BY id COLLATE "C";
        PERFORM public_content.claim_match_permalink(organization_id,id,fixture)
          FROM public_content.authoritative_match_routes ORDER BY organization_id COLLATE "C",id COLLATE "C";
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
      DECLARE draft club.football_match_drafts; identifier text;
      BEGIN
        IF NEW.status NOT IN ('Scheduled','Completed','Cancelled') THEN RETURN NEW; END IF;
        IF TG_OP='UPDATE' AND OLD.status IN ('Scheduled','Completed','Cancelled') AND
          OLD.fixture IS NOT DISTINCT FROM NEW.fixture THEN RETURN NEW; END IF;
        SELECT d.* INTO STRICT draft FROM club.football_match_drafts d WHERE d.id=NEW.draft_id;
        IF NOT club.match_fixture_visible(draft) THEN RETURN NEW; END IF;
        IF (NEW.fixture->>'organization_id') IS DISTINCT FROM draft.organization_id
          OR jsonb_typeof(NEW.fixture->'home_team') IS DISTINCT FROM 'string' OR btrim(NEW.fixture->>'home_team')=''
          OR jsonb_typeof(NEW.fixture->'away_team') IS DISTINCT FROM 'string' OR btrim(NEW.fixture->>'away_team')=''
          OR coalesce(NEW.fixture->>'match_date','') !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
        THEN RETURN NEW; END IF;
        identifier:=NEW.fixture->>'id';
        IF EXISTS (SELECT 1 FROM public_content.documents d WHERE d.kind='fixture'
          AND d.organization_id=draft.organization_id AND d.id=identifier) THEN RETURN NEW; END IF;
        PERFORM public_content.reserve_imported_route_id('match',identifier);
        PERFORM public_content.claim_match_permalink(draft.organization_id,identifier,NEW.fixture);
        RETURN NEW;
      END $native$;
      REVOKE ALL ON FUNCTION club.reserve_published_fixture_route() FROM PUBLIC;
      CREATE TRIGGER reserve_published_fixture_route AFTER INSERT OR UPDATE OF fixture,status ON club.football_match_publications
        FOR EACH ROW EXECUTE FUNCTION club.reserve_published_fixture_route();

      CREATE FUNCTION public_content.read_published_match_routes(_organization text,_ids text[])
      RETURNS TABLE(id text,slug text,aliases text[],fixture text)
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $routes$
        SELECT m.id,max(a.slug) FILTER(WHERE a.is_current),
          coalesce(array_agg(a.slug ORDER BY a.slug) FILTER(WHERE NOT a.is_current),ARRAY[]::text[]),
          m.fixture::text
        FROM public_content.authoritative_match_routes m JOIN public_content.route_slug_aliases a ON a.route_kind='match'
          AND a.organization_id=m.organization_id AND a.entity_id=m.id AND a.locale='el'
        WHERE _organization IN ('lefteria_fc','lefteria_fc_academy') AND m.organization_id=_organization
          AND cardinality(_ids) BETWEEN 1 AND 512 AND m.id=ANY(_ids)
        GROUP BY m.id,m.fixture HAVING count(*) FILTER(WHERE a.is_current)=1
      $routes$;
      REVOKE ALL ON FUNCTION public_content.read_published_match_routes(text,text[]) FROM PUBLIC;
      """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION public_content.read_published_match_routes(text,text[]);
      DROP TRIGGER reserve_published_fixture_route ON club.football_match_publications;
      DROP FUNCTION club.reserve_published_fixture_route();
      DROP TRIGGER reserve_imported_fixture_routes ON public_content.import_state;
      DROP TRIGGER reserve_section_fixture_routes ON public_sections.current;
      DROP FUNCTION public_content.reserve_imported_fixture_routes();
      DROP FUNCTION public_content.assign_published_match_routes();
      DROP FUNCTION public_content.claim_match_permalink(text,text,jsonb);
      DROP FUNCTION public_content.lookup_published_match_routes(text,text[]);
      DROP VIEW public_content.authoritative_match_routes;
      DROP VIEW public_content.match_route_sources;
      DROP INDEX club.ix_public_match_fixture_id;
      """);
}
