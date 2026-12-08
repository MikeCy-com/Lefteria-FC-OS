using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209120500_TrainingHubAcademyContinuationPreparationOperator")]
public sealed class TrainingHubAcademyContinuationPreparationOperator : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- The two Academy-specific continuation prerequisites have one reviewed
      -- OFF/OFF -> ON/ON transition. No configuration or evidence is seeded.
      CREATE TABLE hub.training_academy_continuation_preparation_events (
        singleton boolean PRIMARY KEY CHECK(singleton),
        approval_reference uuid NOT NULL UNIQUE CHECK(approval_reference<>'00000000-0000-0000-0000-000000000000'),
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        actor_session_id uuid NOT NULL,
        base_approved_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        base_approved_at timestamptz NOT NULL CHECK(isfinite(base_approved_at)),
        decided_at timestamptz NOT NULL CHECK(isfinite(decided_at)),
        CHECK(base_approved_at<=decided_at)
      );
      ALTER TABLE hub.training_academy_continuation_preparation_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_academy_continuation_preparation_events FROM PUBLIC;
      CREATE TRIGGER training_academy_continuation_preparation_immutable BEFORE UPDATE OR DELETE
        ON hub.training_academy_continuation_preparation_events
        FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_academy_continuation_preparation_no_truncate BEFORE TRUNCATE
        ON hub.training_academy_continuation_preparation_events
        FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.admin_manage_training_academy_continuation_preparation(
        _digest text,_operation text,_approval uuid,_attested boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $desk$
      DECLARE
        v_owner CONSTANT text:='lefteria_fc_academy';
        v_actor uuid;v_role text;v_session uuid;v_now timestamptz;
        v_release hub.training_delivery_release%ROWTYPE;
        v_evidence hub.training_academy_continuation_preparation_events%ROWTYPE;
        v_reviewer_current boolean:=false;v_status text;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role FROM club.authorize_admin_football(_digest,v_owner);
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'academy_continuation_preparation_denied' USING ERRCODE='42501'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('inspect','prepare')
          OR (_operation='inspect' AND (_approval IS NOT NULL OR _attested IS NOT NULL))
          OR (_operation='prepare' AND (_approval IS NULL OR _approval='00000000-0000-0000-0000-000000000000'
            OR _attested IS DISTINCT FROM true))
          THEN RAISE EXCEPTION 'academy_continuation_preparation_invalid' USING ERRCODE='22023'; END IF;
        IF current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'academy_continuation_preparation_stale' USING ERRCODE='40001'; END IF;

        IF _operation='prepare' THEN
          SELECT * INTO v_release FROM hub.training_delivery_release WHERE singleton FOR UPDATE;
        ELSE
          SELECT * INTO v_release FROM hub.training_delivery_release WHERE singleton FOR SHARE;
        END IF;
        SELECT * INTO v_evidence FROM hub.training_academy_continuation_preparation_events WHERE singleton;
        v_status:=CASE
          WHEN v_release.singleton IS NULL THEN 'unavailable'
          WHEN v_release.academy_lesson_start_enabled<>v_release.academy_lesson_continuation_finish_enabled THEN 'mixed'
          WHEN v_release.academy_lesson_start_enabled AND v_evidence.singleton
            AND v_evidence.base_approved_by=v_release.approved_by AND v_evidence.base_approved_at=v_release.approved_at
            THEN 'prepared'
          WHEN v_release.academy_lesson_start_enabled OR v_evidence.singleton THEN 'inconsistent'
          ELSE 'unprepared'
        END;

        IF _operation='prepare' AND v_release.singleton IS NOT NULL THEN
          -- Hold the global delivery review authority across the CAS, without
          -- changing its approval, release state or any other Academy option.
          PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g
            ON g.admin_account_id=a.id AND g.organization_id=v_owner
            WHERE a.id=v_release.approved_by AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            FOR SHARE OF a,g;
          v_reviewer_current:=FOUND;
        END IF;

        -- The gate and reviewer locks may wait. Refresh the exact current
        -- actor and sample server time after all potentially blocking locks.
        PERFORM 1 FROM club.authorize_admin_football(_digest,v_owner)
          WHERE actor_id=v_actor AND account_role='super_admin';
        IF NOT FOUND THEN RAISE EXCEPTION 'academy_continuation_preparation_denied' USING ERRCODE='42501'; END IF;
        v_now:=clock_timestamp();
        SELECT s.id INTO STRICT v_session FROM identity.admin_sessions s
          WHERE s.token_digest=_digest AND s.admin_account_id=v_actor AND s.revoked_at IS NULL AND s.expires_at>v_now;

        IF _operation='prepare' THEN
          IF v_status='unavailable' OR NOT v_release.enabled OR NOT v_reviewer_current OR NOT isfinite(v_release.approved_at)
            OR v_release.approved_at>v_now OR v_release.academy_youth_cutoff_enabled
            THEN RAISE EXCEPTION 'academy_continuation_preparation_unavailable' USING ERRCODE='55000'; END IF;
          IF v_status<>'unprepared'
            THEN RAISE EXCEPTION 'academy_continuation_preparation_stale' USING ERRCODE='40001'; END IF;
          INSERT INTO hub.training_academy_continuation_preparation_events
            (singleton,approval_reference,actor_id,actor_session_id,base_approved_by,base_approved_at,decided_at)
          VALUES(true,_approval,v_actor,v_session,v_release.approved_by,v_release.approved_at,v_now);
          UPDATE hub.training_delivery_release
            SET academy_lesson_start_enabled=true,academy_lesson_continuation_finish_enabled=true
            WHERE singleton AND enabled AND NOT academy_lesson_start_enabled
              AND NOT academy_lesson_continuation_finish_enabled AND NOT academy_youth_cutoff_enabled
            RETURNING * INTO STRICT v_release;
          v_status:='prepared';
        END IF;

        RETURN jsonb_build_object('status',v_status,
          'lesson_start_enabled',coalesce(v_release.academy_lesson_start_enabled,false),
          'continuation_finish_enabled',coalesce(v_release.academy_lesson_continuation_finish_enabled,false),
          'youth_cutoff_enabled',coalesce(v_release.academy_youth_cutoff_enabled,false));
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'academy_continuation_preparation_denied' USING ERRCODE='42501';
      END $desk$;
      REVOKE ALL ON FUNCTION hub.admin_manage_training_academy_continuation_preparation(text,text,uuid,boolean) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
      LOCK TABLE hub.training_academy_continuation_preparation_events IN ACCESS EXCLUSIVE MODE;
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_academy_continuation_preparation_events)
          THEN RAISE EXCEPTION 'academy_continuation_preparation_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.admin_manage_training_academy_continuation_preparation(text,text,uuid,boolean);
      DROP TABLE hub.training_academy_continuation_preparation_events;
      """);
}
