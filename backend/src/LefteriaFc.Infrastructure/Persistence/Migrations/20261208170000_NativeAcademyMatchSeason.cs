using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208170000_NativeAcademyMatchSeason")]
public sealed class NativeAcademyMatchSeason : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          ALTER TABLE club.football_match_drafts
            ADD COLUMN record_season_id text,
            ADD COLUMN record_season_name text,
            ADD CONSTRAINT football_match_draft_record_season CHECK (
              (record_season_id IS NULL AND record_season_name IS NULL) OR
              (record_season_id IS NOT NULL AND record_season_name IS NOT NULL
               AND organization_id='lefteria_fc_academy' AND academy_group_id IS NOT NULL
               AND length(record_season_id) BETWEEN 1 AND 128 AND length(record_season_name) BETWEEN 1 AND 100)
            );

          -- Called only inside the existing territory-authorized administration.
          CREATE FUNCTION club.academy_match_record_seasons() RETURNS TABLE(id text,name text)
          LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $catalog$
            SELECT d.id::text,d.data_json->>'name'
            FROM public_sections.current c
            JOIN public_sections.snapshots s ON s.version=c.snapshot_version
            JOIN public_content.import_state b ON b.digest=s.base_public_digest
            JOIN public_sections.documents d ON d.snapshot_version=c.snapshot_version
            WHERE d.kind='season' AND d.organization_id='lefteria_fc_academy'
              AND d.data_json->'is_archived'='false'::jsonb
              AND jsonb_typeof(d.data_json->'name')='string'
              AND length(btrim(d.data_json->>'name'))>0 AND length(d.data_json->>'name')<=100
              AND d.data_json->>'name' !~ '[[:cntrl:]]'
              AND s.documents_count=(SELECT count(*) FROM public_sections.documents n WHERE n.snapshot_version=s.version)
          $catalog$;
          REVOKE ALL ON FUNCTION club.academy_match_record_seasons() FROM PUBLIC;

          CREATE FUNCTION club.selected_academy_match_season_name(_id text) RETURNS text
          LANGUAGE plpgsql VOLATILE STRICT SET search_path=pg_catalog,pg_temp AS $select$
          DECLARE v_name text;
          BEGIN
            -- Serialize selection with a publication switching the active pointer.
            PERFORM 1 FROM public_sections.current WHERE id='current' FOR SHARE;
            SELECT s.name INTO v_name FROM club.academy_match_record_seasons() s WHERE s.id=_id;
            IF v_name IS NULL THEN RAISE EXCEPTION 'football_match_season_unavailable' USING ERRCODE='22023'; END IF;
            RETURN v_name;
          END $select$;
          REVOKE ALL ON FUNCTION club.selected_academy_match_season_name(text) FROM PUBLIC;

          CREATE FUNCTION club.reject_match_season_change() RETURNS trigger LANGUAGE plpgsql
          SET search_path=pg_catalog,pg_temp AS $fixed$
          BEGIN RAISE EXCEPTION 'football_match_season_is_immutable'; END $fixed$;
          REVOKE ALL ON FUNCTION club.reject_match_season_change() FROM PUBLIC;
          CREATE TRIGGER immutable_academy_match_season
            BEFORE UPDATE OF record_season_id,record_season_name ON club.football_match_drafts
            FOR EACH ROW WHEN ((OLD.record_season_id,OLD.record_season_name)
              IS DISTINCT FROM (NEW.record_season_id,NEW.record_season_name))
            EXECUTE FUNCTION club.reject_match_season_change();
          """);
        Patch(migrationBuilder, true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          LOCK TABLE club.football_match_drafts IN ACCESS EXCLUSIVE MODE;
          DO $guard$ BEGIN
            IF EXISTS(SELECT 1 FROM club.football_match_drafts WHERE record_season_id IS NOT NULL)
            THEN RAISE EXCEPTION 'native_match_season_requires_forward_recovery'; END IF;
          END $guard$;
          """);
        Patch(migrationBuilder, false);
        migrationBuilder.Sql("""
          DROP TRIGGER immutable_academy_match_season ON club.football_match_drafts;
          DROP FUNCTION club.reject_match_season_change();
          DROP FUNCTION club.selected_academy_match_season_name(text);
          DROP FUNCTION club.academy_match_record_seasons();
          ALTER TABLE club.football_match_drafts
            DROP CONSTRAINT football_match_draft_record_season, DROP COLUMN record_season_id, DROP COLUMN record_season_name;
          """);
    }

    private static void Patch(MigrationBuilder migrationBuilder, bool up)
    {
        const string create = "club.create_admin_football_resource(text,text,text,jsonb)";
        const string read = "club.read_admin_football_directory(text,text)";
        const string publish = "club.write_admin_match_publication(text,text,uuid,integer,text,integer,integer,boolean)";

        Replace(read, "'cities',CASE", """
            'match_seasons',CASE WHEN _owner='lefteria_fc_academy' THEN
              (SELECT coalesce(jsonb_agg(to_jsonb(s) ORDER BY s.name,s.id),'[]'::jsonb) FROM club.academy_match_record_seasons() s)
              ELSE '[]'::jsonb END,
            'cities',CASE
            """);
        Replace(read, "'home_game',m.home_game,", "'season_id',m.record_season_id,'season_name',m.record_season_name,'home_game',m.home_game,");
        Replace(create, "(SELECT count(*) FROM jsonb_object_keys(_data))>12", """
            (SELECT count(*) FROM jsonb_object_keys(_data - 'season_id'))>12
            OR (_data ? 'season_id' AND (_kind<>'match_draft' OR _owner<>'lefteria_fc_academy'
                OR jsonb_typeof(_data->'season_id') NOT IN ('string','null')
                OR (nullif(_data->>'season_id','') IS NOT NULL AND jsonb_typeof(_data->'home_game') IS DISTINCT FROM 'boolean')))
            OR (_kind='match_draft' AND _data ?| ARRAY['season_name','recorded_season_id','recorded_season','club_is_home','recorded_match_category'])
            """);
        Replace(create, "home_game,competition,arrival_local,match_type,google_maps_url)",
            "home_game,competition,arrival_local,match_type,google_maps_url,record_season_id,record_season_name)");
        Replace(create, "nullif(_data->>'match_type',''),v_maps);", """
            nullif(_data->>'match_type',''),v_maps,nullif(_data->>'season_id',''),
            club.selected_academy_match_season_name(nullif(_data->>'season_id','')));
            """);
        Replace(publish, "v_status:=CASE WHEN _action='publish_result'", """
            IF d.record_season_id IS NOT NULL THEN
              v_fixture:=v_fixture || jsonb_build_object(
                'season',d.record_season_name,'recorded_season_id',d.record_season_id,
                'recorded_season',d.record_season_name,'club_is_home',d.home_game,
                'recorded_match_category',CASE
                  WHEN lower(d.competition) LIKE '%friendly%' OR d.competition ~ '[Φφ][Ιι][Λλ]' OR d.match_type='friendly' THEN 'friendly'
                  WHEN d.match_type IN ('official','tournament') THEN 'competitive' ELSE 'other' END);
            END IF;
            v_status:=CASE WHEN _action='publish_result'
            """);

        // Keep routine OIDs, grants and all preceding scope checks in both
        // directions. Each patch must match one reviewed SQL anchor.
        void Replace(string routine, string previous, string next)
        {
            var before = up ? previous : next;
            var after = up ? next : previous;
            migrationBuilder.Sql($$"""
              DO $patch$
              DECLARE definition text:=pg_get_functiondef('{{routine}}'::regprocedure);
              BEGIN
                IF (length(definition)-length(replace(definition,$before${{before}}$before$,'')))<>length($before${{before}}$before$)
                THEN RAISE EXCEPTION 'native_match_season_anchor_missing_or_ambiguous'; END IF;
                EXECUTE replace(definition,$before${{before}}$before$,$after${{after}}$after$);
              END $patch$;
              """);
        }
    }
}
