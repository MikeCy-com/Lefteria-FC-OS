using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209120600_TrainingHubAcademyYouthCutoffOperator")]
public sealed class TrainingHubAcademyYouthCutoffOperator : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- A distinct recorded Academy decision. Creating this table and function
      -- does not initialize or enable delivery, or expose a WebAdmin capability.
      CREATE TABLE hub.training_academy_youth_cutoff_decision (
        singleton boolean PRIMARY KEY CHECK(singleton),
        decision_reference uuid NOT NULL CHECK(decision_reference<>'00000000-0000-0000-0000-000000000000'),
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        actor_session_id uuid NOT NULL,
        occurred_at timestamptz NOT NULL CHECK(isfinite(occurred_at))
      );
      ALTER TABLE hub.training_academy_youth_cutoff_decision ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON TABLE hub.training_academy_youth_cutoff_decision FROM PUBLIC;
      CREATE TRIGGER training_academy_youth_cutoff_decision_immutable BEFORE UPDATE OR DELETE
        ON hub.training_academy_youth_cutoff_decision FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_academy_youth_cutoff_decision_no_truncate BEFORE TRUNCATE
        ON hub.training_academy_youth_cutoff_decision FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.admin_manage_training_academy_youth_cutoff(
        _digest text,_operation text,_expected_enabled boolean,_decision_reference uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $cutoff$
      DECLARE
        v_owner CONSTANT text:='lefteria_fc_academy';
        v_actor uuid;v_role text;v_session uuid;v_now timestamptz;
        v_release hub.training_delivery_release%ROWTYPE;
        v_present boolean;
        v_preparation hub.training_academy_continuation_preparation_events%ROWTYPE;
        v_reviewer uuid;v_reviewer_count integer:=0;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role FROM club.authorize_admin_football(_digest,v_owner);
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'academy_youth_cutoff_denied' USING ERRCODE='42501'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('inspect','enable')
          OR (_operation='inspect' AND (_expected_enabled IS NOT NULL OR _decision_reference IS NOT NULL))
          OR (_operation='enable' AND (_expected_enabled IS DISTINCT FROM false
            OR _decision_reference IS NULL OR _decision_reference='00000000-0000-0000-0000-000000000000'))
          THEN RAISE EXCEPTION 'academy_youth_cutoff_invalid' USING ERRCODE='22023'; END IF;
        IF current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'academy_youth_cutoff_stale' USING ERRCODE='40001'; END IF;

        -- The existing release singleton is the write serialization point.
        -- Never initialize it or wait for a learner advisory lock here.
        IF _operation='enable' THEN
          SELECT * INTO v_release FROM hub.training_delivery_release WHERE singleton FOR UPDATE;
        ELSE
          SELECT * INTO v_release FROM hub.training_delivery_release WHERE singleton FOR SHARE;
        END IF;
        v_present:=FOUND;

        -- The existing authorization holds current actor/session/grant locks;
        -- reauthorize after the release lock wait before interpreting state.
        SELECT actor_id,account_role INTO STRICT v_actor,v_role FROM club.authorize_admin_football(_digest,v_owner);
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'academy_youth_cutoff_denied' USING ERRCODE='42501'; END IF;
        v_now:=clock_timestamp();
        SELECT s.id INTO STRICT v_session FROM identity.admin_sessions s
          WHERE s.token_digest=_digest AND s.admin_account_id=v_actor AND s.revoked_at IS NULL AND s.expires_at>v_now;

        IF _operation='enable' THEN
          IF NOT v_present OR v_release.academy_youth_cutoff_enabled IS DISTINCT FROM _expected_enabled
            OR v_release.enabled IS DISTINCT FROM true
            OR NOT isfinite(v_release.approved_at) OR v_release.approved_at>v_now
            OR v_release.academy_lesson_start_enabled IS DISTINCT FROM true
            OR v_release.academy_lesson_continuation_finish_enabled IS DISTINCT FROM true
            OR v_release.academy_youth_cutoff_approved_by IS NOT NULL
            OR v_release.academy_youth_cutoff_approved_at IS NOT NULL
            OR EXISTS (SELECT 1 FROM hub.training_academy_youth_cutoff_decision WHERE singleton)
            THEN RAISE EXCEPTION 'academy_youth_cutoff_stale' USING ERRCODE='40001'; END IF;
          -- Raw ON/ON flags are insufficient. Retain the immutable
          -- preparation decision for the current base approval and require
          -- a distinct cutoff decision. This never writes the prep ledger.
          SELECT * INTO v_preparation FROM hub.training_academy_continuation_preparation_events
            WHERE singleton FOR SHARE;
          IF NOT FOUND OR v_preparation.approval_reference=_decision_reference
            OR v_preparation.base_approved_by IS DISTINCT FROM v_release.approved_by
            OR v_preparation.base_approved_at IS DISTINCT FROM v_release.approved_at
            OR v_preparation.decided_at<v_release.approved_at
            THEN RAISE EXCEPTION 'academy_youth_cutoff_stale' USING ERRCODE='40001'; END IF;
          -- Continued lessons require the already-approved base delivery
          -- release and its current reviewer. Hold the preparation authority
          -- too, in a consistent order, without updating either approval.
          FOR v_reviewer IN
            SELECT a.id FROM identity.admin_accounts a JOIN identity.admin_organization_grants g
              ON g.admin_account_id=a.id AND g.organization_id=v_owner
              WHERE a.id IN (v_release.approved_by,v_preparation.actor_id)
                AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
              ORDER BY a.id FOR SHARE OF a,g
          LOOP
            v_reviewer_count:=v_reviewer_count+1;
          END LOOP;
          IF v_reviewer_count<>(CASE WHEN v_release.approved_by=v_preparation.actor_id THEN 1 ELSE 2 END)
            THEN RAISE EXCEPTION 'academy_youth_cutoff_stale' USING ERRCODE='40001'; END IF;
          -- The evidence/reviewer locks may wait. Refresh current session
          -- authority and capture the cutoff timestamp after all those waits.
          SELECT actor_id,account_role INTO STRICT v_actor,v_role FROM club.authorize_admin_football(_digest,v_owner);
          IF v_role IS DISTINCT FROM 'super_admin'
            THEN RAISE EXCEPTION 'academy_youth_cutoff_denied' USING ERRCODE='42501'; END IF;
          v_now:=clock_timestamp();
          SELECT s.id INTO STRICT v_session FROM identity.admin_sessions s
            WHERE s.token_digest=_digest AND s.admin_account_id=v_actor AND s.revoked_at IS NULL AND s.expires_at>v_now;
          IF v_preparation.decided_at>v_now
            THEN RAISE EXCEPTION 'academy_youth_cutoff_stale' USING ERRCODE='40001'; END IF;
          UPDATE hub.training_delivery_release
            SET academy_youth_cutoff_enabled=true, academy_youth_cutoff_approved_by=v_actor,
                academy_youth_cutoff_approved_at=v_now
            WHERE singleton AND academy_youth_cutoff_enabled IS FALSE
            RETURNING * INTO STRICT v_release;
          INSERT INTO hub.training_academy_youth_cutoff_decision
            (singleton,decision_reference,actor_id,actor_session_id,occurred_at)
            VALUES(true,_decision_reference,v_actor,v_session,v_now);
        END IF;

        -- Do not call the runtime cutoff reader: its deny-on-revoked historical
        -- approval must not prevent a current operator from inspecting state.
        RETURN jsonb_build_object('status',CASE WHEN NOT v_present THEN 'missing'
          WHEN v_release.academy_youth_cutoff_enabled THEN 'enabled' ELSE 'disabled' END,
          'recorded', EXISTS (SELECT 1 FROM hub.training_academy_youth_cutoff_decision d
            WHERE d.singleton AND d.actor_id=v_release.academy_youth_cutoff_approved_by
              AND d.occurred_at=v_release.academy_youth_cutoff_approved_at));
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'academy_youth_cutoff_denied' USING ERRCODE='42501';
      END $cutoff$;
      REVOKE ALL ON FUNCTION hub.admin_manage_training_academy_youth_cutoff(text,text,boolean,uuid) FROM PUBLIC;
      """);

    // Never use infrastructure rollback to turn a live youth cutoff back off.
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
      LOCK TABLE hub.training_academy_youth_cutoff_decision IN ACCESS EXCLUSIVE MODE;
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_delivery_release WHERE academy_youth_cutoff_enabled)
          OR EXISTS(SELECT 1 FROM hub.training_academy_youth_cutoff_decision)
          THEN RAISE EXCEPTION 'academy_youth_cutoff_decision_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.admin_manage_training_academy_youth_cutoff(text,text,boolean,uuid);
      DROP TABLE hub.training_academy_youth_cutoff_decision;
      """);
}
