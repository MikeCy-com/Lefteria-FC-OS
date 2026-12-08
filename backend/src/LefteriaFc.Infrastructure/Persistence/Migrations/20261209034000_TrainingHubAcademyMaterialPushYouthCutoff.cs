using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209034000_TrainingHubAcademyMaterialPushYouthCutoff")]
public sealed class TrainingHubAcademyMaterialPushYouthCutoff : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION hub.training_academy_material_push_cutoff_ok(
        _device uuid,_expected_session uuid,_expected_generation bigint
      ) RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY INVOKER
        SET search_path=pg_catalog,pg_temp SET lock_timeout='25ms' AS $age$
      DECLARE v_session record;v_cutoff boolean;
      BEGIN
        v_cutoff:=hub.training_academy_youth_cutoff_enabled();
        IF NOT v_cutoff THEN RETURN true; END IF;
        IF current_setting('transaction_isolation')<>'read committed' THEN RAISE SQLSTATE 'P1841'; END IF;
        SELECT p.device_session_id,p.generation,p.identity_id,i.normalized_phone,s.expires_at
          INTO v_session
          FROM hub.training_material_push_preferences p
          JOIN club.mobile_push_subscriptions d ON d.id=p.subscription_id AND d.identity_id=p.identity_id
          JOIN identity.training_mobile_sessions s ON s.device_session_id=p.device_session_id
            AND s.identity_id=p.identity_id AND s.generation=p.generation
          JOIN identity.mobile_identities i ON i.id=p.identity_id AND i.role='player' AND i.is_active
          WHERE p.subscription_id=_device AND p.enabled AND s.revoked_at IS NULL
            AND s.expires_at>clock_timestamp() AND d.revoked_at IS NULL
            AND (_expected_session IS NULL OR (s.device_session_id=_expected_session AND s.generation=_expected_generation));
        IF NOT FOUND THEN RETURN false; END IF;
        -- This is the existing tracked Academy own-player DOB authority:
        -- identity/session + roster, then #884 shared key before DOB tuples.
        -- Target/recheck's original material authority still locks and verifies
        -- exact active scope, approved current material, consent and unread.
        PERFORM hub.assert_training_academy_youth_delivery(v_session.device_session_id,
          v_session.generation,v_session.identity_id,v_session.normalized_phone,'player',v_session.expires_at);
        RETURN v_session.expires_at>clock_timestamp();
      EXCEPTION WHEN lock_not_available OR object_not_in_prerequisite_state THEN
        -- Lock contention or lost review is not permanent material revocation.
        -- Defer rather than letting the original recheck cancel a valid row.
        RAISE SQLSTATE 'P1841';
      WHEN insufficient_privilege THEN RETURN false;
      END $age$;
      REVOKE ALL ON FUNCTION hub.training_academy_material_push_cutoff_ok(uuid,uuid,bigint) FROM PUBLIC;

      CREATE OR REPLACE FUNCTION hub.training_material_push_target(_kind text,_device uuid)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $target$
      DECLARE v_session record;v_ack jsonb;
      BEGIN
        IF _kind='player' THEN
          IF NOT hub.training_academy_material_push_cutoff_ok(_device,NULL,NULL) THEN RETURN NULL; END IF;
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
        IF _kind='player' THEN
          IF NOT hub.training_academy_material_push_cutoff_ok(_device,v_session.device_session_id,v_session.generation)
            THEN RETURN NULL; END IF;
        END IF;
        RETURN jsonb_build_object('session',v_session.device_session_id,'generation',v_session.generation,
          'assignment',v_ack->'assignment_id','unit',v_ack->'unit_version_id','revision',v_ack->'revision_id');
      EXCEPTION WHEN insufficient_privilege THEN RETURN NULL;
      END $target$;

      CREATE OR REPLACE FUNCTION hub.enqueue_training_material_push(_kind text,_device uuid)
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
          IF _kind='player' THEN
            IF NOT hub.training_academy_material_push_cutoff_ok(
              _device,(v_target->>'session')::uuid,(v_target->>'generation')::bigint)
              THEN RAISE SQLSTATE 'P1840'; END IF;
          END IF;
        END IF;
        RETURN true;
      EXCEPTION WHEN SQLSTATE 'P1840' OR SQLSTATE 'P1841' THEN RETURN true;
      END $enqueue$;

      CREATE OR REPLACE FUNCTION hub.recheck_training_material_push(_id uuid)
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
        
        IF v_row.device_kind='player' AND v_target IS NOT NULL THEN
          IF NOT hub.training_academy_material_push_cutoff_ok(v_row.device_id,v_row.device_session_id,v_row.generation)
            THEN v_target:=NULL; END IF;
        END IF;
        IF v_row.expires_at<=clock_timestamp() OR v_target IS DISTINCT FROM jsonb_build_object(
          'session',v_row.device_session_id,'generation',v_row.generation,'assignment',v_row.assignment_id,
          'unit',v_row.unit_version_id,'revision',v_row.revision_id) THEN
          UPDATE hub.training_material_push_queue SET status='cancelled',lease_token=NULL,lease_until=NULL,next_attempt_at=NULL WHERE id=_id;
          RETURN false;
        END IF;
        RETURN true;
      EXCEPTION WHEN SQLSTATE 'P1841' THEN RETURN false;
      END $recheck$;

      CREATE OR REPLACE FUNCTION hub.recheck_training_material_push(_id uuid,_token uuid)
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
        IF _token IS NULL OR v_row.lease_token IS DISTINCT FROM _token OR v_row.lease_until IS NULL OR v_row.lease_until<=clock_timestamp() THEN RETURN false; END IF;
        IF v_row.device_kind='player' AND v_target IS NOT NULL THEN
          IF NOT hub.training_academy_material_push_cutoff_ok(v_row.device_id,v_row.device_session_id,v_row.generation)
            THEN v_target:=NULL; END IF;
        END IF;
        IF v_row.expires_at<=clock_timestamp() OR v_target IS DISTINCT FROM jsonb_build_object(
          'session',v_row.device_session_id,'generation',v_row.generation,'assignment',v_row.assignment_id,
          'unit',v_row.unit_version_id,'revision',v_row.revision_id) THEN
          UPDATE hub.training_material_push_queue SET status='cancelled',lease_token=NULL,lease_until=NULL,next_attempt_at=NULL WHERE id=_id AND lease_token=_token AND lease_until>clock_timestamp();
          RETURN false;
        END IF;
        RETURN true;
      EXCEPTION WHEN SQLSTATE 'P1841' THEN RETURN false;
      END $recheck$;

      CREATE OR REPLACE FUNCTION hub.claim_training_material_push(_limit integer)
      RETURNS TABLE(queue_id uuid,lease_token uuid,lease_until timestamptz)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $claim$
      DECLARE v_id uuid;v_bound timestamptz;v_now timestamptz;
        v_kind text;v_device uuid;v_session uuid;v_generation bigint;
        v_after uuid;v_last uuid;v_count integer:=0;
      BEGIN
        IF _limit IS NULL OR _limit NOT BETWEEN 1 AND 25
          THEN RAISE EXCEPTION 'training_material_push_claim_limit' USING ERRCODE='22023'; END IF;
        IF NOT pg_try_advisory_xact_lock(hashtextextended('training-material-push-scan',0))
          THEN RETURN; END IF;
        SELECT s.claim_after INTO STRICT v_after FROM hub.training_material_push_scan_state s WHERE s.singleton FOR UPDATE;
        v_bound:=clock_timestamp();
        -- Count candidates, including quiet or unconfigured devices, so
        -- repeated bounded calls eventually reach the rest of the queue.
        FOR v_id IN SELECT q.id FROM hub.training_material_push_queue q
          WHERE q.status='pending' AND (v_after IS NULL OR q.id>v_after) AND (q.expires_at<=v_bound OR
            ((q.lease_until IS NULL OR q.lease_until<=v_bound)
              AND (q.next_attempt_at IS NULL OR q.next_attempt_at<=v_bound)))
          ORDER BY q.id LIMIT _limit
        LOOP
          v_last:=v_id;v_count:=v_count+1;
          BEGIN
          IF NOT hub.recheck_training_material_push(v_id) THEN CONTINUE; END IF;
          v_now:=clock_timestamp();
          UPDATE hub.training_material_push_queue q SET status='cancelled',
            lease_token=NULL,lease_until=NULL,next_attempt_at=NULL
            WHERE q.id=v_id AND q.status='pending'
              AND (q.expires_at<=v_now OR (q.attempt_count=3 AND (q.lease_until IS NULL OR q.lease_until<=v_now)));
          IF FOUND THEN CONTINUE; END IF;

          IF NOT hub.training_material_push_policy_open(v_id) THEN CONTINUE; END IF; v_now:=clock_timestamp();
          UPDATE hub.training_material_push_queue q SET
            lease_token=gen_random_uuid(),lease_until=least(q.expires_at,v_now+interval '2 minutes'),
            attempt_count=q.attempt_count+1,next_attempt_at=NULL
            WHERE q.id=v_id AND q.status='pending' AND q.expires_at>v_now AND q.attempt_count<3
              AND (q.lease_until IS NULL OR q.lease_until<=v_now)
              AND (q.next_attempt_at IS NULL OR q.next_attempt_at<=v_now)
            RETURNING q.id,q.lease_token,q.lease_until,q.device_kind,q.device_id,q.device_session_id,q.generation
              INTO queue_id,lease_token,lease_until,v_kind,v_device,v_session,v_generation;
          IF FOUND THEN
            IF v_kind='player' THEN
              IF NOT hub.training_academy_material_push_cutoff_ok(v_device,v_session,v_generation)
                THEN RAISE SQLSTATE 'P1840'; END IF;
              -- The post-write authority check can wait past a short lease.
              -- Roll the tentative lease and attempt back instead of emitting it.
              IF lease_until<=clock_timestamp() THEN RAISE SQLSTATE 'P1840'; END IF;
            END IF;
            RETURN NEXT;
          END IF;
          EXCEPTION WHEN SQLSTATE 'P1840' OR SQLSTATE 'P1841' THEN CONTINUE;
          END;
        END LOOP;
        UPDATE hub.training_material_push_scan_state SET claim_after=CASE WHEN v_count=_limit THEN v_last ELSE NULL END WHERE singleton;
      END $claim$;

      CREATE OR REPLACE FUNCTION hub.may_dispatch_training_material_push(_id uuid,_token uuid)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $dispatch$
      DECLARE v_now timestamptz;v_row hub.training_material_push_queue%ROWTYPE;
      BEGIN
        IF _id IS NULL OR _token IS NULL
          THEN RAISE EXCEPTION 'training_material_push_dispatch_input' USING ERRCODE='22023'; END IF;
        IF NOT pg_try_advisory_xact_lock(hashtextextended('training-material-push-scan',0))
          THEN RETURN false; END IF;
        v_now:=clock_timestamp();
        SELECT q.* INTO v_row FROM hub.training_material_push_queue q
          WHERE q.id=_id AND q.status='pending' AND q.lease_token=_token
            AND q.lease_until>v_now AND q.expires_at>v_now;
        IF NOT FOUND THEN RETURN false; END IF;
        IF NOT hub.recheck_training_material_push(_id,_token) THEN RETURN false; END IF;
        IF NOT hub.training_material_push_policy_open(_id) THEN RETURN false; END IF;
        IF v_row.device_kind='player' THEN
          IF NOT hub.training_academy_material_push_cutoff_ok(v_row.device_id,v_row.device_session_id,v_row.generation)
            THEN RETURN false; END IF;
        END IF;
        v_now:=clock_timestamp();
        RETURN EXISTS(SELECT 1 FROM hub.training_material_push_queue q
          WHERE q.id=_id AND q.status='pending' AND q.lease_token=_token
            AND q.lease_until>v_now AND q.expires_at>v_now);
      EXCEPTION WHEN SQLSTATE 'P1841' THEN RETURN false;
      END $dispatch$;

      CREATE OR REPLACE FUNCTION hub.finish_training_material_push(_id uuid,_token uuid,_outcome text)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $finish$
      DECLARE v_now timestamptz;v_retry timestamptz;v_row hub.training_material_push_queue%ROWTYPE;
      BEGIN
        IF _id IS NULL OR _token IS NULL OR _outcome IS NULL OR _outcome NOT IN ('retry','complete')
          THEN RAISE EXCEPTION 'training_material_push_finish_input' USING ERRCODE='22023'; END IF;
        IF NOT pg_try_advisory_xact_lock(hashtextextended('training-material-push-scan',0))
          THEN RETURN false; END IF;
        SELECT q.* INTO v_row FROM hub.training_material_push_queue q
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
        IF NOT FOUND THEN RETURN false; END IF;
        IF v_row.device_kind='player' THEN
          IF NOT hub.training_academy_material_push_cutoff_ok(v_row.device_id,v_row.device_session_id,v_row.generation)
            THEN RAISE SQLSTATE 'P1840'; END IF;
          -- Settle only if the original lease and queue remain live after
          -- the final authority check, even though the update cleared them.
          v_now:=clock_timestamp();
          IF v_row.lease_until<=v_now OR v_row.expires_at<=v_now THEN RAISE SQLSTATE 'P1840'; END IF;
        END IF;
        RETURN true;
      EXCEPTION WHEN SQLSTATE 'P1840' OR SQLSTATE 'P1841' THEN RETURN false;
      END $finish$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_delivery_release WHERE academy_youth_cutoff_enabled)
          THEN RAISE EXCEPTION 'training_academy_material_push_cutoff_disable_before_rollback';
        END IF;
      END $protect$;

      CREATE OR REPLACE FUNCTION hub.training_material_push_target(_kind text,_device uuid)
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

      CREATE OR REPLACE FUNCTION hub.enqueue_training_material_push(_kind text,_device uuid)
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

      CREATE OR REPLACE FUNCTION hub.recheck_training_material_push(_id uuid)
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
          UPDATE hub.training_material_push_queue SET status='cancelled',lease_token=NULL,lease_until=NULL,next_attempt_at=NULL WHERE id=_id;
          RETURN false;
        END IF;
        RETURN true;
      END $recheck$;

      CREATE OR REPLACE FUNCTION hub.recheck_training_material_push(_id uuid,_token uuid)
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
        IF _token IS NULL OR v_row.lease_token IS DISTINCT FROM _token OR v_row.lease_until IS NULL OR v_row.lease_until<=clock_timestamp() THEN RETURN false; END IF;
        IF v_row.expires_at<=clock_timestamp() OR v_target IS DISTINCT FROM jsonb_build_object(
          'session',v_row.device_session_id,'generation',v_row.generation,'assignment',v_row.assignment_id,
          'unit',v_row.unit_version_id,'revision',v_row.revision_id) THEN
          UPDATE hub.training_material_push_queue SET status='cancelled',lease_token=NULL,lease_until=NULL,next_attempt_at=NULL WHERE id=_id AND lease_token=_token AND lease_until>clock_timestamp();
          RETURN false;
        END IF;
        RETURN true;
      END $recheck$;

      CREATE OR REPLACE FUNCTION hub.claim_training_material_push(_limit integer)
      RETURNS TABLE(queue_id uuid,lease_token uuid,lease_until timestamptz)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $claim$
      DECLARE v_id uuid;v_bound timestamptz;v_now timestamptz;
        v_after uuid;v_last uuid;v_count integer:=0;
      BEGIN
        IF _limit IS NULL OR _limit NOT BETWEEN 1 AND 25
          THEN RAISE EXCEPTION 'training_material_push_claim_limit' USING ERRCODE='22023'; END IF;
        IF NOT pg_try_advisory_xact_lock(hashtextextended('training-material-push-scan',0))
          THEN RETURN; END IF;
        SELECT s.claim_after INTO STRICT v_after FROM hub.training_material_push_scan_state s WHERE s.singleton FOR UPDATE;
        v_bound:=clock_timestamp();
        -- Count candidates, including quiet or unconfigured devices, so
        -- repeated bounded calls eventually reach the rest of the queue.
        FOR v_id IN SELECT q.id FROM hub.training_material_push_queue q
          WHERE q.status='pending' AND (v_after IS NULL OR q.id>v_after) AND (q.expires_at<=v_bound OR
            ((q.lease_until IS NULL OR q.lease_until<=v_bound)
              AND (q.next_attempt_at IS NULL OR q.next_attempt_at<=v_bound)))
          ORDER BY q.id LIMIT _limit
        LOOP
          v_last:=v_id;v_count:=v_count+1;
          IF NOT hub.recheck_training_material_push(v_id) THEN CONTINUE; END IF;
          v_now:=clock_timestamp();
          UPDATE hub.training_material_push_queue q SET status='cancelled',
            lease_token=NULL,lease_until=NULL,next_attempt_at=NULL
            WHERE q.id=v_id AND q.status='pending'
              AND (q.expires_at<=v_now OR (q.attempt_count=3 AND (q.lease_until IS NULL OR q.lease_until<=v_now)));
          IF FOUND THEN CONTINUE; END IF;

          IF NOT hub.training_material_push_policy_open(v_id) THEN CONTINUE; END IF; v_now:=clock_timestamp();
          UPDATE hub.training_material_push_queue q SET
            lease_token=gen_random_uuid(),lease_until=least(q.expires_at,v_now+interval '2 minutes'),
            attempt_count=q.attempt_count+1,next_attempt_at=NULL
            WHERE q.id=v_id AND q.status='pending' AND q.expires_at>v_now AND q.attempt_count<3
              AND (q.lease_until IS NULL OR q.lease_until<=v_now)
              AND (q.next_attempt_at IS NULL OR q.next_attempt_at<=v_now)
            RETURNING q.id,q.lease_token,q.lease_until INTO queue_id,lease_token,lease_until;
          IF FOUND THEN RETURN NEXT; END IF;
        END LOOP;
        UPDATE hub.training_material_push_scan_state SET claim_after=CASE WHEN v_count=_limit THEN v_last ELSE NULL END WHERE singleton;
      END $claim$;

      CREATE OR REPLACE FUNCTION hub.may_dispatch_training_material_push(_id uuid,_token uuid)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $dispatch$
      DECLARE v_now timestamptz;
      BEGIN
        IF _id IS NULL OR _token IS NULL
          THEN RAISE EXCEPTION 'training_material_push_dispatch_input' USING ERRCODE='22023'; END IF;
        IF NOT pg_try_advisory_xact_lock(hashtextextended('training-material-push-scan',0))
          THEN RETURN false; END IF;
        v_now:=clock_timestamp();
        PERFORM 1 FROM hub.training_material_push_queue q
          WHERE q.id=_id AND q.status='pending' AND q.lease_token=_token
            AND q.lease_until>v_now AND q.expires_at>v_now;
        IF NOT FOUND THEN RETURN false; END IF;
        IF NOT hub.recheck_training_material_push(_id,_token) THEN RETURN false; END IF;
        IF NOT hub.training_material_push_policy_open(_id) THEN RETURN false; END IF;
        v_now:=clock_timestamp();
        RETURN EXISTS(SELECT 1 FROM hub.training_material_push_queue q
          WHERE q.id=_id AND q.status='pending' AND q.lease_token=_token
            AND q.lease_until>v_now AND q.expires_at>v_now);
      END $dispatch$;

      CREATE OR REPLACE FUNCTION hub.finish_training_material_push(_id uuid,_token uuid,_outcome text)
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

      DROP FUNCTION hub.training_academy_material_push_cutoff_ok(uuid,uuid,bigint);
      """);
}
