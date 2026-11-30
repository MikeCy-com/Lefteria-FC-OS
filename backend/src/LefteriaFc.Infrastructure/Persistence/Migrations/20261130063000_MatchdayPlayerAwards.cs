using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Personal historical trophies from closed, attendance-scoped ballots.
/// No pending votes, voter identities or another player's private statistics
/// are returned. The existing official match workspace remains authoritative.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130063000_MatchdayPlayerAwards")]
public sealed class MatchdayPlayerAwards : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE INDEX ix_matchday_ballots_candidate ON club.matchday_ballots(match_id,player_id);

      CREATE FUNCTION club.read_mobile_matchday_awards(_actor uuid,_phone text,_role text,
        _expires timestamptz,_offset integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $awards$
      DECLARE v_items jsonb;v_count integer;v_own integer;
      BEGIN
        IF _actor IS NULL OR _role IS NULL OR _role NOT IN ('player','parent') OR _expires IS NULL
          OR _expires<=clock_timestamp() OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 100000
        THEN RAISE EXCEPTION 'matchday_awards_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM identity.mobile_identities i WHERE i.id=_actor AND i.normalized_phone=_phone
          AND i.role=_role AND i.is_active FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'matchday_awards_denied' USING ERRCODE='42501'; END IF;
        SELECT count(*) INTO v_own FROM (
          SELECT player_id FROM club.matchday_member_players(_actor,_phone,_role,_expires,'lefteria_fc')
          UNION
          SELECT player_id FROM club.matchday_member_players(_actor,_phone,_role,_expires,'lefteria_fc_academy')
        ) own;
        IF v_own=0 OR (_role='player' AND v_own<>1)
        THEN RAISE EXCEPTION 'matchday_awards_denied' USING ERRCODE='42501'; END IF;
        WITH own AS MATERIALIZED (
          SELECT 'lefteria_fc'::text AS owner,player_id FROM club.matchday_member_players(_actor,_phone,_role,_expires,'lefteria_fc')
          UNION ALL
          SELECT 'lefteria_fc_academy'::text,player_id FROM club.matchday_member_players(_actor,_phone,_role,_expires,'lefteria_fc_academy')
        ), eligible AS (
          SELECT w.match_id,w.organization_id,w.attendance_ids,w.statistics,w.state,d.finished_at,
            o.player_id,c.staff_day,c.member_projection_json,p.name
          FROM own o JOIN club.match_workspaces w ON w.organization_id=o.owner AND w.attendance_ids ? o.player_id
          JOIN club.matchday_windows d ON d.match_id=w.match_id
          JOIN club.calendar_items c ON c.kind=w.kind AND c.id=w.match_id AND c.organization_id=w.organization_id
          JOIN club.players p ON p.id=o.player_id AND p.organization_id=o.owner
          WHERE d.finished_at+interval '48 hours'<=clock_timestamp()
            AND NOT c.is_cancelled AND NOT c.is_archived AND lower(c.status) IN ('completed','finished','ft','final')
            AND c.member_projection_json IS NOT NULL AND w.timing_frozen
            AND (SELECT count(*) FROM club.calendar_item_scopes s WHERE s.kind=c.kind AND s.event_id=c.id)=1
            AND EXISTS(SELECT 1 FROM club.calendar_item_scopes s WHERE s.kind=c.kind AND s.event_id=c.id
              AND s.organization_id=w.organization_id AND s.record_id=w.host_id
              AND s.scope_kind=CASE WHEN w.organization_id='lefteria_fc' THEN 'team' ELSE 'group' END)
        ), winners AS (
          SELECT e.*,vote.votes, vote.tied
          FROM eligible e
          CROSS JOIN LATERAL (
            WITH counts AS (
              SELECT b.player_id,count(*) AS votes FROM club.matchday_ballots b
              WHERE b.match_id=e.match_id AND e.attendance_ids ? b.player_id::text GROUP BY b.player_id
            )
            SELECT t.votes,(SELECT count(*) FROM counts x WHERE x.votes=t.votes)>1 AS tied
            FROM counts t WHERE t.player_id=e.player_id AND t.votes=(SELECT max(votes) FROM counts)
          ) vote
        ), page AS MATERIALIZED (
          SELECT * FROM winners ORDER BY finished_at DESC,match_id COLLATE "C",player_id COLLATE "C" OFFSET _offset LIMIT 51
        ), projected AS (
          SELECT q.*,CASE WHEN q.state='approved' THEN (
            SELECT s.value- 'player_id' FROM jsonb_array_elements(q.statistics) s(value)
            WHERE s.value->>'player_id'=q.player_id
          ) ELSE (
            SELECT jsonb_build_object('minutes_played',r.minutes_played,'goals',r.goals,'assists',r.assists)
            FROM club.matchday_reports r WHERE r.match_id=q.match_id AND r.player_id=q.player_id AND r.status='approved'
          ) END AS stat
          FROM page q
        )
        SELECT coalesce(jsonb_agg(jsonb_build_object('match_id',p.match_id,'organization_id',p.organization_id,
          'player_id',p.player_id,'player_name',p.name,'match_date',p.staff_day,'finished_at',p.finished_at,
          'title',coalesce(nullif(left(p.member_projection_json->>'title',200),''),'Αγώνας'),
          'votes',p.votes,'shared_award',p.tied,'statistics',p.stat)
          ORDER BY p.finished_at DESC,p.match_id COLLATE "C",p.player_id COLLATE "C"),'[]'::jsonb),count(*)::integer
        INTO v_items,v_count FROM projected p;
        IF _expires<=clock_timestamp() THEN RAISE EXCEPTION 'matchday_awards_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('offset',_offset,'has_more',v_count>50,'items',v_items-50);
      END $awards$;
      REVOKE ALL ON FUNCTION club.read_mobile_matchday_awards(uuid,text,text,timestamptz,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Preserve the matchday achievement read contract using forward recovery.");
}
