using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204139000_TrainingHubMaterialPushQueue")]
public sealed class TrainingHubMaterialPushQueue : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Private owner-only queue. No raw endpoints, phone, title or body.
      -- A device/revision/assignment can be queued once, even after expiry.
      -- An actual delivery lease, isolated sender and retention are separate.
      CREATE TABLE hub.training_material_push_queue(
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
        device_kind text NOT NULL CHECK(device_kind IN ('player','fan')),
        device_id uuid NOT NULL,
        device_session_id uuid NOT NULL,
        generation bigint NOT NULL CHECK(generation>0),
        assignment_id uuid NOT NULL,
        unit_version_id uuid NOT NULL,
        revision_id uuid NOT NULL REFERENCES hub.revisions(id) ON DELETE RESTRICT,
        status text NOT NULL DEFAULT 'pending' CHECK(status IN ('pending','cancelled')),
        queued_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        expires_at timestamptz NOT NULL,
        CHECK(isfinite(queued_at) AND isfinite(expires_at) AND expires_at>queued_at),
        UNIQUE(device_kind,device_id,assignment_id,revision_id),
        FOREIGN KEY(assignment_id,unit_version_id)
          REFERENCES hub.training_learner_units(id,unit_version_id) ON DELETE RESTRICT
      );
      CREATE INDEX training_material_push_queue_pending ON hub.training_material_push_queue(expires_at,id)
        WHERE status='pending';
      ALTER TABLE hub.training_material_push_queue ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_material_push_queue FROM PUBLIC;

      -- Derive the exact current unread target only from the existing
      -- eligibility authority. Its locks keep device/session bindings stable
      -- during this transaction. Never accept a caller-selected revision.
      CREATE FUNCTION hub.training_material_push_target(_kind text,_device uuid)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $target$
      DECLARE v_session record;v_ack jsonb;
      BEGIN
        IF _kind='player' THEN
          IF NOT hub.training_material_push_eligible(_device) THEN RETURN NULL; END IF;
          SELECT p.device_session_id,p.generation,p.identity_id,i.normalized_phone,s.expires_at
            INTO v_session
            FROM hub.training_material_push_preferences p
            JOIN identity.training_mobile_sessions s ON s.device_session_id=p.device_session_id
              AND s.identity_id=p.identity_id AND s.generation=p.generation
            JOIN identity.mobile_identities i ON i.id=p.identity_id AND i.role='player'
            WHERE p.subscription_id=_device AND p.enabled;
        ELSIF _kind='fan' THEN
          IF NOT hub.training_fan_material_push_eligible(_device) THEN RETURN NULL; END IF;
          SELECT d.device_session_id,d.generation,d.identity_id,i.normalized_phone,s.expires_at
            INTO v_session
            FROM hub.training_fan_material_push_devices d
            JOIN identity.training_mobile_sessions s ON s.device_session_id=d.device_session_id
              AND s.identity_id=d.identity_id AND s.generation=d.generation
            JOIN identity.mobile_identities i ON i.id=d.identity_id AND i.role='fan'
            WHERE d.id=_device AND d.endpoint IS NOT NULL;
        ELSE RAISE EXCEPTION 'training_material_push_invalid_kind' USING ERRCODE='22023'; END IF;
        IF NOT FOUND THEN RETURN NULL; END IF;
        v_ack:=hub.training_passing_material_acknowledgment(v_session.device_session_id,
          v_session.generation,v_session.identity_id,v_session.normalized_phone,_kind,v_session.expires_at,
          'read',NULL,NULL,NULL);
        IF v_ack->>'status' IS DISTINCT FROM 'available' OR v_ack->>'acknowledged' IS DISTINCT FROM 'false'
          THEN RETURN NULL; END IF;
        RETURN jsonb_build_object('session',v_session.device_session_id,'generation',v_session.generation,
          'assignment',v_ack->'assignment_id','unit',v_ack->'unit_version_id','revision',v_ack->'revision_id');
      EXCEPTION WHEN insufficient_privilege THEN RETURN NULL;
      END $target$;

      -- Single-device evaluation is intentionally bounded. A future
      -- dedicated scanner may call this in small batches. The result is
      -- opaque and does not reveal whether a particular learner was queued.
      CREATE FUNCTION hub.enqueue_training_material_push(_kind text,_device uuid)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $enqueue$
      DECLARE v_target jsonb;v_now timestamptz;
      BEGIN
        IF _kind IS NULL OR _kind NOT IN ('player','fan') OR _device IS NULL
          THEN RAISE EXCEPTION 'training_material_push_invalid_device' USING ERRCODE='22023'; END IF;
        v_target:=hub.training_material_push_target(_kind,_device);
        v_now:=clock_timestamp();
        IF v_target IS NOT NULL THEN
          INSERT INTO hub.training_material_push_queue(device_kind,device_id,device_session_id,generation,
            assignment_id,unit_version_id,revision_id,queued_at,expires_at)
          VALUES(_kind,_device,(v_target->>'session')::uuid,(v_target->>'generation')::bigint,
            (v_target->>'assignment')::uuid,(v_target->>'unit')::uuid,(v_target->>'revision')::uuid,
            v_now,v_now+interval '48 hours')
          ON CONFLICT(device_kind,device_id,assignment_id,revision_id) DO NOTHING;
        END IF;
        RETURN true;
      END $enqueue$;

      -- Recheck exact queued target before a future lease/send. Cancel
      -- monotonically: an expired/revoked/acknowledged entry is not revived.
      -- No outbound call and no endpoint is returned.
      CREATE FUNCTION hub.recheck_training_material_push(_id uuid)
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
        IF v_row.expires_at<=clock_timestamp() OR v_target IS DISTINCT FROM jsonb_build_object(
          'session',v_row.device_session_id,'generation',v_row.generation,'assignment',v_row.assignment_id,
          'unit',v_row.unit_version_id,'revision',v_row.revision_id) THEN
          UPDATE hub.training_material_push_queue SET status='cancelled' WHERE id=_id;
          RETURN false;
        END IF;
        RETURN true;
      END $recheck$;
      REVOKE ALL ON FUNCTION hub.training_material_push_target(text,uuid),
        hub.enqueue_training_material_push(text,uuid),hub.recheck_training_material_push(uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_material_push_queue)
          THEN RAISE EXCEPTION 'training_material_push_queue_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.recheck_training_material_push(uuid),
        hub.enqueue_training_material_push(text,uuid),hub.training_material_push_target(text,uuid);
      DROP TABLE hub.training_material_push_queue;
      """);
}
