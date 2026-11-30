using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Single-attempt reservations and private outcome receipts. No role
/// receives worker execution privileges and no entitlement is seeded.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130095000_FacebookDispatchAttempts")]
public sealed class FacebookDispatchAttempts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE TABLE marketing.facebook_dispatch_entitlements(
        connection_id uuid PRIMARY KEY REFERENCES marketing.social_connections(id),
        organization_id text NOT NULL CHECK(organization_id IN ('lefteria_fc','lefteria_fc_academy')),
        connection_revision integer NOT NULL CHECK(connection_revision>0),
        verified_until timestamptz NOT NULL
      );
      CREATE TABLE marketing.facebook_dispatch_attempts(
        job_id uuid PRIMARY KEY REFERENCES marketing.social_delivery_jobs(id),
        attempt_id uuid NOT NULL UNIQUE DEFAULT gen_random_uuid(),
        page_id text NOT NULL CHECK(page_id ~ '^[0-9]{1,32}$'),
        state text NOT NULL DEFAULT 'reserved' CHECK(state IN ('reserved','accepted','rejected','unknown')),
        reserved_at timestamptz NOT NULL DEFAULT statement_timestamp(),
        completed_at timestamptz,
        provider_post_id text UNIQUE,
        reason text,
        CHECK((state='reserved')=(completed_at IS NULL)),
        CHECK((state='reserved')=(reason IS NULL)),
        CHECK((state='accepted')=(provider_post_id IS NOT NULL)),
        CHECK(provider_post_id IS NULL OR (provider_post_id ~ '^[0-9]{1,32}_[0-9]{1,32}$'
          AND split_part(provider_post_id,'_',1)=page_id)),
        CHECK(reason IS NULL OR (state='accepted' AND reason='scheduled_not_published')
          OR (state='rejected' AND reason IN ('invalid_schedule','page_not_verified','provider_rejected','credential_unavailable'))
          OR (state='unknown' AND reason='reconcile_required'))
      );
      ALTER TABLE marketing.facebook_dispatch_entitlements ENABLE ROW LEVEL SECURITY;
      ALTER TABLE marketing.facebook_dispatch_attempts ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON marketing.facebook_dispatch_entitlements,marketing.facebook_dispatch_attempts FROM PUBLIC;

      -- Existing held-only UI must never claim a dispatched or unresolved job
      -- was cancelled locally, or replace its plan with an apparently fresh job.
      -- This deliberately blocks edits until receipt-aware reconciliation exists.
      CREATE FUNCTION marketing.guard_attempted_social_plan()
      RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $guard$
      BEGIN
        IF EXISTS(SELECT 1 FROM marketing.social_delivery_jobs j
          JOIN marketing.facebook_dispatch_attempts a ON a.job_id=j.id WHERE j.plan_id=OLD.id)
          THEN RAISE EXCEPTION 'social_delivery_requires_reconciliation' USING ERRCODE='40001'; END IF;
        IF TG_OP='DELETE' THEN RETURN OLD; END IF;
        RETURN NEW;
      END $guard$;
      CREATE TRIGGER social_plan_attempt_guard BEFORE UPDATE OR DELETE ON marketing.social_post_plans
        FOR EACH ROW EXECUTE FUNCTION marketing.guard_attempted_social_plan();
      CREATE FUNCTION marketing.guard_attempted_social_job()
      RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $guard$
      BEGIN
        IF EXISTS(SELECT 1 FROM marketing.facebook_dispatch_attempts WHERE job_id=OLD.id)
          THEN RAISE EXCEPTION 'social_delivery_requires_reconciliation' USING ERRCODE='40001'; END IF;
        IF TG_OP='DELETE' THEN RETURN OLD; END IF;
        RETURN NEW;
      END $guard$;
      CREATE TRIGGER social_job_attempt_guard BEFORE UPDATE OR DELETE ON marketing.social_delivery_jobs
        FOR EACH ROW EXECUTE FUNCTION marketing.guard_attempted_social_job();

      CREATE FUNCTION marketing.reserve_facebook_dispatch(_owner text,_connection uuid)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $reserve$
      DECLARE v_row record;v_attempt uuid;
      BEGIN
        IF _owner IS NULL OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy') OR _connection IS NULL
          THEN RAISE EXCEPTION 'social_dispatch_invalid_scope' USING ERRCODE='22023'; END IF;
        SELECT j.id,j.caption,j.planned_at,c.external_account_id,c.credential_envelope
          INTO v_row
          FROM marketing.social_delivery_jobs j
          JOIN marketing.social_post_plans p ON p.id=j.plan_id AND p.organization_id=j.organization_id
            AND p.revision=j.plan_revision AND NOT p.archived
          JOIN marketing.social_connections c ON c.id=j.connection_id AND c.organization_id=j.organization_id
            AND c.revision=j.connection_revision AND c.provider='facebook'
          JOIN marketing.facebook_dispatch_entitlements e ON e.connection_id=c.id AND e.organization_id=c.organization_id
            AND e.connection_revision=c.revision
          JOIN marketing.social_delivery_approvals a ON a.plan_id=p.id AND a.plan_revision=p.revision
            AND a.organization_id=p.organization_id
          JOIN identity.admin_accounts u ON u.id=a.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=u.id AND g.organization_id=p.organization_id
          WHERE j.organization_id=_owner AND j.connection_id=_connection AND j.provider='facebook'
            AND j.state='held' AND c.credential_envelope IS NOT NULL AND c.external_account_id ~ '^[0-9]{1,32}$'
            AND 'CREATE_CONTENT'=ANY(c.tasks)
            AND e.verified_until>clock_timestamp() AND u.is_active AND NOT u.invite_pending
            AND NOT u.otp2fa_enabled AND u.password_hash IS NOT NULL AND u.role IN ('super_admin','manager')
            AND j.planned_at>=clock_timestamp()+interval '12 minutes'
            AND j.planned_at<=clock_timestamp()+interval '74 days'
            AND NOT EXISTS(SELECT 1 FROM marketing.facebook_dispatch_attempts d WHERE d.job_id=j.id)
            AND NOT EXISTS(SELECT 1 FROM marketing.social_delivery_jobs sibling
              LEFT JOIN marketing.social_connections sc ON sc.id=sibling.connection_id
              WHERE sibling.plan_id=p.id AND sibling.plan_revision=p.revision AND
                (sibling.state<>'held' OR sc.id IS NULL OR sc.organization_id<>p.organization_id
                  OR sc.revision<>sibling.connection_revision OR sc.credential_envelope IS NULL))
          ORDER BY j.planned_at,j.id LIMIT 1
          FOR UPDATE OF p,j SKIP LOCKED FOR SHARE OF c,e,u,g SKIP LOCKED;
        IF NOT FOUND THEN RETURN NULL; END IF;
        -- The unique job key is the final race boundary. No lease expiry
        -- or retry can reopen a reservation, even when a process crashes.
        INSERT INTO marketing.facebook_dispatch_attempts(job_id,page_id)
          VALUES(v_row.id,v_row.external_account_id)
          ON CONFLICT(job_id) DO NOTHING RETURNING attempt_id INTO v_attempt;
        IF v_attempt IS NULL THEN RETURN NULL; END IF;
        RETURN jsonb_build_object('job_id',v_row.id,'attempt_id',v_attempt,'organization_id',_owner,
          'page_id',v_row.external_account_id,'credential_envelope',v_row.credential_envelope,
          'caption',v_row.caption,'planned_at',v_row.planned_at);
      END $reserve$;

      CREATE FUNCTION marketing.complete_facebook_dispatch(_owner text,_connection uuid,_job uuid,_attempt uuid,
        _state text,_receipt text,_reason text)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $complete$
      BEGIN
        IF _owner IS NULL OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy') OR _connection IS NULL
          OR _job IS NULL OR _attempt IS NULL OR _state IS NULL OR _state NOT IN ('accepted','rejected','unknown')
          OR _reason IS NULL OR NOT ((_state='accepted' AND _reason='scheduled_not_published'
            AND _receipt IS NOT NULL AND _receipt ~ '^[0-9]{1,32}_[0-9]{1,32}$')
            OR (_state='rejected' AND _receipt IS NULL AND _reason IN ('invalid_schedule','page_not_verified','provider_rejected','credential_unavailable'))
            OR (_state='unknown' AND _receipt IS NULL AND _reason='reconcile_required'))
          THEN RAISE EXCEPTION 'social_dispatch_invalid_outcome' USING ERRCODE='22023'; END IF;
        UPDATE marketing.facebook_dispatch_attempts a
          SET state=_state,provider_post_id=_receipt,reason=_reason,completed_at=statement_timestamp()
          FROM marketing.social_delivery_jobs j
          WHERE a.job_id=_job AND a.attempt_id=_attempt AND a.state='reserved' AND j.id=a.job_id
            AND j.organization_id=_owner AND j.connection_id=_connection
            AND (_receipt IS NULL OR split_part(_receipt,'_',1)=a.page_id);
        RETURN FOUND;
      END $complete$;

      REVOKE ALL ON FUNCTION marketing.guard_attempted_social_plan(),marketing.guard_attempted_social_job(),
        marketing.reserve_facebook_dispatch(text,uuid),marketing.complete_facebook_dispatch(text,uuid,uuid,uuid,text,text,text)
        FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM marketing.facebook_dispatch_attempts)
          OR EXISTS(SELECT 1 FROM marketing.facebook_dispatch_entitlements) THEN
          RAISE EXCEPTION 'social_dispatch_requires_forward_recovery';
        END IF;
      END $guard$;
      DROP TRIGGER social_plan_attempt_guard ON marketing.social_post_plans;
      DROP TRIGGER social_job_attempt_guard ON marketing.social_delivery_jobs;
      DROP FUNCTION marketing.guard_attempted_social_plan();
      DROP FUNCTION marketing.guard_attempted_social_job();
      DROP FUNCTION marketing.reserve_facebook_dispatch(text,uuid);
      DROP FUNCTION marketing.complete_facebook_dispatch(text,uuid,uuid,uuid,text,text,text);
      DROP TABLE marketing.facebook_dispatch_attempts;
      DROP TABLE marketing.facebook_dispatch_entitlements;
      """);
}
