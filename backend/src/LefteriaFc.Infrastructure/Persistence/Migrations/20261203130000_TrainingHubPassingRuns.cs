using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203130000_TrainingHubPassingRuns")]
public sealed class TrainingHubPassingRuns : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      ALTER TABLE hub.training_delivery_release ADD COLUMN passing_game_enabled boolean NOT NULL DEFAULT false;
      CREATE TABLE hub.training_passing_unit_mappings (
        unit_version_id uuid PRIMARY KEY REFERENCES hub.training_unit_versions(id) ON DELETE RESTRICT,
        scenario_version_id uuid NOT NULL REFERENCES hub.training_passing_scenario_versions(id) ON DELETE RESTRICT,
        reviewed_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        reviewed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        review_case uuid NOT NULL UNIQUE CHECK(review_case<>'00000000-0000-0000-0000-000000000000')
      );
      CREATE TABLE hub.training_passing_runs (
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
        learner_id uuid NOT NULL REFERENCES hub.training_learners(id) ON DELETE RESTRICT,
        assignment_id uuid NOT NULL,
        unit_version_id uuid NOT NULL REFERENCES hub.training_passing_unit_mappings(unit_version_id) ON DELETE RESTRICT,
        scenario_version_id uuid NOT NULL REFERENCES hub.training_passing_scenario_versions(id) ON DELETE RESTRICT,
        identity_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE RESTRICT,
        device_session_id uuid NOT NULL,
        generation bigint NOT NULL CHECK(generation>0),
        request_id uuid NOT NULL CHECK(request_id<>'00000000-0000-0000-0000-000000000000'),
        issued_at timestamptz NOT NULL CHECK(isfinite(issued_at)),
        expires_at timestamptz NOT NULL CHECK(isfinite(expires_at) AND expires_at>issued_at AND expires_at<=issued_at+interval '15 minutes'),
        FOREIGN KEY(assignment_id,unit_version_id) REFERENCES hub.training_learner_units(id,unit_version_id) ON DELETE RESTRICT,
        UNIQUE(learner_id,request_id)
      );
      CREATE INDEX training_passing_runs_learner_time ON hub.training_passing_runs(learner_id,issued_at DESC);
      ALTER TABLE hub.training_passing_unit_mappings ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_passing_runs ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_passing_unit_mappings,hub.training_passing_runs FROM PUBLIC;
      CREATE TRIGGER training_passing_unit_mapping_immutable BEFORE UPDATE OR DELETE
        ON hub.training_passing_unit_mappings FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_passing_run_immutable BEFORE UPDATE OR DELETE
        ON hub.training_passing_runs FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- A human-approved exact mapping. Changing it requires a new unit
      -- version, not an update to a released learner's historical mapping.
      CREATE FUNCTION hub.admin_map_training_passing_unit(_digest text,_unit uuid,_scenario uuid,_case uuid,_attested boolean)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $map$
      DECLARE v_actor uuid;v_role text;v_unit hub.training_unit_versions%ROWTYPE;v_scenario hub.training_passing_scenario_versions%ROWTYPE;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role<>'super_admin' THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501'; END IF;
        IF hub.admin_training_review(_digest,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->>'status'
          IS DISTINCT FROM 'available' THEN RAISE EXCEPTION 'training_game_disabled' USING ERRCODE='55000'; END IF;
        IF _unit IS NULL OR _scenario IS NULL OR _case IS NULL OR _case='00000000-0000-0000-0000-000000000000'
          OR _attested IS DISTINCT FROM true THEN RAISE EXCEPTION 'training_game_invalid' USING ERRCODE='22023'; END IF;
        SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=_unit;
        SELECT * INTO STRICT v_scenario FROM hub.training_passing_scenario_versions WHERE id=_scenario;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-unit:'||v_unit.policy_version||':'||v_unit.age_band||':'||
          v_unit.locale||':'||v_unit.position||':'||v_unit.unit_number,0));
        IF hub.current_training_unit_version(v_unit.policy_version,v_unit.age_band,v_unit.locale,v_unit.position,v_unit.unit_number)
          IS DISTINCT FROM _unit OR hub.current_training_passing_scenario(v_scenario.scenario_id,v_unit.policy_version,
            v_unit.age_band,v_unit.locale,v_unit.position) IS DISTINCT FROM _scenario
          THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501'; END IF;
        IF NOT EXISTS(SELECT 1 FROM hub.training_lesson_band_events e
          WHERE e.content_id=v_unit.lesson_content_id AND e.policy_version=v_unit.policy_version
            AND e.age_band=v_unit.age_band AND e.locale=v_unit.locale AND e.decision_version=v_unit.lesson_decision_version
            AND e.topic='passing')
          THEN RAISE EXCEPTION 'training_game_topic_mismatch' USING ERRCODE='42501'; END IF;
        INSERT INTO hub.training_passing_unit_mappings(unit_version_id,scenario_version_id,reviewed_by,review_case)
          VALUES(_unit,_scenario,v_actor,_case) ON CONFLICT(unit_version_id) DO NOTHING;
        IF NOT EXISTS(SELECT 1 FROM hub.training_passing_unit_mappings WHERE unit_version_id=_unit
          AND scenario_version_id=_scenario AND reviewed_by=v_actor AND review_case=_case)
          THEN RAISE EXCEPTION 'training_game_mapping_stale' USING ERRCODE='40001'; END IF;
        RETURN jsonb_build_object('status','mapped','unit_version_id',_unit,'scenario_version_id',_scenario);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN RAISE EXCEPTION 'training_game_denied' USING ERRCODE='42501';
      END $map$;
      REVOKE ALL ON FUNCTION hub.admin_map_training_passing_unit(text,uuid,uuid,uuid,boolean) FROM PUBLIC;

      -- Private issuance/read authority. No browser clocks, learner IDs,
      -- arbitrary scenario selectors or score inputs. Read reauthorizes
      -- every time and is the future trusted verifier's source definition.
      CREATE FUNCTION hub.training_passing_run(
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
            IF EXISTS(SELECT 1 FROM hub.training_passing_runs WHERE learner_id=v_assignment.learner_id AND expires_at>v_now)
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
      REVOKE ALL ON FUNCTION hub.training_passing_run(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_passing_runs) OR EXISTS(SELECT 1 FROM hub.training_passing_unit_mappings)
          THEN RAISE EXCEPTION 'training_game_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.training_passing_run(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,uuid);
      DROP FUNCTION hub.admin_map_training_passing_unit(text,uuid,uuid,uuid,boolean);
      DROP TABLE hub.training_passing_runs;
      DROP TABLE hub.training_passing_unit_mappings;
      ALTER TABLE hub.training_delivery_release DROP COLUMN passing_game_enabled;
      """);
}
