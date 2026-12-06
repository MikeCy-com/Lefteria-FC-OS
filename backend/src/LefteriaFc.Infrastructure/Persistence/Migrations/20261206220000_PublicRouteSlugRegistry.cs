using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261206220000_PublicRouteSlugRegistry")]
public sealed class PublicRouteSlugRegistry : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE public_content.route_legacy_names (
        route_kind text NOT NULL CHECK (route_kind IN ('academy-group','team','player','staff','match','event','sponsor','partner','season')),
        locale text NOT NULL CHECK (locale ~ '^[a-z]{2}(-[a-z]{2})?$'),
        slug text COLLATE "C" NOT NULL CHECK (length(slug) BETWEEN 1 AND 80 AND slug ~ '^[a-z0-9]+(-[a-z0-9]+)*$'),
        PRIMARY KEY (route_kind,locale,slug)
      );
      CREATE TABLE public_content.route_slug_aliases (
        route_kind text NOT NULL CHECK (route_kind IN ('academy-group','team','player','staff','match','event','sponsor','partner','season')),
        organization_id text NOT NULL CHECK (organization_id IN ('lefteria_fc','lefteria_fc_academy')),
        locale text NOT NULL CHECK (locale ~ '^[a-z]{2}(-[a-z]{2})?$'),
        entity_id text COLLATE "C" NOT NULL CHECK (length(entity_id) BETWEEN 1 AND 128),
        slug text COLLATE "C" NOT NULL CHECK (length(slug) BETWEEN 1 AND 80 AND slug ~ '^[a-z0-9]+(-[a-z0-9]+)*$'),
        basis text COLLATE "C" NOT NULL CHECK (length(basis) BETWEEN 1 AND 80),
        is_current boolean NOT NULL,
        PRIMARY KEY (route_kind,locale,slug)
      );
      CREATE UNIQUE INDEX route_slug_current_entity ON public_content.route_slug_aliases
        (route_kind,organization_id,locale,entity_id) WHERE is_current;
      CREATE INDEX route_slug_entity_history ON public_content.route_slug_aliases
        (route_kind,organization_id,locale,entity_id);
      ALTER TABLE public_content.route_legacy_names ENABLE ROW LEVEL SECURITY;
      ALTER TABLE public_content.route_slug_aliases ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON public_content.route_legacy_names,public_content.route_slug_aliases FROM PUBLIC;

      -- Reserve every pre-existing readable raw ID before claiming any names for a route.
      -- Pre-existing bookmarks and permanent aliases must never identify different records.
      CREATE FUNCTION public_content.reserve_route_legacy_id(_kind text,_locale text,_id text)
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $reserve$
      BEGIN
        IF _id IS NULL OR length(_id)>80 OR _id COLLATE "C" !~ '^[a-z0-9]+(-[a-z0-9]+)*$' THEN RETURN; END IF;
        IF current_setting('transaction_isolation') <> 'read committed'
          THEN RAISE EXCEPTION 'route_slug_read_committed_required' USING ERRCODE='25001'; END IF;
        PERFORM pg_advisory_xact_lock(54958847,hashtext(_kind || ':' || _locale));
        IF EXISTS (SELECT 1 FROM public_content.route_slug_aliases WHERE route_kind=_kind AND locale=_locale AND slug=_id)
          THEN RAISE EXCEPTION 'route_slug_legacy_collision' USING ERRCODE='23505'; END IF;
        INSERT INTO public_content.route_legacy_names(route_kind,locale,slug) VALUES(_kind,_locale,_id)
          ON CONFLICT DO NOTHING;
      END $reserve$;

      CREATE FUNCTION public_content.route_slug_stem(_public_name text,_fallback text)
      RETURNS text LANGUAGE plpgsql IMMUTABLE STRICT SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $stem$
      DECLARE stem text;
      BEGIN
        stem := regexp_replace(normalize(_public_name,NFD),U&'[\0300-\036f]','','g');
        stem := lower(translate(stem,'ΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩ','αβγδεζηθικλμνξοπρστυφχψω') COLLATE "C");
        stem := regexp_replace(stem,'[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}','','g');
        stem := replace(replace(replace(stem,'θ','th'),'χ','ch'),'ψ','ps');
        stem := translate(stem,'αβγδεζηικλμνξοπρσςτυφω','avgdeziiklmnxoprsstyfo');
        stem := rtrim(left(trim(both '-' from regexp_replace(stem COLLATE "C",'[^a-z0-9]+','-','g')),80),'-');
        RETURN CASE WHEN stem='' THEN _fallback ELSE stem END;
      END $stem$;
      REVOKE ALL ON FUNCTION public_content.route_slug_stem(text,text) FROM PUBLIC;

      -- Publish-time allocation only. A rename retains its previous alias, and a
      -- record returning to an earlier name recovers its own existing reservation.
      CREATE FUNCTION public_content.claim_route_slug(_kind text,_org text,_locale text,_id text,_public_name text)
      RETURNS text LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $claim$
      DECLARE
        stem text; candidate text; ending text; ordinal integer := 1;
        old_slug text; old_basis text;
      BEGIN
        IF _kind IS NULL OR _kind NOT IN ('academy-group','team','player','staff','match','event','sponsor','partner','season')
          OR _org IS NULL OR _org NOT IN ('lefteria_fc','lefteria_fc_academy')
          OR _locale IS NULL OR _locale COLLATE "C" !~ '^[a-z]{2}(-[a-z]{2})?$'
          OR _id IS NULL OR length(_id) NOT BETWEEN 1 AND 128
          OR _public_name IS NULL OR length(_public_name)>2048
          THEN RAISE EXCEPTION 'route_slug_invalid' USING ERRCODE='22023'; END IF;
        IF current_setting('transaction_isolation') <> 'read committed'
          THEN RAISE EXCEPTION 'route_slug_read_committed_required' USING ERRCODE='25001'; END IF;

        stem := public_content.route_slug_stem(_public_name,_kind);

        PERFORM pg_advisory_xact_lock(54958847,hashtext(_kind || ':' || _locale));
        SELECT a.slug,a.basis INTO old_slug,old_basis FROM public_content.route_slug_aliases a
          WHERE a.route_kind=_kind AND a.organization_id=_org AND a.locale=_locale AND a.entity_id=_id AND a.is_current;
        IF old_basis=stem THEN RETURN old_slug; END IF;
        LOOP
          ending := CASE WHEN ordinal=1 THEN '' ELSE '-'||ordinal::text END;
          candidate := rtrim(left(stem,80-length(ending)),'-')||ending;
          EXIT WHEN NOT (_kind='academy-group' AND candidate IN ('groups','registration','philosophy'))
            AND NOT (_kind='sponsor' AND candidate IN ('first-team','academy'))
            AND NOT EXISTS (SELECT 1 FROM public_content.route_legacy_names WHERE route_kind=_kind AND locale=_locale AND slug=candidate)
            AND NOT EXISTS (SELECT 1 FROM public_content.route_slug_aliases a WHERE a.route_kind=_kind AND a.locale=_locale AND a.slug=candidate
              AND (a.organization_id,a.entity_id) IS DISTINCT FROM (_org,_id));
          ordinal := ordinal+1;
        END LOOP;
        UPDATE public_content.route_slug_aliases SET is_current=false
          WHERE route_kind=_kind AND organization_id=_org AND locale=_locale AND entity_id=_id AND is_current;
        INSERT INTO public_content.route_slug_aliases(route_kind,organization_id,locale,entity_id,slug,basis,is_current)
          VALUES(_kind,_org,_locale,_id,candidate,stem,true)
          ON CONFLICT (route_kind,locale,slug) DO UPDATE SET is_current=true,basis=excluded.basis
            WHERE (route_slug_aliases.organization_id,route_slug_aliases.entity_id)=(excluded.organization_id,excluded.entity_id);
        IF NOT FOUND THEN RAISE EXCEPTION 'route_slug_retry' USING ERRCODE='40001'; END IF;
        RETURN candidate;
      END $claim$;
      REVOKE ALL ON FUNCTION public_content.reserve_route_legacy_id(text,text,text) FROM PUBLIC;
      REVOKE ALL ON FUNCTION public_content.claim_route_slug(text,text,text,text,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM public_content.route_slug_aliases) OR EXISTS(SELECT 1 FROM public_content.route_legacy_names)
          THEN RAISE EXCEPTION 'public_route_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION public_content.claim_route_slug(text,text,text,text,text);
      DROP FUNCTION public_content.reserve_route_legacy_id(text,text,text);
      DROP FUNCTION public_content.route_slug_stem(text,text);
      DROP TABLE public_content.route_slug_aliases,public_content.route_legacy_names;
      """);
}
