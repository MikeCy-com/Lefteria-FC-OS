using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261207162000_MobileCoachTrainingAttendance")]
public sealed class MobileCoachTrainingAttendance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION club.read_mobile_coach_training_attendance(
        _sid uuid, _generation bigint, _identity uuid, _phone text, _role text,
        _expires timestamptz, _month date
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $attendance$
      DECLARE
        v_owner CONSTANT text := 'lefteria_fc_academy';
        v_today date := (statement_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        v_has_groups boolean;
        v_result jsonb;
      BEGIN
        IF _role IS DISTINCT FROM 'coach' THEN
          RAISE EXCEPTION 'coach_attendance_denied' USING ERRCODE='42501';
        END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _month IS NULL OR NOT isfinite(_month) OR extract(day FROM _month)<>1
          OR _month>v_today THEN
          RAISE EXCEPTION 'coach_attendance_invalid_month' USING ERRCODE='22023';
        END IF;
        IF NOT EXISTS (SELECT 1 FROM club.calendar_import_state WHERE id='initial' AND is_complete)
          OR NOT EXISTS (SELECT 1 FROM migration.staff_relationship_import_state WHERE id='initial') THEN
          RAISE EXCEPTION 'coach_attendance_source_unavailable' USING ERRCODE='55000';
        END IF;

        -- Evaluate the mobile group grant, active territory, current roster and marks in one snapshot.
        WITH assigned AS MATERIALIZED (
          SELECT a.group_id
          FROM jsonb_array_elements(club.read_mobile_chat_groups(_identity,_phone,_role,_expires)->'groups') room
          JOIN club.academy_group_location_assignments a ON a.group_id=room->>'id' AND a.organization_id=v_owner
          JOIN club.football_operational_scopes s ON s.id=a.scope_id AND s.organization_id=a.organization_id
            AND s.academy_city_id=a.city_id
          JOIN club.football_cities city ON city.id=a.city_id AND city.is_active
          JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=city.id AND l.is_active
          WHERE room->>'organization_id'=v_owner AND room->>'kind'='academy_group'
        ), sessions AS MATERIALIZED (
          SELECT c.id
          FROM club.calendar_items c
          WHERE c.organization_id=v_owner AND c.kind='training' AND NOT c.is_archived AND NOT c.is_cancelled
            AND lower(coalesce(c.status,'')) NOT IN ('cancelled','canceled','postponed')
            AND c.staff_day>=_month AND c.staff_day<_month+interval '1 month' AND c.staff_end_day<=v_today
            AND (c.staff_day<v_today OR coalesce(c.staff_projection_json->>'local_time','')<=
              to_char(statement_timestamp() AT TIME ZONE 'Asia/Nicosia','HH24:MI:SS'))
            AND EXISTS (SELECT 1 FROM club.calendar_item_scopes s WHERE s.organization_id=v_owner
              AND s.kind='training' AND s.event_id=c.id)
            AND NOT EXISTS (SELECT 1 FROM club.calendar_item_scopes s WHERE s.organization_id=v_owner
              AND s.kind='training' AND s.event_id=c.id AND (s.scope_kind<>'group'
                OR NOT EXISTS (SELECT 1 FROM assigned a WHERE a.group_id=s.academy_group_id)))
        ), marks AS (
          SELECT m.event_id,m.player_id,m.status FROM sessions e JOIN club.academy_training_attendance m
            ON m.organization_id=v_owner AND m.kind='training' AND m.event_id=e.id
          UNION ALL
          SELECT h.event_id,h.player_id,h.status FROM sessions e JOIN club.calendar_responses h
            ON h.organization_id=v_owner AND h.kind='training' AND h.event_id=e.id AND h.collection='attendance'
          WHERE NOT EXISTS (SELECT 1 FROM club.academy_training_attendance m WHERE m.organization_id=v_owner
            AND m.kind='training' AND m.event_id=h.event_id AND m.player_id=h.player_id)
        ), eligible_marks AS (
          SELECT m.event_id,m.status FROM marks m JOIN club.players p
            ON p.organization_id=v_owner AND p.id=m.player_id AND p.team_type='Academy'
              AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
          WHERE EXISTS (SELECT 1 FROM club.calendar_item_scopes s WHERE s.organization_id=v_owner
            AND s.kind='training' AND s.event_id=m.event_id AND s.scope_kind='group'
            AND (p.primary_academy_group_id=s.academy_group_id OR EXISTS (
              SELECT 1 FROM club.player_academy_groups g WHERE g.organization_id=v_owner
                AND g.player_id=p.id AND g.academy_group_id=s.academy_group_id)))
        )
        SELECT EXISTS (SELECT 1 FROM assigned), jsonb_build_object(
          'month',to_char(_month,'YYYY-MM'),'organization_id',v_owner,
          'present',count(*) FILTER (WHERE status='present'),'absent',count(*) FILTER (WHERE status='absent'),
          'sessions_with_marks',count(DISTINCT event_id))
          INTO v_has_groups,v_result FROM eligible_marks;
        IF NOT v_has_groups THEN
          RAISE EXCEPTION 'coach_attendance_denied' USING ERRCODE='42501';
        END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        RETURN v_result;
      END $attendance$;
      REVOKE ALL ON FUNCTION club.read_mobile_coach_training_attendance(uuid,bigint,uuid,text,text,timestamptz,date) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION club.read_mobile_coach_training_attendance(uuid,bigint,uuid,text,text,timestamptz,date);
      """);
}
