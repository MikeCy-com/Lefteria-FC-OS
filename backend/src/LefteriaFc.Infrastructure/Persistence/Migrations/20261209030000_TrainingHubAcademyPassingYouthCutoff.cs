using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209030000_TrainingHubAcademyPassingYouthCutoff")]
public sealed class TrainingHubAcademyPassingYouthCutoff : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(PassingWithCutoff);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
          DO $protect$ BEGIN
            IF EXISTS (SELECT 1 FROM hub.training_delivery_release WHERE academy_youth_cutoff_enabled)
              THEN RAISE EXCEPTION 'training_academy_passing_cutoff_disable_before_rollback';
            END IF;
          END $protect$;
          """);
        migrationBuilder.Sql(OriginalPassing);
    }

    // Pinned bodies preserve function identities, mobile and verifier ACLs.
    private const string PassingWithCutoff = """
      CREATE OR REPLACE FUNCTION hub.training_passing_run(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_assignment uuid,_version uuid,_request uuid,_run uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $run$
      DECLARE v_page jsonb;v_assignment hub.training_learner_units%ROWTYPE;
        v_unit hub.training_unit_versions%ROWTYPE;v_scenario hub.training_passing_scenario_versions%ROWTYPE;
        v_mapping hub.training_passing_unit_mappings%ROWTYPE;v_run hub.training_passing_runs%ROWTYPE;v_now timestamptz;
        v_cutoff boolean:=false;v_reply jsonb;
      BEGIN
        IF _operation IS NULL OR _operation NOT IN ('start','read') OR _assignment IS NULL OR _version IS NULL
          OR (_operation='start' AND (_request IS NULL OR _request='00000000-0000-0000-0000-000000000000' OR _run IS NOT NULL))
          OR (_operation='read' AND (_run IS NULL OR _request IS NOT NULL))
          THEN RAISE EXCEPTION 'training_game_invalid' USING ERRCODE='22023'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role NOT IN ('player','fan') THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.passing_game_enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_game_disabled' USING ERRCODE='55000'; END IF;
        IF _role='player' THEN
          BEGIN
            v_cutoff:=hub.training_academy_youth_cutoff_enabled();
          EXCEPTION WHEN object_not_in_prerequisite_state THEN
            RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501';
          END;
          IF v_cutoff THEN
            -- Existing exact Academy authority now acquires #884's shared
            -- DOB gate before the canonical classifier and learner locks.
            PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
          END IF;
        END IF;
        <<game_decision>>
        BEGIN
          v_page:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,'read',NULL,NULL,NULL);
          IF v_page->>'status' IS DISTINCT FROM 'released'
            OR (v_page->>'assignment_id')::uuid IS DISTINCT FROM _assignment
            OR (v_page->>'unit_version_id')::uuid IS DISTINCT FROM _version
            THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501'; END IF;
          SELECT * INTO STRICT v_assignment FROM hub.training_learner_units WHERE id=_assignment AND unit_version_id=_version;
          SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=_version;
          SELECT * INTO v_mapping FROM hub.training_passing_unit_mappings WHERE unit_version_id=_version;
          IF NOT FOUND THEN v_reply:=jsonb_build_object('status','no_approved_scenario'); EXIT game_decision; END IF;
          PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
            AND g.organization_id='lefteria_fc_academy'
            WHERE a.id=v_mapping.reviewed_by AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
              AND v_mapping.reviewed_at<=clock_timestamp() FOR SHARE OF a,g;
          IF NOT FOUND THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501'; END IF;
          SELECT * INTO STRICT v_scenario FROM hub.training_passing_scenario_versions WHERE id=v_mapping.scenario_version_id;
          IF hub.current_training_passing_scenario(v_scenario.scenario_id,v_unit.policy_version,v_unit.age_band,
            v_unit.locale,v_unit.position) IS DISTINCT FROM v_scenario.id
            THEN v_reply:=jsonb_build_object('status','no_approved_scenario'); EXIT game_decision; END IF;
          v_now:=clock_timestamp();
          IF _expires<=v_now THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501'; END IF;
          IF v_now<v_assignment.released_at+interval '48 hours'
            THEN v_reply:=jsonb_build_object('status','locked'); EXIT game_decision; END IF;
          -- training_learner_unit already holds the per-learner transaction
          -- lock. Requests serialize even across concurrent devices.
          IF _operation='start' THEN
            SELECT * INTO v_run FROM hub.training_passing_runs
              WHERE learner_id=v_assignment.learner_id AND request_id=_request;
            IF NOT FOUND THEN
              IF EXISTS(SELECT 1 FROM hub.training_passing_runs open_run
                WHERE open_run.learner_id=v_assignment.learner_id AND open_run.expires_at>v_now
                  AND NOT EXISTS(SELECT 1 FROM hub.training_passing_results closed_run WHERE closed_run.run_id=open_run.id))
                THEN v_reply:=jsonb_build_object('status','run_in_progress'); EXIT game_decision; END IF;
              IF (SELECT count(*) FROM hub.training_passing_runs WHERE learner_id=v_assignment.learner_id
                  AND issued_at>v_now-interval '24 hours')>=20
                THEN v_reply:=jsonb_build_object('status','practice_limit'); EXIT game_decision; END IF;
              INSERT INTO hub.training_passing_runs(learner_id,assignment_id,unit_version_id,scenario_version_id,
                identity_id,device_session_id,generation,request_id,issued_at,expires_at)
                VALUES(v_assignment.learner_id,_assignment,_version,v_scenario.id,_identity,_sid,_generation,_request,
                  v_now,least(_expires,v_now+interval '15 minutes')) RETURNING * INTO v_run;
            END IF;
          ELSE
            SELECT * INTO v_run FROM hub.training_passing_runs WHERE id=_run AND learner_id=v_assignment.learner_id;
          END IF;
          IF v_run.id IS NULL OR v_run.assignment_id<>_assignment OR v_run.unit_version_id<>_version
            OR v_run.scenario_version_id<>v_scenario.id OR v_run.identity_id<>_identity OR v_run.device_session_id<>_sid
            OR v_run.generation<>_generation OR v_run.expires_at<=v_now
            THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501'; END IF;
          v_reply:=jsonb_build_object('status','issued','run_id',v_run.id,'scenario_version_id',v_scenario.id,
            'fingerprint',v_scenario.fingerprint,'definition',v_scenario.definition,'title',v_scenario.title,
            'objective',v_scenario.objective,'issued_at',v_run.issued_at,'expires_at',v_run.expires_at);
        END game_decision;
        IF v_cutoff THEN
          PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
          v_now:=clock_timestamp();
          IF _expires<=v_now OR (v_reply->>'status'='issued' AND v_run.expires_at<=v_now)
            THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501'; END IF;
        END IF;
        RETURN v_reply;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501';
      END $run$;

      CREATE OR REPLACE FUNCTION hub.record_training_passing_result(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _assignment uuid,_version uuid,_run uuid,_scenario_version uuid,_fingerprint text,_digest text,
        _rule integer,_ticks integer,_opportunities integer,_received integer,_intercepted integer,
        _decision integer,_execution integer
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $record$
      DECLARE v_authority jsonb;v_result hub.training_passing_results%ROWTYPE;
        v_run hub.training_passing_runs%ROWTYPE;v_limit integer;v_now timestamptz;
      BEGIN
        IF _assignment IS NULL OR _version IS NULL OR _run IS NULL OR _scenario_version IS NULL
          OR _fingerprint IS NULL OR _fingerprint !~ '^[0-9a-f]{64}$'
          OR _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
          OR _rule IS DISTINCT FROM 1 OR _ticks IS NULL OR _ticks NOT BETWEEN 1 AND 1200
          OR _opportunities IS NULL OR _opportunities NOT BETWEEN 0 AND _ticks
          OR _received IS NULL OR _received NOT BETWEEN 0 AND _opportunities
          OR _intercepted IS NULL OR _intercepted NOT BETWEEN 0 AND 1
          OR _decision IS NULL OR _decision NOT BETWEEN 0 AND 2*_opportunities
          OR _execution IS NULL OR _execution NOT BETWEEN 0 AND 2400
          THEN RAISE EXCEPTION 'training_game_result_invalid' USING ERRCODE='22023'; END IF;
        IF _received+_intercepted<>_opportunities OR _execution<>2*_received
          THEN RAISE EXCEPTION 'training_game_result_invalid' USING ERRCODE='22023'; END IF;
        v_authority:=hub.training_passing_run(_sid,_generation,_identity,_phone,_role,_expires,
          'read',_assignment,_version,NULL,_run);
        IF v_authority->>'status' IS DISTINCT FROM 'issued'
          OR (v_authority->>'scenario_version_id')::uuid IS DISTINCT FROM _scenario_version
          OR v_authority->>'fingerprint' IS DISTINCT FROM _fingerprint
          OR (v_authority->'definition'->>'rule_version')::integer IS DISTINCT FROM _rule
          THEN RAISE EXCEPTION 'training_game_result_denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO STRICT v_run FROM hub.training_passing_runs WHERE id=_run;
        v_limit:=(v_authority->'definition'->>'tick_limit')::integer;
        v_now:=clock_timestamp();
        IF v_now>=v_run.expires_at OR _expires<=v_now
          THEN RAISE EXCEPTION 'training_game_result_denied' USING ERRCODE='42501'; END IF;
        IF _ticks>v_limit OR (_intercepted=0 AND _ticks<>v_limit)
          OR v_now<v_run.issued_at+_ticks*interval '100 milliseconds'
          THEN RAISE EXCEPTION 'training_game_result_invalid' USING ERRCODE='22023'; END IF;
        -- The run lookup holds the same per-learner transaction lock as
        -- issuance, so another verifier cannot overwrite or race closure.
        SELECT * INTO v_result FROM hub.training_passing_results WHERE run_id=_run;
        IF NOT FOUND THEN
          INSERT INTO hub.training_passing_results(run_id,command_digest,rule_version,ticks,opportunities,
            received,intercepted,decision_points,execution_points,completed_at)
          VALUES(_run,_digest,_rule,_ticks,_opportunities,_received,_intercepted,_decision,_execution,v_now)
          RETURNING * INTO v_result;
        ELSIF (v_result.command_digest,v_result.rule_version,v_result.ticks,v_result.opportunities,v_result.received,
          v_result.intercepted,v_result.decision_points,v_result.execution_points)
          IS DISTINCT FROM (_digest,_rule,_ticks,_opportunities,_received,_intercepted,_decision,_execution)
          THEN RAISE EXCEPTION 'training_game_result_already_recorded' USING ERRCODE='40001'; END IF;
        -- The inner 'read' acquired the reviewed cutoff, exact source,
        -- learner and DOB locks again on this separate verifier connection.
        -- Do not commit the result if the trusted age or expiry changes late.
        IF _role='player' THEN
          IF hub.training_academy_youth_cutoff_enabled() THEN
            PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
            PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
            v_now:=clock_timestamp();
            IF _expires<=v_now OR v_run.expires_at<=v_now
              THEN RAISE EXCEPTION 'training_game_result_denied' USING ERRCODE='42501'; END IF;
          END IF;
        END IF;
        RETURN jsonb_build_object('status','completed','run_id',_run,'rule_version',v_result.rule_version,
          'ticks',v_result.ticks,'opportunities',v_result.opportunities,'received',v_result.received,
          'intercepted',v_result.intercepted,'decision_points',v_result.decision_points,
          'execution_points',v_result.execution_points,'completed_at',v_result.completed_at);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_game_result_denied' USING ERRCODE='42501';
      END $record$;
    """;

    private const string OriginalPassing = """
      CREATE OR REPLACE FUNCTION hub.training_passing_run(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_assignment uuid,_version uuid,_request uuid,_run uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $run$
      DECLARE v_page jsonb;v_assignment hub.training_learner_units%ROWTYPE;
        v_unit hub.training_unit_versions%ROWTYPE;v_scenario hub.training_passing_scenario_versions%ROWTYPE;
        v_mapping hub.training_passing_unit_mappings%ROWTYPE;v_run hub.training_passing_runs%ROWTYPE;v_now timestamptz;
      BEGIN
        IF _operation IS NULL OR _operation NOT IN ('start','read') OR _assignment IS NULL OR _version IS NULL
          OR (_operation='start' AND (_request IS NULL OR _request='00000000-0000-0000-0000-000000000000' OR _run IS NOT NULL))
          OR (_operation='read' AND (_run IS NULL OR _request IS NOT NULL))
          THEN RAISE EXCEPTION 'training_game_invalid' USING ERRCODE='22023'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role NOT IN ('player','fan') THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.passing_game_enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_game_disabled' USING ERRCODE='55000'; END IF;
        v_page:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,'read',NULL,NULL,NULL);
        IF v_page->>'status' IS DISTINCT FROM 'released'
          OR (v_page->>'assignment_id')::uuid IS DISTINCT FROM _assignment
          OR (v_page->>'unit_version_id')::uuid IS DISTINCT FROM _version
          THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO STRICT v_assignment FROM hub.training_learner_units WHERE id=_assignment AND unit_version_id=_version;
        SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=_version;
        SELECT * INTO v_mapping FROM hub.training_passing_unit_mappings WHERE unit_version_id=_version;
        IF NOT FOUND THEN RETURN jsonb_build_object('status','no_approved_scenario'); END IF;
        PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
          AND g.organization_id='lefteria_fc_academy'
          WHERE a.id=v_mapping.reviewed_by AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            AND v_mapping.reviewed_at<=clock_timestamp() FOR SHARE OF a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO STRICT v_scenario FROM hub.training_passing_scenario_versions WHERE id=v_mapping.scenario_version_id;
        IF hub.current_training_passing_scenario(v_scenario.scenario_id,v_unit.policy_version,v_unit.age_band,
          v_unit.locale,v_unit.position) IS DISTINCT FROM v_scenario.id
          THEN RETURN jsonb_build_object('status','no_approved_scenario'); END IF;
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501'; END IF;
        IF v_now<v_assignment.released_at+interval '48 hours'
          THEN RETURN jsonb_build_object('status','locked'); END IF;
        -- training_learner_unit already holds the per-learner transaction
        -- lock. Requests serialize even across concurrent devices.
        IF _operation='start' THEN
          SELECT * INTO v_run FROM hub.training_passing_runs
            WHERE learner_id=v_assignment.learner_id AND request_id=_request;
          IF NOT FOUND THEN
            IF EXISTS(SELECT 1 FROM hub.training_passing_runs open_run
              WHERE open_run.learner_id=v_assignment.learner_id AND open_run.expires_at>v_now
                AND NOT EXISTS(SELECT 1 FROM hub.training_passing_results closed_run WHERE closed_run.run_id=open_run.id))
              THEN RETURN jsonb_build_object('status','run_in_progress'); END IF;
            IF (SELECT count(*) FROM hub.training_passing_runs WHERE learner_id=v_assignment.learner_id
                AND issued_at>v_now-interval '24 hours')>=20
              THEN RETURN jsonb_build_object('status','practice_limit'); END IF;
            INSERT INTO hub.training_passing_runs(learner_id,assignment_id,unit_version_id,scenario_version_id,
              identity_id,device_session_id,generation,request_id,issued_at,expires_at)
              VALUES(v_assignment.learner_id,_assignment,_version,v_scenario.id,_identity,_sid,_generation,_request,
                v_now,least(_expires,v_now+interval '15 minutes')) RETURNING * INTO v_run;
          END IF;
        ELSE
          SELECT * INTO v_run FROM hub.training_passing_runs WHERE id=_run AND learner_id=v_assignment.learner_id;
        END IF;
        IF v_run.id IS NULL OR v_run.assignment_id<>_assignment OR v_run.unit_version_id<>_version
          OR v_run.scenario_version_id<>v_scenario.id OR v_run.identity_id<>_identity OR v_run.device_session_id<>_sid
          OR v_run.generation<>_generation OR v_run.expires_at<=v_now
          THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('status','issued','run_id',v_run.id,'scenario_version_id',v_scenario.id,
          'fingerprint',v_scenario.fingerprint,'definition',v_scenario.definition,'title',v_scenario.title,
          'objective',v_scenario.objective,'issued_at',v_run.issued_at,'expires_at',v_run.expires_at);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501';
      END $run$;

      CREATE OR REPLACE FUNCTION hub.record_training_passing_result(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _assignment uuid,_version uuid,_run uuid,_scenario_version uuid,_fingerprint text,_digest text,
        _rule integer,_ticks integer,_opportunities integer,_received integer,_intercepted integer,
        _decision integer,_execution integer
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $record$
      DECLARE v_authority jsonb;v_result hub.training_passing_results%ROWTYPE;
        v_run hub.training_passing_runs%ROWTYPE;v_limit integer;v_now timestamptz;
      BEGIN
        IF _assignment IS NULL OR _version IS NULL OR _run IS NULL OR _scenario_version IS NULL
          OR _fingerprint IS NULL OR _fingerprint !~ '^[0-9a-f]{64}$'
          OR _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
          OR _rule IS DISTINCT FROM 1 OR _ticks IS NULL OR _ticks NOT BETWEEN 1 AND 1200
          OR _opportunities IS NULL OR _opportunities NOT BETWEEN 0 AND _ticks
          OR _received IS NULL OR _received NOT BETWEEN 0 AND _opportunities
          OR _intercepted IS NULL OR _intercepted NOT BETWEEN 0 AND 1
          OR _decision IS NULL OR _decision NOT BETWEEN 0 AND 2*_opportunities
          OR _execution IS NULL OR _execution NOT BETWEEN 0 AND 2400
          THEN RAISE EXCEPTION 'training_game_result_invalid' USING ERRCODE='22023'; END IF;
        IF _received+_intercepted<>_opportunities OR _execution<>2*_received
          THEN RAISE EXCEPTION 'training_game_result_invalid' USING ERRCODE='22023'; END IF;
        v_authority:=hub.training_passing_run(_sid,_generation,_identity,_phone,_role,_expires,
          'read',_assignment,_version,NULL,_run);
        IF v_authority->>'status' IS DISTINCT FROM 'issued'
          OR (v_authority->>'scenario_version_id')::uuid IS DISTINCT FROM _scenario_version
          OR v_authority->>'fingerprint' IS DISTINCT FROM _fingerprint
          OR (v_authority->'definition'->>'rule_version')::integer IS DISTINCT FROM _rule
          THEN RAISE EXCEPTION 'training_game_result_denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO STRICT v_run FROM hub.training_passing_runs WHERE id=_run;
        v_limit:=(v_authority->'definition'->>'tick_limit')::integer;
        v_now:=clock_timestamp();
        IF v_now>=v_run.expires_at OR _expires<=v_now
          THEN RAISE EXCEPTION 'training_game_result_denied' USING ERRCODE='42501'; END IF;
        IF _ticks>v_limit OR (_intercepted=0 AND _ticks<>v_limit)
          OR v_now<v_run.issued_at+_ticks*interval '100 milliseconds'
          THEN RAISE EXCEPTION 'training_game_result_invalid' USING ERRCODE='22023'; END IF;
        -- The run lookup holds the same per-learner transaction lock as
        -- issuance, so another verifier cannot overwrite or race closure.
        SELECT * INTO v_result FROM hub.training_passing_results WHERE run_id=_run;
        IF NOT FOUND THEN
          INSERT INTO hub.training_passing_results(run_id,command_digest,rule_version,ticks,opportunities,
            received,intercepted,decision_points,execution_points,completed_at)
          VALUES(_run,_digest,_rule,_ticks,_opportunities,_received,_intercepted,_decision,_execution,v_now)
          RETURNING * INTO v_result;
        ELSIF (v_result.command_digest,v_result.rule_version,v_result.ticks,v_result.opportunities,v_result.received,
          v_result.intercepted,v_result.decision_points,v_result.execution_points)
          IS DISTINCT FROM (_digest,_rule,_ticks,_opportunities,_received,_intercepted,_decision,_execution)
          THEN RAISE EXCEPTION 'training_game_result_already_recorded' USING ERRCODE='40001'; END IF;
        RETURN jsonb_build_object('status','completed','run_id',_run,'rule_version',v_result.rule_version,
          'ticks',v_result.ticks,'opportunities',v_result.opportunities,'received',v_result.received,
          'intercepted',v_result.intercepted,'decision_points',v_result.decision_points,
          'execution_points',v_result.execution_points,'completed_at',v_result.completed_at);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_game_result_denied' USING ERRCODE='42501';
      END $record$;
    """;
}
