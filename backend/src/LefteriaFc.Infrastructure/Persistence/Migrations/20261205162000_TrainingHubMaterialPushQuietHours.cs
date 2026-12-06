using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261205162000_TrainingHubMaterialPushQuietHours")]
public sealed class TrainingHubMaterialPushQuietHours : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Require an explicit IANA zone; no offset, abbreviation, or assumed default.
      CREATE FUNCTION hub.training_material_push_timezone_valid(_zone text)
      RETURNS boolean LANGUAGE sql STABLE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $zone$
        SELECT coalesce(length(_zone)<=128 AND
          (_zone='UTC' OR _zone COLLATE "C" ~ '^[A-Za-z][A-Za-z0-9_+-]*(/[A-Za-z0-9_+-]+)+$')
          AND _zone NOT LIKE 'posix/%' AND _zone NOT LIKE 'right/%'
          AND EXISTS(SELECT 1 FROM pg_catalog.pg_timezone_names z WHERE z.name COLLATE "C"=_zone COLLATE "C"),false)
      $zone$;

      CREATE TABLE hub.training_material_push_quiet_hours(
        device_kind text NOT NULL CHECK(device_kind IN ('player','fan')),
        device_id uuid NOT NULL,
        device_session_id uuid NOT NULL,
        generation bigint NOT NULL CHECK(generation>0),
        timezone_name text NOT NULL CHECK(hub.training_material_push_timezone_valid(timezone_name)),
        quiet_start_minute integer NOT NULL CHECK(quiet_start_minute BETWEEN 0 AND 1439),
        quiet_end_minute integer NOT NULL CHECK(quiet_end_minute BETWEEN 0 AND 1439),
        CHECK(quiet_start_minute<>quiet_end_minute),
        PRIMARY KEY(device_kind,device_id,device_session_id,generation)
      );
      ALTER TABLE hub.training_material_push_quiet_hours ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_material_push_quiet_hours FROM PUBLIC;
      ALTER TABLE hub.training_material_push_scan_state ADD COLUMN claim_after uuid;

      -- Convert the instant to the named zone before comparing local minutes.
      -- During repeated hours both occurrences of a local minute agree;
      -- a nonexistent local minute is never observed.
      CREATE FUNCTION hub.training_material_push_quiet_open(
        _zone text,_start integer,_end integer,_at timestamptz)
      RETURNS boolean LANGUAGE plpgsql STABLE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $quiet$
      DECLARE v_local timestamp;v_minute integer;
      BEGIN
        IF NOT hub.training_material_push_timezone_valid(_zone)
          OR _start IS NULL OR _start NOT BETWEEN 0 AND 1439
          OR _end IS NULL OR _end NOT BETWEEN 0 AND 1439 OR _start=_end
          OR _at IS NULL OR NOT isfinite(_at)
          THEN RAISE EXCEPTION 'training_material_push_invalid_quiet_hours' USING ERRCODE='22023'; END IF;
        v_local:=timezone(_zone,_at);
        v_minute:=extract(hour FROM v_local)::integer*60+extract(minute FROM v_local)::integer;
        IF _start<_end THEN RETURN v_minute<_start OR v_minute>=_end; END IF;
        RETURN v_minute>=_end AND v_minute<_start;
      END $quiet$;

      -- Only call after fresh exact authority. Lock policy while checking
      -- the wall clock so an owner update cannot race this transaction. A
      -- policy write in progress defers instead of waiting on stale authority.
      CREATE FUNCTION hub.training_material_push_policy_open(_id uuid)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $policy$
      DECLARE v_policy hub.training_material_push_quiet_hours%ROWTYPE;
      BEGIN
        SELECT p.* INTO v_policy FROM hub.training_material_push_queue q
          JOIN hub.training_material_push_quiet_hours p USING(device_kind,device_id,device_session_id,generation)
          WHERE q.id=_id AND q.status='pending' FOR SHARE OF p NOWAIT;
        IF NOT FOUND THEN RETURN false; END IF;
        RETURN hub.training_material_push_quiet_open(v_policy.timezone_name,v_policy.quiet_start_minute,
          v_policy.quiet_end_minute,clock_timestamp());
      -- A configured zone removed by a later tzdata update is likewise
      -- unusable; defer just this candidate, not the whole batch.
      EXCEPTION WHEN lock_not_available OR invalid_parameter_value THEN RETURN false;
      END $policy$;

      -- Readiness only. No recipient data and no provider handoff.
      CREATE FUNCTION hub.may_dispatch_training_material_push(_id uuid,_token uuid)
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

      REVOKE ALL ON FUNCTION hub.training_material_push_timezone_valid(text),
        hub.training_material_push_quiet_open(text,integer,integer,timestamptz),
        hub.training_material_push_policy_open(uuid),
        hub.may_dispatch_training_material_push(uuid,uuid) FROM PUBLIC;
      """+BuildClaim(quietHours:true));

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_material_push_quiet_hours)
          THEN RAISE EXCEPTION 'training_material_push_quiet_hours_require_forward_recovery'; END IF;
      END $protect$;
      """+BuildClaim(quietHours:false)+"""
      DROP FUNCTION hub.may_dispatch_training_material_push(uuid,uuid),hub.training_material_push_policy_open(uuid),
        hub.training_material_push_quiet_open(text,integer,integer,timestamptz);
      DROP TABLE hub.training_material_push_quiet_hours;
      DROP FUNCTION hub.training_material_push_timezone_valid(text);
      ALTER TABLE hub.training_material_push_scan_state DROP COLUMN claim_after;
      """);

    // Keep the existing lease shape, limits and terminal behavior on both
    // versions. Rollback restores the original candidate order and selection.
    private static string BuildClaim(bool quietHours)=>Claim
        .Replace("/*CURSOR_VARS*/",quietHours?"v_after uuid;v_last uuid;v_count integer:=0;":"",StringComparison.Ordinal)
        .Replace("/*CURSOR_READ*/",quietHours
          ? "SELECT s.claim_after INTO STRICT v_after FROM hub.training_material_push_scan_state s WHERE s.singleton FOR UPDATE;"
          : "",StringComparison.Ordinal)
        .Replace("/*CURSOR_FILTER*/",quietHours?"AND (v_after IS NULL OR q.id>v_after)":"",StringComparison.Ordinal)
        .Replace("/*ORDER*/",quietHours?"q.id":"coalesce(q.next_attempt_at,q.queued_at),q.id",StringComparison.Ordinal)
        .Replace("/*VISIT*/",quietHours?"v_last:=v_id;v_count:=v_count+1;":"",StringComparison.Ordinal)
        .Replace("/*QUIET_FENCE*/",quietHours
          ? "IF NOT hub.training_material_push_policy_open(v_id) THEN CONTINUE; END IF; v_now:=clock_timestamp();"
          : "",StringComparison.Ordinal)
        .Replace("/*CURSOR_WRITE*/",quietHours
          ? "UPDATE hub.training_material_push_scan_state SET claim_after=CASE WHEN v_count=_limit THEN v_last ELSE NULL END WHERE singleton;"
          : "",StringComparison.Ordinal);

    private const string Claim = """
      CREATE OR REPLACE FUNCTION hub.claim_training_material_push(_limit integer)
      RETURNS TABLE(queue_id uuid,lease_token uuid,lease_until timestamptz)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $claim$
      DECLARE v_id uuid;v_bound timestamptz;v_now timestamptz;
        /*CURSOR_VARS*/
      BEGIN
        IF _limit IS NULL OR _limit NOT BETWEEN 1 AND 25
          THEN RAISE EXCEPTION 'training_material_push_claim_limit' USING ERRCODE='22023'; END IF;
        IF NOT pg_try_advisory_xact_lock(hashtextextended('training-material-push-scan',0))
          THEN RETURN; END IF;
        /*CURSOR_READ*/
        v_bound:=clock_timestamp();
        -- Count candidates, including quiet or unconfigured devices, so
        -- repeated bounded calls eventually reach the rest of the queue.
        FOR v_id IN SELECT q.id FROM hub.training_material_push_queue q
          WHERE q.status='pending' /*CURSOR_FILTER*/ AND (q.expires_at<=v_bound OR
            ((q.lease_until IS NULL OR q.lease_until<=v_bound)
              AND (q.next_attempt_at IS NULL OR q.next_attempt_at<=v_bound)))
          ORDER BY /*ORDER*/ LIMIT _limit
        LOOP
          /*VISIT*/
          IF NOT hub.recheck_training_material_push(v_id) THEN CONTINUE; END IF;
          v_now:=clock_timestamp();
          UPDATE hub.training_material_push_queue q SET status='cancelled',
            lease_token=NULL,lease_until=NULL,next_attempt_at=NULL
            WHERE q.id=v_id AND q.status='pending'
              AND (q.expires_at<=v_now OR (q.attempt_count=3 AND (q.lease_until IS NULL OR q.lease_until<=v_now)));
          IF FOUND THEN CONTINUE; END IF;

          /*QUIET_FENCE*/
          UPDATE hub.training_material_push_queue q SET
            lease_token=gen_random_uuid(),lease_until=least(q.expires_at,v_now+interval '2 minutes'),
            attempt_count=q.attempt_count+1,next_attempt_at=NULL
            WHERE q.id=v_id AND q.status='pending' AND q.expires_at>v_now AND q.attempt_count<3
              AND (q.lease_until IS NULL OR q.lease_until<=v_now)
              AND (q.next_attempt_at IS NULL OR q.next_attempt_at<=v_now)
            RETURNING q.id,q.lease_token,q.lease_until INTO queue_id,lease_token,lease_until;
          IF FOUND THEN RETURN NEXT; END IF;
        END LOOP;
        /*CURSOR_WRITE*/
      END $claim$;
      """;
}
