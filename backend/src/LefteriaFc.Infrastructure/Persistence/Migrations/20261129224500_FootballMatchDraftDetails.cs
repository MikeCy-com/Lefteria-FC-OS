using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261129224500_FootballMatchDraftDetails")]
public sealed class FootballMatchDraftDetails : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      ALTER TABLE club.football_match_drafts
        ADD COLUMN arrival_local time,
        ADD COLUMN match_type varchar(16),
        ADD COLUMN google_maps_url varchar(2048),
        ADD CONSTRAINT football_match_arrival_before_kickoff CHECK(arrival_local IS NULL OR arrival_local<=kickoff_local),
        ADD CONSTRAINT football_match_type_valid CHECK(match_type IS NULL OR match_type IN ('friendly','official','tournament','other')),
        ADD CONSTRAINT football_match_map_valid CHECK(google_maps_url IS NULL OR (
          (google_maps_url ~ '^https://(www[.])?google[.][a-z.]+/maps(/|[?]|$)' OR google_maps_url ~ '^https://maps[.]app[.]goo[.]gl/')
          AND google_maps_url !~ '[[:cntrl:][:space:]]'));
      DO $patch$
      DECLARE definition text;
      BEGIN
        SELECT pg_get_functiondef('club.read_admin_football_directory(text,text)'::regprocedure) INTO definition;
        IF strpos(definition,$old$'home_game',m.home_game,'competition',m.competition,$old$)=0 THEN RAISE EXCEPTION 'football_match_details_anchor_missing'; END IF;
        EXECUTE replace(definition,$old$'home_game',m.home_game,'competition',m.competition,$old$,$new$'home_game',m.home_game,'competition',m.competition,'arrival_local',m.arrival_local,'match_type',m.match_type,'google_maps_url',m.google_maps_url,$new$);
        SELECT pg_get_functiondef('club.create_admin_football_resource(text,text,text,jsonb)'::regprocedure) INTO definition;
        IF strpos(definition,$old$v_time:=(_data->>'kickoff_local')::time;$old$)=0 THEN RAISE EXCEPTION 'football_match_details_anchor_missing'; END IF;
        EXECUTE replace(definition,$old$v_time:=(_data->>'kickoff_local')::time;$old$,$new$v_time:=(_data->>'kickoff_local')::time;
        IF nullif(_data->>'arrival_local','') IS NOT NULL AND ((_data->>'arrival_local') !~ '^([01][0-9]|2[0-3]):[0-5][0-9]$' OR (_data->>'arrival_local')::time>v_time) THEN RAISE EXCEPTION 'football_match_arrival_invalid' USING ERRCODE='22023'; END IF;
        IF nullif(_data->>'match_type','') IS NOT NULL AND (_data->>'match_type') NOT IN ('friendly','official','tournament','other') THEN RAISE EXCEPTION 'football_match_type_invalid' USING ERRCODE='22023'; END IF;$new$);
        SELECT pg_get_functiondef('club.create_admin_football_resource(text,text,text,jsonb)'::regprocedure) INTO definition;
        IF strpos(definition,$old$home_game,competition)$old$)=0 THEN RAISE EXCEPTION 'football_match_details_anchor_missing'; END IF;
        EXECUTE replace(definition,$old$home_game,competition)$old$,$new$home_game,competition,arrival_local,match_type,google_maps_url)$new$);
        SELECT pg_get_functiondef('club.create_admin_football_resource(text,text,text,jsonb)'::regprocedure) INTO definition;
        IF strpos(definition,$old$v_location,v_opp,v_field,v_date,v_time,v_home,v_competition);$old$)=0 THEN RAISE EXCEPTION 'football_match_details_anchor_missing'; END IF;
        EXECUTE replace(definition,$old$v_location,v_opp,v_field,v_date,v_time,v_home,v_competition);$old$,$new$v_location,v_opp,v_field,v_date,v_time,v_home,v_competition,nullif(_data->>'arrival_local','')::time,nullif(_data->>'match_type',''),v_maps);$new$);
      END $patch$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM club.football_match_drafts WHERE arrival_local IS NOT NULL OR match_type IS NOT NULL OR google_maps_url IS NOT NULL)
        THEN RAISE EXCEPTION 'football_match_details_requires_forward_recovery'; END IF;
      END $guard$;
      DO $patch$
      DECLARE definition text;
      BEGIN
        SELECT pg_get_functiondef('club.create_admin_football_resource(text,text,text,jsonb)'::regprocedure) INTO definition;
        IF strpos(definition,$old$v_location,v_opp,v_field,v_date,v_time,v_home,v_competition,nullif(_data->>'arrival_local','')::time,nullif(_data->>'match_type',''),v_maps);$old$)=0 THEN RAISE EXCEPTION 'football_match_details_anchor_missing'; END IF;
        EXECUTE replace(definition,$old$v_location,v_opp,v_field,v_date,v_time,v_home,v_competition,nullif(_data->>'arrival_local','')::time,nullif(_data->>'match_type',''),v_maps);$old$,$new$v_location,v_opp,v_field,v_date,v_time,v_home,v_competition);$new$);
        SELECT pg_get_functiondef('club.create_admin_football_resource(text,text,text,jsonb)'::regprocedure) INTO definition;
        IF strpos(definition,$old$home_game,competition,arrival_local,match_type,google_maps_url)$old$)=0 THEN RAISE EXCEPTION 'football_match_details_anchor_missing'; END IF;
        EXECUTE replace(definition,$old$home_game,competition,arrival_local,match_type,google_maps_url)$old$,$new$home_game,competition)$new$);
        SELECT pg_get_functiondef('club.create_admin_football_resource(text,text,text,jsonb)'::regprocedure) INTO definition;
        IF strpos(definition,$old$v_time:=(_data->>'kickoff_local')::time;
        IF nullif(_data->>'arrival_local','') IS NOT NULL AND ((_data->>'arrival_local') !~ '^([01][0-9]|2[0-3]):[0-5][0-9]$' OR (_data->>'arrival_local')::time>v_time) THEN RAISE EXCEPTION 'football_match_arrival_invalid' USING ERRCODE='22023'; END IF;
        IF nullif(_data->>'match_type','') IS NOT NULL AND (_data->>'match_type') NOT IN ('friendly','official','tournament','other') THEN RAISE EXCEPTION 'football_match_type_invalid' USING ERRCODE='22023'; END IF;$old$)=0 THEN RAISE EXCEPTION 'football_match_details_anchor_missing'; END IF;
        EXECUTE replace(definition,$old$v_time:=(_data->>'kickoff_local')::time;
        IF nullif(_data->>'arrival_local','') IS NOT NULL AND ((_data->>'arrival_local') !~ '^([01][0-9]|2[0-3]):[0-5][0-9]$' OR (_data->>'arrival_local')::time>v_time) THEN RAISE EXCEPTION 'football_match_arrival_invalid' USING ERRCODE='22023'; END IF;
        IF nullif(_data->>'match_type','') IS NOT NULL AND (_data->>'match_type') NOT IN ('friendly','official','tournament','other') THEN RAISE EXCEPTION 'football_match_type_invalid' USING ERRCODE='22023'; END IF;$old$,$new$v_time:=(_data->>'kickoff_local')::time;$new$);
        SELECT pg_get_functiondef('club.read_admin_football_directory(text,text)'::regprocedure) INTO definition;
        IF strpos(definition,$old$'home_game',m.home_game,'competition',m.competition,'arrival_local',m.arrival_local,'match_type',m.match_type,'google_maps_url',m.google_maps_url,$old$)=0 THEN RAISE EXCEPTION 'football_match_details_anchor_missing'; END IF;
        EXECUTE replace(definition,$old$'home_game',m.home_game,'competition',m.competition,'arrival_local',m.arrival_local,'match_type',m.match_type,'google_maps_url',m.google_maps_url,$old$,$new$'home_game',m.home_game,'competition',m.competition,$new$);
      END $patch$;
      ALTER TABLE club.football_match_drafts DROP COLUMN arrival_local,DROP COLUMN match_type,DROP COLUMN google_maps_url;
      """);
}
