using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Staff calendar summaries only. No raw calendar SELECT for Web Admin.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261225120000_AdminDashboardCalendar")]
public sealed class AdminDashboardCalendar : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE FUNCTION club.read_admin_calendar_month(_digest text,_owner text,_month date)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $calendar$
        DECLARE
          v_role text; v_actor uuid; v_staff text;
          v_assigned text[] := ARRAY[]::text[];
          v_events jsonb;
        BEGIN
          IF _owner IS NULL OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
             OR _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
             OR _month IS NULL OR _month NOT BETWEEN DATE '2000-01-01' AND DATE '2100-12-01'
             OR extract(day FROM _month)<>1 THEN
            RAISE EXCEPTION 'invalid_calendar_scope' USING ERRCODE='22023';
          END IF;

          PERFORM identity.lock_admin_club_authority(_digest,_owner);
          SELECT a.id,a.role INTO v_actor,v_role
            FROM identity.admin_sessions s
            JOIN identity.admin_accounts a ON a.id=s.admin_account_id
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_owner
            WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
              AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL;
          IF NOT FOUND OR v_role NOT IN ('super_admin','manager','coach') THEN
            RAISE EXCEPTION 'calendar_scope_denied' USING ERRCODE='42501';
          END IF;
          IF NOT EXISTS(SELECT 1 FROM club.calendar_import_state WHERE id='initial' AND is_complete)
            OR NOT EXISTS(SELECT 1 FROM club.roster_import_state WHERE id='initial') THEN
            RAISE EXCEPTION 'calendar_not_ready' USING ERRCODE='55000';
          END IF;

          IF v_role='coach' THEN
            IF _owner='lefteria_fc_academy' THEN
              -- Reuse the locked coach selector, including its active city/site checks.
              BEGIN
                SELECT ARRAY(SELECT item->>'id' FROM jsonb_array_elements(
                  club.read_admin_coach_training_groups(_digest)->'groups') item) INTO v_assigned;
              EXCEPTION WHEN insufficient_privilege THEN
                RAISE EXCEPTION 'calendar_scope_denied' USING ERRCODE='42501';
              END;
            ELSE
              SELECT st.id INTO v_staff FROM identity.admin_staff_links link
                JOIN club.staff st ON st.id=link.staff_id
                WHERE link.admin_account_id=v_actor AND st.is_active AND NOT st.is_archived
                  AND st.job_role IN ('Head Coach','Assistant Coach','Goalkeeper Coach','Fitness Coach','Youth Coach')
                FOR SHARE OF link,st;
              IF NOT FOUND THEN RAISE EXCEPTION 'calendar_scope_denied' USING ERRCODE='42501'; END IF;
              SELECT ARRAY(SELECT t.team_id FROM club.staff_teams t
                JOIN club.football_operational_scopes scope
                  ON scope.team_id=t.team_id AND scope.organization_id=t.organization_id
                WHERE t.staff_id=v_staff AND t.organization_id=_owner
                ORDER BY t.team_id FOR SHARE OF t,scope) INTO v_assigned;
            END IF;
          END IF;

          -- Compute authority once per host. A single foreign host invalidates
          -- the entire shared event. Only an owner-wide super admin may see
          -- items with no host. Guests and attendee identities are never read.
          WITH hosts AS MATERIALIZED (
            SELECT 'team' AS kind,t.id,t.name FROM club.teams t
              WHERE (_owner='lefteria_fc' OR v_role='super_admin') AND t.organization_id=_owner
            UNION ALL
            SELECT 'group',g.id,g.name FROM club.academy_groups g
              WHERE _owner='lefteria_fc_academy' AND g.organization_id=_owner
          ), allowed AS MATERIALIZED (
            SELECT h.* FROM hosts h WHERE CASE v_role
              WHEN 'super_admin' THEN true
              WHEN 'coach' THEN h.id=ANY(v_assigned)
              WHEN 'manager' THEN club.admin_app_notice_group_allowed(v_actor,_owner,h.id)
              ELSE false END
          ), visible AS (
            SELECT c.id,c.kind,c.staff_day,c.staff_end_day,c.is_cancelled,
              c.staff_projection_json AS projection,links.groups
            FROM club.calendar_items c
            CROSS JOIN LATERAL (
              SELECT count(*) AS hosts,count(h.id) AS accepted,
                jsonb_agg(jsonb_build_object('id',h.id,'name',h.name) ORDER BY h.id) AS groups
              FROM club.calendar_item_scopes s
              LEFT JOIN allowed h ON h.id=s.record_id AND h.kind=s.scope_kind
              WHERE s.organization_id=c.organization_id AND s.kind=c.kind AND s.event_id=c.id
            ) links
            WHERE c.organization_id=_owner AND NOT c.is_archived
              -- No generic events:read capability exists for web coaches.
              AND (v_role<>'coach' OR c.kind IN ('training','match'))
              AND c.staff_day<(_month+interval '1 month')::date AND c.staff_end_day>=_month
              AND links.hosts=links.accepted AND (v_role='super_admin' OR links.hosts>0)
            ORDER BY c.staff_day,c.kind,c.id LIMIT 1001
          )
          SELECT coalesce(jsonb_agg(jsonb_build_object(
            'id',v.id,'kind',v.kind,'day',v.staff_day,'end_day',v.staff_end_day,
            'time',CASE WHEN v.projection->>'local_time' ~ '^([01][0-9]|2[0-3]):[0-5][0-9]'
              THEN left(v.projection->>'local_time',5) END,
            'title',left(regexp_replace(v.projection->>'title','[[:cntrl:]]',' ','g'),250),
            'location',nullif(left(btrim(regexp_replace(v.projection->>'location','[[:cntrl:]]',' ','g')),250),''),
            'is_cancelled',v.is_cancelled,'groups',coalesce(v.groups,'[]'::jsonb)
          ) ORDER BY v.staff_day,v.kind,v.id),'[]'::jsonb) INTO v_events FROM visible v;
          IF jsonb_array_length(v_events)>1000 THEN
            RAISE EXCEPTION 'calendar_month_too_large' USING ERRCODE='54000';
          END IF;
          RETURN jsonb_build_object('organization_id',_owner,'month',to_char(_month,'YYYY-MM'),'events',v_events);
        END $calendar$;
        REVOKE ALL ON FUNCTION club.read_admin_calendar_month(text,text,date) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP FUNCTION club.read_admin_calendar_month(text,text,date);
        """);
}
