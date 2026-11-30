using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Durable, immutable per-account preparation records. No dispatch,
/// credential access or provider-side cancellation is enabled by this migration.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130093000_SocialDeliveryLedger")]
public sealed class SocialDeliveryLedger : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE TABLE marketing.social_delivery_jobs(
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
        organization_id text NOT NULL CHECK(organization_id IN ('lefteria_fc','lefteria_fc_academy')),
        plan_id uuid NOT NULL REFERENCES marketing.social_post_plans(id),
        plan_revision integer NOT NULL CHECK(plan_revision>0),
        connection_id uuid NOT NULL REFERENCES marketing.social_connections(id),
        connection_revision integer NOT NULL CHECK(connection_revision>0),
        provider text NOT NULL CHECK(provider IN ('facebook','instagram','google_business','tiktok','youtube','linkedin','x')),
        caption text NOT NULL CHECK(length(caption) BETWEEN 1 AND 5000),
        planned_at timestamptz NOT NULL,
        state text NOT NULL DEFAULT 'held' CHECK(state IN ('held','cancelled')),
        created_at timestamptz NOT NULL DEFAULT statement_timestamp(),
        cancelled_at timestamptz,
        CHECK((state='cancelled')=(cancelled_at IS NOT NULL)),
        UNIQUE(plan_id,plan_revision,connection_id)
      );
      CREATE INDEX social_delivery_owner_plan ON marketing.social_delivery_jobs(organization_id,plan_id,plan_revision);
      ALTER TABLE marketing.social_delivery_jobs ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON TABLE marketing.social_delivery_jobs FROM PUBLIC;

      CREATE FUNCTION marketing.social_delivery_projection(_owner text,_plan uuid,_revision integer)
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

      CREATE FUNCTION marketing.read_social_delivery_jobs(_digest text,_owner text,_plan uuid,_revision integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $read$
      BEGIN
        PERFORM marketing.require_campaign_admin(_digest,_owner,false);
        IF _plan IS NULL OR _revision IS NULL OR _revision<1
          THEN RAISE EXCEPTION 'social_delivery_invalid' USING ERRCODE='22023'; END IF;
        IF NOT EXISTS(SELECT 1 FROM marketing.social_post_plans WHERE id=_plan AND organization_id=_owner)
          THEN RAISE EXCEPTION 'social_delivery_denied' USING ERRCODE='42501'; END IF;
        RETURN marketing.social_delivery_projection(_owner,_plan,_revision);
      END $read$;

      CREATE FUNCTION marketing.prepare_social_delivery_jobs(_digest text,_owner text,_plan uuid,_revision integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $prepare$
      DECLARE v_actor uuid;v_session uuid;v_plan marketing.social_post_plans%ROWTYPE;
        v_target record;v_count integer;v_inserted integer;
      BEGIN
        v_actor:=marketing.require_campaign_admin(_digest,_owner,true);
        IF _plan IS NULL OR _revision IS NULL OR _revision<1
          THEN RAISE EXCEPTION 'social_delivery_invalid' USING ERRCODE='22023'; END IF;
        SELECT * INTO v_plan FROM marketing.social_post_plans
          WHERE id=_plan AND organization_id=_owner FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'social_delivery_denied' USING ERRCODE='42501'; END IF;
        IF v_plan.revision<>_revision OR v_plan.archived
          THEN RAISE EXCEPTION 'social_delivery_conflict' USING ERRCODE='40001'; END IF;
        -- A prepared revision is immutable, even after cancellation. Explicitly
        -- edit the plan to create a different revision; do not resurrect jobs.
        IF EXISTS(SELECT 1 FROM marketing.social_delivery_jobs WHERE plan_id=_plan AND plan_revision=_revision)
          THEN RETURN marketing.social_delivery_projection(_owner,_plan,_revision); END IF;
        IF EXISTS(SELECT 1 FROM marketing.social_delivery_jobs WHERE plan_id=_plan AND state='held')
          THEN RAISE EXCEPTION 'social_delivery_previous_held' USING ERRCODE='40001'; END IF;
        v_count:=0;
        FOR v_target IN SELECT t.connection_id,t.connection_revision
          FROM marketing.social_post_targets t WHERE t.plan_id=_plan ORDER BY t.connection_id LOOP
          PERFORM id FROM marketing.social_connections WHERE id=v_target.connection_id
            AND organization_id=_owner AND revision=v_target.connection_revision
            AND credential_envelope IS NOT NULL FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'social_delivery_account_conflict' USING ERRCODE='40001'; END IF;
          v_count:=v_count+1;
        END LOOP;
        IF v_count NOT BETWEEN 1 AND 12 THEN RAISE EXCEPTION 'social_delivery_invalid' USING ERRCODE='22023'; END IF;
        INSERT INTO marketing.social_delivery_jobs(organization_id,plan_id,plan_revision,connection_id,
          connection_revision,provider,caption,planned_at)
          SELECT _owner,_plan,_revision,t.connection_id,t.connection_revision,c.provider,t.caption,v_plan.planned_at
          FROM marketing.social_post_targets t JOIN marketing.social_connections c ON c.id=t.connection_id
          WHERE t.plan_id=_plan AND c.organization_id=_owner;
        GET DIAGNOSTICS v_inserted=ROW_COUNT;
        IF v_inserted<>v_count THEN RAISE EXCEPTION 'social_delivery_conflict' USING ERRCODE='40001'; END IF;
        SELECT id INTO v_session FROM identity.admin_sessions WHERE token_digest=_digest;
        INSERT INTO audit.security_events(id,occurred_at,actor_identity_id,device_session_id,action,outcome,subject_digest,reason_code,actor_realm)
          VALUES(gen_random_uuid(),statement_timestamp(),v_actor,v_session,'admin.social.delivery','succeeded',
            md5(_plan::text),'prepared_held','admin');
        RETURN marketing.social_delivery_projection(_owner,_plan,_revision);
      END $prepare$;

      CREATE FUNCTION marketing.cancel_held_social_delivery_jobs(_digest text,_owner text,_plan uuid,_revision integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $cancel$
      DECLARE v_actor uuid;v_session uuid;
      BEGIN
        v_actor:=marketing.require_campaign_admin(_digest,_owner,true);
        IF _plan IS NULL OR _revision IS NULL OR _revision<1
          THEN RAISE EXCEPTION 'social_delivery_invalid' USING ERRCODE='22023'; END IF;
        PERFORM id FROM marketing.social_post_plans WHERE id=_plan AND organization_id=_owner FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'social_delivery_denied' USING ERRCODE='42501'; END IF;
        IF NOT EXISTS(SELECT 1 FROM marketing.social_delivery_jobs WHERE organization_id=_owner AND plan_id=_plan AND plan_revision=_revision)
          THEN RAISE EXCEPTION 'social_delivery_conflict' USING ERRCODE='40001'; END IF;
        UPDATE marketing.social_delivery_jobs SET state='cancelled',cancelled_at=statement_timestamp()
          WHERE organization_id=_owner AND plan_id=_plan AND plan_revision=_revision AND state='held';
        IF FOUND THEN
          SELECT id INTO v_session FROM identity.admin_sessions WHERE token_digest=_digest;
          INSERT INTO audit.security_events(id,occurred_at,actor_identity_id,device_session_id,action,outcome,subject_digest,reason_code,actor_realm)
            VALUES(gen_random_uuid(),statement_timestamp(),v_actor,v_session,'admin.social.delivery','succeeded',
              md5(_plan::text),'cancelled_held','admin');
        END IF;
        RETURN marketing.social_delivery_projection(_owner,_plan,_revision);
      END $cancel$;
      REVOKE ALL ON FUNCTION marketing.social_delivery_projection(text,uuid,integer),
        marketing.read_social_delivery_jobs(text,text,uuid,integer),
        marketing.prepare_social_delivery_jobs(text,text,uuid,integer),
        marketing.cancel_held_social_delivery_jobs(text,text,uuid,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM marketing.social_delivery_jobs) THEN
          RAISE EXCEPTION 'social_delivery_requires_forward_recovery';
        END IF;
      END $guard$;
      DROP FUNCTION marketing.cancel_held_social_delivery_jobs(text,text,uuid,integer);
      DROP FUNCTION marketing.prepare_social_delivery_jobs(text,text,uuid,integer);
      DROP FUNCTION marketing.read_social_delivery_jobs(text,text,uuid,integer);
      DROP FUNCTION marketing.social_delivery_projection(text,uuid,integer);
      DROP TABLE marketing.social_delivery_jobs;
      """);
}
