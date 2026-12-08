using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208160000_PublicAcademyFixtureRecordFacts")]
public sealed class PublicAcademyFixtureRecordFacts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Derive a small public supplement from the already retained, matching
      -- fixture evidence. Keep the version-one signed import and replay intact.
      LOCK TABLE public_sections.current IN SHARE ROW EXCLUSIVE MODE;
      CREATE TABLE public_sections.academy_fixture_record_facts (
        snapshot_version integer NOT NULL, id text NOT NULL, group_id text NOT NULL,
        recorded_season text, club_is_home boolean,
        recorded_match_category text CHECK (recorded_match_category IN ('friendly','competitive','other')),
        PRIMARY KEY(snapshot_version,id)
      );
      REVOKE ALL ON public_sections.academy_fixture_record_facts FROM PUBLIC;

      CREATE FUNCTION public_sections.rebuild_academy_fixture_record_facts() RETURNS void
      LANGUAGE sql SET search_path=pg_catalog,pg_temp AS $facts$
        -- Normal MVCC writes keep an in-flight reader on its original snapshot
        -- while the next publication atomically replaces the derived facts.
        DELETE FROM public_sections.academy_fixture_record_facts;
        INSERT INTO public_sections.academy_fixture_record_facts
          (snapshot_version,id,group_id,recorded_season,club_is_home,recorded_match_category)
        WITH source AS MATERIALIZED (
          SELECT s.snapshot_version,
            CASE WHEN pg_input_is_valid(s.source_json,'jsonb') THEN s.source_json::jsonb END AS item
          FROM public_sections.current c
          JOIN migration.public_sections_source s ON s.snapshot_version=c.snapshot_version
          WHERE s.collection='fixtures' AND NOT EXISTS (
            SELECT 1 FROM migration.public_sections_issues i
            WHERE (i.snapshot_version,i.collection,i.ordinal)=(s.snapshot_version,s.collection,s.ordinal)
          )
        )
        SELECT d.snapshot_version,d.id,d.data_json->>'academy_group_id' AS group_id,
          CASE WHEN jsonb_typeof(s.item->'season')='string'
                 AND s.item->>'season'=d.data_json->>'season'
               THEN d.data_json->>'season' END AS recorded_season,
          CASE WHEN jsonb_typeof(s.item->'is_home')='boolean'
               THEN (s.item->>'is_home')::boolean END AS club_is_home,
          CASE WHEN lower(d.data_json->>'competition') LIKE '%friendly%'
                    OR (d.data_json->>'competition') ~ '[Φφ][Ιι][Λλ]'
                    OR s.item->>'match_type'='friendly' THEN 'friendly'
               WHEN s.item->>'match_type' IN ('championship','cup','tournament') THEN 'competitive'
               WHEN coalesce(jsonb_typeof(s.item->'match_type'),'null') IN ('string','null') THEN 'other'
          END AS recorded_match_category
        FROM source s JOIN public_sections.documents d
          ON d.snapshot_version=s.snapshot_version AND d.kind='fixture'
          AND d.organization_id='lefteria_fc_academy' AND d.id=s.item->>'id'
        JOIN public_sections.documents g
          ON g.snapshot_version=d.snapshot_version AND g.kind='academy_group'
          AND g.organization_id=d.organization_id AND g.id=d.data_json->>'academy_group_id'
        WHERE coalesce(s.item->>'organization_id',d.organization_id)=d.organization_id
          AND coalesce(s.item->>'academy_group_id',s.item->>'group_id')=g.id
          AND (s.item->>'group_id' IS NULL OR s.item->>'group_id'=g.id)
          AND d.data_json->>'team_type'='Academy';
      $facts$;
      REVOKE ALL ON FUNCTION public_sections.rebuild_academy_fixture_record_facts() FROM PUBLIC;
      SELECT public_sections.rebuild_academy_fixture_record_facts();

      -- Import commits publish the pointer and its evidence atomically. Refresh
      -- at commit so EF insert ordering cannot expose an incomplete version.
      CREATE FUNCTION public_sections.refresh_academy_fixture_record_facts() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $refresh$
      BEGIN
        PERFORM public_sections.rebuild_academy_fixture_record_facts();
        RETURN NULL;
      END $refresh$;
      REVOKE ALL ON FUNCTION public_sections.refresh_academy_fixture_record_facts() FROM PUBLIC;
      CREATE CONSTRAINT TRIGGER refresh_academy_fixture_record_facts
        AFTER INSERT OR UPDATE OR DELETE ON public_sections.current
        DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
        EXECUTE FUNCTION public_sections.refresh_academy_fixture_record_facts();
      CREATE TRIGGER clear_academy_fixture_record_facts
        AFTER TRUNCATE ON public_sections.current FOR EACH STATEMENT
        EXECUTE FUNCTION public_sections.refresh_academy_fixture_record_facts();
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- All rows are derived. Reapplying rebuilds the currently published facts.
      DROP TRIGGER clear_academy_fixture_record_facts ON public_sections.current;
      DROP TRIGGER refresh_academy_fixture_record_facts ON public_sections.current;
      DROP FUNCTION public_sections.refresh_academy_fixture_record_facts();
      DROP FUNCTION public_sections.rebuild_academy_fixture_record_facts();
      DROP TABLE public_sections.academy_fixture_record_facts;
      """);
}
