using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261205161000_TrainingHubMaterialPushLease")]
public sealed class TrainingHubMaterialPushLease : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- The original unique key stays intact for every terminal outcome.
      -- A leased row remains pending so the existing scanner can cancel it.
      ALTER TABLE hub.training_material_push_queue
        DROP CONSTRAINT training_material_push_queue_status_check,
        ADD CONSTRAINT training_material_push_queue_status_check CHECK(status IN ('pending','cancelled','completed')),
        ADD COLUMN lease_token uuid,
        ADD COLUMN lease_until timestamptz,
        ADD COLUMN attempt_count integer NOT NULL DEFAULT 0 CHECK(attempt_count BETWEEN 0 AND 3),
        ADD COLUMN next_attempt_at timestamptz,
        ADD CONSTRAINT training_material_push_lease_shape CHECK(
          (lease_token IS NULL)=(lease_until IS NULL)
          AND (lease_until IS NULL OR (attempt_count>0 AND isfinite(lease_until) AND lease_until<=expires_at))
          AND (next_attempt_at IS NULL OR (lease_token IS NULL AND attempt_count>0
            AND isfinite(next_attempt_at) AND next_attempt_at<expires_at))
          AND (status='pending' OR (lease_token IS NULL AND next_attempt_at IS NULL))
          AND (status<>'completed' OR attempt_count>0));
      CREATE INDEX training_material_push_claim_due
        ON hub.training_material_push_queue((coalesce(next_attempt_at,queued_at)),id)
        WHERE status='pending';
      """+BuildRecheck(leaseColumns:true)+BuildRecheck(leaseColumns:true,tokenAware:true)+"""

      -- Returns only opaque handles, not identity, endpoint or material data.
      -- Owner-only; this is not a provider handoff.
      CREATE FUNCTION hub.claim_training_material_push(_limit integer)
      RETURNS TABLE(queue_id uuid,lease_token uuid,lease_until timestamptz)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $claim$
      DECLARE v_id uuid;v_bound timestamptz;v_now timestamptz;
      BEGIN
        IF _limit IS NULL OR _limit NOT BETWEEN 1 AND 25
          THEN RAISE EXCEPTION 'training_material_push_claim_limit' USING ERRCODE='22023'; END IF;
        IF NOT pg_try_advisory_xact_lock(hashtextextended('training-material-push-scan',0))
          THEN RETURN; END IF;
        v_bound:=clock_timestamp();
        -- Bound candidate visits, not just output. Never lock a queue row
        -- before recheck has acquired its live session/material authority.
        FOR v_id IN SELECT q.id FROM hub.training_material_push_queue q
          WHERE q.status='pending' AND (q.expires_at<=v_bound OR
            ((q.lease_until IS NULL OR q.lease_until<=v_bound)
              AND (q.next_attempt_at IS NULL OR q.next_attempt_at<=v_bound)))
          ORDER BY coalesce(q.next_attempt_at,q.queued_at),q.id LIMIT _limit
        LOOP
          IF NOT hub.recheck_training_material_push(v_id) THEN CONTINUE; END IF;
          v_now:=clock_timestamp();
          UPDATE hub.training_material_push_queue q SET status='cancelled',
            lease_token=NULL,lease_until=NULL,next_attempt_at=NULL
            WHERE q.id=v_id AND q.status='pending'
              AND (q.expires_at<=v_now OR (q.attempt_count=3 AND (q.lease_until IS NULL OR q.lease_until<=v_now)));
          IF FOUND THEN CONTINUE; END IF;

          UPDATE hub.training_material_push_queue q SET
            lease_token=gen_random_uuid(),lease_until=least(q.expires_at,v_now+interval '2 minutes'),
            attempt_count=q.attempt_count+1,next_attempt_at=NULL
            WHERE q.id=v_id AND q.status='pending' AND q.expires_at>v_now AND q.attempt_count<3
              AND (q.lease_until IS NULL OR q.lease_until<=v_now)
              AND (q.next_attempt_at IS NULL OR q.next_attempt_at<=v_now)
            RETURNING q.id,q.lease_token,q.lease_until INTO queue_id,lease_token,lease_until;
          IF FOUND THEN RETURN NEXT; END IF;
        END LOOP;
      END $claim$;

      -- A stale/mismatched token is read-only. Reauthorization on an exact
      -- current lease may instead cancel the row if authority disappeared.
      -- "complete" closes this private queue row; it asserts no external send.
      CREATE FUNCTION hub.finish_training_material_push(_id uuid,_token uuid,_outcome text)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $finish$
      DECLARE v_now timestamptz;v_retry timestamptz;
      BEGIN
        IF _id IS NULL OR _token IS NULL OR _outcome IS NULL OR _outcome NOT IN ('retry','complete')
          THEN RAISE EXCEPTION 'training_material_push_finish_input' USING ERRCODE='22023'; END IF;
        IF NOT pg_try_advisory_xact_lock(hashtextextended('training-material-push-scan',0))
          THEN RETURN false; END IF;
        PERFORM 1 FROM hub.training_material_push_queue q
          WHERE q.id=_id AND q.status='pending' AND q.lease_token=_token
            AND q.lease_until>clock_timestamp() AND q.expires_at>clock_timestamp();
        IF NOT FOUND THEN RETURN false; END IF;
        IF NOT hub.recheck_training_material_push(_id,_token) THEN RETURN false; END IF;
        v_now:=clock_timestamp();
        v_retry:=v_now+interval '5 minutes';
        UPDATE hub.training_material_push_queue q SET
          status=CASE WHEN _outcome='complete' THEN 'completed'
            WHEN q.attempt_count<3 AND v_retry<q.expires_at THEN 'pending' ELSE 'cancelled' END,
          lease_token=NULL,lease_until=NULL,
          next_attempt_at=CASE WHEN _outcome='retry' AND q.attempt_count<3 AND v_retry<q.expires_at
            THEN v_retry ELSE NULL END
          WHERE q.id=_id AND q.status='pending' AND q.lease_token=_token
            AND q.lease_until>v_now AND q.expires_at>v_now;
        RETURN FOUND;
      END $finish$;

      REVOKE ALL ON FUNCTION hub.recheck_training_material_push(uuid,uuid),
        hub.claim_training_material_push(integer),
        hub.finish_training_material_push(uuid,uuid,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        -- Dropping used lease metadata could reopen attempts; use forward recovery.
        IF EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE attempt_count>0 OR status='completed')
          THEN RAISE EXCEPTION 'training_material_push_lease_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.finish_training_material_push(uuid,uuid,text),hub.claim_training_material_push(integer),
        hub.recheck_training_material_push(uuid,uuid);
      DROP INDEX hub.training_material_push_claim_due;
      """+BuildRecheck(leaseColumns:false)+"""
      ALTER TABLE hub.training_material_push_queue
        DROP CONSTRAINT training_material_push_lease_shape,
        DROP CONSTRAINT training_material_push_queue_status_check,
        ADD CONSTRAINT training_material_push_queue_status_check CHECK(status IN ('pending','cancelled')),
        DROP COLUMN next_attempt_at,DROP COLUMN attempt_count,DROP COLUMN lease_until,DROP COLUMN lease_token;
      """);

    // Keep authority and lock order identical across both signatures. Only
    // finish fences cancellation on a still-live token after those locks.
    private static string BuildRecheck(bool leaseColumns,bool tokenAware=false)=>Recheck
        .Replace("/*TOKEN_ARG*/",tokenAware?",_token uuid":"",StringComparison.Ordinal)
        .Replace("/*TOKEN_FENCE*/",tokenAware
          ? "IF _token IS NULL OR v_row.lease_token IS DISTINCT FROM _token OR v_row.lease_until IS NULL OR v_row.lease_until<=clock_timestamp() THEN RETURN false; END IF;"
          : "",StringComparison.Ordinal)
        .Replace("/*LEASE_CLEAR*/",leaseColumns?",lease_token=NULL,lease_until=NULL,next_attempt_at=NULL":"",StringComparison.Ordinal)
        .Replace("/*TOKEN_UPDATE_FENCE*/",tokenAware
          ? " AND lease_token=_token AND lease_until>clock_timestamp()"
          : "",StringComparison.Ordinal);

    // Same authority and lock order as the queue's original recheck.
    private const string Recheck = """
      CREATE OR REPLACE FUNCTION hub.recheck_training_material_push(_id uuid/*TOKEN_ARG*/)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $recheck$
      DECLARE v_row hub.training_material_push_queue%ROWTYPE;v_target jsonb;
      BEGIN
        SELECT * INTO v_row FROM hub.training_material_push_queue WHERE id=_id AND status='pending';
        IF NOT FOUND THEN RETURN false; END IF;
        IF v_row.expires_at>clock_timestamp() THEN
          v_target:=hub.training_material_push_target(v_row.device_kind,v_row.device_id);
        END IF;
        -- Acquire queue lock only after existing session/material locks.
        -- Never trust a stale candidate after another worker cancels it.
        SELECT * INTO v_row FROM hub.training_material_push_queue WHERE id=_id AND status='pending' FOR UPDATE;
        IF NOT FOUND THEN RETURN false; END IF;
        /*TOKEN_FENCE*/
        IF v_row.expires_at<=clock_timestamp() OR v_target IS DISTINCT FROM jsonb_build_object(
          'session',v_row.device_session_id,'generation',v_row.generation,'assignment',v_row.assignment_id,
          'unit',v_row.unit_version_id,'revision',v_row.revision_id) THEN
          UPDATE hub.training_material_push_queue SET status='cancelled'/*LEASE_CLEAR*/ WHERE id=_id/*TOKEN_UPDATE_FENCE*/;
          RETURN false;
        END IF;
        RETURN true;
      END $recheck$;
      """;
}
