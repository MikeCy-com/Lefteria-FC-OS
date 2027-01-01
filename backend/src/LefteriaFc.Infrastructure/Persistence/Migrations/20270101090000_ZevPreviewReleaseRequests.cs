using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Owner-consented preview requests for independent host review only.
/// A reviewed request grants no authority to deploy and never executes a host command.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270101090000_ZevPreviewReleaseRequests")]
public sealed class ZevPreviewReleaseRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.preview_release_requests(
          request_id uuid PRIMARY KEY CHECK(request_id<>'00000000-0000-0000-0000-000000000000'),
          actor_id uuid NOT NULL, session_id uuid NOT NULL,
          release_id uuid NOT NULL CHECK(release_id<>'00000000-0000-0000-0000-000000000000'),
          plan_sha256 text NOT NULL CHECK(plan_sha256 ~ '^[0-9a-f]{64}$'),
          revision bigint NOT NULL CHECK(revision BETWEEN 0 AND 9007199254740991),
          report_sequence bigint NOT NULL CHECK(report_sequence BETWEEN 1 AND 9007199254740991),
          report_sha256 text NOT NULL CHECK(report_sha256 ~ '^[0-9a-f]{64}$'),
          action text NOT NULL CHECK(action IN ('deploy','pause','rollback')),
          state text NOT NULL CHECK(state IN ('pending_review','reviewed','declined','cancelled','expired')),
          requested_at timestamptz NOT NULL CHECK(isfinite(requested_at)),
          expires_at timestamptz NOT NULL CHECK(isfinite(expires_at) AND expires_at>requested_at AND expires_at<=requested_at+interval '5 minutes'),
          resolved_at timestamptz CHECK(isfinite(resolved_at) AND resolved_at>=requested_at),
          CHECK((state='pending_review')=(resolved_at IS NULL))
        );
        CREATE UNIQUE INDEX zev_preview_release_one_pending ON zev.preview_release_requests((true)) WHERE state='pending_review';
        CREATE INDEX zev_preview_release_requests_actor ON zev.preview_release_requests(actor_id,requested_at DESC);
        ALTER TABLE zev.preview_release_requests ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.preview_release_requests FROM PUBLIC;

        CREATE FUNCTION zev.preview_release_request_row(_request uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('request_id',q.request_id,'release_id',q.release_id,'plan_sha256',q.plan_sha256,
            'revision',q.revision,'report_sequence',q.report_sequence,'action',q.action,
            'state',CASE WHEN q.state='pending_review' AND q.expires_at<=clock_timestamp() THEN 'expired' ELSE q.state END,
            'requested_at',q.requested_at,'expires_at',q.expires_at,
            'resolved_at',CASE WHEN q.state='pending_review' AND q.expires_at<=clock_timestamp() THEN q.expires_at ELSE q.resolved_at END)
          FROM zev.preview_release_requests q WHERE q.request_id=_request;
        $row$;

        CREATE FUNCTION zev.preview_release_request_eligible(_p jsonb,_action text,_tick timestamptz) RETURNS boolean
          LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $eligible$
          SELECT coalesce(
            _p->>'environment'='preview' AND _p->>'target_id'='lefteria-os-preview'
            AND _p->'production_authorized'='false'::jsonb AND _p->'execution_enabled'='true'::jsonb
            AND (_p->>'reported_at')::timestamptz BETWEEN _tick-interval '2 minutes' AND _tick
            AND (_p->>'rollback_until')::timestamptz>_tick
            AND CASE _action
              WHEN 'pause' THEN _p->>'state' NOT IN ('deployment_in_progress','rollback_in_progress','rolled_back')
              WHEN 'deploy' THEN _p->>'state'='ready' AND (_p->>'approval_expires_at')::timestamptz>_tick
                AND _p->'monitor_enabled'='true'::jsonb
                AND (_p->'observation'->>'observed_at')::timestamptz BETWEEN _tick-interval '2 minutes' AND _tick
                AND _p->'observation'->>'source_sha'=_p->>'previous_sha'
                AND _p->'observation'->'health'='{"api":"healthy","web":"healthy","readiness":"healthy","critical_smoke":"healthy"}'::jsonb
              WHEN 'rollback' THEN _p->>'state'='rollback_required' AND _p->'auto_rollback'='true'::jsonb
                AND _p->'rollback_attempted'='false'::jsonb AND _p->'monitor_enabled'='true'::jsonb
                AND (_p->'observation'->>'observed_at')::timestamptz BETWEEN _tick-interval '2 minutes' AND _tick
                AND _p->'observation'->>'release_id'=_p->>'release_id'
                AND _p->'observation'->>'source_sha'=_p->>'source_sha'
                AND EXISTS(SELECT 1 FROM jsonb_each_text(_p->'observation'->'health') h WHERE h.value='failed')
                AND NOT EXISTS(SELECT 1 FROM jsonb_each_text(_p->'observation'->'health') h WHERE h.value NOT IN ('healthy','failed'))
              ELSE false END,false);
        $eligible$;

        CREATE FUNCTION zev.admin_read_preview_release_requests(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE actor uuid;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          RETURN coalesce((SELECT jsonb_agg(zev.preview_release_request_row(q.request_id) ORDER BY q.requested_at DESC,q.request_id DESC)
            FROM (SELECT request_id,requested_at FROM zev.preview_release_requests WHERE actor_id=actor
              ORDER BY requested_at DESC,request_id DESC LIMIT 50) q),'[]'::jsonb);
        END $read$;

        CREATE FUNCTION zev.admin_create_preview_release_request(_digest text,_request uuid,_release uuid,_plan text,
          _revision bigint,_sequence bigint,_report text,_action text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $create$
        DECLARE actor uuid; sid uuid; prior zev.preview_release_requests%ROWTYPE;
          latest zev.preview_release_latest%ROWTYPE; p jsonb; tick timestamptz; expires timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _request IS NULL OR _request='00000000-0000-0000-0000-000000000000' OR _release IS NULL OR
            _plan IS NULL OR _plan !~ '^[0-9a-f]{64}$' OR _revision IS NULL OR _revision NOT BETWEEN 0 AND 9007199254740991 OR
            _sequence IS NULL OR _sequence NOT BETWEEN 1 AND 9007199254740991 OR _report IS NULL OR _report !~ '^[0-9a-f]{64}$'
            OR _action IS NULL OR _action NOT IN ('deploy','pause','rollback') THEN
            RAISE EXCEPTION 'zev_invalid_release_request' USING ERRCODE='22023'; END IF;
          SELECT s.id INTO STRICT sid FROM identity.admin_sessions s WHERE s.token_digest=_digest AND s.admin_account_id=actor;
          LOCK TABLE zev.preview_release_requests IN SHARE ROW EXCLUSIVE MODE;
          tick:=clock_timestamp();
          UPDATE zev.preview_release_requests q SET state='expired',resolved_at=q.expires_at
            WHERE q.state='pending_review' AND q.expires_at<=tick;
          SELECT * INTO prior FROM zev.preview_release_requests WHERE request_id=_request;
          IF FOUND THEN
            IF prior.actor_id<>actor OR prior.session_id<>sid THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
            IF prior.release_id<>_release OR prior.plan_sha256<>_plan OR prior.revision<>_revision OR
              prior.report_sequence<>_sequence OR prior.report_sha256<>_report OR prior.action<>_action THEN
              RAISE EXCEPTION 'zev_release_request_conflict' USING ERRCODE='23505'; END IF;
            RETURN zev.preview_release_request_row(_request);
          END IF;
          SELECT * INTO latest FROM zev.preview_release_latest WHERE singleton FOR SHARE;
          IF NOT FOUND OR latest.release_id<>_release OR latest.plan_sha256<>_plan OR
            latest.revision IS DISTINCT FROM _revision OR latest.sequence<>_sequence OR
            encode(sha256(convert_to(latest.payload,'UTF8')),'hex')<>_report THEN
            RAISE EXCEPTION 'zev_release_report_changed' USING ERRCODE='55000'; END IF;
          p:=latest.payload::jsonb;
          tick:=clock_timestamp();
          IF NOT zev.preview_release_request_eligible(p,_action,tick) THEN
            RAISE EXCEPTION 'zev_release_request_blocked' USING ERRCODE='55000'; END IF;
          IF EXISTS(SELECT 1 FROM zev.preview_release_requests WHERE state='pending_review') OR
            (SELECT count(*) FROM zev.preview_release_requests)>=10000 OR
            (SELECT count(*) FROM zev.preview_release_requests WHERE actor_id=actor AND requested_at>=tick-interval '1 hour')>=12 THEN
            RAISE EXCEPTION 'zev_release_request_capacity' USING ERRCODE='55000'; END IF;
          expires:=least(tick+interval '5 minutes', (p->>'rollback_until')::timestamptz,
            CASE WHEN _action='deploy' THEN (p->>'approval_expires_at')::timestamptz ELSE 'infinity'::timestamptz END);
          IF expires<=tick THEN RAISE EXCEPTION 'zev_release_request_expired' USING ERRCODE='55000'; END IF;
          INSERT INTO zev.preview_release_requests(request_id,actor_id,session_id,release_id,plan_sha256,revision,
            report_sequence,report_sha256,action,state,requested_at,expires_at)
          VALUES(_request,actor,sid,_release,_plan,_revision,_sequence,_report,_action,'pending_review',tick,expires);
          RETURN zev.preview_release_request_row(_request);
        END $create$;

        CREATE FUNCTION zev.admin_cancel_preview_release_request(_digest text,_request uuid) RETURNS jsonb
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

        -- Host role may read only a particular pending request and its current status
        -- envelope. It cannot obtain actor/session credentials or invoke an executor.
        CREATE FUNCTION zev.host_read_preview_release_request(_request uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $hostread$
          SELECT jsonb_build_object('request',zev.preview_release_request_row(q.request_id),
            'status',jsonb_build_object('payload',l.payload,'signature',l.signature))
          FROM zev.preview_release_requests q JOIN zev.preview_release_latest l
            ON l.singleton AND l.release_id=q.release_id AND l.plan_sha256=q.plan_sha256 AND l.revision=q.revision
          WHERE q.request_id=_request AND q.state='pending_review' AND q.expires_at>clock_timestamp();
        $hostread$;

        CREATE FUNCTION zev.host_review_preview_release_request(_request uuid,_sequence bigint,_report text,_accept boolean) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $review$
        DECLARE prior zev.preview_release_requests%ROWTYPE; current_report zev.preview_release_latest%ROWTYPE;
          digest text; actor uuid; tick timestamptz;
        BEGIN
          IF _request IS NULL OR _sequence IS NULL OR _sequence NOT BETWEEN 1 AND 9007199254740991 OR
            _report IS NULL OR _report !~ '^[0-9a-f]{64}$' OR _accept IS NULL THEN
            RAISE EXCEPTION 'zev_invalid_release_request' USING ERRCODE='22023'; END IF;
          SELECT * INTO prior FROM zev.preview_release_requests WHERE request_id=_request;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_release_request_missing' USING ERRCODE='55000'; END IF;
          SELECT s.token_digest INTO digest FROM identity.admin_sessions s WHERE s.id=prior.session_id AND s.admin_account_id=prior.actor_id;
          actor:=zev.assert_monitor_admin(digest);
          IF actor<>prior.actor_id THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          SELECT * INTO STRICT prior FROM zev.preview_release_requests WHERE request_id=_request FOR UPDATE;
          SELECT * INTO current_report FROM zev.preview_release_latest WHERE singleton FOR SHARE;
          tick:=clock_timestamp();
          IF NOT FOUND OR prior.state<>'pending_review' OR prior.expires_at<=tick OR current_report.release_id<>prior.release_id OR
            current_report.plan_sha256<>prior.plan_sha256 OR current_report.revision IS DISTINCT FROM prior.revision OR
            current_report.sequence<>_sequence OR _sequence<prior.report_sequence OR
            encode(sha256(convert_to(current_report.payload,'UTF8')),'hex')<>_report OR
            NOT zev.preview_release_request_eligible(current_report.payload::jsonb,prior.action,tick) THEN
            RAISE EXCEPTION 'zev_release_request_changed' USING ERRCODE='55000'; END IF;
          UPDATE zev.preview_release_requests SET state=CASE WHEN _accept THEN 'reviewed' ELSE 'declined' END,
            resolved_at=tick WHERE request_id=_request;
          RETURN zev.preview_release_request_row(_request);
        END $review$;
        REVOKE ALL ON FUNCTION zev.preview_release_request_row(uuid),zev.preview_release_request_eligible(jsonb,text,timestamptz),
          zev.admin_read_preview_release_requests(text),zev.admin_create_preview_release_request(text,uuid,uuid,text,bigint,bigint,text,text),
          zev.admin_cancel_preview_release_request(text,uuid),zev.host_read_preview_release_request(uuid),
          zev.host_review_preview_release_request(uuid,bigint,text,boolean) FROM PUBLIC;
        """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.preview_release_requests IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.preview_release_requests) THEN
            RAISE EXCEPTION 'zev_release_request_history_requires_forward_recovery';
          END IF;
        END $protect$;
        DROP FUNCTION zev.host_review_preview_release_request(uuid,bigint,text,boolean);
        DROP FUNCTION zev.host_read_preview_release_request(uuid);
        DROP FUNCTION zev.admin_cancel_preview_release_request(text,uuid);
        DROP FUNCTION zev.admin_create_preview_release_request(text,uuid,uuid,text,bigint,bigint,text,text);
        DROP FUNCTION zev.admin_read_preview_release_requests(text);
        DROP FUNCTION zev.preview_release_request_eligible(jsonb,text,timestamptz);
        DROP FUNCTION zev.preview_release_request_row(uuid);
        DROP TABLE zev.preview_release_requests;
        """);
}
