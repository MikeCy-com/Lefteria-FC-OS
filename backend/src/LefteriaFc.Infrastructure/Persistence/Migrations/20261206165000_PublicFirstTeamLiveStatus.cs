using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>One read-only projection of verified First Team live coverage. No runtime grant is implicit.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261206165000_PublicFirstTeamLiveStatus")]
public sealed class PublicFirstTeamLiveStatus : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Missing or invalid scope is unavailable even for a historical finished revision.
      CREATE OR REPLACE FUNCTION club.read_first_team_live_match() RETURNS jsonb
      LANGUAGE sql VOLATILE SET search_path=pg_catalog,pg_temp AS $read$
        SELECT coalesce((
          SELECT CASE
            WHEN p.draft_id IS NULL OR (p.fixture->>'id') IS DISTINCT FROM ('os-match-'||d.id::text)
              OR (p.fixture->>'organization_id') IS DISTINCT FROM 'lefteria_fc'
              OR jsonb_typeof(p.fixture->'home_team') IS DISTINCT FROM 'string'
              OR jsonb_typeof(p.fixture->'away_team') IS DISTINCT FROM 'string'
              THEN jsonb_build_object('status','unavailable')
            WHEN p.status IN ('Completed','Cancelled') THEN jsonb_build_object('status','idle')
            WHEN p.version IS DISTINCT FROM l.publication_version OR p.status IS DISTINCT FROM 'Scheduled'
              THEN jsonb_build_object('status','unavailable')
            WHEN l.phase='finished' THEN jsonb_build_object('status','idle')
            WHEN l.valid_until IS NULL OR l.valid_until<=clock_timestamp() THEN jsonb_build_object('status','unavailable')
            WHEN l.phase='half_time' THEN jsonb_build_object('status','idle')
            WHEN l.phase='live' THEN jsonb_build_object('status','live','fixture',jsonb_build_object(
              'id',p.fixture->>'id','home_team',p.fixture->>'home_team','away_team',p.fixture->>'away_team',
              'home_score',l.home_score,'away_score',l.away_score,'team_type','First Team'))
            ELSE jsonb_build_object('status','unavailable') END
          FROM club.first_team_live_match_current c JOIN club.first_team_live_match_revisions l USING(revision)
          LEFT JOIN club.football_match_drafts d ON d.id=l.draft_id AND d.organization_id='lefteria_fc'
            AND d.academy_group_id IS NULL AND d.academy_location_id IS NULL AND d.club_team_id IS NOT NULL
            AND club.match_fixture_visible(d) AND club.is_unique_published_live_first_team(d.club_team_id)
          LEFT JOIN club.football_match_publications p ON p.draft_id=d.id
          WHERE c.singleton),jsonb_build_object('status','unavailable'))
      $read$;
      REVOKE ALL ON FUNCTION club.read_first_team_live_match() FROM PUBLIC;
      CREATE FUNCTION club.read_public_first_team_live_match() RETURNS jsonb
      LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $public_read$
        SELECT club.read_first_team_live_match();
      $public_read$;
      REVOKE ALL ON FUNCTION club.read_public_first_team_live_match() FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION club.read_public_first_team_live_match();
      CREATE OR REPLACE FUNCTION club.read_first_team_live_match() RETURNS jsonb
      LANGUAGE sql VOLATILE SET search_path=pg_catalog,pg_temp AS $read$
        SELECT coalesce((
          SELECT CASE
            WHEN l.phase='finished' OR p.status IN ('Completed','Cancelled') THEN jsonb_build_object('status','idle')
            WHEN l.valid_until<=clock_timestamp() OR p.version IS DISTINCT FROM l.publication_version
              OR p.status IS DISTINCT FROM 'Scheduled' THEN jsonb_build_object('status','unavailable')
            WHEN l.phase='half_time' THEN jsonb_build_object('status','idle')
            ELSE jsonb_build_object('status','live','fixture',jsonb_build_object(
              'id',p.fixture->>'id','home_team',p.fixture->>'home_team','away_team',p.fixture->>'away_team',
              'home_score',l.home_score,'away_score',l.away_score,'team_type','First Team')) END
          FROM club.first_team_live_match_current c JOIN club.first_team_live_match_revisions l USING(revision)
          LEFT JOIN club.football_match_drafts d ON d.id=l.draft_id AND d.organization_id='lefteria_fc'
            AND d.academy_group_id IS NULL AND d.academy_location_id IS NULL AND d.club_team_id IS NOT NULL
            AND club.match_fixture_visible(d) AND club.is_unique_published_live_first_team(d.club_team_id)
          LEFT JOIN club.football_match_publications p ON p.draft_id=d.id
          WHERE c.singleton),jsonb_build_object('status','unavailable'))
      $read$;
      REVOKE ALL ON FUNCTION club.read_first_team_live_match() FROM PUBLIC;
      """);
}
