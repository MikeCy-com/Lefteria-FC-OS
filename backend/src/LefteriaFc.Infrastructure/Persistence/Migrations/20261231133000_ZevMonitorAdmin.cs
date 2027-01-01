using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Owner-scoped monitor dashboard and audited commands. The worker
/// still has exactly one fixed action and cannot use administrator operations.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261231133000_ZevMonitorAdmin")]
public sealed class ZevMonitorAdmin : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.monitor_admin_events (
          id uuid PRIMARY KEY,
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          occurred_at timestamptz NOT NULL CHECK(isfinite(occurred_at)),
          action text NOT NULL CHECK(action IN ('configure','enqueue','cancel')),
          revision bigint CHECK(revision>=0),
          request_id uuid REFERENCES zev.monitor_jobs(id) ON DELETE RESTRICT,
          CHECK ((action='configure' AND revision IS NOT NULL AND request_id IS NULL) OR
                 (action IN ('enqueue','cancel') AND revision IS NULL AND request_id IS NOT NULL))
        );
        ALTER TABLE zev.monitor_admin_events ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.monitor_admin_events FROM PUBLIC;

        CREATE FUNCTION zev.assert_monitor_admin(_digest text) RETURNS uuid
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $guard$
        DECLARE actor uuid;
        BEGIN
          IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$' THEN
            RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501';
          END IF;
          BEGIN
            -- Same account/session/grant locking order as the existing club authority.
            PERFORM identity.lock_admin_club_authority(_digest,'lefteria_fc');
            PERFORM identity.lock_admin_club_authority(_digest,'lefteria_fc_academy');
          EXCEPTION WHEN raise_exception THEN
            RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501';
          END;
          SELECT a.id INTO actor FROM identity.admin_accounts a
            JOIN identity.admin_sessions s ON s.admin_account_id=a.id
            WHERE s.token_digest=_digest AND s.revoked_at IS NULL
              AND s.expires_at>clock_timestamp() AND a.role='super_admin'
              AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled
              AND a.password_hash IS NOT NULL AND identity.admin_sms_session_allowed(s.id,a.id)
              AND EXISTS(SELECT 1 FROM identity.admin_organization_grants g
                WHERE g.admin_account_id=a.id AND g.organization_id='lefteria_fc')
              AND EXISTS(SELECT 1 FROM identity.admin_organization_grants g
                WHERE g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy');
          IF actor IS NULL THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          RETURN actor;
        END $guard$;

        CREATE FUNCTION zev.monitor_snapshot() RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $snapshot$
          SELECT jsonb_build_object(
            'revision',c.revision,'enabled',c.enabled,'interval_minutes',c.interval_minutes,
            'next_due_at',c.next_due_at,'last_tick_at',c.last_tick_at,'last_tick_state',c.last_tick_state,
            'queued_count',(SELECT count(*) FROM zev.monitor_jobs WHERE state='queued'),
            'total_count',(SELECT count(*) FROM zev.monitor_jobs),
            'jobs',COALESCE((SELECT jsonb_agg(to_jsonb(j) ORDER BY (j.state='queued') DESC,j.requested_at DESC,j.id DESC)
                FROM (SELECT id,source,action,requested_at,expires_at,state,finished_at,
                             club_schema,playerx_schema,footvers_schema
                      FROM zev.monitor_jobs
                      ORDER BY (state='queued') DESC,requested_at DESC,id DESC LIMIT 50) j),'[]'::jsonb))
          FROM zev.monitor_control c WHERE singleton;
        $snapshot$;

        CREATE FUNCTION zev.admin_read_monitor(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        BEGIN
          PERFORM zev.assert_monitor_admin(_digest);
          RETURN zev.monitor_snapshot();
        END $f$;

        CREATE FUNCTION zev.admin_configure_monitor(_digest text,_enabled boolean,_minutes integer,_expected bigint)
          RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        DECLARE actor uuid; before_revision bigint; after_revision bigint;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _expected IS NULL OR _expected<0 OR _expected>=9007199254740991 THEN
            RAISE EXCEPTION 'zev_invalid_configuration' USING ERRCODE='22023';
          END IF;
          SELECT revision INTO STRICT before_revision FROM zev.monitor_control WHERE singleton FOR UPDATE;
          after_revision:=zev.configure_monitor(_enabled,_minutes,_expected);
          IF after_revision<>before_revision THEN
            INSERT INTO zev.monitor_admin_events(id,actor_id,occurred_at,action,revision)
              VALUES(gen_random_uuid(),actor,clock_timestamp(),'configure',after_revision);
          END IF;
          RETURN zev.monitor_snapshot();
        END $f$;

        CREATE FUNCTION zev.admin_enqueue_monitor(_digest text,_request uuid) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        DECLARE actor uuid; already_exists boolean;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          PERFORM 1 FROM zev.monitor_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_control_missing'; END IF;
          already_exists:=EXISTS(SELECT 1 FROM zev.monitor_jobs WHERE id=_request);
          PERFORM zev.enqueue_monitor(_request);
          IF NOT already_exists THEN
            INSERT INTO zev.monitor_admin_events(id,actor_id,occurred_at,action,request_id)
              VALUES(gen_random_uuid(),actor,clock_timestamp(),'enqueue',_request);
          END IF;
          RETURN zev.monitor_snapshot();
        END $f$;

        CREATE FUNCTION zev.admin_cancel_monitor(_digest text,_request uuid) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        DECLARE actor uuid;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _request IS NULL OR _request='00000000-0000-0000-0000-000000000000' THEN
            RAISE EXCEPTION 'zev_invalid_request' USING ERRCODE='22023';
          END IF;
          IF zev.cancel_monitor(_request) THEN
            INSERT INTO zev.monitor_admin_events(id,actor_id,occurred_at,action,request_id)
              VALUES(gen_random_uuid(),actor,clock_timestamp(),'cancel',_request);
          END IF;
          RETURN zev.monitor_snapshot();
        END $f$;
        REVOKE ALL ON FUNCTION zev.assert_monitor_admin(text),zev.monitor_snapshot(),
          zev.admin_read_monitor(text),zev.admin_configure_monitor(text,boolean,integer,bigint),
          zev.admin_enqueue_monitor(text,uuid),zev.admin_cancel_monitor(text,uuid) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.monitor_admin_events IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.monitor_admin_events) THEN
            RAISE EXCEPTION 'zev_admin_history_requires_forward_recovery';
          END IF;
        END $protect$;
        DROP FUNCTION zev.admin_cancel_monitor(text,uuid);
        DROP FUNCTION zev.admin_enqueue_monitor(text,uuid);
        DROP FUNCTION zev.admin_configure_monitor(text,boolean,integer,bigint);
        DROP FUNCTION zev.admin_read_monitor(text);
        DROP FUNCTION zev.monitor_snapshot();
        DROP FUNCTION zev.assert_monitor_admin(text);
        DROP TABLE zev.monitor_admin_events;
        """);
}
