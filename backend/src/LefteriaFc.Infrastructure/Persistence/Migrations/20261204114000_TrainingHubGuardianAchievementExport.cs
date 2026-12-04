using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204114000_TrainingHubGuardianAchievementExport")]
public sealed class TrainingHubGuardianAchievementExport : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- A distinct, default-off release decision for guardian-operated
      -- exports; adult Fan eligibility is not guardian release approval.
      ALTER TABLE hub.training_delivery_release
        ADD COLUMN guardian_educational_sharing_enabled boolean NOT NULL DEFAULT false;

      -- Shared owner-only evidence calculation. Never grant this function
      -- directly to a runtime; a learner ID is not a permission.
      CREATE FUNCTION hub.training_educational_achievement_evidence(_learner uuid,_now timestamptz)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $evidence$
      DECLARE v_lessons integer;v_units integer;v_practice integer;v_items jsonb;
      BEGIN
        IF _learner IS NULL OR _now IS NULL OR NOT isfinite(_now)
          THEN RAISE EXCEPTION 'training_achievement_denied' USING ERRCODE='42501'; END IF;
        -- A recovered assignment can have several attempts for the same
        -- unit number. Count it once; past verified work stays recognized.
        SELECT count(DISTINCT u.unit_number)::integer INTO v_lessons
          FROM hub.training_learner_units u JOIN hub.training_unit_lesson_completions c
            ON c.assignment_id=u.id AND c.unit_version_id=u.unit_version_id
          WHERE u.learner_id=_learner AND c.completed_at>=u.released_at AND c.completed_at<=_now;
        SELECT count(DISTINCT u.unit_number)::integer INTO v_units
          FROM hub.training_learner_units u JOIN hub.training_unit_assessments a
            ON a.assignment_id=u.id AND a.unit_version_id=u.unit_version_id
          JOIN hub.training_unit_lesson_completions c
            ON c.assignment_id=u.id AND c.unit_version_id=u.unit_version_id
          WHERE u.learner_id=_learner AND c.completed_at>=u.released_at
            AND a.submitted_at>=c.completed_at AND a.submitted_at<=_now;
        -- Practice counts distinct learning units containing a completed
        -- verified exercise with at least one decision opportunity.
        -- More attempts in the same unit never accelerate badge progress.
        SELECT count(DISTINCT u.unit_number)::integer INTO v_practice
          FROM hub.training_learner_units u
          JOIN hub.training_passing_runs run ON run.learner_id=u.learner_id
            AND run.assignment_id=u.id AND run.unit_version_id=u.unit_version_id
          JOIN hub.training_passing_results res ON res.run_id=run.id
          WHERE u.learner_id=_learner AND res.rule_version=1 AND res.opportunities>=1
            AND res.completed_at>=run.issued_at AND res.completed_at<=_now;
        SELECT jsonb_agg(jsonb_build_object('code',c.code,'target',c.target,
            'progress',least(c.target,c.progress),'earned',c.progress>=c.target) ORDER BY c.sequence)
          INTO v_items FROM (VALUES
            (1,'first_lesson',1,v_lessons),
            (2,'first_assessment',1,v_units),
            (3,'learning_consistency',4,v_units),
            (4,'football_scholar',10,v_units),
            (5,'first_football_iq',1,v_practice),
            (6,'football_iq_explorer',5,v_practice),
            (7,'football_iq_scholar',10,v_practice)
          ) c(sequence,code,target,progress);
        RETURN jsonb_build_object('status','available','catalog_version',1,'items',v_items);
      END $evidence$;
      REVOKE ALL ON FUNCTION hub.training_educational_achievement_evidence(uuid,timestamptz) FROM PUBLIC;

      CREATE OR REPLACE FUNCTION hub.read_training_educational_achievements(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $awards$
      DECLARE v_enrollment jsonb;v_learner uuid;v_now timestamptz;
        v_result jsonb;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS NULL OR _role NOT IN ('player','fan')
          THEN RAISE EXCEPTION 'training_achievement_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_achievement_disabled' USING ERRCODE='55000'; END IF;
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          THEN RAISE EXCEPTION 'training_achievement_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        v_now:=clock_timestamp();
        IF v_learner IS NULL OR _expires<=v_now
          THEN RAISE EXCEPTION 'training_achievement_denied' USING ERRCODE='42501'; END IF;
        v_result:=hub.training_educational_achievement_evidence(v_learner,v_now);
        IF _expires<=clock_timestamp() THEN RAISE EXCEPTION 'training_achievement_denied' USING ERRCODE='42501'; END IF;
        RETURN v_result;
      END $awards$;

      CREATE FUNCTION hub.authorize_training_guardian_educational_share(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_player text,_code text,_format text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $share$
      DECLARE v_consent jsonb;v_learner uuid;v_awards jsonb;v_primary text;v_group text;v_count integer:=0;
      BEGIN
        -- The consent operation checks the tracked Parent session, exact
        -- original OTP claim, current verified proof and latest opt-in.
        -- Its transaction lock serializes withdrawal with authorization.
        v_consent:=hub.training_guardian_share_consent(_sid,_generation,_identity,_phone,_role,_expires,
          _player,'read',NULL,NULL);
        IF v_consent->>'status' IS DISTINCT FROM 'granted'
          THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
        IF _code IS NULL OR _code NOT IN ('first_lesson','first_assessment','learning_consistency',
            'football_scholar','first_football_iq','football_iq_explorer','football_iq_scholar')
          OR _format IS NULL OR _format NOT IN ('story','square')
          THEN RAISE EXCEPTION 'training_guardian_share_invalid' USING ERRCODE='22023'; END IF;
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.guardian_educational_sharing_enabled
            AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_guardian_share_disabled' USING ERRCODE='55000'; END IF;

        -- The current Academy player and every group must remain active
        -- in the canonical territory. Do not impersonate a Player session.
        SELECT p.primary_academy_group_id INTO STRICT v_primary FROM club.players p
          WHERE p.id=_player AND p.organization_id='lefteria_fc_academy'
            AND p.team_type='Academy' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred FOR SHARE;
        PERFORM 1 FROM club.player_academy_groups m
          WHERE m.organization_id='lefteria_fc_academy' AND m.player_id=_player FOR SHARE;
        FOR v_group IN
          SELECT m.member_group FROM (
            SELECT v_primary AS member_group WHERE v_primary IS NOT NULL
            UNION SELECT a.academy_group_id::text FROM club.player_academy_groups a
              WHERE a.organization_id='lefteria_fc_academy' AND a.player_id=_player
          ) m ORDER BY m.member_group
        LOOP
          PERFORM 1 FROM club.academy_group_location_assignments a
            JOIN club.academy_groups g ON g.id=a.group_id AND g.organization_id=a.organization_id
            JOIN club.football_cities c ON c.id=a.city_id AND c.is_active
            JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=a.city_id AND l.is_active
            JOIN club.football_operational_scopes s ON s.id=a.scope_id
              AND s.organization_id=a.organization_id AND s.academy_city_id=a.city_id
            WHERE a.organization_id='lefteria_fc_academy' AND a.group_id=v_group FOR SHARE OF a,g,c,l,s;
          IF NOT FOUND THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
          v_count:=v_count+1;
        END LOOP;
        IF v_count=0 THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
        SELECT l.id INTO STRICT v_learner FROM hub.training_learners l
          JOIN hub.training_enrollments e ON e.learner_id=l.id
          WHERE l.organization_id='lefteria_fc_academy' AND l.kind='academy_player'
            AND l.academy_player_id=_player AND l.fan_identity_id IS NULL FOR SHARE OF l,e;
        v_awards:=hub.training_educational_achievement_evidence(v_learner,clock_timestamp());
        IF NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_awards->'items') i
          WHERE i->>'code'=_code AND i->'earned'='true'::jsonb)
          THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
        v_consent:=hub.training_guardian_share_consent(_sid,_generation,_identity,_phone,_role,_expires,
          _player,'read',NULL,NULL);
        IF v_consent->>'status' IS DISTINCT FROM 'granted' OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('status','authorized','catalog_version',1,'code',_code,'format',_format);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501';
      END $share$;
      REVOKE ALL ON FUNCTION hub.authorize_training_guardian_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text,text)
        FROM PUBLIC;
      -- No mobile runtime grant, public endpoint, or release approval.
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.authorize_training_guardian_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text,text);
      CREATE OR REPLACE FUNCTION hub.read_training_educational_achievements(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $awards$
      DECLARE v_enrollment jsonb;v_learner uuid;v_now timestamptz;
        v_lessons integer;v_units integer;v_practice integer;v_items jsonb;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS NULL OR _role NOT IN ('player','fan')
          THEN RAISE EXCEPTION 'training_achievement_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_achievement_disabled' USING ERRCODE='55000'; END IF;
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          THEN RAISE EXCEPTION 'training_achievement_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        v_now:=clock_timestamp();
        IF v_learner IS NULL OR _expires<=v_now
          THEN RAISE EXCEPTION 'training_achievement_denied' USING ERRCODE='42501'; END IF;
        -- A recovered assignment can have several attempts for the same
        -- unit number. Count it once; past verified work stays recognized.
        SELECT count(DISTINCT u.unit_number)::integer INTO v_lessons
          FROM hub.training_learner_units u JOIN hub.training_unit_lesson_completions c
            ON c.assignment_id=u.id AND c.unit_version_id=u.unit_version_id
          WHERE u.learner_id=v_learner AND c.completed_at>=u.released_at AND c.completed_at<=v_now;
        SELECT count(DISTINCT u.unit_number)::integer INTO v_units
          FROM hub.training_learner_units u JOIN hub.training_unit_assessments a
            ON a.assignment_id=u.id AND a.unit_version_id=u.unit_version_id
          JOIN hub.training_unit_lesson_completions c
            ON c.assignment_id=u.id AND c.unit_version_id=u.unit_version_id
          WHERE u.learner_id=v_learner AND c.completed_at>=u.released_at
            AND a.submitted_at>=c.completed_at AND a.submitted_at<=v_now;
        -- Practice counts distinct learning units containing a completed
        -- verified exercise with at least one decision opportunity.
        -- More attempts in the same unit never accelerate badge progress.
        SELECT count(DISTINCT u.unit_number)::integer INTO v_practice
          FROM hub.training_learner_units u
          JOIN hub.training_passing_runs run ON run.learner_id=u.learner_id
            AND run.assignment_id=u.id AND run.unit_version_id=u.unit_version_id
          JOIN hub.training_passing_results res ON res.run_id=run.id
          WHERE u.learner_id=v_learner AND res.rule_version=1 AND res.opportunities>=1
            AND res.completed_at>=run.issued_at AND res.completed_at<=v_now;
        SELECT jsonb_agg(jsonb_build_object('code',c.code,'target',c.target,
            'progress',least(c.target,c.progress),'earned',c.progress>=c.target) ORDER BY c.sequence)
          INTO v_items FROM (VALUES
            (1,'first_lesson',1,v_lessons),
            (2,'first_assessment',1,v_units),
            (3,'learning_consistency',4,v_units),
            (4,'football_scholar',10,v_units),
            (5,'first_football_iq',1,v_practice),
            (6,'football_iq_explorer',5,v_practice),
            (7,'football_iq_scholar',10,v_practice)
          ) c(sequence,code,target,progress);
        IF _expires<=clock_timestamp() THEN RAISE EXCEPTION 'training_achievement_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('status','available','catalog_version',1,'items',v_items);
      END $awards$;
      DROP FUNCTION hub.training_educational_achievement_evidence(uuid,timestamptz);
      ALTER TABLE hub.training_delivery_release DROP COLUMN guardian_educational_sharing_enabled;
      """);
}
