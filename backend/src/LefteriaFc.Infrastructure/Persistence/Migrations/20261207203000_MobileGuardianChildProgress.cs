using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261207203000_MobileGuardianChildProgress")]
public sealed class MobileGuardianChildProgress : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.family_coach_reports (
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
        request_id uuid NOT NULL,
        coach_identity_id uuid NOT NULL REFERENCES identity.mobile_identities(id),
        organization_id varchar(32) NOT NULL, player_id varchar(128) COLLATE "C" NOT NULL,
        report_text text NOT NULL CHECK (length(report_text) BETWEEN 1 AND 1600 AND report_text ~ '[^[:space:]]'),
        published_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        UNIQUE(coach_identity_id,request_id),
        FOREIGN KEY(organization_id,player_id) REFERENCES club.players(organization_id,id)
      );
      CREATE INDEX ix_family_coach_reports_child ON club.family_coach_reports(organization_id,player_id,published_at DESC,id);
      ALTER TABLE club.family_coach_reports ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.family_coach_reports FROM PUBLIC;

      -- This is a separately written family report. Player-only feedback and private evaluations are never copied.
      CREATE FUNCTION club.publish_mobile_family_coach_report(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _owner text,_player text,_request uuid,_text text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $publish$
      DECLARE v_staff text;v_report club.family_coach_reports%ROWTYPE;
      BEGIN
        IF _role IS DISTINCT FROM 'coach' THEN RAISE EXCEPTION 'family_report_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _owner IS NULL OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy') OR _player IS NULL
          OR length(_player) NOT BETWEEN 1 AND 128 OR _request IS NULL OR _request='00000000-0000-0000-0000-000000000000'
          OR _text IS NULL OR length(_text) NOT BETWEEN 1 AND 1600 OR _text !~ '[^[:space:]]'
        THEN RAISE EXCEPTION 'family_report_invalid' USING ERRCODE='22023'; END IF;
        SELECT s.id INTO STRICT v_staff FROM identity.mobile_record_links l
        JOIN identity.canonical_contact_bindings b ON b.collection=l.collection AND b.kind=l.kind
          AND b.source_id=l.record_id AND b.normalized_phone=l.normalized_phone
        JOIN club.staff s ON s.id=l.record_id AND s.is_active AND NOT s.is_archived
        WHERE l.identity_id=_identity AND l.normalized_phone=_phone AND l.role='coach'
          AND l.kind='staff_own' AND l.collection='staff' FOR SHARE OF l,b,s;
        IF NOT club.current_feedback_coach_assignment(_identity,_phone,_expires,_owner,v_staff,_player)
          THEN RAISE EXCEPTION 'family_report_assignment_denied' USING ERRCODE='42501'; END IF;
        INSERT INTO club.family_coach_reports(request_id,coach_identity_id,organization_id,player_id,report_text)
          VALUES(_request,_identity,_owner,_player,_text) ON CONFLICT(coach_identity_id,request_id) DO NOTHING;
        SELECT * INTO STRICT v_report FROM club.family_coach_reports
          WHERE coach_identity_id=_identity AND request_id=_request FOR SHARE;
        IF v_report.organization_id<>_owner OR v_report.player_id<>_player OR v_report.report_text<>_text
          THEN RAISE EXCEPTION 'family_report_request_conflict' USING ERRCODE='40001'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF NOT club.current_feedback_coach_assignment(_identity,_phone,_expires,_owner,v_staff,_player)
          THEN RAISE EXCEPTION 'family_report_assignment_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('id',v_report.id,'player_id',v_report.player_id,'organization_id',v_report.organization_id);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'family_report_denied' USING ERRCODE='42501';
      END $publish$;

      CREATE FUNCTION club.read_mobile_family_child_progress(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,_player text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE v_today date:=(statement_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        v_result jsonb;
      BEGIN
        IF _role IS DISTINCT FROM 'parent' THEN RAISE EXCEPTION 'family_child_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        -- Check the current direct relationship, birth evidence and report visibility in a single snapshot.
        WITH child AS MATERIALIZED (
          SELECT p.id,p.organization_id,p.team_type FROM club.players p
          WHERE p.id=_player AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
            AND (EXISTS (SELECT 1 FROM identity.mobile_record_links l JOIN identity.canonical_contact_bindings b
                   ON b.collection=l.collection AND b.kind=l.kind AND b.source_id=l.record_id AND b.normalized_phone=l.normalized_phone
                 WHERE l.identity_id=_identity AND l.normalized_phone=_phone AND l.role='parent'
                   AND l.collection='players' AND l.kind='guardian' AND l.record_id=p.id AND b.player_id=p.id)
              OR EXISTS (SELECT 1 FROM identity.current_academy_guardian_claims(_phone) c
                 WHERE c.player_id=p.id AND c.organization_id=p.organization_id))
        )
        SELECT jsonb_build_object('player_id',c.id,'organization_id',c.organization_id,
          'training_hub_eligible',coalesce(c.organization_id='lefteria_fc_academy' AND c.team_type='Academy'
              AND isfinite(b.dob) AND b.dob<=v_today AND extract(year FROM age(v_today,b.dob)) BETWEEN 6 AND 14,false),
          'coach_reports',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',r.id,'text',r.report_text,'published_at',r.published_at)
            ORDER BY r.published_at DESC,r.id),'[]'::jsonb)
            FROM (SELECT id,report_text,published_at FROM club.family_coach_reports
              WHERE organization_id=c.organization_id AND player_id=c.id ORDER BY published_at DESC,id LIMIT 20) r))
        INTO STRICT v_result FROM child c
        CROSS JOIN LATERAL (SELECT coalesce(
          (SELECT f.birth_date_override FROM club.academy_player_private_profiles f
            WHERE f.player_id=c.id AND f.organization_id=c.organization_id),
          (SELECT CASE WHEN count(*)=1 THEN min(r.applicant_birth_date) END
            FROM academy_intake.registration_placements x JOIN academy_intake.registrations r
              ON r.id=x.registration_id AND r.organization_id=x.organization_id AND r.onboarded_player_id=x.player_id
            WHERE x.player_id=c.id AND x.organization_id=c.organization_id AND r.status='approved')) AS dob) b;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        RETURN v_result;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'family_child_denied' USING ERRCODE='42501';
      END $read$;
      DO $age$ DECLARE definition text;
      BEGIN
        definition:=pg_get_functiondef('hub.mobile_training_guardian_learning_summary(uuid,bigint,uuid,text,text,timestamptz,text)'::regprocedure);
        IF position('extract(year FROM age(v_today,v_birth)) NOT BETWEEN 6 AND 18' IN definition)=0
          THEN RAISE EXCEPTION 'Unexpected guardian learning age policy'; END IF;
        EXECUTE replace(definition,'extract(year FROM age(v_today,v_birth)) NOT BETWEEN 6 AND 18',
          'extract(year FROM age(v_today,v_birth)) NOT BETWEEN 6 AND 14');
      END $age$;
      REVOKE ALL ON FUNCTION club.read_mobile_family_child_progress(uuid,bigint,uuid,text,text,timestamptz,text),
        club.publish_mobile_family_coach_report(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM club.family_coach_reports) THEN
          RAISE EXCEPTION 'Preserve published family reports; use forward recovery.';
        END IF;
      END $guard$;
      DO $age$ DECLARE definition text;
      BEGIN
        definition:=pg_get_functiondef('hub.mobile_training_guardian_learning_summary(uuid,bigint,uuid,text,text,timestamptz,text)'::regprocedure);
        IF position('extract(year FROM age(v_today,v_birth)) NOT BETWEEN 6 AND 14' IN definition)=0
          THEN RAISE EXCEPTION 'Unexpected guardian learning age policy'; END IF;
        EXECUTE replace(definition,'extract(year FROM age(v_today,v_birth)) NOT BETWEEN 6 AND 14',
          'extract(year FROM age(v_today,v_birth)) NOT BETWEEN 6 AND 18');
      END $age$;
      DROP FUNCTION club.read_mobile_family_child_progress(uuid,bigint,uuid,text,text,timestamptz,text),
        club.publish_mobile_family_coach_report(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,text);
      DROP TABLE club.family_coach_reports;
      """);
}
