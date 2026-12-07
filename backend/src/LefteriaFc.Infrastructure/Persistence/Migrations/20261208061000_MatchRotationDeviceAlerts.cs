using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208061000_MatchRotationDeviceAlerts")]
public sealed class MatchRotationDeviceAlerts : Migration
{
    protected override void Up(MigrationBuilder m) => m.Sql("""
      CREATE TABLE club.match_rotation_alert_devices (
        endpoint_hash text PRIMARY KEY CHECK(endpoint_hash ~ '^[0-9a-f]{64}$'),
        endpoint text NOT NULL CHECK(length(endpoint) BETWEEN 24 AND 2048),
        match_id varchar(128) COLLATE "C" NOT NULL,
        kind text NOT NULL DEFAULT 'match' CHECK(kind='match'),
        host_id varchar(128) COLLATE "C" NOT NULL,
        coach uuid NOT NULL REFERENCES identity.mobile_identities(id),
        device_session uuid NOT NULL REFERENCES identity.training_mobile_sessions(device_session_id) ON DELETE CASCADE,
        generation bigint NOT NULL CHECK(generation>0),session_expires timestamptz NOT NULL,expires_at timestamptz NOT NULL,
        last_step integer NOT NULL DEFAULT 0,attempt_step integer,attempts integer NOT NULL DEFAULT 0,
        lease uuid,after_time timestamptz NOT NULL DEFAULT clock_timestamp(),
        CHECK(expires_at<=session_expires),
        FOREIGN KEY(kind,match_id) REFERENCES club.match_workspaces(kind,match_id) ON DELETE CASCADE
      );
      CREATE INDEX ix_match_rotation_alert_expiry ON club.match_rotation_alert_devices(expires_at);
      ALTER TABLE club.match_rotation_alert_devices ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.match_rotation_alert_devices FROM PUBLIC;

      CREATE FUNCTION club.mobile_rotation_alert(_sid uuid,_generation bigint,_actor uuid,_phone text,_expires timestamptz,
        _match text,_op text,_hash text,_endpoint text) RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $device$
      DECLARE scope record; row_ club.match_rotation_alert_devices%ROWTYPE;
      BEGIN
        IF _op IS NULL OR _op NOT IN ('status','enable','disable') OR _hash IS NULL OR _hash !~ '^[0-9a-f]{64}$'
          OR (_op='enable' AND (_endpoint IS NULL OR length(_endpoint) NOT BETWEEN 24 AND 2048
            OR encode(sha256(convert_to(_endpoint,'UTF8')),'hex')<>_hash))
          OR (_op<>'enable' AND _endpoint IS NOT NULL) THEN RAISE invalid_parameter_value; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_actor,_phone,'coach',_expires);
        SELECT * INTO row_ FROM club.match_rotation_alert_devices WHERE endpoint_hash=_hash FOR UPDATE;
        IF _op='disable' THEN
          DELETE FROM club.match_rotation_alert_devices WHERE endpoint_hash=_hash AND match_id=_match
            AND coach=_actor AND device_session=_sid AND generation=_generation;
          RETURN false;
        END IF;
        SELECT * INTO STRICT scope FROM club.require_mobile_match_host(_actor,_phone,'coach',_expires,_match);
        IF scope.owner<>'lefteria_fc_academy' OR scope.completed THEN RAISE insufficient_privilege; END IF;
        IF _op='status' THEN RETURN coalesce(row_.match_id=_match AND row_.host_id=scope.host AND row_.coach=_actor
          AND row_.device_session=_sid AND row_.generation=_generation AND row_.expires_at>clock_timestamp(),false); END IF;
        IF scope.day<>(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date THEN RAISE insufficient_privilege; END IF;
        IF row_.endpoint_hash IS NOT NULL AND row_.expires_at>clock_timestamp() AND
          (row_.coach,row_.device_session,row_.generation,row_.match_id) IS DISTINCT FROM (_actor,_sid,_generation,_match)
          THEN RAISE insufficient_privilege; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('rotation-alert:'||_actor::text,0));
        IF row_.endpoint_hash IS NULL AND (SELECT count(*) FROM club.match_rotation_alert_devices
          WHERE coach=_actor AND expires_at>clock_timestamp())>=6 THEN RAISE EXCEPTION 'rotation_device_capacity' USING ERRCODE='40001'; END IF;
        INSERT INTO club.match_rotation_alert_devices(endpoint_hash,endpoint,match_id,host_id,coach,device_session,generation,session_expires,expires_at)
          VALUES(_hash,_endpoint,_match,scope.host,_actor,_sid,_generation,_expires,least(_expires,clock_timestamp()+interval '4 hours'))
          ON CONFLICT(endpoint_hash) DO UPDATE SET expires_at=EXCLUDED.expires_at,session_expires=EXCLUDED.session_expires
          WHERE match_rotation_alert_devices.coach=_actor AND match_rotation_alert_devices.device_session=_sid
            AND match_rotation_alert_devices.generation=_generation AND match_rotation_alert_devices.match_id=_match;
        IF NOT FOUND THEN RAISE insufficient_privilege; END IF;
        RETURN true;
      END $device$;

      CREATE FUNCTION club.due_rotation_alert_step(c club.match_rotation_clocks) RETURNS integer
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $due$
        SELECT CASE WHEN c.status='running' AND c.confirmed_step+1<jsonb_array_length(c.periods)
          AND elapsed >= (c.periods->(c.confirmed_step+1)->>'start_seconds')::integer AND elapsed<c.duration_seconds
          THEN c.confirmed_step+1 END FROM
          (SELECT extract(epoch FROM c.accumulated+greatest(interval '0',statement_timestamp()-c.running_since)) AS elapsed) x;
      $due$;

      CREATE FUNCTION club.claim_rotation_alerts(_limit integer)
      RETURNS TABLE(endpoint_hash text,token uuid) LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $claim$
      BEGIN
        IF _limit IS NULL OR _limit NOT BETWEEN 1 AND 20 THEN RAISE invalid_parameter_value; END IF;
        DELETE FROM club.match_rotation_alert_devices d WHERE d.endpoint_hash IN (
          SELECT e.endpoint_hash FROM club.match_rotation_alert_devices e WHERE e.expires_at<=clock_timestamp()
          ORDER BY e.expires_at LIMIT 50 FOR UPDATE SKIP LOCKED);
        RETURN QUERY WITH due AS (
          SELECT d.endpoint_hash,club.due_rotation_alert_step(c) AS step FROM club.match_rotation_alert_devices d
            JOIN club.match_rotation_clocks c ON c.match_id=d.match_id AND c.host_id=d.host_id
          WHERE d.expires_at>clock_timestamp() AND d.after_time<=clock_timestamp()
            AND club.due_rotation_alert_step(c)>d.last_step
          ORDER BY d.after_time,d.endpoint_hash LIMIT _limit FOR UPDATE OF d SKIP LOCKED)
          UPDATE club.match_rotation_alert_devices d SET lease=gen_random_uuid(),after_time=clock_timestamp()+interval '20 seconds',
            attempts=CASE WHEN d.attempt_step=due.step THEN d.attempts+1 ELSE 1 END,attempt_step=due.step
            FROM due WHERE d.endpoint_hash=due.endpoint_hash RETURNING d.endpoint_hash,d.lease;
      END $claim$;

      -- Reserve at most one network attempt after rechecking the session, host and
      -- running clock. An ambiguous network timeout must not repeat a substitution.
      CREATE FUNCTION club.take_rotation_alert(_hash text,_token uuid) RETURNS text LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $take$
      DECLARE d club.match_rotation_alert_devices%ROWTYPE; scope record; phone text; step integer;
      BEGIN
        SELECT * INTO d FROM club.match_rotation_alert_devices WHERE endpoint_hash=_hash AND lease=_token
          AND after_time>clock_timestamp() AND expires_at>clock_timestamp() FOR UPDATE;
        IF NOT FOUND OR d.attempt_step<=d.last_step THEN RETURN NULL; END IF;
        SELECT i.normalized_phone INTO phone FROM identity.mobile_identities i WHERE i.id=d.coach AND i.role='coach' AND i.is_active;
        BEGIN
          PERFORM identity.assert_training_mobile_session(d.device_session,d.generation,d.coach,phone,'coach',d.session_expires);
          SELECT * INTO STRICT scope FROM club.require_mobile_match_host(d.coach,phone,'coach',d.session_expires,d.match_id);
          IF scope.owner<>'lefteria_fc_academy' OR scope.host<>d.host_id OR scope.completed THEN RAISE insufficient_privilege; END IF;
        EXCEPTION WHEN insufficient_privilege OR no_data_found OR too_many_rows THEN
          DELETE FROM club.match_rotation_alert_devices WHERE endpoint_hash=_hash; RETURN NULL;
        END;
        SELECT club.due_rotation_alert_step(c) INTO step FROM club.match_rotation_clocks c
          WHERE c.match_id=d.match_id AND c.host_id=d.host_id FOR SHARE;
        IF step IS DISTINCT FROM d.attempt_step THEN RETURN NULL; END IF;
        UPDATE club.match_rotation_alert_devices SET last_step=step WHERE endpoint_hash=_hash;
        RETURN d.endpoint;
      END $take$;
      CREATE FUNCTION club.finish_rotation_alert(_hash text,_token uuid,_result text) RETURNS void
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
      BEGIN
        IF _result='gone' THEN DELETE FROM club.match_rotation_alert_devices WHERE endpoint_hash=_hash AND lease=_token;
        ELSE
          UPDATE club.match_rotation_alert_devices SET lease=NULL,after_time=clock_timestamp()+interval '5 seconds',
            last_step=CASE WHEN _result='rate_limited' AND attempts<3 AND last_step=attempt_step THEN last_step-1 ELSE last_step END
            WHERE endpoint_hash=_hash AND lease=_token;
        END IF;
      END $finish$;
      REVOKE ALL ON FUNCTION club.mobile_rotation_alert(uuid,bigint,uuid,text,timestamptz,text,text,text,text),
        club.due_rotation_alert_step(club.match_rotation_clocks),club.claim_rotation_alerts(integer),
        club.take_rotation_alert(text,uuid),club.finish_rotation_alert(text,uuid,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder m) => m.Sql("""
      DROP FUNCTION club.mobile_rotation_alert(uuid,bigint,uuid,text,timestamptz,text,text,text,text),
        club.claim_rotation_alerts(integer),club.take_rotation_alert(text,uuid),club.finish_rotation_alert(text,uuid,text),
        club.due_rotation_alert_step(club.match_rotation_clocks);
      DROP TABLE club.match_rotation_alert_devices;
      """);
}
