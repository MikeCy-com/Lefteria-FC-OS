using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Personal unlock progress, derived from verified records. A goal
/// milestone uses a single approved match, never a sum of unreviewed reports.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130065000_PlayerAchievementCollection")]
public sealed class PlayerAchievementCollection : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION club.read_player_achievement_collection(_actor uuid,_phone text,_role text,
        _expires timestamptz)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $collection$
      DECLARE v_today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        v_from date;v_items jsonb;v_count integer;
      BEGIN
        IF _actor IS NULL OR _role IS NULL OR _role NOT IN ('player','parent') OR _expires IS NULL
          OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'collection_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM identity.mobile_identities i WHERE i.id=_actor AND i.normalized_phone=_phone
          AND i.role=_role AND i.is_active FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'collection_denied' USING ERRCODE='42501'; END IF;
        v_from:=(date_trunc('year',v_today-interval '8 months')+interval '8 months'-interval '1 year')::date;
        WITH own AS MATERIALIZED (
          SELECT 'lefteria_fc_academy'::text AS owner,player_id
            FROM club.matchday_member_players(_actor,_phone,_role,_expires,'lefteria_fc_academy')
          UNION ALL
          SELECT 'lefteria_fc'::text,player_id
            FROM club.matchday_member_players(_actor,_phone,_role,_expires,'lefteria_fc')
        ), games AS MATERIALIZED (
          SELECT o.owner,o.player_id,w.match_id,c.staff_day AS day,w.state,w.statistics,w.attendance_ids,
            left(coalesce(nullif(c.member_projection_json->>'title',''),'Αγώνας'),200) AS title,
            d.finished_at
          FROM own o JOIN club.match_workspaces w ON w.organization_id=o.owner AND w.attendance_ids ? o.player_id
          JOIN club.calendar_items c ON c.kind=w.kind AND c.id=w.match_id AND c.organization_id=o.owner
          LEFT JOIN club.matchday_windows d ON d.match_id=w.match_id
          WHERE c.staff_day<=v_today AND NOT c.is_cancelled AND NOT c.is_archived
            AND c.member_projection_json IS NOT NULL AND w.timing_frozen
            AND lower(c.status) IN ('completed','finished','ft','final')
            AND (SELECT count(*) FROM club.calendar_item_scopes s WHERE s.kind=c.kind AND s.event_id=c.id)=1
            AND EXISTS(SELECT 1 FROM club.calendar_item_scopes s WHERE s.kind=c.kind AND s.event_id=c.id
              AND s.organization_id=w.organization_id AND s.record_id=w.host_id
              AND s.scope_kind=CASE WHEN w.organization_id='lefteria_fc' THEN 'team' ELSE 'group' END)
        ), stats AS MATERIALIZED (
          SELECT g.*,CASE WHEN g.state='approved' THEN (
            SELECT s.value-'player_id' FROM jsonb_array_elements(g.statistics) s(value)
            WHERE s.value->>'player_id'=g.player_id
          ) ELSE (
            SELECT jsonb_build_object('minutes_played',r.minutes_played,'goals',r.goals,'assists',r.assists)
            FROM club.matchday_reports r WHERE r.match_id=g.match_id AND r.player_id=g.player_id AND r.status='approved'
          ) END AS stat
          FROM games g
        ), scoring AS (
          SELECT s.owner,s.player_id,s.match_id,s.day,s.title,s.stat,
            (s.stat->>'goals')::integer AS goals,(s.stat->>'assists')::integer AS assists
          FROM stats s WHERE s.stat IS NOT NULL AND (s.stat->>'minutes_played')::integer>0
        ), mvp AS (
          SELECT g.owner,g.player_id,count(*)::integer AS wins
          FROM games g WHERE g.finished_at+interval '48 hours'<=clock_timestamp()
            AND EXISTS(
              WITH counts AS (
                SELECT b.player_id,count(*) AS votes FROM club.matchday_ballots b
                WHERE b.match_id=g.match_id AND g.attendance_ids ? b.player_id::text GROUP BY b.player_id
              )
              SELECT 1 FROM counts x WHERE x.player_id=g.player_id AND x.votes=(SELECT max(votes) FROM counts)
            )
          GROUP BY g.owner,g.player_id
        ), training AS (
          SELECT o.owner,o.player_id,c.id AS event_id,c.staff_day AS day,'training'::text AS activity
          FROM own o JOIN club.calendar_items c ON c.organization_id=o.owner AND c.kind='training'
          LEFT JOIN club.academy_training_attendance a ON a.organization_id=o.owner
            AND a.kind=c.kind AND a.event_id=c.id AND a.player_id=o.player_id
          LEFT JOIN club.calendar_responses h ON h.organization_id=o.owner AND h.kind=c.kind
            AND h.event_id=c.id AND h.player_id=o.player_id AND h.collection='attendance'
          WHERE o.owner='lefteria_fc_academy' AND c.staff_day>=v_from AND c.staff_end_day<v_today
            AND NOT c.is_cancelled AND NOT c.is_archived AND c.member_projection_json IS NOT NULL
            AND lower(coalesce(c.status,'')) NOT IN ('cancelled','canceled','postponed')
            AND coalesce(a.status,h.status)='present'
          GROUP BY o.owner,o.player_id,c.id,c.staff_day
        ), evidence AS (
          SELECT * FROM training UNION ALL
          SELECT owner,player_id,match_id,day,'match'::text FROM games WHERE day>=v_from
        ), buckets AS (
          SELECT e.owner,e.player_id,e.activity,b.period,b.start_day,count(*)::integer AS attended
          FROM evidence e CROSS JOIN LATERAL (
            SELECT 'week'::text AS period,date_trunc('week',e.day)::date AS start_day WHERE e.activity='training'
            UNION ALL SELECT 'month',date_trunc('month',e.day)::date
            UNION ALL SELECT 'season',(date_trunc('year',e.day-interval '8 months')+interval '8 months')::date
            WHERE e.owner='lefteria_fc_academy' AND extract(month FROM e.day) NOT IN (7,8)
          ) b
          WHERE b.start_day>=v_from
          GROUP BY e.owner,e.player_id,e.activity,b.period,b.start_day
        ), best AS (
          SELECT owner,player_id,activity,period,max(attended) AS progress FROM buckets
          GROUP BY owner,player_id,activity,period
        ), catalog AS (
          SELECT o.owner,o.player_id,p.name AS player_name,r.code,r.target,
            CASE WHEN r.code='mvp' THEN coalesce(m.wins,0)
              WHEN r.metric='goals' THEN coalesce(s.goals,0)
              WHEN r.metric='assists' THEN coalesce(s.assists,0)
              ELSE coalesce(a.progress,0) END AS progress,
            CASE WHEN s.match_id IS NOT NULL AND r.metric IN ('goals','assists') THEN
              jsonb_build_object('match_id',s.match_id,'match_date',s.day,'title',s.title,'statistics',s.stat)
              ELSE NULL END AS match_evidence
          FROM own o JOIN club.players p ON p.id=o.player_id AND p.organization_id=o.owner
          CROSS JOIN (VALUES
            ('mvp',1,'mvp',NULL::text,NULL::text),
            ('first_goal',1,'goals',NULL,NULL),('brace',2,'goals',NULL,NULL),
            ('hat_trick',3,'goals',NULL,NULL),('four_goals',4,'goals',NULL,NULL),
            ('first_assist',1,'assists',NULL,NULL),('playmaker',3,'assists',NULL,NULL),
            ('training_week',2,'attendance','training','week'),
            ('training_month',8,'attendance','training','month'),
            ('training_season',40,'attendance','training','season'),
            ('match_month',3,'attendance','match','month'),
            ('match_season',10,'attendance','match','season')
          ) r(code,target,metric,activity,period)
          LEFT JOIN mvp m ON m.owner=o.owner AND m.player_id=o.player_id
          LEFT JOIN best a ON a.owner=o.owner AND a.player_id=o.player_id AND a.activity=r.activity AND a.period=r.period
          LEFT JOIN LATERAL (
            SELECT s.* FROM scoring s WHERE s.owner=o.owner AND s.player_id=o.player_id AND r.metric IN ('goals','assists')
            ORDER BY CASE WHEN r.metric='goals' THEN s.goals ELSE s.assists END DESC,s.day DESC,s.match_id COLLATE "C" LIMIT 1
          ) s ON true
          WHERE o.owner='lefteria_fc_academy' OR (r.activity IS DISTINCT FROM 'training' AND r.period IS DISTINCT FROM 'season')
        ), bounded AS (
          SELECT * FROM catalog ORDER BY owner,player_id,code LIMIT 1001
        )
        SELECT coalesce(jsonb_agg(jsonb_build_object('organization_id',b.owner,'player_id',b.player_id,
          'player_name',b.player_name,'code',b.code,'target',b.target,'progress',b.progress,
          'earned',b.progress>=b.target,'match_evidence',b.match_evidence)
          ORDER BY b.owner,b.player_id,b.code),'[]'::jsonb),count(*)::integer INTO v_items,v_count FROM bounded b;
        IF v_count>1000 THEN RAISE EXCEPTION 'collection_limit' USING ERRCODE='54000'; END IF;
        IF _expires<=clock_timestamp() THEN RAISE EXCEPTION 'collection_denied' USING ERRCODE='42501'; END IF;
        RETURN v_items;
      END $collection$;
      REVOKE ALL ON FUNCTION club.read_player_achievement_collection(uuid,text,text,timestamptz) FROM PUBLIC;

      DO $patch$
      DECLARE definition text;anchor constant text:=$old$'attendance_achievements',CASE WHEN _offset=0 THEN club.read_player_attendance_achievements(_actor,_phone,_role,_expires) ELSE '[]'::jsonb END);$old$;
      BEGIN
        SELECT pg_get_functiondef('club.read_mobile_matchday_awards(uuid,text,text,timestamptz,integer)'::regprocedure) INTO definition;
        IF strpos(definition,anchor)=0 OR length(definition)-length(replace(definition,anchor,''))<>length(anchor)
          THEN RAISE EXCEPTION 'achievement_collection_anchor_missing'; END IF;
        EXECUTE replace(definition,anchor,$new$'attendance_achievements',CASE WHEN _offset=0 THEN club.read_player_attendance_achievements(_actor,_phone,_role,_expires) ELSE '[]'::jsonb END,
          'collection',CASE WHEN _offset=0 THEN club.read_player_achievement_collection(_actor,_phone,_role,_expires) ELSE '[]'::jsonb END);$new$);
      END $patch$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Preserve verified achievement read contracts using forward recovery.");
}
