using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Read-only, exact-player history of recorded Academy training evidence.
/// No reconstructed eligibility, membership changes, or additional attendance store.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261210100000_Player360RecordedAttendanceHistory")]
public sealed class Player360RecordedAttendanceHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION club.read_admin_academy_player_attendance_history(
        _digest text,_owner text,_player text,_from date,_to date
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $history$
      DECLARE
        v_actor uuid;
        v_today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        v_rows jsonb;v_count integer;
      BEGIN
        IF _owner IS DISTINCT FROM 'lefteria_fc_academy'
          OR _digest IS NULL OR _digest !~ '^[a-f0-9]{64}$'
          OR _player IS NULL OR length(_player) NOT BETWEEN 1 AND 128
          OR _player ~ '[[:cntrl:]]'
          OR _from IS NULL OR _to IS NULL
          OR NOT isfinite(_from) OR NOT isfinite(_to)
          OR _from<DATE '1900-01-01' OR _to>DATE '9999-12-31'
          OR _from>_to OR _to-_from>365
        THEN RAISE EXCEPTION 'attendance_history_invalid_scope' USING ERRCODE='22023'; END IF;

        -- The canonical private profile authority locks and validates the
        -- exact active Academy player and current account/organization grant.
        SELECT a.actor_id INTO STRICT v_actor
          FROM club.authorize_academy_private_profile(_digest,_player,false) a;
        PERFORM 1 FROM identity.admin_accounts
          WHERE id=v_actor AND role='super_admin' AND is_active FOR SHARE;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'attendance_history_denied' USING ERRCODE='42501'; END IF;
        IF NOT EXISTS(SELECT 1 FROM club.calendar_import_state
          WHERE id='initial' AND is_complete)
        THEN RAISE EXCEPTION 'attendance_history_not_ready' USING ERRCODE='55000'; END IF;

        -- Exact owner/event/player keys; the current corrected actual mark
        -- outranks its imported source. RSVP is a separate field, not presence.
        -- Current membership cannot establish historical expected attendance.
        WITH records AS MATERIALIZED (
          SELECT c.id AS event_id,c.staff_day AS day,c.staff_end_day AS end_day,
            left(coalesce(nullif(c.staff_projection_json->>'title',''),'Προπόνηση'),250) AS title,
            CASE WHEN m.status IN ('present','absent') THEN m.status
              WHEN h.status IN ('present','absent') THEN h.status END AS attendance,
            CASE WHEN m.status IN ('present','absent') THEN 'os_manager'
              WHEN h.status IN ('present','absent') THEN 'legacy_import'
              ELSE 'not_recorded' END AS attendance_source,
            CASE WHEN r.status IN ('going','not_going','maybe','no_response') THEN r.status END AS rsvp
          FROM club.calendar_items c
          LEFT JOIN club.academy_training_attendance m ON m.organization_id=c.organization_id
            AND m.kind=c.kind AND m.event_id=c.id AND m.player_id=_player
          LEFT JOIN club.calendar_responses h ON h.organization_id=c.organization_id
            AND h.kind=c.kind AND h.event_id=c.id AND h.player_id=_player
            AND h.collection='attendance'
          LEFT JOIN LATERAL (
            SELECT x.status FROM club.calendar_responses x
              WHERE x.organization_id=c.organization_id AND x.kind=c.kind
                AND x.event_id=c.id AND x.player_id=_player
                AND x.collection IN ('availability','event_attendance')
              ORDER BY CASE WHEN x.collection='availability' THEN 0 ELSE 1 END
              LIMIT 1
          ) r ON true
          WHERE c.organization_id=_owner AND c.kind='training'
            AND c.staff_day BETWEEN _from AND _to AND c.staff_end_day<=v_today
            AND NOT c.is_cancelled AND NOT c.is_archived
            AND lower(coalesce(c.status,'')) NOT IN ('cancelled','canceled','postponed')
        ), evidence AS MATERIALIZED (
          -- With date-only calendar evidence, today's RSVP alone cannot
          -- establish that a session has already occurred. Actual marks remain
          -- visible on the same day; past RSVP remains explicitly unconfirmed.
          SELECT * FROM records WHERE attendance IS NOT NULL
            OR (rsvp IS NOT NULL AND end_day<v_today)
        ), bounded AS (
          SELECT * FROM evidence
            WHERE club.admin_training_event_scope_allowed(v_actor,_owner,event_id)
            ORDER BY day DESC,event_id COLLATE "C" LIMIT 501
        )
        SELECT coalesce(jsonb_agg(jsonb_build_object(
          'event_id',b.event_id,'day',b.day,'title',b.title,
          'attendance',b.attendance,'attendance_source',b.attendance_source,'rsvp',b.rsvp)
          ORDER BY b.day DESC,b.event_id COLLATE "C"),'[]'::jsonb),count(*)::integer
        INTO v_rows,v_count FROM bounded b;
        IF v_count>500 THEN
          RAISE EXCEPTION 'attendance_history_too_large' USING ERRCODE='54000'; END IF;
        RETURN jsonb_build_object('organization_id',_owner,'player_id',_player,
          'from',_from,'to',_to,'rows',v_rows);
      END $history$;
      REVOKE ALL ON FUNCTION club.read_admin_academy_player_attendance_history(text,text,text,date,date) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION club.read_admin_academy_player_attendance_history(text,text,text,date,date);
      """);
}
