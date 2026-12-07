using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261207213000_WebCoachFamilyReports")]
public sealed class WebCoachFamilyReports : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      ALTER TABLE club.family_coach_reports
        ALTER COLUMN coach_identity_id DROP NOT NULL,
        ADD COLUMN coach_admin_id uuid REFERENCES identity.admin_accounts(id),
        ADD CONSTRAINT ck_family_report_single_author CHECK (num_nonnulls(coach_identity_id,coach_admin_id)=1),
        ADD CONSTRAINT uq_family_report_admin_request UNIQUE (coach_admin_id,request_id);

      CREATE FUNCTION academy_private.family_report_web_coach(_digest text,_owner text)
      RETURNS TABLE(actor_id uuid,session_id uuid,staff_id text)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $coach$
      BEGIN
        IF _owner IS NULL OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy') OR _digest IS NULL OR _digest !~ '^[a-f0-9]{64}$'
          THEN RAISE EXCEPTION 'family_report_invalid' USING ERRCODE='22023'; END IF;
        BEGIN
          PERFORM identity.lock_admin_club_authority(_digest,_owner);
        EXCEPTION WHEN raise_exception THEN RAISE EXCEPTION 'family_report_denied' USING ERRCODE='42501'; END;
        SELECT a.id,s.id,coach.id INTO STRICT actor_id,session_id,staff_id
          FROM identity.admin_sessions s JOIN identity.admin_accounts a ON a.id=s.admin_account_id
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_owner
          JOIN identity.admin_staff_links link ON link.admin_account_id=a.id
          JOIN club.staff coach ON coach.id=link.staff_id AND coach.is_active AND NOT coach.is_archived
            AND coach.job_role IN ('Head Coach','Assistant Coach','Goalkeeper Coach','Fitness Coach','Youth Coach')
          WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
            AND a.role='coach' AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
          FOR SHARE OF s,a,g,link,coach;
        RETURN NEXT;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN RAISE EXCEPTION 'family_report_denied' USING ERRCODE='42501';
      END $coach$;

      CREATE FUNCTION academy_private.family_report_web_players(_staff text,_owner text)
      RETURNS TABLE(id text,name text) LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $players$
        WITH assigned_groups AS MATERIALIZED (
          SELECT a.group_id FROM club.academy_group_location_assignments a
          JOIN club.football_operational_scopes f ON f.id=a.scope_id AND f.organization_id=a.organization_id AND f.academy_city_id=a.city_id
          JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=a.city_id AND l.is_active
          JOIN club.football_cities c ON c.id=a.city_id AND c.is_active
          WHERE a.organization_id=_owner AND (EXISTS(SELECT 1 FROM club.staff_academy_groups g WHERE g.staff_id=_staff
            AND g.organization_id=a.organization_id AND g.academy_group_id=a.group_id AND (g.from_admin OR g.from_plural OR g.from_singular))
            OR EXISTS(SELECT 1 FROM club.academy_group_coaches g WHERE g.staff_id=_staff AND g.organization_id=a.organization_id AND g.academy_group_id=a.group_id))
        )
        SELECT p.id::text,p.name::text FROM club.players p WHERE p.organization_id=_owner AND p.is_active AND NOT p.is_archived
          AND NOT p.is_transferred AND (
            (_owner='lefteria_fc' AND p.team_type='First Team' AND EXISTS(SELECT 1 FROM club.staff_teams t WHERE t.staff_id=_staff
              AND t.organization_id=p.organization_id AND t.team_id=p.team_id AND (t.from_admin OR t.from_plural OR t.from_singular)))
            OR (_owner='lefteria_fc_academy' AND p.team_type='Academy' AND EXISTS(SELECT 1 FROM assigned_groups g
              WHERE g.group_id=p.primary_academy_group_id OR EXISTS(SELECT 1 FROM club.player_academy_groups m
                WHERE m.organization_id=p.organization_id AND m.player_id=p.id AND m.academy_group_id=g.group_id))))
      $players$;

      CREATE FUNCTION academy_private.read_web_family_report_players(_digest text,_owner text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $list$
      DECLARE coach record; result jsonb;
      BEGIN
        SELECT * INTO STRICT coach FROM academy_private.family_report_web_coach(_digest,_owner);
        SELECT jsonb_build_object('organization_id',_owner,'players',coalesce(jsonb_agg(to_jsonb(p)
          ORDER BY p.name COLLATE "C",p.id COLLATE "C"),'[]'::jsonb)) INTO result
          FROM academy_private.family_report_web_players(coach.staff_id,_owner) p;
        RETURN result;
      END $list$;

      CREATE FUNCTION academy_private.publish_web_family_coach_report(_digest text,_owner text,_player text,_request uuid,_text text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $publish$
      DECLARE coach record; report club.family_coach_reports%ROWTYPE;
      BEGIN
        IF _player IS NULL OR length(_player) NOT BETWEEN 1 AND 128 OR _request IS NULL OR _request='00000000-0000-0000-0000-000000000000'
          OR _text IS NULL OR length(_text) NOT BETWEEN 1 AND 1600 OR _text !~ '[^[:space:]]'
          THEN RAISE EXCEPTION 'family_report_invalid' USING ERRCODE='22023'; END IF;
        SELECT * INTO STRICT coach FROM academy_private.family_report_web_coach(_digest,_owner);
        PERFORM p.id FROM club.players p WHERE p.organization_id=_owner AND p.id=_player AND EXISTS(
          SELECT 1 FROM academy_private.family_report_web_players(coach.staff_id,_owner) permitted WHERE permitted.id=p.id)
          FOR SHARE OF p;
        IF NOT FOUND THEN RAISE EXCEPTION 'family_report_denied' USING ERRCODE='42501'; END IF;
        INSERT INTO club.family_coach_reports(request_id,coach_admin_id,organization_id,player_id,report_text)
          VALUES (_request,coach.actor_id,_owner,_player,_text) ON CONFLICT(coach_admin_id,request_id) DO NOTHING;
        IF FOUND THEN
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,organization_id,reason_code)
            VALUES(gen_random_uuid(),'admin',clock_timestamp(),coach.actor_id,coach.session_id,'admin.family_report.published',
              'succeeded',_owner,'coach_shared_with_guardians');
        END IF;
        SELECT * INTO STRICT report FROM club.family_coach_reports r WHERE r.coach_admin_id=coach.actor_id AND r.request_id=_request FOR SHARE;
        IF report.organization_id<>_owner OR report.player_id<>_player OR report.report_text<>_text
          THEN RAISE EXCEPTION 'family_report_conflict' USING ERRCODE='40001'; END IF;
        IF NOT EXISTS(SELECT 1 FROM academy_private.family_report_web_players(coach.staff_id,_owner) p WHERE p.id=_player)
          THEN RAISE EXCEPTION 'family_report_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('id',report.id,'player_id',report.player_id,'organization_id',report.organization_id);
      END $publish$;
      REVOKE ALL ON FUNCTION academy_private.family_report_web_coach(text,text),academy_private.family_report_web_players(text,text),
        academy_private.read_web_family_report_players(text,text),academy_private.publish_web_family_coach_report(text,text,text,uuid,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM club.family_coach_reports WHERE coach_admin_id IS NOT NULL)
          THEN RAISE EXCEPTION 'Preserve published family reports using forward recovery'; END IF;
      END $guard$;
      DROP FUNCTION academy_private.publish_web_family_coach_report(text,text,text,uuid,text),academy_private.read_web_family_report_players(text,text);
      DROP FUNCTION academy_private.family_report_web_players(text,text),academy_private.family_report_web_coach(text,text);
      ALTER TABLE club.family_coach_reports DROP CONSTRAINT ck_family_report_single_author,
        DROP COLUMN coach_admin_id,ALTER COLUMN coach_identity_id SET NOT NULL;
      """);
}
