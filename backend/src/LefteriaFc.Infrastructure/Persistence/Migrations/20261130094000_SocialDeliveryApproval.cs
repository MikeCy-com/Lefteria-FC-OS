using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Separate content approval bound to an immutable prepared revision.
/// Approval is not a provider grant or permission to dispatch.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130094000_SocialDeliveryApproval")]
public sealed class SocialDeliveryApproval : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE TABLE marketing.social_delivery_approvals(
        organization_id text NOT NULL CHECK(organization_id IN ('lefteria_fc','lefteria_fc_academy')),
        plan_id uuid NOT NULL REFERENCES marketing.social_post_plans(id),
        plan_revision integer NOT NULL CHECK(plan_revision>0),
        approved_by uuid NOT NULL REFERENCES identity.admin_accounts(id),
        approved_at timestamptz NOT NULL DEFAULT statement_timestamp(),
        PRIMARY KEY(plan_id,plan_revision)
      );
      ALTER TABLE marketing.social_delivery_approvals ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON TABLE marketing.social_delivery_approvals FROM PUBLIC;

      CREATE OR REPLACE FUNCTION marketing.social_delivery_projection(_owner text,_plan uuid,_revision integer)
      RETURNS jsonb LANGUAGE sql STABLE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $project$
        SELECT jsonb_build_object('organization_id',_owner,'plan_id',_plan,'plan_revision',_revision,
          'dispatch_enabled',false,
          'approval_status',CASE
            WHEN NOT EXISTS(SELECT 1 FROM marketing.social_delivery_approvals a
              WHERE a.organization_id=_owner AND a.plan_id=_plan AND a.plan_revision=_revision) THEN 'unapproved'
            WHEN COALESCE(bool_and(j.state='held' AND p.revision=j.plan_revision AND NOT p.archived AND
              c.revision=j.connection_revision AND c.credential_envelope IS NOT NULL),false) THEN 'approved'
            ELSE 'stale' END,
          'jobs',COALESCE(jsonb_agg(jsonb_build_object(
            'id',j.id,'connection_id',j.connection_id,'connection_revision',j.connection_revision,
            'provider',j.provider,'caption',j.caption,'planned_at',j.planned_at,'state',j.state,
            'created_at',j.created_at,'cancelled_at',j.cancelled_at,
            'current',p.revision=j.plan_revision AND NOT p.archived AND
              c.revision=j.connection_revision AND c.credential_envelope IS NOT NULL)
            ORDER BY j.connection_id),'[]'::jsonb))
        FROM marketing.social_delivery_jobs j
        JOIN marketing.social_post_plans p ON p.id=j.plan_id AND p.organization_id=j.organization_id
        JOIN marketing.social_connections c ON c.id=j.connection_id AND c.organization_id=j.organization_id
        WHERE j.organization_id=_owner AND j.plan_id=_plan AND j.plan_revision=_revision
      $project$;

      CREATE FUNCTION marketing.approve_social_delivery_jobs(_digest text,_owner text,_plan uuid,_revision integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $approve$
      DECLARE v_actor uuid;v_session uuid;v_plan marketing.social_post_plans%ROWTYPE;
        v_job record;v_count integer:=0;
      BEGIN
        v_actor:=marketing.require_campaign_admin(_digest,_owner,true);
        IF NOT EXISTS(SELECT 1 FROM identity.admin_accounts WHERE id=v_actor AND role IN ('super_admin','manager'))
          THEN RAISE EXCEPTION 'social_approval_denied' USING ERRCODE='42501'; END IF;
        IF _plan IS NULL OR _revision IS NULL OR _revision<1
          THEN RAISE EXCEPTION 'social_approval_invalid' USING ERRCODE='22023'; END IF;
        SELECT * INTO v_plan FROM marketing.social_post_plans WHERE id=_plan AND organization_id=_owner FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'social_approval_denied' USING ERRCODE='42501'; END IF;
        IF v_plan.revision<>_revision OR v_plan.archived
          THEN RAISE EXCEPTION 'social_approval_conflict' USING ERRCODE='40001'; END IF;
        FOR v_job IN SELECT * FROM marketing.social_delivery_jobs
          WHERE organization_id=_owner AND plan_id=_plan AND plan_revision=_revision ORDER BY connection_id LOOP
          IF v_job.state<>'held' THEN RAISE EXCEPTION 'social_approval_conflict' USING ERRCODE='40001'; END IF;
          PERFORM id FROM marketing.social_connections WHERE id=v_job.connection_id AND organization_id=_owner
            AND revision=v_job.connection_revision AND credential_envelope IS NOT NULL FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'social_approval_account_conflict' USING ERRCODE='40001'; END IF;
          v_count:=v_count+1;
        END LOOP;
        IF v_count NOT BETWEEN 1 AND 12 THEN RAISE EXCEPTION 'social_approval_requires_preparation' USING ERRCODE='40001'; END IF;
        INSERT INTO marketing.social_delivery_approvals(organization_id,plan_id,plan_revision,approved_by)
          VALUES(_owner,_plan,_revision,v_actor) ON CONFLICT(plan_id,plan_revision) DO NOTHING;
        IF FOUND THEN
          SELECT id INTO v_session FROM identity.admin_sessions WHERE token_digest=_digest;
          INSERT INTO audit.security_events(id,occurred_at,actor_identity_id,device_session_id,action,outcome,subject_digest,reason_code,actor_realm)
            VALUES(gen_random_uuid(),statement_timestamp(),v_actor,v_session,'admin.social.delivery','succeeded',
              md5(_plan::text),'approved_held','admin');
        END IF;
        RETURN marketing.social_delivery_projection(_owner,_plan,_revision);
      END $approve$;
      REVOKE ALL ON FUNCTION marketing.approve_social_delivery_jobs(text,text,uuid,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM marketing.social_delivery_approvals) THEN
          RAISE EXCEPTION 'social_approval_requires_forward_recovery';
        END IF;
      END $guard$;
      DROP FUNCTION marketing.approve_social_delivery_jobs(text,text,uuid,integer);
      CREATE OR REPLACE FUNCTION marketing.social_delivery_projection(_owner text,_plan uuid,_revision integer)
      RETURNS jsonb LANGUAGE sql STABLE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $project$
        SELECT jsonb_build_object('organization_id',_owner,'plan_id',_plan,'plan_revision',_revision,
          'dispatch_enabled',false,'jobs',COALESCE(jsonb_agg(jsonb_build_object(
            'id',j.id,'connection_id',j.connection_id,'connection_revision',j.connection_revision,
            'provider',j.provider,'caption',j.caption,'planned_at',j.planned_at,'state',j.state,
            'created_at',j.created_at,'cancelled_at',j.cancelled_at,
            'current',p.revision=j.plan_revision AND NOT p.archived AND
              c.revision=j.connection_revision AND c.credential_envelope IS NOT NULL)
            ORDER BY j.connection_id),'[]'::jsonb))
        FROM marketing.social_delivery_jobs j
        JOIN marketing.social_post_plans p ON p.id=j.plan_id AND p.organization_id=j.organization_id
        JOIN marketing.social_connections c ON c.id=j.connection_id AND c.organization_id=j.organization_id
        WHERE j.organization_id=_owner AND j.plan_id=_plan AND j.plan_revision=_revision
      $project$;
      DROP TABLE marketing.social_delivery_approvals;
      """);
}
