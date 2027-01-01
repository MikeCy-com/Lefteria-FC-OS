using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Durable, fixed-scope ZEV monitor. No application data writes, model, or
/// automatic activation. The migration owner controls the schedule and intake.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261231131500_ZevMonitorFoundation")]
public sealed class ZevMonitorFoundation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE SCHEMA zev;
        REVOKE ALL ON SCHEMA zev FROM PUBLIC;

        CREATE TABLE zev.monitor_control (
          singleton boolean PRIMARY KEY CHECK(singleton),
          revision bigint NOT NULL CHECK(revision>=0),
          enabled boolean NOT NULL,
          interval_minutes integer NOT NULL CHECK(interval_minutes BETWEEN 5 AND 60),
          next_due_at timestamptz,
          last_tick_at timestamptz,
          last_tick_state text,
          CHECK ((last_tick_at IS NULL AND last_tick_state IS NULL) OR
                 (last_tick_at IS NOT NULL AND isfinite(last_tick_at) AND last_tick_state IS NOT NULL AND
                  last_tick_state IN ('paused','idle','completed','expired','capacity'))),
          CHECK ((enabled AND next_due_at IS NOT NULL AND isfinite(next_due_at)) OR
                 (NOT enabled AND next_due_at IS NULL))
        );
        INSERT INTO zev.monitor_control(singleton,revision,enabled,interval_minutes,next_due_at) VALUES(true,0,false,15,NULL);
        CREATE TABLE zev.monitor_control_events (
          revision bigint PRIMARY KEY CHECK(revision>0),
          changed_at timestamptz NOT NULL CHECK(isfinite(changed_at)),
          enabled boolean NOT NULL,
          interval_minutes integer NOT NULL CHECK(interval_minutes BETWEEN 5 AND 60)
        );
        CREATE TABLE zev.monitor_jobs (
          id uuid PRIMARY KEY CHECK(id<>'00000000-0000-0000-0000-000000000000'),
          source text NOT NULL CHECK(source IN ('operator','scheduled')),
          action text NOT NULL CHECK(action='inspect_platform_schema'),
          requested_at timestamptz NOT NULL CHECK(isfinite(requested_at)),
          expires_at timestamptz NOT NULL CHECK(expires_at=requested_at+interval '24 hours'),
          state text NOT NULL CHECK(state IN ('queued','completed','cancelled','expired')),
          finished_at timestamptz,
          club_schema boolean,
          playerx_schema boolean,
          footvers_schema boolean,
          CHECK ((state='queued' AND finished_at IS NULL) OR
                 (state<>'queued' AND finished_at IS NOT NULL AND isfinite(finished_at)
                   AND finished_at>=requested_at)),
          CHECK ((state='completed' AND club_schema IS NOT NULL AND playerx_schema IS NOT NULL
                   AND footvers_schema IS NOT NULL) OR
                 (state<>'completed' AND club_schema IS NULL AND playerx_schema IS NULL
                   AND footvers_schema IS NULL))
        );
        CREATE INDEX ix_zev_monitor_queue ON zev.monitor_jobs(requested_at,id) WHERE state='queued';
        CREATE INDEX ix_zev_monitor_recent ON zev.monitor_jobs(requested_at DESC,id);
        ALTER TABLE zev.monitor_control ENABLE ROW LEVEL SECURITY;
        ALTER TABLE zev.monitor_control_events ENABLE ROW LEVEL SECURITY;
        ALTER TABLE zev.monitor_jobs ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON ALL TABLES IN SCHEMA zev FROM PUBLIC;

        -- These three functions are migration-owner operations only. Future
        -- admin endpoints need their own live authorization boundary before grants.
        CREATE FUNCTION zev.configure_monitor(_enabled boolean,_minutes integer,_expected bigint)
          RETURNS bigint LANGUAGE plpgsql VOLATILE SECURITY DEFINER
          SET search_path=pg_catalog,pg_temp AS $f$
        DECLARE cfg zev.monitor_control%ROWTYPE; tick timestamptz;
        BEGIN
          IF _enabled IS NULL OR _minutes IS NULL OR _minutes NOT BETWEEN 5 AND 60
            OR _expected IS NULL OR _expected<0 THEN
            RAISE EXCEPTION 'zev_invalid_configuration' USING ERRCODE='22023';
          END IF;
          SELECT * INTO STRICT cfg FROM zev.monitor_control WHERE singleton FOR UPDATE;
          IF cfg.revision<>_expected THEN
            RAISE EXCEPTION 'zev_stale_configuration' USING ERRCODE='40001';
          END IF;
          IF cfg.enabled=_enabled AND cfg.interval_minutes=_minutes THEN RETURN cfg.revision; END IF;
          tick:=clock_timestamp();
          UPDATE zev.monitor_control SET revision=revision+1,enabled=_enabled,
            interval_minutes=_minutes,next_due_at=CASE WHEN _enabled THEN tick ELSE NULL END
            WHERE singleton RETURNING * INTO cfg;
          INSERT INTO zev.monitor_control_events VALUES(cfg.revision,tick,cfg.enabled,cfg.interval_minutes);
          RETURN cfg.revision;
        END $f$;

        CREATE FUNCTION zev.enqueue_monitor(_request uuid) RETURNS uuid
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        DECLARE tick timestamptz;
        BEGIN
          IF _request IS NULL OR _request='00000000-0000-0000-0000-000000000000' THEN
            RAISE EXCEPTION 'zev_invalid_request' USING ERRCODE='22023';
          END IF;
          PERFORM 1 FROM zev.monitor_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_control_missing'; END IF;
          IF EXISTS(SELECT 1 FROM zev.monitor_jobs WHERE id=_request AND source='operator') THEN
            RETURN _request;
          END IF;
          IF EXISTS(SELECT 1 FROM zev.monitor_jobs WHERE id=_request) THEN
            RAISE EXCEPTION 'zev_request_conflict' USING ERRCODE='23505';
          END IF;
          IF (SELECT count(*) FROM zev.monitor_jobs WHERE state='queued')>=32 OR
             (SELECT count(*) FROM zev.monitor_jobs)>=25000 THEN
            RAISE EXCEPTION 'zev_queue_capacity' USING ERRCODE='55000';
          END IF;
          tick:=clock_timestamp();
          INSERT INTO zev.monitor_jobs(id,source,action,requested_at,expires_at,state)
            VALUES(_request,'operator','inspect_platform_schema',tick,tick+interval '24 hours','queued');
          RETURN _request;
        END $f$;

        CREATE FUNCTION zev.cancel_monitor(_request uuid) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        BEGIN
          PERFORM 1 FROM zev.monitor_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_control_missing'; END IF;
          UPDATE zev.monitor_jobs SET state='cancelled',finished_at=greatest(clock_timestamp(),requested_at)
            WHERE id=_request AND state='queued' AND source='operator';
          RETURN FOUND;
        END $f$;

        -- One atomic, bounded local job per call. The same lock serializes
        -- scheduling, cancellation, pause and execution across API replicas.
        -- No caller-supplied SQL, HTTP destination, payload or result.
        -- There is no externally visible side effect to retry or lease here:
        -- a rollback loses the entire observation and schedule advance.
        CREATE FUNCTION zev.monitor_tick_internal() RETURNS text
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        DECLARE cfg zev.monitor_control%ROWTYPE; job zev.monitor_jobs%ROWTYPE;
          tick timestamptz; result_club boolean; result_playerx boolean; result_footvers boolean;
        BEGIN
          SELECT * INTO STRICT cfg FROM zev.monitor_control WHERE singleton FOR UPDATE;
          IF NOT cfg.enabled THEN RETURN 'paused'; END IF;
          tick:=clock_timestamp();
          SELECT * INTO job FROM zev.monitor_jobs WHERE state='queued' ORDER BY requested_at,id LIMIT 1;
          IF FOUND THEN
            IF job.expires_at<=tick THEN
              UPDATE zev.monitor_jobs SET state='expired',finished_at=greatest(tick,requested_at) WHERE id=job.id;
              RETURN 'expired';
            END IF;
          ELSE
            IF cfg.next_due_at>tick THEN RETURN 'idle'; END IF;
            IF (SELECT count(*) FROM zev.monitor_jobs)>=25000 THEN RETURN 'capacity'; END IF;
            INSERT INTO zev.monitor_jobs(id,source,action,requested_at,expires_at,state)
              VALUES(gen_random_uuid(),'scheduled','inspect_platform_schema',tick,tick+interval '24 hours','queued')
              RETURNING * INTO job;
            UPDATE zev.monitor_control SET next_due_at=tick+make_interval(mins=>cfg.interval_minutes)
              WHERE singleton;
          END IF;

          -- These are schema-presence observations, not readiness or uptime.
          -- Only catalog metadata is read. No learner, fan, finance or family data.
          result_club:=to_regclass('identity.admin_accounts') IS NOT NULL
            AND to_regclass('identity.admin_sessions') IS NOT NULL
            AND to_regclass('club.calendar_responses') IS NOT NULL;
          result_playerx:=to_regclass('hub.playerx_agents') IS NOT NULL
            AND to_regclass('hub.ai_education_briefs') IS NOT NULL
            AND to_regprocedure('hub.read_playerx_agents(text,text)') IS NOT NULL;
          result_footvers:=to_regclass('footvers.footvers_controls') IS NOT NULL
            AND to_regclass('footvers.subscription_plans') IS NOT NULL
            AND to_regprocedure('club.footvers_manage_settings(text,text,jsonb)') IS NOT NULL;
          UPDATE zev.monitor_jobs SET state='completed',finished_at=greatest(clock_timestamp(),requested_at),
            club_schema=result_club,playerx_schema=result_playerx,footvers_schema=result_footvers
            WHERE id=job.id;
          RETURN 'completed';
        END $f$;

        -- A database tick records a real invocation even when paused or idle.
        -- It is not proof of process uptime. The private implementation keeps
        -- the same transaction lock until this observation is committed.
        CREATE FUNCTION zev.monitor_tick() RETURNS text
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        DECLARE observed text;
        BEGIN
          observed:=zev.monitor_tick_internal();
          UPDATE zev.monitor_control SET last_tick_at=clock_timestamp(),last_tick_state=observed WHERE singleton;
          RETURN observed;
        END $f$;
        REVOKE ALL ON ALL FUNCTIONS IN SCHEMA zev FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.monitor_control,zev.monitor_control_events,zev.monitor_jobs IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.monitor_jobs) OR EXISTS(SELECT 1 FROM zev.monitor_control_events)
            OR EXISTS(SELECT 1 FROM zev.monitor_control WHERE enabled OR revision<>0 OR last_tick_at IS NOT NULL) THEN
            RAISE EXCEPTION 'zev_history_requires_forward_recovery';
          END IF;
        END $protect$;
        DROP FUNCTION zev.monitor_tick();
        DROP FUNCTION zev.monitor_tick_internal();
        DROP FUNCTION zev.cancel_monitor(uuid);
        DROP FUNCTION zev.enqueue_monitor(uuid);
        DROP FUNCTION zev.configure_monitor(boolean,integer,bigint);
        DROP TABLE zev.monitor_jobs,zev.monitor_control_events,zev.monitor_control;
        DROP SCHEMA zev;
        """);
}
