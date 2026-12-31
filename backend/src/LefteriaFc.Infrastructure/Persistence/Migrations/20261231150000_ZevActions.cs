using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Three typed, owner-initiated business actions. The receipt and
/// underlying database operation commit together. No model or worker authority.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261231150000_ZevActions")]
public sealed class ZevActions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.action_control(singleton boolean PRIMARY KEY CHECK(singleton));
        INSERT INTO zev.action_control VALUES(true);
        CREATE TABLE zev.action_receipts(
          id uuid PRIMARY KEY CHECK(id<>'00000000-0000-0000-0000-000000000000'),
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          plan_id uuid REFERENCES zev.brain_plans(id) ON DELETE RESTRICT,
          action text NOT NULL CHECK(action IN ('academy_fee_report','footvers_safety_report','playerx_draft')),
          month date,
          agent text,
          expected_revision bigint,
          created_at timestamptz NOT NULL CHECK(isfinite(created_at)),
          payload jsonb NOT NULL CHECK(jsonb_typeof(payload)='object'),
          CHECK ((action='academy_fee_report' AND month IS NOT NULL AND
                month BETWEEN DATE '2020-01-01' AND DATE '2100-12-01' AND EXTRACT(day FROM month)=1
                AND agent IS NULL AND expected_revision IS NULL) OR
            (action='footvers_safety_report' AND month IS NULL AND agent IS NULL AND expected_revision IS NULL) OR
            (action='playerx_draft' AND month IS NULL AND agent IS NOT NULL AND
                agent IN ('confidence','teamwork','resilience','learning','wellbeing','passing_decisions','passing_execution')
                AND expected_revision IS NOT NULL AND expected_revision BETWEEN 1 AND 9007199254740990))
        );
        CREATE INDEX ix_zev_action_actor_recent ON zev.action_receipts(actor_id,created_at DESC,id);
        ALTER TABLE zev.action_control ENABLE ROW LEVEL SECURITY;
        ALTER TABLE zev.action_receipts ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.action_control,zev.action_receipts FROM PUBLIC;

        CREATE FUNCTION zev.action_receipt_row(_id uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('id',r.id,'plan_id',r.plan_id,'action',r.action,
            'month',r.month,'agent',r.agent,'expected_revision',r.expected_revision,
            'created_at',r.created_at,'fees',CASE WHEN r.action='academy_fee_report' THEN r.payload ELSE NULL END,
            'safety',CASE WHEN r.action='footvers_safety_report' THEN r.payload ELSE NULL END,
            'draft',CASE WHEN r.action='playerx_draft' THEN r.payload ELSE NULL END)
          FROM zev.action_receipts r WHERE r.id=_id;
        $row$;

        CREATE FUNCTION zev.admin_read_actions(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE actor uuid; result jsonb;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          SELECT jsonb_build_object('total',(SELECT count(*) FROM zev.action_receipts WHERE actor_id=actor),
            'receipts',coalesce((SELECT jsonb_agg(zev.action_receipt_row(id) ORDER BY created_at DESC,id)
              FROM (SELECT id,created_at FROM zev.action_receipts WHERE actor_id=actor
                    ORDER BY created_at DESC,id LIMIT 30) rows),'[]'::jsonb)) INTO result;
          RETURN result;
        END $read$;

        CREATE FUNCTION zev.admin_execute_action(_digest text,_id uuid,_plan uuid,_action text,
          _month date,_agent text,_expected bigint,_confirmed boolean) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $execute$
        DECLARE actor uuid; previous zev.action_receipts%ROWTYPE; goal_name text; raw jsonb;
          result jsonb; run_row jsonb; agent_row jsonb;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL OR _id='00000000-0000-0000-0000-000000000000'
            OR _action IS NULL OR _confirmed IS NULL
            OR (_plan IS NOT NULL AND _plan='00000000-0000-0000-0000-000000000000')
            OR NOT (CASE _action
              WHEN 'academy_fee_report' THEN _month IS NOT NULL AND
                _month BETWEEN DATE '2020-01-01' AND DATE '2100-12-01' AND EXTRACT(day FROM _month)=1
                AND _agent IS NULL AND _expected IS NULL AND NOT _confirmed
              WHEN 'footvers_safety_report' THEN _month IS NULL AND _agent IS NULL AND _expected IS NULL AND NOT _confirmed
              WHEN 'playerx_draft' THEN _month IS NULL AND _agent IS NOT NULL AND
                _agent IN ('confidence','teamwork','resilience','learning','wellbeing','passing_decisions','passing_execution')
                AND _expected IS NOT NULL AND _expected BETWEEN 1 AND 9007199254740990 AND _confirmed
              ELSE false END)
          THEN RAISE EXCEPTION 'zev_invalid_action' USING ERRCODE='22023'; END IF;
          goal_name:=CASE _action WHEN 'academy_fee_report' THEN 'club_finance'
            WHEN 'footvers_safety_report' THEN 'footvers_review' WHEN 'playerx_draft' THEN 'playerx_content' END;
          IF _plan IS NOT NULL AND NOT EXISTS(SELECT 1 FROM zev.brain_plans WHERE id=_plan AND goal=goal_name)
            THEN RAISE EXCEPTION 'zev_action_plan_mismatch' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.action_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_action_control_missing'; END IF;
          SELECT * INTO previous FROM zev.action_receipts WHERE id=_id;
          IF FOUND THEN
            IF previous.actor_id<>actor OR previous.action<>_action OR
              previous.plan_id IS DISTINCT FROM _plan OR previous.month IS DISTINCT FROM _month OR
              previous.agent IS DISTINCT FROM _agent OR previous.expected_revision IS DISTINCT FROM _expected
              THEN RAISE EXCEPTION 'zev_action_id_conflict' USING ERRCODE='23505'; END IF;
            RETURN zev.action_receipt_row(_id);
          END IF;
          IF (SELECT count(*) FROM zev.action_receipts)>=10000 THEN
            RAISE EXCEPTION 'zev_action_capacity' USING ERRCODE='55000'; END IF;

          CASE _action
          WHEN 'academy_fee_report' THEN
            -- Existing whole-organization accounting authority, not a second
            -- financial calculation. Keep only the two monthly ledger summaries.
            raw:=finance.read_admin_accounting_overview(_digest,'lefteria_fc_academy',_month);
            IF raw->>'organization_id' IS DISTINCT FROM 'lefteria_fc_academy' OR
               raw->>'month' IS DISTINCT FROM _month::text OR raw->>'currency' IS DISTINCT FROM 'EUR' OR
               jsonb_typeof(raw->'academy_training_fees') IS DISTINCT FROM 'object' OR
               jsonb_typeof(raw->'general_charges') IS DISTINCT FROM 'object'
              THEN RAISE EXCEPTION 'zev_invalid_finance_projection'; END IF;
            result:=jsonb_build_object('currency','EUR',
              'training',jsonb_build_object(
                'issued_count',raw#>'{academy_training_fees,issued_count}',
                'cancelled_count',raw#>'{academy_training_fees,cancelled_count}',
                'cancelled_cents',raw#>'{academy_training_fees,cancelled_cents}',
                'issued_cents',raw#>'{academy_training_fees,issued_cents}',
                'paid_cents',raw#>'{academy_training_fees,paid_cents}',
                'open_cents',raw#>'{academy_training_fees,open_cents}',
                'review_cents',raw#>'{academy_training_fees,review_cents}'),
              'general',jsonb_build_object(
                'issued_count',raw#>'{general_charges,issued_count}',
                'issued_cents',raw#>'{general_charges,issued_cents}',
                'collected_cents',raw#>'{general_charges,collected_cents}',
                'outstanding_cents',raw#>'{general_charges,outstanding_cents}',
                'overdue_count',raw#>'{general_charges,overdue_count}'));
          WHEN 'footvers_safety_report' THEN
            -- Reuse the safety inbox scope; never retain posts, IDs, case
            -- contents, signals or moderator assignments in ZEV.
            raw:=club.footvers_safety_inbox(_digest,'lefteria_fc','overview',NULL);
            IF jsonb_typeof(raw) IS DISTINCT FROM 'object' OR
               NOT (raw ?& ARRAY['total','urgent','unassigned'])
              THEN RAISE EXCEPTION 'zev_invalid_safety_projection'; END IF;
            result:=jsonb_build_object('total',raw->'total','urgent',raw->'urgent','unassigned',raw->'unassigned');
          WHEN 'playerx_draft' THEN
            -- Existing agent owns age, language, pending checks, revision,
            -- education quota and publication boundary. Reuse the request ID.
            raw:=hub.run_playerx_agent(_digest,'lefteria_fc_academy',_agent,_expected,_id);
            IF raw->>'organization_id' IS DISTINCT FROM 'lefteria_fc_academy'
              THEN RAISE EXCEPTION 'zev_invalid_playerx_projection'; END IF;
            SELECT a INTO agent_row FROM jsonb_array_elements(raw->'agents') a WHERE a->>'agent'=_agent;
            SELECT r INTO run_row FROM jsonb_array_elements(agent_row->'runs') r WHERE r->>'run_id'=_id::text;
            IF run_row IS NULL OR run_row->>'status' IS DISTINCT FROM 'pending' OR
              (agent_row->>'revision')::bigint IS DISTINCT FROM _expected+1
              THEN RAISE EXCEPTION 'zev_invalid_draft_receipt'; END IF;
            result:=jsonb_build_object('brief_id',_id,'status','pending',
              'agent_revision',agent_row->'revision','age_min',run_row->'age_min','age_max',run_row->'age_max',
              'language',run_row->'language');
          END CASE;
          INSERT INTO zev.action_receipts(id,actor_id,plan_id,action,month,agent,expected_revision,created_at,payload)
            VALUES(_id,actor,_plan,_action,_month,_agent,_expected,clock_timestamp(),result);
          RETURN zev.action_receipt_row(_id);
        END $execute$;

        REVOKE ALL ON FUNCTION zev.action_receipt_row(uuid),zev.admin_read_actions(text),
          zev.admin_execute_action(text,uuid,uuid,text,date,text,bigint,boolean) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.action_control,zev.action_receipts IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.action_receipts) THEN
            RAISE EXCEPTION 'zev_action_history_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.admin_execute_action(text,uuid,uuid,text,date,text,bigint,boolean);
        DROP FUNCTION zev.admin_read_actions(text);
        DROP FUNCTION zev.action_receipt_row(uuid);
        DROP TABLE zev.action_receipts,zev.action_control;
        """);
}
