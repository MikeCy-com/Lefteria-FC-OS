using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203153000_TrainingHubPassingHistory")]
public sealed class TrainingHubPassingHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Owner-only internal evidence projection. No new personal data is
      -- stored, no raw commands are recovered, no worker or client grant.
      CREATE FUNCTION hub.read_training_passing_history(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $history$
      DECLARE v_enrollment jsonb;v_learner uuid;v_now timestamptz;v_result jsonb;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS NULL OR _role NOT IN ('player','fan')
          THEN RAISE EXCEPTION 'training_game_history_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.passing_game_enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_game_history_disabled' USING ERRCODE='55000'; END IF;
        -- Resolve current academy membership/paid fan entitlement via the
        -- same authoritative enrollment path, never a supplied learner ID.
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          THEN RAISE EXCEPTION 'training_game_history_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        v_now:=clock_timestamp();
        IF v_learner IS NULL OR _expires<=v_now
          THEN RAISE EXCEPTION 'training_game_history_denied' USING ERRCODE='42501'; END IF;
        -- The last 30 days and 100 closed runs are an internal projection
        -- window, not a deletion policy. Open runs never count as evidence.
        WITH recent AS MATERIALIZED (
          SELECT run.scenario_version_id,res.rule_version,res.completed_at,res.opportunities,
            res.received,res.intercepted,res.decision_points,res.execution_points
          FROM hub.training_passing_runs run
          JOIN hub.training_passing_results res ON res.run_id=run.id
          JOIN hub.training_learner_units unit ON unit.id=run.assignment_id
            AND unit.unit_version_id=run.unit_version_id AND unit.learner_id=run.learner_id
          WHERE run.learner_id=v_learner AND run.issued_at>=v_now-interval '31 days'
            AND res.completed_at>=v_now-interval '30 days' AND res.completed_at<=v_now
          ORDER BY res.completed_at DESC,run.id DESC LIMIT 100
        ), grouped AS (
          SELECT scenario_version_id,rule_version,count(*)::integer AS completed_runs,
            count(*) FILTER(WHERE opportunities>=5)::integer AS substantial_runs,
            sum(opportunities)::integer AS opportunities,sum(received)::integer AS received,
            sum(intercepted)::integer AS intercepted,sum(decision_points)::integer AS decision_points,
            sum(execution_points)::integer AS execution_points,max(completed_at) AS latest_at
          FROM recent GROUP BY scenario_version_id,rule_version
        )
        SELECT jsonb_build_object('status','available','window_days',30,
          'sample_limit',100,'samples',coalesce(jsonb_agg(jsonb_build_object(
            'scenario_version_id',scenario_version_id,'rule_version',rule_version,
            'completed_runs',completed_runs,'substantial_runs',substantial_runs,
            'opportunities',opportunities,'received',received,'intercepted',intercepted,
            'decision_points',decision_points,'execution_points',execution_points,
            'evidence_status',CASE WHEN opportunities>=5 AND completed_runs>=2 THEN 'sufficient' ELSE 'insufficient' END,
            'decision_percent',CASE WHEN opportunities>=5 AND completed_runs>=2
              THEN round(100.0*decision_points/(2*opportunities))::integer ELSE NULL END,
            'execution_percent',CASE WHEN opportunities>=5 AND completed_runs>=2
              THEN round(100.0*execution_points/(2*opportunities))::integer ELSE NULL END
          ) ORDER BY latest_at DESC,scenario_version_id,rule_version),'[]'::jsonb))
        INTO v_result FROM grouped;
        RETURN v_result;
      END $history$;
      REVOKE ALL ON FUNCTION hub.read_training_passing_history(uuid,bigint,uuid,text,text,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.read_training_passing_history(uuid,bigint,uuid,text,text,timestamptz);
      """);
}
