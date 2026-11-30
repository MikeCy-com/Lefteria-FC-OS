using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>One verified statistics contribution per player and completed
/// match. Keep imported aggregate statistics separate until reconciled.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130081000_VerifiedPlayerMatchStatistics")]
public sealed class VerifiedPlayerMatchStatistics : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Internal projection only: all callers must bind a currently authorized
      -- player and organization before invoking it.
      CREATE FUNCTION club.verified_player_match_statistics(_owner text,_player text)
      RETURNS jsonb LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $stats$
        WITH matches AS (
          SELECT w.match_id,w.state,w.statistics,c.staff_day
          FROM club.match_workspaces w
          JOIN club.calendar_items c ON c.organization_id=w.organization_id AND c.kind=w.kind AND c.id=w.match_id
          WHERE w.organization_id=_owner AND w.kind='match' AND w.timing_frozen
            AND w.attendance_ids ? _player
            AND c.staff_day<=(statement_timestamp() AT TIME ZONE 'Asia/Nicosia')::date
            AND NOT c.is_cancelled AND NOT c.is_archived AND c.member_projection_json IS NOT NULL
            AND lower(c.status) IN ('completed','finished','ft','final')
            AND (SELECT count(*) FROM club.calendar_item_scopes s WHERE s.kind=c.kind AND s.event_id=c.id)=1
            AND EXISTS(SELECT 1 FROM club.calendar_item_scopes s WHERE s.kind=c.kind AND s.event_id=c.id
              AND s.organization_id=w.organization_id AND s.record_id=w.host_id
              AND s.scope_kind=CASE WHEN _owner='lefteria_fc' THEN 'team' ELSE 'group' END)
        ), verified AS (
          SELECT m.match_id,m.staff_day,CASE WHEN m.state='approved' THEN (
            SELECT x.value-'player_id' FROM jsonb_array_elements(m.statistics) x(value)
            WHERE x.value->>'player_id'=_player
          ) ELSE (
            SELECT jsonb_build_object('minutes_played',r.minutes_played,'goals',r.goals,'assists',r.assists)
            FROM club.matchday_reports r WHERE r.match_id=m.match_id AND r.player_id=_player AND r.status='approved'
          ) END AS stat
          FROM matches m
        ), recorded AS (
          SELECT staff_day,(stat->>'minutes_played')::integer AS minutes_played,
            (stat->>'goals')::integer AS goals,(stat->>'assists')::integer AS assists
          FROM verified WHERE stat IS NOT NULL
        )
        SELECT jsonb_build_object('verified_matches',count(*),
          'appearances',count(*) FILTER(WHERE minutes_played>0),
          'minutes_played',coalesce(sum(minutes_played),0),
          'goals',coalesce(sum(goals),0),'assists',coalesce(sum(assists),0),
          'first_match_date',min(staff_day),'last_match_date',max(staff_day))
        FROM recorded
      $stats$;
      REVOKE ALL ON FUNCTION club.verified_player_match_statistics(text,text) FROM PUBLIC;

      CREATE FUNCTION club.read_own_verified_match_statistics(_actor uuid,_phone text,_role text,_expires timestamptz)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $own$
      DECLARE v_items jsonb;v_count integer;
      BEGIN
        IF _actor IS NULL OR _role NOT IN ('player','parent') OR _expires IS NULL OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'verified_statistics_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM identity.mobile_identities i WHERE i.id=_actor AND i.normalized_phone=_phone
          AND i.role=_role AND i.is_active FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'verified_statistics_denied' USING ERRCODE='42501'; END IF;
        WITH own AS MATERIALIZED (
          SELECT 'lefteria_fc'::text AS owner,player_id FROM club.matchday_member_players(_actor,_phone,_role,_expires,'lefteria_fc')
          UNION ALL
          SELECT 'lefteria_fc_academy'::text,player_id FROM club.matchday_member_players(_actor,_phone,_role,_expires,'lefteria_fc_academy')
        ), bounded AS (
          SELECT o.owner,o.player_id,p.name FROM own o JOIN club.players p
            ON p.id=o.player_id AND p.organization_id=o.owner ORDER BY o.owner,o.player_id LIMIT 101
        )
        SELECT coalesce(jsonb_agg(jsonb_build_object('organization_id',b.owner,'player_id',b.player_id,
          'player_name',b.name,'statistics',club.verified_player_match_statistics(b.owner,b.player_id))
          ORDER BY b.owner,b.player_id),'[]'::jsonb),count(*)::integer INTO v_items,v_count FROM bounded b;
        IF v_count=0 OR v_count>100 OR (_role='player' AND v_count<>1) OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'verified_statistics_denied' USING ERRCODE='42501'; END IF;
        RETURN v_items;
      END $own$;
      REVOKE ALL ON FUNCTION club.read_own_verified_match_statistics(uuid,text,text,timestamptz) FROM PUBLIC;

      -- Extend the existing scoped awards response on its initial page only.
      -- The same verified records already power goal and assist trophies.
      DO $patch$
      DECLARE definition text;anchor constant text:=$old$'collection',CASE WHEN _offset=0 THEN club.read_player_achievement_collection(_actor,_phone,_role,_expires) ELSE '[]'::jsonb END));$old$;
      BEGIN
        SELECT pg_get_functiondef('club.read_mobile_matchday_awards(uuid,text,text,timestamptz,integer)'::regprocedure) INTO definition;
        IF strpos(definition,anchor)=0 OR length(definition)-length(replace(definition,anchor,''))<>length(anchor)
          THEN RAISE EXCEPTION 'verified_statistics_awards_anchor_missing'; END IF;
        EXECUTE replace(definition,anchor,$new$'collection',CASE WHEN _offset=0 THEN club.read_player_achievement_collection(_actor,_phone,_role,_expires) ELSE '[]'::jsonb END,
          'verified_statistics',CASE WHEN _offset=0 THEN club.read_own_verified_match_statistics(_actor,_phone,_role,_expires) ELSE '[]'::jsonb END));$new$);
      END $patch$;

      -- The private Academy profile already checks every current group and
      -- location grant before reading the child. No new public projection.
      DO $patch$
      DECLARE definition text;anchor constant text:=$old$RETURN v_details;$old$;
      BEGIN
        SELECT pg_get_functiondef('club.read_admin_academy_player_profile(text,text)'::regprocedure) INTO definition;
        IF strpos(definition,anchor)=0 OR length(definition)-length(replace(definition,anchor,''))<>length(anchor)
          THEN RAISE EXCEPTION 'verified_statistics_admin_anchor_missing'; END IF;
        EXECUTE replace(definition,anchor,$new$RETURN v_details||jsonb_build_object('verified_match_statistics',
          club.verified_player_match_statistics('lefteria_fc_academy',_player));$new$);
      END $patch$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Preserve verified statistics projections using forward recovery.");
}
