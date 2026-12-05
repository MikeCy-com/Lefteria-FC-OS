using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261205195000_TrainingHubGuardianLearningSummary")]
public sealed class TrainingHubGuardianLearningSummary : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      ALTER TABLE hub.training_delivery_release
        ADD COLUMN guardian_learning_summary_enabled boolean NOT NULL DEFAULT false;

      CREATE FUNCTION hub.mobile_training_guardian_learning_summary(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_player text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $summary$
      DECLARE v_owner CONSTANT text:='lefteria_fc_academy';
        v_registration uuid;v_challenge uuid;v_child_identity uuid;v_group text;v_primary text;v_count integer:=0;
        v_today date;v_policy integer;v_reference date;v_birth date;v_override date;v_registered date;
        v_band text;v_position text;v_roster_position text;v_specialization text;v_learner uuid;
        v_assignment hub.training_learner_units%ROWTYPE;v_unit hub.training_unit_versions%ROWTYPE;
        v_result jsonb:='{"status":"on_hold"}'::jsonb;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS DISTINCT FROM 'parent'
          THEN RAISE EXCEPTION 'training_guardian_summary_denied' USING ERRCODE='42501'; END IF;
        IF _player IS NULL OR length(_player) NOT BETWEEN 1 AND 128
          OR _player !~ '^[^[:space:][:cntrl:]](.*[^[:space:][:cntrl:]])?$' OR _player ~ '[[:cntrl:]]'
          THEN RAISE EXCEPTION 'training_guardian_summary_invalid' USING ERRCODE='22023'; END IF;

        -- The native claim excludes delegated and phone-only access. Lock
        -- the original claim, application and proof before considering any
        -- release gate. No educational-sharing consent is read or changed.
        SELECT c.registration_id,q.challenge_id
          INTO STRICT v_registration,v_challenge
          FROM identity.current_academy_guardian_claims(_phone) c
          JOIN identity.academy_guardian_otp_claims q ON q.registration_id=c.registration_id AND q.normalized_phone=_phone
          JOIN academy_intake.guardian_proof_reviews p ON p.registration_id=c.registration_id AND p.status='verified_proof'
          JOIN academy_intake.registration_placements x ON x.registration_id=c.registration_id AND x.player_id=_player
          JOIN academy_intake.registrations r ON r.id=c.registration_id AND r.status='approved'
          WHERE c.player_id=_player AND c.organization_id=v_owner FOR SHARE OF q,p,x,r;

        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
          WHERE r.singleton AND r.enabled AND r.guardian_learning_summary_enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_guardian_summary_disabled' USING ERRCODE='55000'; END IF;
        PERFORM 1 FROM hub.training_review_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
          WHERE r.singleton AND r.enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_guardian_summary_disabled' USING ERRCODE='55000'; END IF;

        -- Resolve the actual Academy subject rather than fabricating a
        -- learner session. The player lock is the roster writer's anchor.
        SELECT i.id,p.primary_academy_group_id,p.position INTO STRICT v_child_identity,v_primary,v_roster_position
          FROM club.players p
          JOIN identity.mobile_record_links l ON l.collection='players' AND l.record_id=p.id
            AND l.role='player' AND l.kind='player_own'
          JOIN identity.mobile_identities i ON i.id=l.identity_id AND i.normalized_phone=l.normalized_phone
            AND i.role='player' AND i.is_active AND i.normalized_phone~'^[1-9][0-9]{7,14}$'
          JOIN identity.canonical_contact_bindings b ON b.collection=l.collection AND b.kind=l.kind
            AND b.source_id=l.record_id AND b.normalized_phone=i.normalized_phone
          WHERE p.id=_player AND p.organization_id=v_owner AND p.team_type='Academy'
            AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred FOR SHARE OF i,l,b,p NOWAIT;
        PERFORM 1 FROM club.player_academy_groups m
          WHERE m.organization_id=v_owner AND m.player_id=_player FOR SHARE NOWAIT;
        FOR v_group IN
          SELECT membership.group_id FROM (
            SELECT v_primary AS group_id WHERE v_primary IS NOT NULL
            UNION SELECT a.academy_group_id::text FROM club.player_academy_groups a
              WHERE a.organization_id=v_owner AND a.player_id=_player
          ) membership ORDER BY membership.group_id
        LOOP
          PERFORM 1 FROM club.academy_group_location_assignments a
            JOIN club.academy_groups g ON g.id=a.group_id AND g.organization_id=a.organization_id
            JOIN club.football_cities c ON c.id=a.city_id AND c.is_active
            JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=a.city_id AND l.is_active
            JOIN club.football_operational_scopes s ON s.id=a.scope_id
              AND s.organization_id=a.organization_id AND s.academy_city_id=a.city_id
            WHERE a.organization_id=v_owner AND a.group_id=v_group FOR SHARE OF a,g,c,l,s NOWAIT;
          IF NOT FOUND THEN RAISE EXCEPTION 'training_guardian_summary_denied' USING ERRCODE='42501'; END IF;
          v_count:=v_count+1;
        END LOOP;
        IF v_count=0 THEN RAISE EXCEPTION 'training_guardian_summary_denied' USING ERRCODE='42501'; END IF;

        <<project_summary>>
        BEGIN
          -- Same private age/position facts as Academy classification. An
          -- unavailable classification is a hold only after full proof/scope.
          v_today:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
          SELECT y.version,y.age_reference_date INTO v_policy,v_reference
            FROM hub.training_age_policies y
            JOIN identity.admin_accounts a ON a.id=y.reviewed_by
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
            WHERE y.enabled AND v_today BETWEEN y.season_start AND y.season_end AND y.reviewed_at<=clock_timestamp()
              AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF y,a,g NOWAIT;
          IF NOT FOUND THEN EXIT project_summary; END IF;
          PERFORM 1 FROM hub.training_age_policy_bands b WHERE b.policy_version=v_policy FOR SHARE NOWAIT;
          IF (SELECT count(*) FROM hub.training_age_policy_bands b WHERE b.policy_version=v_policy)<>13
            THEN EXIT project_summary; END IF;
          SELECT f.birth_date_override INTO v_override FROM club.academy_player_private_profiles f
            WHERE f.player_id=_player AND f.organization_id=v_owner FOR SHARE NOWAIT;
          SELECT r.applicant_birth_date INTO v_registered FROM academy_intake.registrations r
            WHERE r.id=v_registration AND r.onboarded_player_id=_player AND r.status='approved';
          v_birth:=coalesce(v_override,v_registered);
          IF v_birth IS NULL OR NOT isfinite(v_birth) OR v_birth>v_today OR v_birth>v_reference
            OR extract(year FROM age(v_today,v_birth)) NOT BETWEEN 6 AND 18
            THEN EXIT project_summary; END IF;
          SELECT b.age_band INTO v_band FROM hub.training_age_policy_bands b
            WHERE b.policy_version=v_policy AND b.age_years=extract(year FROM age(v_reference,v_birth))::integer;
          IF NOT FOUND THEN EXIT project_summary; END IF;
          SELECT s.specialization INTO v_specialization FROM hub.player_learning_specializations s
            WHERE s.organization_id=v_owner AND s.player_id=_player AND s.roster_position=v_roster_position FOR SHARE NOWAIT;
          v_position:=coalesce(v_specialization,CASE v_roster_position
            WHEN 'Goalkeeper' THEN 'goalkeeper' WHEN 'Defender' THEN 'defender'
            WHEN 'Midfielder' THEN 'midfielder' ELSE 'all' END);

          SELECT l.id INTO v_learner FROM hub.training_learners l JOIN hub.training_enrollments e ON e.learner_id=l.id
            WHERE l.organization_id=v_owner AND l.kind='academy_player' AND l.academy_player_id=_player
              AND l.fan_identity_id IS NULL FOR SHARE OF l,e NOWAIT;
          -- Reuse the canonical learner → legacy → curriculum lock order.
          -- A read-only summary can defer instead of waiting on these writers.
          IF v_learner IS NOT NULL AND NOT pg_try_advisory_xact_lock(
              hashtextextended('training-learner-unit:'||v_learner::text,0))
            THEN EXIT project_summary; END IF;
          IF NOT pg_try_advisory_xact_lock(hashtextextended('training-academy-legacy-source:'||v_child_identity::text,0))
            OR NOT hub.training_academy_auto_legacy_clear(v_learner,v_child_identity)
            THEN EXIT project_summary; END IF;
          IF v_learner IS NULL THEN
            v_result:='{"status":"not_started"}'::jsonb;
            EXIT project_summary;
          END IF;
          SELECT a.* INTO v_assignment FROM hub.training_learner_units a
            WHERE a.learner_id=v_learner ORDER BY a.unit_number DESC,a.attempt DESC LIMIT 1;
          IF NOT FOUND THEN
            v_result:='{"status":"not_started"}'::jsonb;
            EXIT project_summary;
          END IF;
          SELECT u.* INTO v_unit FROM hub.training_unit_versions u WHERE u.id=v_assignment.unit_version_id;
          IF NOT FOUND OR v_unit.policy_version<>v_policy OR v_unit.age_band<>v_band OR v_unit.position<>v_position
            OR v_unit.unit_number<>v_assignment.unit_number OR v_assignment.released_at>clock_timestamp()
            THEN EXIT project_summary; END IF;
          IF NOT pg_try_advisory_xact_lock(hashtextextended('training-unit:'||v_policy||':'||v_band||':'||
            v_unit.locale||':'||v_position||':'||v_unit.unit_number,0)) THEN EXIT project_summary; END IF;
          PERFORM 1 FROM hub.content c WHERE c.id=v_unit.lesson_content_id FOR SHARE NOWAIT;
          IF NOT FOUND OR hub.current_training_unit_version(v_policy,v_band,v_unit.locale,v_position,v_unit.unit_number)
            IS DISTINCT FROM v_unit.id THEN EXIT project_summary; END IF;
          SELECT jsonb_build_object('status','available','unit_number',v_assignment.unit_number,
              'lesson_completed',EXISTS(SELECT 1 FROM hub.training_unit_lesson_completions c
                WHERE c.assignment_id=v_assignment.id AND c.unit_version_id=v_unit.id AND c.completed_at<=clock_timestamp()),
              'assessment_completed',EXISTS(SELECT 1 FROM hub.training_unit_assessments a
                WHERE a.assignment_id=v_assignment.id AND a.unit_version_id=v_unit.id AND a.submitted_at<=clock_timestamp()))
            INTO v_result;
        EXCEPTION WHEN lock_not_available THEN
          v_result:='{"status":"on_hold"}'::jsonb;
        END project_summary;

        -- Even a hold/not-started response requires the live canonical link.
        -- Clock checks below use actual time, including after any lock wait.
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF NOT EXISTS (
          SELECT 1 FROM identity.current_academy_guardian_claims(_phone) c
          JOIN identity.academy_guardian_otp_claims q ON q.registration_id=c.registration_id
          JOIN academy_intake.guardian_proof_reviews p ON p.registration_id=c.registration_id
          WHERE c.registration_id=v_registration AND c.player_id=_player AND c.organization_id=v_owner
            AND q.challenge_id=v_challenge AND q.expires_at>clock_timestamp()
            AND p.reviewed_at+interval '90 days'>clock_timestamp()
        ) THEN RAISE EXCEPTION 'training_guardian_summary_denied' USING ERRCODE='42501'; END IF;
        IF v_today IS DISTINCT FROM (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date
          THEN RETURN '{"status":"on_hold"}'::jsonb; END IF;
        RETURN v_result;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_guardian_summary_denied' USING ERRCODE='42501';
      WHEN lock_not_available THEN
        RAISE EXCEPTION 'training_guardian_summary_unavailable' USING ERRCODE='55000';
      END $summary$;
      REVOKE ALL ON FUNCTION hub.mobile_training_guardian_learning_summary(uuid,bigint,uuid,text,text,timestamptz,text)
        FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_delivery_release WHERE guardian_learning_summary_enabled)
          THEN RAISE EXCEPTION 'training_guardian_summary_requires_forward_disable'; END IF;
      END $protect$;
      DROP FUNCTION hub.mobile_training_guardian_learning_summary(uuid,bigint,uuid,text,text,timestamptz,text);
      ALTER TABLE hub.training_delivery_release DROP COLUMN guardian_learning_summary_enabled;
      """);
}
