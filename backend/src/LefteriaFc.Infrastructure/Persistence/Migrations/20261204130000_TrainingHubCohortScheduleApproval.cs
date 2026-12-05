using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204130000_TrainingHubCohortScheduleApproval")]
public sealed class TrainingHubCohortScheduleApproval : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE TABLE hub.training_cohort_schedule_revocations(
        release_revision integer PRIMARY KEY REFERENCES hub.training_cohort_schedule_approvals(release_revision) ON DELETE RESTRICT,
        revoked_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        approval_reference uuid NOT NULL UNIQUE CHECK(approval_reference<>'00000000-0000-0000-0000-000000000000'),
        revoked_at timestamptz NOT NULL DEFAULT clock_timestamp()
      );
      ALTER TABLE hub.training_cohort_schedule_revocations ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_cohort_schedule_revocations FROM PUBLIC;
      CREATE TRIGGER training_cohort_schedule_revocation_immutable BEFORE UPDATE OR DELETE
        ON hub.training_cohort_schedule_revocations FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.admin_manage_training_cohort_schedule(
        _digest text,_operation text,_revision integer,_reference uuid,_attested boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $approval$
      DECLARE v_actor uuid;v_role text;v_revision integer;v_approval text;v_eligible boolean;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'training_cohort_schedule_denied' USING ERRCODE='42501'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('read','approve','revoke')
          OR (_operation='read' AND (_revision IS NOT NULL OR _reference IS NOT NULL OR _attested IS NOT NULL))
          OR (_operation<>'read' AND (_revision IS NULL OR _revision<1 OR _reference IS NULL
            OR _reference='00000000-0000-0000-0000-000000000000' OR _attested IS DISTINCT FROM true))
          THEN RAISE EXCEPTION 'training_cohort_schedule_invalid' USING ERRCODE='22023'; END IF;
        -- Serialize decisions with the scheduler's live delivery row lock.
        IF _operation='read' THEN
          SELECT cohort_demand_revision INTO v_revision FROM hub.training_delivery_release WHERE singleton FOR SHARE;
        ELSE
          SELECT cohort_demand_revision INTO v_revision FROM hub.training_delivery_release WHERE singleton FOR UPDATE;
        END IF;
        IF NOT FOUND THEN
          IF _operation<>'read' THEN RAISE EXCEPTION 'training_cohort_schedule_unavailable' USING ERRCODE='55000'; END IF;
          RETURN '{"status":"unavailable","release_revision":0,"approval":"not_approved","eligible":false,"evaluated_today":false}'::jsonb;
        END IF;
        IF _operation<>'read' AND _revision<>v_revision
          THEN RAISE EXCEPTION 'training_cohort_schedule_stale' USING ERRCODE='40001'; END IF;
        v_approval:=CASE WHEN EXISTS(SELECT 1 FROM hub.training_cohort_schedule_revocations WHERE release_revision=v_revision)
          THEN 'revoked' WHEN EXISTS(SELECT 1 FROM hub.training_cohort_schedule_approvals WHERE release_revision=v_revision)
          THEN 'approved' ELSE 'not_approved' END;
        IF _operation='approve' THEN
          IF v_approval<>'not_approved' THEN RAISE EXCEPTION 'training_cohort_schedule_decision_exists' USING ERRCODE='22023'; END IF;
          IF NOT hub.training_cohort_release_current() THEN RAISE EXCEPTION 'training_cohort_schedule_unavailable' USING ERRCODE='55000'; END IF;
          IF EXISTS(SELECT 1 FROM hub.training_cohort_schedule_revocations WHERE approval_reference=_reference)
            THEN RAISE EXCEPTION 'training_cohort_schedule_reference_used' USING ERRCODE='23505'; END IF;
          INSERT INTO hub.training_cohort_schedule_approvals(release_revision,approved_by,approval_reference)
            VALUES(v_revision,v_actor,_reference);
          v_approval:='approved';
        ELSIF _operation='revoke' THEN
          IF v_approval<>'approved' THEN RAISE EXCEPTION 'training_cohort_schedule_decision_exists' USING ERRCODE='22023'; END IF;
          IF EXISTS(SELECT 1 FROM hub.training_cohort_schedule_approvals WHERE approval_reference=_reference)
            THEN RAISE EXCEPTION 'training_cohort_schedule_reference_used' USING ERRCODE='23505'; END IF;
          INSERT INTO hub.training_cohort_schedule_revocations(release_revision,revoked_by,approval_reference)
            VALUES(v_revision,v_actor,_reference);
          v_approval:='revoked';
        END IF;
        v_eligible:=v_approval='approved' AND hub.training_cohort_release_current() AND EXISTS(
          SELECT 1 FROM hub.training_cohort_schedule_approvals s
          JOIN identity.admin_accounts a ON a.id=s.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE s.release_revision=v_revision AND s.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending);
        RETURN jsonb_build_object('status','available','release_revision',v_revision,'approval',v_approval,
          'eligible',v_eligible,'evaluated_today',EXISTS(SELECT 1 FROM hub.training_cohort_schedule_runs
            WHERE run_day=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date));
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_cohort_schedule_denied' USING ERRCODE='42501';
      END $approval$;
      REVOKE ALL ON FUNCTION hub.admin_manage_training_cohort_schedule(text,text,integer,uuid,boolean) FROM PUBLIC;

      CREATE OR REPLACE FUNCTION hub.run_training_cohort_schedule()
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $schedule$
      DECLARE v_day date;v_week date;v_revision integer;v_actor uuid;v_policy integer;
        v_cohort record;v_result jsonb;v_queued integer:=0;
      BEGIN
        -- Lock release authority first, including the live safeguarding gate.
        IF NOT hub.training_cohort_release_current() THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
        SELECT d.cohort_demand_revision,a.id INTO STRICT v_revision,v_actor
          FROM hub.training_delivery_release d
          JOIN hub.training_cohort_schedule_approvals s ON s.release_revision=d.cohort_demand_revision
          JOIN identity.admin_accounts a ON a.id=s.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE d.singleton AND s.approved_at<=clock_timestamp()
            AND NOT EXISTS(SELECT 1 FROM hub.training_cohort_schedule_revocations r WHERE r.release_revision=s.release_revision)
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
          FOR SHARE OF d,s,a,g;
        SELECT p.version INTO STRICT v_policy FROM hub.training_age_policies p
          JOIN identity.admin_accounts a ON a.id=p.reviewed_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE p.enabled AND (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date BETWEEN p.season_start AND p.season_end
            AND p.reviewed_at<=clock_timestamp() AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
          FOR SHARE OF p,a,g;
        IF (SELECT count(*) FROM hub.training_age_policy_bands WHERE policy_version=v_policy)<>13
          THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
        v_day:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        v_week:=date_trunc('week',v_day::timestamp)::date;
        -- One atomic daily sweep, even with multiple scheduler instances.
        IF NOT pg_try_advisory_xact_lock(hashtextextended('training-cohort-daily-schedule',0))
          THEN RETURN '{"status":"busy"}'::jsonb; END IF;
        IF EXISTS(SELECT 1 FROM hub.training_cohort_schedule_runs WHERE run_day=v_day)
          THEN RETURN '{"status":"already_evaluated"}'::jsonb; END IF;
        DELETE FROM hub.training_cohort_demand_signals WHERE week_start<v_week;
        -- At most seven bands × two locales × two focuses; threshold,
        -- current material checks and weekly idempotency are shared with
        -- the manual request path. No per-learner data leaves this function.
        FOR v_cohort IN
          SELECT DISTINCT age_band,locale,focus FROM hub.training_cohort_demand_signals
          WHERE week_start=v_week AND policy_version=v_policy
          ORDER BY age_band,locale,focus
        LOOP
          v_result:=hub.queue_training_cohort_brief_internal(v_actor,NULL,v_cohort.age_band,v_cohort.locale,v_cohort.focus);
          IF v_result->>'status'='queued' THEN v_queued:=v_queued+1;
          ELSIF v_result->>'status' NOT IN ('already_requested','insufficient_demand','material_available','unavailable')
            OR v_result->>'status' IS NULL
          THEN RAISE EXCEPTION 'training_cohort_schedule_unavailable' USING ERRCODE='55000'; END IF;
        END LOOP;
        -- Do not commit across the day boundary. A retry will use the
        -- current date and the shared weekly deduplication rules.
        IF v_day IS DISTINCT FROM (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date
          THEN RAISE EXCEPTION 'training_cohort_schedule_day_changed' USING ERRCODE='40001'; END IF;
        INSERT INTO hub.training_cohort_schedule_runs(run_day,release_revision,queued_briefs)
          VALUES(v_day,v_revision,v_queued);
        RETURN jsonb_build_object('status','evaluated','queued_briefs',v_queued);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RETURN '{"status":"disabled"}'::jsonb;
      END $schedule$;
      -- Preserve existing runtime ACL on the replaced scheduler function.
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_cohort_schedule_revocations)
          THEN RAISE EXCEPTION 'training_cohort_schedule_revocation_requires_forward_recovery'; END IF;
      END $protect$;
      CREATE OR REPLACE FUNCTION hub.run_training_cohort_schedule()
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $schedule$
      DECLARE v_day date;v_week date;v_revision integer;v_actor uuid;v_policy integer;
        v_cohort record;v_result jsonb;v_queued integer:=0;
      BEGIN
        -- Lock release authority first, including the live safeguarding gate.
        IF NOT hub.training_cohort_release_current() THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
        SELECT d.cohort_demand_revision,a.id INTO STRICT v_revision,v_actor
          FROM hub.training_delivery_release d
          JOIN hub.training_cohort_schedule_approvals s ON s.release_revision=d.cohort_demand_revision
          JOIN identity.admin_accounts a ON a.id=s.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE d.singleton AND s.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
          FOR SHARE OF d,s,a,g;
        SELECT p.version INTO STRICT v_policy FROM hub.training_age_policies p
          JOIN identity.admin_accounts a ON a.id=p.reviewed_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE p.enabled AND (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date BETWEEN p.season_start AND p.season_end
            AND p.reviewed_at<=clock_timestamp() AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
          FOR SHARE OF p,a,g;
        IF (SELECT count(*) FROM hub.training_age_policy_bands WHERE policy_version=v_policy)<>13
          THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
        v_day:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        v_week:=date_trunc('week',v_day::timestamp)::date;
        -- One atomic daily sweep, even with multiple scheduler instances.
        IF NOT pg_try_advisory_xact_lock(hashtextextended('training-cohort-daily-schedule',0))
          THEN RETURN '{"status":"busy"}'::jsonb; END IF;
        IF EXISTS(SELECT 1 FROM hub.training_cohort_schedule_runs WHERE run_day=v_day)
          THEN RETURN '{"status":"already_evaluated"}'::jsonb; END IF;
        DELETE FROM hub.training_cohort_demand_signals WHERE week_start<v_week;
        -- At most seven bands × two locales × two focuses; threshold,
        -- current material checks and weekly idempotency are shared with
        -- the manual request path. No per-learner data leaves this function.
        FOR v_cohort IN
          SELECT DISTINCT age_band,locale,focus FROM hub.training_cohort_demand_signals
          WHERE week_start=v_week AND policy_version=v_policy
          ORDER BY age_band,locale,focus
        LOOP
          v_result:=hub.queue_training_cohort_brief_internal(v_actor,NULL,v_cohort.age_band,v_cohort.locale,v_cohort.focus);
          IF v_result->>'status'='queued' THEN v_queued:=v_queued+1;
          ELSIF v_result->>'status' NOT IN ('already_requested','insufficient_demand','material_available','unavailable')
            OR v_result->>'status' IS NULL
          THEN RAISE EXCEPTION 'training_cohort_schedule_unavailable' USING ERRCODE='55000'; END IF;
        END LOOP;
        -- Do not commit across the day boundary. A retry will use the
        -- current date and the shared weekly deduplication rules.
        IF v_day IS DISTINCT FROM (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date
          THEN RAISE EXCEPTION 'training_cohort_schedule_day_changed' USING ERRCODE='40001'; END IF;
        INSERT INTO hub.training_cohort_schedule_runs(run_day,release_revision,queued_briefs)
          VALUES(v_day,v_revision,v_queued);
        RETURN jsonb_build_object('status','evaluated','queued_briefs',v_queued);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RETURN '{"status":"disabled"}'::jsonb;
      END $schedule$;
      DROP FUNCTION hub.admin_manage_training_cohort_schedule(text,text,integer,uuid,boolean);
      DROP TABLE hub.training_cohort_schedule_revocations;
      """);
}
