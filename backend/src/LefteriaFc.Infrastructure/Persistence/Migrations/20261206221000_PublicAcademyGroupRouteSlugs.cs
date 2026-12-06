using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261206221000_PublicAcademyGroupRouteSlugs")]
public sealed class PublicAcademyGroupRouteSlugs : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      LOCK TABLE club.academy_groups, club.academy_group_profiles IN SHARE ROW EXCLUSIVE MODE;

      -- Reserve legacy bare IDs first. Publishing a group must not steal an existing bookmark.
      SELECT public_content.reserve_route_legacy_id('academy-group','el',id)
        FROM club.academy_groups ORDER BY id;
      SELECT public_content.claim_route_slug('academy-group',g.organization_id,'el',g.id,g.name)
        FROM club.academy_groups g
        JOIN club.academy_group_profiles p ON p.organization_id=g.organization_id AND p.group_id=g.id
        WHERE p.is_public ORDER BY g.id;

      CREATE FUNCTION club.sync_public_academy_route_slug() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $group_route$
      DECLARE group_key text; display_name text;
      BEGIN
        IF TG_TABLE_NAME='academy_groups' THEN
          group_key := NEW.id;
          IF TG_OP='INSERT' OR OLD.id IS DISTINCT FROM NEW.id THEN
            PERFORM public_content.reserve_route_legacy_id('academy-group','el',group_key);
          END IF;
        ELSE
          group_key := NEW.group_id;
        END IF;

        -- Serialize a publication change with concurrent renames of the same group.
        SELECT g.name INTO display_name FROM club.academy_groups g
          WHERE g.organization_id='lefteria_fc_academy' AND g.id=group_key FOR NO KEY UPDATE;
        IF FOUND AND EXISTS (SELECT 1 FROM club.academy_group_profiles p
          WHERE p.organization_id='lefteria_fc_academy' AND p.group_id=group_key AND p.is_public) THEN
          PERFORM public_content.claim_route_slug('academy-group','lefteria_fc_academy','el',group_key,display_name);
        END IF;
        RETURN NEW;
      END $group_route$;
      REVOKE ALL ON FUNCTION club.sync_public_academy_route_slug() FROM PUBLIC;
      CREATE TRIGGER academy_group_route_identity AFTER INSERT OR UPDATE OF id,name ON club.academy_groups
        FOR EACH ROW EXECUTE FUNCTION club.sync_public_academy_route_slug();
      CREATE TRIGGER academy_group_route_publication AFTER INSERT OR UPDATE OF is_public ON club.academy_group_profiles
        FOR EACH ROW EXECUTE FUNCTION club.sync_public_academy_route_slug();

      CREATE OR REPLACE FUNCTION club.read_public_academy_group_directory()
      RETURNS jsonb
      LANGUAGE sql STABLE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp
      AS $public_academy$
        SELECT coalesce(jsonb_agg(
            jsonb_build_object(
              'id',g.id,
              'organization_id','lefteria_fc_academy',
              'name',g.name,
              'public_slug',links.current_slug,
              'public_slug_aliases',coalesce(links.former_slugs,'[]'::jsonb),
              'age_range',CASE WHEN p.group_id IS NOT NULL THEN nullif(p.age_range,'') ELSE d.data_json->>'age_range' END,
              'city',CASE WHEN a.group_id IS NOT NULL THEN c.name ELSE d.data_json->>'city' END,
              'location_name',CASE WHEN a.group_id IS NOT NULL THEN l.name ELSE d.data_json->>'location_name' END,
              'city_id',a.city_id,
              'location_id',a.location_id,
              'city_slug',c.slug,
              'location_slug',l.slug,
              'training_schedule',CASE WHEN p.group_id IS NOT NULL THEN nullif(p.training_schedule,'') ELSE d.data_json->>'training_schedule' END,
              'description',CASE WHEN p.group_id IS NOT NULL THEN nullif(p.description,'') ELSE d.data_json->>'description' END,
              'banner_url',CASE WHEN p.group_id IS NOT NULL THEN nullif(p.banner_url,'') ELSE d.data_json->>'banner_url' END,
              'season',CASE WHEN p.group_id IS NOT NULL THEN nullif(p.season,'') ELSE d.data_json->>'season' END,
              'display_order',coalesce(p.display_order,(d.data_json->>'display_order')::integer,0)
            ) ORDER BY coalesce(p.display_order,(d.data_json->>'display_order')::integer,0),g.name,g.id
          ),'[]'::jsonb)
          FROM club.academy_groups g
          JOIN club.academy_group_profiles p
            ON p.organization_id=g.organization_id AND p.group_id=g.id
          LEFT JOIN LATERAL (
            SELECT max(slug) FILTER (WHERE is_current) AS current_slug,
              jsonb_agg(slug ORDER BY slug) FILTER (WHERE NOT is_current) AS former_slugs
            FROM public_content.route_slug_aliases
            WHERE route_kind='academy-group' AND organization_id=g.organization_id
              AND locale='el' AND entity_id=g.id
          ) links ON true
          LEFT JOIN club.academy_group_location_assignments a
            ON a.organization_id=g.organization_id AND a.group_id=g.id
          LEFT JOIN club.football_locations l
            ON l.id=a.location_id AND l.city_id=a.city_id
          LEFT JOIN club.football_cities c ON c.id=a.city_id
          LEFT JOIN public_content.documents d ON d.kind='academy_group'
            AND d.organization_id=g.organization_id AND d.id=g.id
          WHERE g.organization_id='lefteria_fc_academy' AND p.is_public
            AND (a.group_id IS NULL OR (l.is_active AND c.is_active))
        ;
      $public_academy$;

      REVOKE ALL ON FUNCTION club.read_public_academy_group_directory()
        FROM PUBLIC;
    """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP TRIGGER academy_group_route_publication ON club.academy_group_profiles;
      DROP TRIGGER academy_group_route_identity ON club.academy_groups;
      DROP FUNCTION club.sync_public_academy_route_slug();
      -- Keep historical reservations for a forward recovery or subsequent rollout.
      CREATE OR REPLACE FUNCTION club.read_public_academy_group_directory()
      RETURNS jsonb
      LANGUAGE sql STABLE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp
      AS $public_academy$
        SELECT coalesce(jsonb_agg(
            jsonb_build_object(
              'id',g.id,
              'organization_id','lefteria_fc_academy',
              'name',g.name,
              'age_range',CASE WHEN p.group_id IS NOT NULL THEN nullif(p.age_range,'') ELSE d.data_json->>'age_range' END,
              'city',CASE WHEN a.group_id IS NOT NULL THEN c.name ELSE d.data_json->>'city' END,
              'location_name',CASE WHEN a.group_id IS NOT NULL THEN l.name ELSE d.data_json->>'location_name' END,
              'city_id',a.city_id,
              'location_id',a.location_id,
              'city_slug',c.slug,
              'location_slug',l.slug,
              'training_schedule',CASE WHEN p.group_id IS NOT NULL THEN nullif(p.training_schedule,'') ELSE d.data_json->>'training_schedule' END,
              'description',CASE WHEN p.group_id IS NOT NULL THEN nullif(p.description,'') ELSE d.data_json->>'description' END,
              'banner_url',CASE WHEN p.group_id IS NOT NULL THEN nullif(p.banner_url,'') ELSE d.data_json->>'banner_url' END,
              'season',CASE WHEN p.group_id IS NOT NULL THEN nullif(p.season,'') ELSE d.data_json->>'season' END,
              'display_order',coalesce(p.display_order,(d.data_json->>'display_order')::integer,0)
            ) ORDER BY coalesce(p.display_order,(d.data_json->>'display_order')::integer,0),g.name,g.id
          ),'[]'::jsonb)
          FROM club.academy_groups g
          JOIN club.academy_group_profiles p
            ON p.organization_id=g.organization_id AND p.group_id=g.id
          LEFT JOIN club.academy_group_location_assignments a
            ON a.organization_id=g.organization_id AND a.group_id=g.id
          LEFT JOIN club.football_locations l
            ON l.id=a.location_id AND l.city_id=a.city_id
          LEFT JOIN club.football_cities c ON c.id=a.city_id
          LEFT JOIN public_content.documents d ON d.kind='academy_group'
            AND d.organization_id=g.organization_id AND d.id=g.id
          WHERE g.organization_id='lefteria_fc_academy' AND p.is_public
            AND (a.group_id IS NULL OR (l.is_active AND c.is_active))
        ;
      $public_academy$;

      REVOKE ALL ON FUNCTION club.read_public_academy_group_directory()
        FROM PUBLIC;
    """);
}
