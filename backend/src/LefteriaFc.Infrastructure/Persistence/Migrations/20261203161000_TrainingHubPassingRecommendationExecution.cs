using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

// Policy V1 correction before any player-facing release. Keep the approved
// target and minimal DTO unchanged; no existing evidence is rewritten.
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203161000_TrainingHubPassingRecommendationExecution")]
public sealed class TrainingHubPassingRecommendationExecution : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE OR REPLACE FUNCTION hub.read_training_passing_recommendation(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $recommend$
      DECLARE v_history jsonb;v_enrollment jsonb;v_page jsonb;v_learner uuid;
        v_assignment hub.training_learner_units%ROWTYPE;v_unit hub.training_unit_versions%ROWTYPE;
        v_mapping hub.training_passing_unit_mappings%ROWTYPE;v_scenario hub.training_passing_scenario_versions%ROWTYPE;
        v_now timestamptz;v_decision integer;v_execution integer;v_focus text;
      BEGIN
        -- Reuse the current session, enrollment and human-approved delivery
        -- checks. No supplied learner, scenario, result or recommendation.
        v_history:=hub.read_training_passing_history(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_history->>'status' IS DISTINCT FROM 'available'
          THEN RAISE EXCEPTION 'training_recommendation_denied' USING ERRCODE='42501'; END IF;
        v_page:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,'read',NULL,NULL,NULL);
        IF v_page->>'status' IS DISTINCT FROM 'released'
          THEN RETURN jsonb_build_object('status','current_unit_first','policy_version',1); END IF;
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          THEN RAISE EXCEPTION 'training_recommendation_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        SELECT * INTO STRICT v_assignment FROM hub.training_learner_units
          WHERE id=(v_page->>'assignment_id')::uuid AND unit_version_id=(v_page->>'unit_version_id')::uuid
            AND learner_id=v_learner;
        SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=v_assignment.unit_version_id;
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_recommendation_denied' USING ERRCODE='42501'; END IF;
        IF v_page->'lesson_completed_at' IS NULL OR v_page->'lesson_completed_at'='null'::jsonb
          OR v_now<v_assignment.released_at+interval '48 hours'
          OR (v_enrollment->>'classification_changed')::boolean IS DISTINCT FROM false
          THEN RETURN jsonb_build_object('status','current_unit_first','policy_version',1); END IF;
        SELECT * INTO v_mapping FROM hub.training_passing_unit_mappings WHERE unit_version_id=v_unit.id;
        IF NOT FOUND THEN RETURN jsonb_build_object('status','no_approved_practice','policy_version',1); END IF;
        PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
          AND g.organization_id='lefteria_fc_academy'
          WHERE a.id=v_mapping.reviewed_by AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            AND v_mapping.reviewed_at<=v_now FOR SHARE OF a,g;
        IF NOT FOUND THEN RETURN jsonb_build_object('status','no_approved_practice','policy_version',1); END IF;
        SELECT * INTO STRICT v_scenario FROM hub.training_passing_scenario_versions WHERE id=v_mapping.scenario_version_id;
        IF hub.current_training_passing_scenario(v_scenario.scenario_id,v_unit.policy_version,v_unit.age_band,
            v_unit.locale,v_unit.position) IS DISTINCT FROM v_scenario.id
          THEN RETURN jsonb_build_object('status','no_approved_practice','policy_version',1); END IF;
        -- Exactly comparable Rule V1 attempts in the same bounded 30-day
        -- history window. Require two substantial runs with repeated low
        -- decision scores or terminal interceptions. Rule V1 ends after
        -- the first interception, so execution percentage cannot fall
        -- below 60% in a run containing five opportunities. Interceptions
        -- indicate practice outcomes, not a diagnosis of technique.
        WITH recent AS MATERIALIZED (
          SELECT run.scenario_version_id,res.rule_version,res.opportunities,res.decision_points,res.intercepted
          FROM hub.training_passing_runs run
          JOIN hub.training_passing_results res ON res.run_id=run.id
          JOIN hub.training_learner_units u ON u.id=run.assignment_id AND u.unit_version_id=run.unit_version_id
            AND u.learner_id=run.learner_id
          WHERE run.learner_id=v_learner AND run.issued_at>=v_now-interval '31 days'
            AND res.completed_at>=v_now-interval '30 days' AND res.completed_at<=v_now
          ORDER BY res.completed_at DESC,run.id DESC LIMIT 100
        )
        SELECT count(*) FILTER(WHERE decision_points*100<120*opportunities)::integer,
          count(*) FILTER(WHERE intercepted=1)::integer
        INTO v_decision,v_execution FROM recent
        WHERE scenario_version_id=v_scenario.id AND rule_version=1 AND opportunities>=5;
        v_focus:=hub.training_passing_focus_v1(v_decision,v_execution);
        IF _expires<=clock_timestamp() THEN RAISE EXCEPTION 'training_recommendation_denied' USING ERRCODE='42501'; END IF;
        IF v_focus='none' THEN RETURN jsonb_build_object('status','no_repeated_difficulty','policy_version',1); END IF;
        -- Suggest only the current reviewed exercise. No new assignment,
        -- dates, messages or skill rating, and no raw evidence in projection.
        RETURN jsonb_build_object('status','optional_practice','policy_version',1,'focus',v_focus,
          'assignment_id',v_assignment.id,'unit_version_id',v_unit.id,'scenario_version_id',v_scenario.id);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_recommendation_denied' USING ERRCODE='42501';
      END $recommend$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE OR REPLACE FUNCTION hub.read_training_passing_recommendation(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $recommend$
      DECLARE v_history jsonb;v_enrollment jsonb;v_page jsonb;v_learner uuid;
        v_assignment hub.training_learner_units%ROWTYPE;v_unit hub.training_unit_versions%ROWTYPE;
        v_mapping hub.training_passing_unit_mappings%ROWTYPE;v_scenario hub.training_passing_scenario_versions%ROWTYPE;
        v_now timestamptz;v_decision integer;v_execution integer;v_focus text;
      BEGIN
        -- Reuse the current session, enrollment and human-approved delivery
        -- checks. No supplied learner, scenario, result or recommendation.
        v_history:=hub.read_training_passing_history(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_history->>'status' IS DISTINCT FROM 'available'
          THEN RAISE EXCEPTION 'training_recommendation_denied' USING ERRCODE='42501'; END IF;
        v_page:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,'read',NULL,NULL,NULL);
        IF v_page->>'status' IS DISTINCT FROM 'released'
          THEN RETURN jsonb_build_object('status','current_unit_first','policy_version',1); END IF;
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          THEN RAISE EXCEPTION 'training_recommendation_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        SELECT * INTO STRICT v_assignment FROM hub.training_learner_units
          WHERE id=(v_page->>'assignment_id')::uuid AND unit_version_id=(v_page->>'unit_version_id')::uuid
            AND learner_id=v_learner;
        SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=v_assignment.unit_version_id;
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_recommendation_denied' USING ERRCODE='42501'; END IF;
        IF v_page->'lesson_completed_at' IS NULL OR v_page->'lesson_completed_at'='null'::jsonb
          OR v_now<v_assignment.released_at+interval '48 hours'
          OR (v_enrollment->>'classification_changed')::boolean IS DISTINCT FROM false
          THEN RETURN jsonb_build_object('status','current_unit_first','policy_version',1); END IF;
        SELECT * INTO v_mapping FROM hub.training_passing_unit_mappings WHERE unit_version_id=v_unit.id;
        IF NOT FOUND THEN RETURN jsonb_build_object('status','no_approved_practice','policy_version',1); END IF;
        PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
          AND g.organization_id='lefteria_fc_academy'
          WHERE a.id=v_mapping.reviewed_by AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            AND v_mapping.reviewed_at<=v_now FOR SHARE OF a,g;
        IF NOT FOUND THEN RETURN jsonb_build_object('status','no_approved_practice','policy_version',1); END IF;
        SELECT * INTO STRICT v_scenario FROM hub.training_passing_scenario_versions WHERE id=v_mapping.scenario_version_id;
        IF hub.current_training_passing_scenario(v_scenario.scenario_id,v_unit.policy_version,v_unit.age_band,
            v_unit.locale,v_unit.position) IS DISTINCT FROM v_scenario.id
          THEN RETURN jsonb_build_object('status','no_approved_practice','policy_version',1); END IF;
        -- Exactly comparable Rule V1 attempts in the same bounded 30-day
        -- history window. Require two independently weak runs, each with
        -- five opportunities; an isolated mistake cannot trigger a focus.
        WITH recent AS MATERIALIZED (
          SELECT run.scenario_version_id,res.rule_version,res.opportunities,res.decision_points,res.execution_points
          FROM hub.training_passing_runs run
          JOIN hub.training_passing_results res ON res.run_id=run.id
          JOIN hub.training_learner_units u ON u.id=run.assignment_id AND u.unit_version_id=run.unit_version_id
            AND u.learner_id=run.learner_id
          WHERE run.learner_id=v_learner AND run.issued_at>=v_now-interval '31 days'
            AND res.completed_at>=v_now-interval '30 days' AND res.completed_at<=v_now
          ORDER BY res.completed_at DESC,run.id DESC LIMIT 100
        )
        SELECT count(*) FILTER(WHERE decision_points*100<120*opportunities)::integer,
          count(*) FILTER(WHERE execution_points*100<120*opportunities)::integer
        INTO v_decision,v_execution FROM recent
        WHERE scenario_version_id=v_scenario.id AND rule_version=1 AND opportunities>=5;
        v_focus:=hub.training_passing_focus_v1(v_decision,v_execution);
        IF _expires<=clock_timestamp() THEN RAISE EXCEPTION 'training_recommendation_denied' USING ERRCODE='42501'; END IF;
        IF v_focus='none' THEN RETURN jsonb_build_object('status','no_repeated_difficulty','policy_version',1); END IF;
        -- Suggest only the current reviewed exercise. No new assignment,
        -- dates, messages or skill rating, and no raw evidence in projection.
        RETURN jsonb_build_object('status','optional_practice','policy_version',1,'focus',v_focus,
          'assignment_id',v_assignment.id,'unit_version_id',v_unit.id,'scenario_version_id',v_scenario.id);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_recommendation_denied' USING ERRCODE='42501';
      END $recommend$;
      """);
}
