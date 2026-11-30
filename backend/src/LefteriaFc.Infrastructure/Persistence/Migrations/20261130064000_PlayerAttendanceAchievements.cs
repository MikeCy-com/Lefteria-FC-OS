using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Verified participation milestones, not inferred perfect attendance.
/// Uses only actual attendance, never RSVP. Awards are reproducible from the
/// current corrected records and scoped to the signed-in player/guardian.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130064000_PlayerAttendanceAchievements")]
public sealed class PlayerAttendanceAchievements : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION club.read_player_attendance_achievements(_actor uuid,_phone text,_role text,
        _expires timestamptz)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $achievements$
      DECLARE v_today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        v_from date;v_items jsonb;v_count integer;
      BEGIN
        -- Only called by the authenticated personal trophy reader. Repeat
        -- identity/role/expiry checks to guard accidental future reuse.
        IF _actor IS NULL OR _role IS NULL OR _role NOT IN ('player','parent')
          OR _expires IS NULL OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'attendance_awards_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM identity.mobile_identities i WHERE i.id=_actor AND i.normalized_phone=_phone
          AND i.role=_role AND i.is_active FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'attendance_awards_denied' USING ERRCODE='42501'; END IF;
        -- Two academic seasons, September through June, plus weekly/monthly
        -- badges in that history. Never imply 100% attendance from a count.
        v_from:=(date_trunc('year',v_today-interval '8 months')+interval '8 months'-interval '1 year')::date;
        WITH own AS MATERIALIZED (
          SELECT 'lefteria_fc_academy'::text AS owner,player_id
            FROM club.matchday_member_players(_actor,_phone,_role,_expires,'lefteria_fc_academy')
          UNION ALL
          SELECT 'lefteria_fc'::text,player_id
            FROM club.matchday_member_players(_actor,_phone,_role,_expires,'lefteria_fc')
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
        ), games AS (
          SELECT o.owner,o.player_id,c.id AS event_id,c.staff_day AS day,'match'::text AS activity
          FROM own o JOIN club.match_workspaces w ON w.organization_id=o.owner AND w.attendance_ids ? o.player_id
          JOIN club.calendar_items c ON c.kind=w.kind AND c.id=w.match_id AND c.organization_id=o.owner
          WHERE c.staff_day>=v_from AND c.staff_day<=v_today
            AND NOT c.is_cancelled AND NOT c.is_archived AND c.member_projection_json IS NOT NULL
            AND lower(c.status) IN ('completed','finished','ft','final') AND w.timing_frozen
            AND (SELECT count(*) FROM club.calendar_item_scopes s WHERE s.kind=c.kind AND s.event_id=c.id)=1
            AND EXISTS(SELECT 1 FROM club.calendar_item_scopes s WHERE s.kind=c.kind AND s.event_id=c.id
              AND s.organization_id=w.organization_id AND s.record_id=w.host_id
              AND s.scope_kind=CASE WHEN w.organization_id='lefteria_fc' THEN 'team' ELSE 'group' END)
        ), evidence AS (
          SELECT * FROM training UNION ALL SELECT * FROM games
        ), buckets AS (
          SELECT e.*,b.period,b.start_day,b.end_day,b.threshold
          FROM evidence e CROSS JOIN LATERAL (
            SELECT 'week'::text AS period,date_trunc('week',e.day)::date AS start_day,
              date_trunc('week',e.day)::date+6 AS end_day,2 AS threshold WHERE e.activity='training'
            UNION ALL
            SELECT 'month',date_trunc('month',e.day)::date,
              (date_trunc('month',e.day)+interval '1 month'-interval '1 day')::date,
              CASE WHEN e.activity='training' THEN 8 ELSE 3 END
            UNION ALL
            SELECT 'season',(date_trunc('year',e.day-interval '8 months')+interval '8 months')::date,
              (date_trunc('year',e.day-interval '8 months')+interval '18 months'-interval '1 day')::date,
              CASE WHEN e.activity='training' THEN 40 ELSE 10 END
            WHERE e.owner='lefteria_fc_academy' AND extract(month FROM e.day) NOT IN (7,8)
          ) b
        ), grouped AS (
          SELECT owner,player_id,activity,period,start_day,end_day,threshold,count(*)::integer AS attended
          FROM buckets WHERE start_day>=v_from GROUP BY owner,player_id,activity,period,start_day,end_day,threshold
        ), earned AS (
          SELECT g.*,p.name AS player_name FROM grouped g JOIN club.players p
            ON p.id=g.player_id AND p.organization_id=g.owner
          WHERE g.attended>=g.threshold
          ORDER BY g.start_day DESC,g.owner,g.player_id,g.activity,g.period LIMIT 1001
        )
        SELECT coalesce(jsonb_agg(jsonb_build_object(
          'organization_id',e.owner,'player_id',e.player_id,'player_name',e.player_name,
          'activity',e.activity,'period',e.period,'start_date',e.start_day,'end_date',e.end_day,
          'attended',e.attended,'threshold',e.threshold,'period_closed',e.end_day<v_today)
          ORDER BY e.start_day DESC,e.owner,e.player_id,e.activity,e.period),'[]'::jsonb),count(*)::integer
        INTO v_items,v_count FROM earned e;
        IF v_count>1000 THEN RAISE EXCEPTION 'attendance_awards_limit' USING ERRCODE='54000'; END IF;
        IF _expires<=clock_timestamp() THEN RAISE EXCEPTION 'attendance_awards_denied' USING ERRCODE='42501'; END IF;
        RETURN v_items;
      END $achievements$;
      REVOKE ALL ON FUNCTION club.read_player_attendance_achievements(uuid,text,text,timestamptz) FROM PUBLIC;

      -- Extend the existing private trophy response without an additional
      -- externally callable route. Only the initial page carries milestones.
      DO $patch$
      DECLARE definition text;anchor constant text:=$old$RETURN jsonb_build_object('offset',_offset,'has_more',v_count>50,'items',v_items-50);$old$;
      BEGIN
        SELECT pg_get_functiondef('club.read_mobile_matchday_awards(uuid,text,text,timestamptz,integer)'::regprocedure) INTO definition;
        IF strpos(definition,anchor)=0 OR length(definition)-length(replace(definition,anchor,''))<>length(anchor)
          THEN RAISE EXCEPTION 'attendance_award_reader_anchor_missing'; END IF;
        EXECUTE replace(definition,anchor,$new$RETURN jsonb_build_object('offset',_offset,'has_more',v_count>50,'items',v_items-50,
          'attendance_achievements',CASE WHEN _offset=0 THEN club.read_player_attendance_achievements(_actor,_phone,_role,_expires) ELSE '[]'::jsonb END);$new$);
      END $patch$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Preserve verified achievement read contracts using forward recovery.");
}
