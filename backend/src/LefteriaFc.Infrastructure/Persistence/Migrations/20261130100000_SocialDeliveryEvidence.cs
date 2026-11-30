using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Safe, read-only delivery evidence in the existing scoped projection.
/// A provider scheduling receipt does not establish publication.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130100000_SocialDeliveryEvidence")]
public sealed class SocialDeliveryEvidence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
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
          'attempted',COALESCE(bool_or(d.job_id IS NOT NULL),false),
          'jobs',COALESCE(jsonb_agg(jsonb_build_object(
            'id',j.id,'connection_id',j.connection_id,'connection_revision',j.connection_revision,
            'provider',j.provider,'caption',j.caption,'planned_at',j.planned_at,'state',j.state,
            'created_at',j.created_at,'cancelled_at',j.cancelled_at,
            'delivery_status',CASE WHEN j.state='cancelled' THEN 'cancelled'
              WHEN d.state='accepted' THEN 'provider_scheduled'
              WHEN d.state='rejected' THEN 'rejected'
              WHEN d.state='reserved' THEN 'reconciliation_required'
              WHEN d.state='unknown' THEN 'reconciliation_required'
              ELSE 'held' END,
            'provider_post_id',d.provider_post_id,
            'attempted_at',d.reserved_at,'outcome_at',d.completed_at,
            'current',p.revision=j.plan_revision AND NOT p.archived AND
              c.revision=j.connection_revision AND c.credential_envelope IS NOT NULL)
            ORDER BY j.connection_id),'[]'::jsonb))
        FROM marketing.social_delivery_jobs j
        JOIN marketing.social_post_plans p ON p.id=j.plan_id AND p.organization_id=j.organization_id
        JOIN marketing.social_connections c ON c.id=j.connection_id AND c.organization_id=j.organization_id
        LEFT JOIN marketing.facebook_dispatch_attempts d ON d.job_id=j.id
        WHERE j.organization_id=_owner AND j.plan_id=_plan AND j.plan_revision=_revision
      $project$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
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
      """);
}
