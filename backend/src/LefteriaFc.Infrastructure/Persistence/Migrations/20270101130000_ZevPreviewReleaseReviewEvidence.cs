using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Retain the exact independently reviewed report separately from
/// the original owner request and the fresh execution claim.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270101130000_ZevPreviewReleaseReviewEvidence")]
public sealed class ZevPreviewReleaseReviewEvidence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.preview_release_review_evidence(
          request_id uuid PRIMARY KEY REFERENCES zev.preview_release_requests(request_id) ON DELETE RESTRICT,
          report_sequence bigint NOT NULL CHECK(report_sequence BETWEEN 1 AND 9007199254740991),
          report_sha256 text NOT NULL CHECK(report_sha256 ~ '^[0-9a-f]{64}$'),
          reviewed_at timestamptz NOT NULL CHECK(isfinite(reviewed_at)),
          accepted boolean NOT NULL
        );
        ALTER TABLE zev.preview_release_review_evidence ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.preview_release_review_evidence FROM PUBLIC;

        -- The original request retains its own sequence/digest. Review
        -- consumes an exact later-or-equal eligible signed report. Execution
        -- may use a newer fresh report only for that same immutable release,
        -- plan, revision and action, under the existing eligibility checks.
        -- Old reviewed rows without an actual receipt cannot be executed.
        CREATE OR REPLACE FUNCTION zev.host_review_preview_release_request(_request uuid,_sequence bigint,_report text,_accept boolean) RETURNS jsonb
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
            (_sequence=prior.report_sequence AND _report<>prior.report_sha256) OR
            encode(sha256(convert_to(current_report.payload,'UTF8')),'hex')<>_report OR
            NOT zev.preview_release_request_eligible(current_report.payload::jsonb,prior.action,tick) THEN
            RAISE EXCEPTION 'zev_release_request_changed' USING ERRCODE='55000'; END IF;
          INSERT INTO zev.preview_release_review_evidence(request_id,report_sequence,report_sha256,reviewed_at,accepted)
            VALUES(_request,_sequence,_report,tick,_accept);
          UPDATE zev.preview_release_requests SET state=CASE WHEN _accept THEN 'reviewed' ELSE 'declined' END,
            resolved_at=tick WHERE request_id=_request;
          RETURN zev.preview_release_request_row(_request);
        END $review$;

        CREATE OR REPLACE FUNCTION zev.host_read_reviewed_preview_release_request(_request uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
          SELECT jsonb_build_object('request',zev.preview_release_request_row(q.request_id),
            'status',jsonb_build_object('payload',l.payload,'signature',l.signature))
          FROM zev.preview_release_requests q
          JOIN zev.preview_release_review_evidence v ON v.request_id=q.request_id AND v.accepted
            AND v.reviewed_at=q.resolved_at AND v.report_sequence>=q.report_sequence
            AND (v.report_sequence>q.report_sequence OR v.report_sha256=q.report_sha256)
          JOIN zev.preview_release_latest l
            ON l.singleton AND l.release_id=q.release_id AND l.plan_sha256=q.plan_sha256 AND l.revision=q.revision
          WHERE q.request_id=_request AND q.state='reviewed' AND q.expires_at>clock_timestamp()
            AND l.sequence>=v.report_sequence
            AND (l.sequence>v.report_sequence OR encode(sha256(convert_to(l.payload,'UTF8')),'hex')=v.report_sha256)
            AND zev.preview_release_request_eligible(l.payload::jsonb,q.action,clock_timestamp())
            AND NOT EXISTS(SELECT 1 FROM zev.preview_release_executions e WHERE e.request_id=q.request_id);
        $read$;

        CREATE OR REPLACE FUNCTION zev.host_claim_preview_release_execution(_request uuid,_action text,_sequence bigint,_report text)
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
            NOT EXISTS(SELECT 1 FROM zev.preview_release_review_evidence v
              WHERE v.request_id=q.request_id AND v.accepted AND v.reviewed_at=q.resolved_at
                AND v.report_sequence>=q.report_sequence AND v.report_sequence<=_sequence
                AND (v.report_sequence>q.report_sequence OR v.report_sha256=q.report_sha256)
                AND (v.report_sequence<_sequence OR v.report_sha256=_report)) OR
            EXISTS(SELECT 1 FROM zev.preview_release_executions e WHERE e.request_id=q.request_id OR e.outcome IS NULL OR e.outcome='unconfirmed')
            THEN RAISE EXCEPTION 'zev_release_execution_blocked' USING ERRCODE='55000'; END IF;
          claim:=gen_random_uuid();
          INSERT INTO zev.preview_release_executions(request_id,claim_id,report_sequence,report_sha256,claimed_at)
            VALUES(_request,claim,_sequence,_report,stamp);
          RETURN jsonb_build_object('request_id',_request,'claim_id',claim,'action',q.action,'release_id',q.release_id,
            'revision',q.revision,'plan_sha256',q.plan_sha256,'report_sequence',_sequence,'report_sha256',_report,
            'expires_at',q.expires_at);
        END $claim$;

        CREATE OR REPLACE FUNCTION zev.host_check_preview_release_execution(_request uuid,_claim uuid) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $check$
        DECLARE q zev.preview_release_requests%ROWTYPE; digest text; actor uuid;
        BEGIN
          SELECT * INTO q FROM zev.preview_release_requests WHERE request_id=_request;
          IF NOT FOUND THEN RETURN false; END IF;
          SELECT s.token_digest INTO digest FROM identity.admin_sessions s WHERE s.id=q.session_id AND s.admin_account_id=q.actor_id;
          actor:=zev.assert_monitor_admin(digest);
          IF actor<>q.actor_id THEN RETURN false; END IF;
          PERFORM 1 FROM zev.preview_release_requests r JOIN zev.preview_release_executions e ON e.request_id=r.request_id
            JOIN zev.preview_release_review_evidence v ON v.request_id=r.request_id AND v.accepted
              AND v.reviewed_at=r.resolved_at AND v.report_sequence>=r.report_sequence AND v.report_sequence<=e.report_sequence
              AND (v.report_sequence>r.report_sequence OR v.report_sha256=r.report_sha256)
              AND (v.report_sequence<e.report_sequence OR v.report_sha256=e.report_sha256)
            WHERE r.request_id=_request AND r.state='reviewed' AND e.claim_id=_claim AND e.outcome IS NULL
              AND r.expires_at>clock_timestamp() FOR SHARE OF r,e,v;
          RETURN FOUND;
        END $check$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.preview_release_review_evidence IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.preview_release_review_evidence) THEN
            RAISE EXCEPTION 'zev_release_review_evidence_requires_forward_recovery';
          END IF;
        END $protect$;
        CREATE OR REPLACE FUNCTION zev.host_check_preview_release_execution(_request uuid,_claim uuid) RETURNS boolean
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
        CREATE OR REPLACE FUNCTION zev.host_claim_preview_release_execution(_request uuid,_action text,_sequence bigint,_report text)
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
        CREATE OR REPLACE FUNCTION zev.host_read_reviewed_preview_release_request(_request uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
          SELECT jsonb_build_object('request',zev.preview_release_request_row(q.request_id),
            'status',jsonb_build_object('payload',l.payload,'signature',l.signature))
          FROM zev.preview_release_requests q JOIN zev.preview_release_latest l
            ON l.singleton AND l.release_id=q.release_id AND l.plan_sha256=q.plan_sha256 AND l.revision=q.revision
          WHERE q.request_id=_request AND q.state='reviewed' AND q.expires_at>clock_timestamp()
            AND NOT EXISTS(SELECT 1 FROM zev.preview_release_executions e WHERE e.request_id=q.request_id);
        $read$;
        CREATE OR REPLACE FUNCTION zev.host_review_preview_release_request(_request uuid,_sequence bigint,_report text,_accept boolean) RETURNS jsonb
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
        DROP TABLE zev.preview_release_review_evidence;
        """);
}
