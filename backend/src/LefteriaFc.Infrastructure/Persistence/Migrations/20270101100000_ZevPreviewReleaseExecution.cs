using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>One-shot audited host execution of independently reviewed preview requests.
/// Claiming a request is not proof of an effect; ambiguous effects block new claims.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270101100000_ZevPreviewReleaseExecution")]
public sealed class ZevPreviewReleaseExecution : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.preview_release_executions(
          request_id uuid PRIMARY KEY REFERENCES zev.preview_release_requests(request_id),
          claim_id uuid NOT NULL UNIQUE,
          report_sequence bigint NOT NULL CHECK(report_sequence BETWEEN 1 AND 9007199254740991),
          report_sha256 text NOT NULL CHECK(report_sha256 ~ '^[0-9a-f]{64}$'),
          claimed_at timestamptz NOT NULL CHECK(isfinite(claimed_at)),
          completed_at timestamptz CHECK(isfinite(completed_at) AND completed_at>=claimed_at),
          outcome text CHECK(outcome IN ('dispatched','paused','unconfirmed')),
          CHECK((outcome IS NULL)=(completed_at IS NULL))
        );
        -- No automatic replay, reclaim, or reset of an unresolved execution.
        CREATE UNIQUE INDEX zev_preview_release_one_execution ON zev.preview_release_executions((true))
          WHERE outcome IS NULL OR outcome='unconfirmed';
        ALTER TABLE zev.preview_release_executions ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.preview_release_executions FROM PUBLIC;

        CREATE OR REPLACE FUNCTION zev.preview_release_request_row(_request uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('request_id',q.request_id,'release_id',q.release_id,'plan_sha256',q.plan_sha256,
            'revision',q.revision,'report_sequence',q.report_sequence,'action',q.action,
            'state',CASE WHEN e.request_id IS NOT NULL THEN
              CASE WHEN e.outcome IS NULL THEN 'execution_claimed' ELSE 'execution_'||e.outcome END
              WHEN q.state IN ('pending_review','reviewed') AND q.expires_at<=clock_timestamp() THEN 'expired'
              ELSE q.state END,
            'requested_at',q.requested_at,'expires_at',q.expires_at,
            'resolved_at',CASE WHEN e.request_id IS NOT NULL THEN e.claimed_at
              WHEN q.state IN ('pending_review','reviewed') AND q.expires_at<=clock_timestamp() THEN q.expires_at
              ELSE q.resolved_at END)
          FROM zev.preview_release_requests q LEFT JOIN zev.preview_release_executions e ON e.request_id=q.request_id
          WHERE q.request_id=_request;
        $row$;

        CREATE OR REPLACE FUNCTION zev.admin_cancel_preview_release_request(_digest text,_request uuid) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $cancel$
        DECLARE actor uuid; prior zev.preview_release_requests%ROWTYPE; tick timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          SELECT * INTO prior FROM zev.preview_release_requests WHERE request_id=_request AND actor_id=actor FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          tick:=clock_timestamp();
          IF prior.state IN ('pending_review','reviewed') AND NOT EXISTS(
            SELECT 1 FROM zev.preview_release_executions WHERE request_id=_request) THEN
            UPDATE zev.preview_release_requests SET
              state=CASE WHEN prior.expires_at<=tick THEN 'expired' ELSE 'cancelled' END,
              resolved_at=least(prior.expires_at,tick) WHERE request_id=_request;
          END IF;
          RETURN zev.preview_release_request_row(_request);
        END $cancel$;

        CREATE FUNCTION zev.host_read_reviewed_preview_release_request(_request uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
          SELECT jsonb_build_object('request',zev.preview_release_request_row(q.request_id),
            'status',jsonb_build_object('payload',l.payload,'signature',l.signature))
          FROM zev.preview_release_requests q JOIN zev.preview_release_latest l
            ON l.singleton AND l.release_id=q.release_id AND l.plan_sha256=q.plan_sha256 AND l.revision=q.revision
          WHERE q.request_id=_request AND q.state='reviewed' AND q.expires_at>clock_timestamp()
            AND NOT EXISTS(SELECT 1 FROM zev.preview_release_executions e WHERE e.request_id=q.request_id);
        $read$;

        CREATE FUNCTION zev.host_claim_preview_release_execution(_request uuid,_action text,_sequence bigint,_report text)
          RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $claim$
        DECLARE q zev.preview_release_requests%ROWTYPE; l zev.preview_release_latest%ROWTYPE;
          digest text; actor uuid; stamp timestamptz; claim uuid;
        BEGIN
          IF _request IS NULL OR _action IS NULL OR _action NOT IN ('deploy','pause','rollback') OR
            _sequence IS NULL OR _sequence NOT BETWEEN 1 AND 9007199254740991 OR
            _report IS NULL OR _report !~ '^[0-9a-f]{64}$' THEN
            RAISE EXCEPTION 'zev_invalid_release_execution' USING ERRCODE='22023'; END IF;
          SELECT * INTO q FROM zev.preview_release_requests WHERE request_id=_request;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_release_request_missing' USING ERRCODE='55000'; END IF;
          SELECT s.token_digest INTO digest FROM identity.admin_sessions s WHERE s.id=q.session_id AND s.admin_account_id=q.actor_id;
          actor:=zev.assert_monitor_admin(digest);
          IF actor<>q.actor_id THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          SELECT * INTO STRICT q FROM zev.preview_release_requests WHERE request_id=_request FOR UPDATE;
          SELECT * INTO l FROM zev.preview_release_latest WHERE singleton FOR SHARE;
          stamp:=clock_timestamp();
          IF NOT FOUND OR q.state<>'reviewed' OR q.action<>_action OR q.expires_at<=stamp OR
            l.release_id<>q.release_id OR l.plan_sha256<>q.plan_sha256 OR l.revision IS DISTINCT FROM q.revision OR
            l.sequence<>_sequence OR _sequence<q.report_sequence OR
            encode(sha256(convert_to(l.payload,'UTF8')),'hex')<>_report OR
            NOT zev.preview_release_request_eligible(l.payload::jsonb,q.action,stamp) OR
            EXISTS(SELECT 1 FROM zev.preview_release_executions e WHERE e.request_id=q.request_id OR e.outcome IS NULL OR e.outcome='unconfirmed')
            THEN RAISE EXCEPTION 'zev_release_execution_blocked' USING ERRCODE='55000'; END IF;
          claim:=gen_random_uuid();
          INSERT INTO zev.preview_release_executions(request_id,claim_id,report_sequence,report_sha256,claimed_at)
            VALUES(_request,claim,_sequence,_report,stamp);
          RETURN jsonb_build_object('request_id',_request,'claim_id',claim,'action',q.action,'release_id',q.release_id,
            'revision',q.revision,'plan_sha256',q.plan_sha256,'report_sequence',_sequence,'report_sha256',_report,
            'expires_at',q.expires_at);
        END $claim$;

        CREATE FUNCTION zev.host_check_preview_release_execution(_request uuid,_claim uuid) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $check$
        DECLARE q zev.preview_release_requests%ROWTYPE; digest text; actor uuid;
        BEGIN
          SELECT * INTO q FROM zev.preview_release_requests WHERE request_id=_request;
          IF NOT FOUND THEN RETURN false; END IF;
          SELECT s.token_digest INTO digest FROM identity.admin_sessions s WHERE s.id=q.session_id AND s.admin_account_id=q.actor_id;
          actor:=zev.assert_monitor_admin(digest);
          IF actor<>q.actor_id THEN RETURN false; END IF;
          PERFORM 1 FROM zev.preview_release_requests r JOIN zev.preview_release_executions e ON e.request_id=r.request_id
            WHERE r.request_id=_request AND r.state='reviewed' AND e.claim_id=_claim AND e.outcome IS NULL
              AND r.expires_at>clock_timestamp() FOR SHARE OF r,e;
          RETURN FOUND;
        END $check$;

        -- A completion receipt may be recorded after expiration/revocation:
        -- it documents an already attempted effect, never grants new authority.
        CREATE FUNCTION zev.host_finish_preview_release_execution(_request uuid,_claim uuid,_outcome text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        BEGIN
          IF _outcome IS NULL OR _outcome NOT IN ('dispatched','paused','unconfirmed') THEN
            RAISE EXCEPTION 'zev_invalid_release_execution' USING ERRCODE='22023'; END IF;
          UPDATE zev.preview_release_executions e SET outcome=_outcome,completed_at=greatest(clock_timestamp(),e.claimed_at)
            FROM zev.preview_release_requests q
            WHERE e.request_id=_request AND e.claim_id=_claim AND e.outcome IS NULL AND q.request_id=e.request_id
              AND (_outcome='unconfirmed' OR (_outcome='paused' AND q.action='pause') OR
                (_outcome='dispatched' AND q.action IN ('deploy','rollback')));
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_release_execution_not_claimed' USING ERRCODE='55000'; END IF;
          RETURN zev.preview_release_request_row(_request);
        END $finish$;

        REVOKE ALL ON FUNCTION zev.host_read_reviewed_preview_release_request(uuid),
          zev.host_claim_preview_release_execution(uuid,text,bigint,text),zev.host_check_preview_release_execution(uuid,uuid),
          zev.host_finish_preview_release_execution(uuid,uuid,text) FROM PUBLIC;
        """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.preview_release_executions IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.preview_release_executions) THEN
            RAISE EXCEPTION 'zev_release_execution_history_requires_forward_recovery';
          END IF;
        END $protect$;
        DROP FUNCTION zev.host_finish_preview_release_execution(uuid,uuid,text);
        DROP FUNCTION zev.host_check_preview_release_execution(uuid,uuid);
        DROP FUNCTION zev.host_claim_preview_release_execution(uuid,text,bigint,text);
        DROP FUNCTION zev.host_read_reviewed_preview_release_request(uuid);
        CREATE OR REPLACE FUNCTION zev.preview_release_request_row(_request uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('request_id',q.request_id,'release_id',q.release_id,'plan_sha256',q.plan_sha256,
            'revision',q.revision,'report_sequence',q.report_sequence,'action',q.action,
            'state',CASE WHEN q.state='pending_review' AND q.expires_at<=clock_timestamp() THEN 'expired' ELSE q.state END,
            'requested_at',q.requested_at,'expires_at',q.expires_at,
            'resolved_at',CASE WHEN q.state='pending_review' AND q.expires_at<=clock_timestamp() THEN q.expires_at ELSE q.resolved_at END)
          FROM zev.preview_release_requests q WHERE q.request_id=_request;
        $row$;
        CREATE OR REPLACE FUNCTION zev.admin_cancel_preview_release_request(_digest text,_request uuid) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $cancel$
        DECLARE actor uuid; prior zev.preview_release_requests%ROWTYPE; tick timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          SELECT * INTO prior FROM zev.preview_release_requests WHERE request_id=_request AND actor_id=actor FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          tick:=clock_timestamp();
          IF prior.state='pending_review' THEN
            UPDATE zev.preview_release_requests SET
              state=CASE WHEN prior.expires_at<=tick THEN 'expired' ELSE 'cancelled' END,
              resolved_at=least(prior.expires_at,tick) WHERE request_id=_request;
          END IF;
          RETURN zev.preview_release_request_row(_request);
        END $cancel$;
        DROP TABLE zev.preview_release_executions;
        """);
}
