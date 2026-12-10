using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Internal native official-match aggregate for a canonical Academy player.
/// This is not a public release or a replacement for the existing member statistics.
/// An independently reviewed publication/consent boundary must authorize any caller.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209120300_AcademyVerifiedOfficialStatistics")]
public sealed class AcademyVerifiedOfficialStatistics : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION club.academy_verified_official_statistics(_player text,_season_id text)
      RETURNS jsonb LANGUAGE sql STABLE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $official$
        WITH subject AS MATERIALIZED (
          SELECT id FROM club.players
          WHERE id=_player AND organization_id='lefteria_fc_academy'
            AND team_type='Academy' AND is_active AND NOT is_archived AND NOT is_transferred
            AND (_season_id IS NULL OR length(_season_id) BETWEEN 1 AND 128)
            AND EXISTS(SELECT 1 FROM club.calendar_import_state WHERE id='initial' AND is_complete)
        ), eligible AS MATERIALIZED (
          SELECT w.match_id,w.state,w.statistics,w.attendance_ids,w.duration_minutes
          FROM subject s
          JOIN club.match_workspaces w ON w.organization_id='lefteria_fc_academy'
            AND w.kind='match' AND w.attendance_ids ? s.id AND w.timing_frozen
          JOIN club.calendar_items c ON c.organization_id=w.organization_id AND c.kind=w.kind AND c.id=w.match_id
          JOIN club.football_match_drafts d ON d.organization_id=w.organization_id
            AND 'os-match-'||d.id::text=w.match_id AND d.academy_group_id=w.host_id
          JOIN club.football_match_publications p ON p.draft_id=d.id
          WHERE d.match_type='official'
            AND lower(coalesce(d.competition,'')) NOT LIKE '%friendly%'
            AND coalesce(d.competition,'') !~ '[Φφ][Ιι][Λλ]'
            AND p.status='Completed' AND club.match_fixture_visible(d)
            AND p.fixture->>'id'=w.match_id AND p.fixture->>'organization_id'=w.organization_id
            AND p.fixture->>'academy_group_id'=w.host_id
            AND (p.fixture->>'recorded_match_category' IS NULL OR p.fixture->>'recorded_match_category'='competitive')
            AND p.fixture->>'recorded_season_id' IS NOT DISTINCT FROM d.record_season_id
            AND (d.record_season_id IS NULL OR
              (p.fixture->>'recorded_season'=d.record_season_name AND p.fixture->>'recorded_match_category'='competitive'))
            AND (_season_id IS NULL OR d.record_season_id=_season_id)
            AND c.source_collection='os_match' AND c.staff_day=d.match_date
            AND c.staff_day<=(statement_timestamp() AT TIME ZONE 'Asia/Nicosia')::date
            AND NOT c.is_cancelled AND NOT c.is_archived AND c.member_projection_json IS NOT NULL
            AND lower(c.status) IN ('completed','finished','ft','final')
            AND (SELECT count(*) FROM club.calendar_item_scopes x WHERE x.kind=c.kind AND x.event_id=c.id)=1
            AND EXISTS(SELECT 1 FROM club.calendar_item_scopes x WHERE x.kind=c.kind AND x.event_id=c.id
              AND x.organization_id=w.organization_id AND x.scope_kind='group' AND x.record_id=w.host_id)
            -- A later legacy import may introduce an overlapping host/slot.
            -- Leave ambiguous history out rather than guessing or summing it.
            AND NOT EXISTS(SELECT 1 FROM club.calendar_items i JOIN club.calendar_item_scopes x
              ON x.kind=i.kind AND x.event_id=i.id AND x.organization_id=i.organization_id
              WHERE i.kind='match' AND i.source_collection='fixtures' AND i.organization_id=w.organization_id
                AND i.staff_day=d.match_date AND left(i.staff_projection_json->>'local_time',5)=to_char(d.kickoff_local,'HH24:MI')
                AND x.scope_kind='group' AND x.record_id=w.host_id)
            AND NOT EXISTS(SELECT 1 FROM public_content.documents i
              WHERE i.kind='fixture' AND i.organization_id=w.organization_id
                AND i.data_json->>'match_date'=d.match_date::text
                AND left(i.data_json->>'match_time',5)=to_char(d.kickoff_local,'HH24:MI')
                AND i.data_json->>'academy_group_id'=w.host_id)
            AND NOT EXISTS(SELECT 1 FROM public_sections.documents i JOIN public_sections.current v
              ON v.snapshot_version=i.snapshot_version
              WHERE i.kind='fixture' AND i.organization_id=w.organization_id
                AND i.data_json->>'match_date'=d.match_date::text
                AND left(i.data_json->>'match_time',5)=to_char(d.kickoff_local,'HH24:MI')
                AND i.data_json->>'academy_group_id'=w.host_id)
        ), raw_stats AS MATERIALIZED (
          SELECT m.match_id,m.duration_minutes,
            CASE WHEN m.state='approved' THEN (
              SELECT CASE WHEN count(*)=1 THEN jsonb_agg(x.value)->0 END
              FROM jsonb_array_elements(m.statistics) x(value) WHERE x.value->>'player_id'=_player
            ) ELSE (
              SELECT CASE WHEN count(*)=1 THEN jsonb_agg(jsonb_build_object(
                'minutes_played',r.minutes_played,'goals',r.goals,'assists',r.assists))->0 END
              FROM club.matchday_reports r WHERE r.match_id=m.match_id AND r.player_id=_player AND r.status='approved'
            ) END AS stat
          FROM eligible m
        ), parsed AS MATERIALIZED (
          SELECT match_id,duration_minutes,
            CASE WHEN jsonb_typeof(stat->'minutes_played')='number' AND stat->>'minutes_played' ~ '^(0|[1-9][0-9]{0,2})$'
              THEN (stat->>'minutes_played')::integer END AS minutes,
            CASE WHEN jsonb_typeof(stat->'goals')='number' AND stat->>'goals' ~ '^(0|[1-9][0-9]{0,2})$'
              THEN (stat->>'goals')::integer END AS goals,
            CASE WHEN jsonb_typeof(stat->'assists')='number' AND stat->>'assists' ~ '^(0|[1-9][0-9]{0,2})$'
              THEN (stat->>'assists')::integer END AS assists
          FROM raw_stats
        ), verified AS (
          SELECT * FROM parsed WHERE duration_minutes BETWEEN 1 AND 180 AND minutes BETWEEN 0 AND duration_minutes
            AND goals BETWEEN 0 AND 50 AND assists BETWEEN 0 AND 50
            AND (minutes>0 OR (goals=0 AND assists=0))
        ), totals AS (
          SELECT count(*) AS verified_count,count(*) FILTER(WHERE minutes>0) AS appearances,
            sum(minutes) AS minutes_played,sum(goals) AS goals,sum(assists) AS assists,
            count(*) FILTER(WHERE goals>=3) AS hat_tricks
          FROM verified
        ), finalized AS (
          SELECT tally.won
          FROM eligible m JOIN club.matchday_windows d ON d.match_id=m.match_id
          CROSS JOIN LATERAL (
            WITH counts AS (
              SELECT b.player_id,count(*) AS votes FROM club.matchday_ballots b
              WHERE b.match_id=m.match_id AND m.attendance_ids ? b.player_id::text GROUP BY b.player_id
            )
            SELECT coalesce(bool_or(player_id=_player AND votes=(SELECT max(votes) FROM counts)),false) AS won
            FROM counts
          ) tally
          WHERE d.finished_at+interval '48 hours'<=statement_timestamp()
        ), awards AS (
          SELECT count(*) AS closed_count,count(*) FILTER(WHERE won) AS wins FROM finalized
        )
        SELECT CASE WHEN EXISTS(SELECT 1 FROM subject) THEN jsonb_build_object(
          'coverage','verified_native_official_only','season_id',_season_id,
          'observed_matches',(SELECT count(*) FROM eligible),'verified_matches',t.verified_count,
          'statistics_incomplete',t.verified_count=0 OR t.verified_count<>(SELECT count(*) FROM eligible),
          'appearances',CASE WHEN t.verified_count>0 THEN t.appearances END,
          'minutes_played',t.minutes_played,'goals',t.goals,'assists',t.assists,
          'average_minutes',CASE WHEN t.appearances>0 THEN round(t.minutes_played::numeric/t.appearances,1) END,
          'hat_tricks',CASE WHEN t.verified_count>0 THEN t.hat_tricks END,
          'closed_award_matches',a.closed_count,'player_of_the_game',CASE WHEN a.closed_count>0 THEN a.wins END
        ) END
        FROM totals t CROSS JOIN awards a
      $official$;
      REVOKE ALL ON FUNCTION club.academy_verified_official_statistics(text,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION club.academy_verified_official_statistics(text,text);
      """);
}
