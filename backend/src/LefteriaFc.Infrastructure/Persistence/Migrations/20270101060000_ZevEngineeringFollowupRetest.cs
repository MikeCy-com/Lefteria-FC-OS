using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>One isolated follow-up build, with a separate attestation domain.
/// Its evidence never enters the ordinary publication tables.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270101060000_ZevEngineeringFollowupRetest")]
public sealed class ZevEngineeringFollowupRetest : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.engineering_followup_builds(
          request_id uuid PRIMARY KEY REFERENCES zev.engineering_followups(request_id) ON DELETE RESTRICT,
          revision integer NOT NULL CHECK(revision IN (2,5)),
          bundle_sha256 text NOT NULL CHECK(bundle_sha256 ~ '^[0-9a-f]{64}$'),
          key_sha256 text NOT NULL CHECK(key_sha256 ~ '^[0-9a-f]{64}$'),
          state text NOT NULL CHECK(state IN ('queued','leased','submitted','verified','rejected','failed','expired','cancelled')),
          queued_at timestamptz NOT NULL CHECK(isfinite(queued_at)),
          updated_at timestamptz NOT NULL CHECK(isfinite(updated_at) AND updated_at>=queued_at),
          claimed_at timestamptz CHECK(isfinite(claimed_at) AND claimed_at BETWEEN queued_at AND updated_at),
          envelope jsonb,lease uuid UNIQUE,lease_until timestamptz CHECK(isfinite(lease_until)),
          payload text,signature text,signer_sha256 text CHECK(signer_sha256 ~ '^[0-9a-f]{64}$'),
          CHECK((state='queued')=(envelope IS NOT NULL)),
          CHECK(state NOT IN ('leased','submitted','verified','rejected','failed') OR claimed_at IS NOT NULL),
          CHECK((state='leased' AND lease IS NOT NULL AND lease_until IS NOT NULL AND lease_until>updated_at)
             OR (state<>'leased' AND lease IS NULL AND lease_until IS NULL)),
          CHECK((state IN ('submitted','verified') AND payload IS NOT NULL AND octet_length(payload) BETWEEN 1 AND 8192
               AND signature IS NOT NULL AND signature ~ '^[A-Za-z0-9+/]{86}==$')
             OR (state NOT IN ('submitted','verified') AND payload IS NULL AND signature IS NULL)),
          CHECK((state='verified')=(signer_sha256 IS NOT NULL))
        );
        CREATE UNIQUE INDEX zev_followup_build_one_lease ON zev.engineering_followup_builds ((true)) WHERE state='leased';
        ALTER TABLE zev.engineering_followup_builds ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.engineering_followup_builds FROM PUBLIC;

        CREATE FUNCTION zev.followup_build_row(_request uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('state',d.state,'queued_at',d.queued_at,'updated_at',d.updated_at,'lease_until',d.lease_until,
            'evidence',CASE WHEN d.state='verified' THEN jsonb_build_object(
              'cycle_id',d.request_id,'revision',d.revision,'bundle_sha256',d.bundle_sha256,'state',p->>'state',
              'exit_code',p->'exit_code','profile',p->>'profile','image_id',p->>'image_id','candidate_blob_sha',p->>'candidate_blob_sha',
              'patch_sha256',p->>'patch_sha256','receipt_sha256',p->>'receipt_sha256','signer_sha256',d.signer_sha256,
              'attestation_sha256',encode(sha256(convert_to(d.payload,'UTF8')),'hex'),'finished_at',p->>'finished_at','recorded_at',d.updated_at)
              ELSE NULL END)
          FROM zev.engineering_followup_builds d CROSS JOIN LATERAL (SELECT CASE WHEN d.state='verified' THEN d.payload::jsonb ELSE NULL END AS p) s WHERE d.request_id=_request;
        $row$;

        CREATE OR REPLACE FUNCTION zev.followup_row(_id uuid,_rev integer) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('request_id',f.request_id,'cycle_id',f.cycle_id,'revision',f.revision,
            'head_sha',f.head_sha,'check_id',f.check_id,
            'state',CASE WHEN f.state='reserved' AND f.lease_until<=statement_timestamp() THEN 'expired' ELSE f.state END,
            'requested_at',f.requested_at,'finished_at',CASE WHEN f.state='reserved' AND f.lease_until<=statement_timestamp()
              THEN f.lease_until ELSE f.finished_at END,'bundle_sha256',f.bundle_sha256,'retest',zev.followup_build_row(f.request_id))
          FROM zev.engineering_followups f WHERE f.cycle_id=_id AND f.revision=_rev;
        $row$;

        CREATE FUNCTION zev.admin_finish_followup_with_build(_digest text,_request uuid,_id uuid,_rev integer,_hash text,_envelope jsonb) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE actor uuid; f zev.engineering_followups%ROWTYPE; result jsonb; tick timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _request IS NULL OR _rev IS NULL OR _rev NOT IN (2,5) OR _hash IS NULL OR _hash !~ '^[0-9a-f]{64}$' OR
             jsonb_typeof(_envelope) IS DISTINCT FROM 'object' OR NOT(_envelope ?& ARRAY[
               'schema_version','cycle_id','revision','bundle_sha256','key_sha256','wrapped_key','nonce','tag','ciphertext']) OR
             (SELECT count(*) FROM jsonb_object_keys(_envelope))<>9 OR
             _envelope->'schema_version' IS DISTINCT FROM '1'::jsonb OR
             _envelope->>'cycle_id' IS DISTINCT FROM _request::text OR _envelope->'revision' IS DISTINCT FROM to_jsonb(_rev) OR
             _envelope->>'bundle_sha256' IS DISTINCT FROM _hash OR
             EXISTS(SELECT 1 FROM unnest(ARRAY['bundle_sha256','key_sha256','wrapped_key','nonce','tag','ciphertext']) k
               WHERE jsonb_typeof(_envelope->k) IS DISTINCT FROM 'string') OR
             _envelope->>'key_sha256' !~ '^[0-9a-f]{64}$' OR length(_envelope->>'wrapped_key')<>512 OR
             _envelope->>'wrapped_key' !~ '^[A-Za-z0-9+/]+$' OR _envelope->>'nonce' !~ '^[A-Za-z0-9+/]{16}$' OR
             _envelope->>'tag' !~ '^[A-Za-z0-9+/]{22}==$' OR length(_envelope->>'ciphertext') NOT BETWEEN 4 AND 43692 OR
             length(_envelope->>'ciphertext')%4<>0 OR _envelope->>'ciphertext' !~ '^[A-Za-z0-9+/]+={0,2}$'
            THEN RAISE EXCEPTION 'zev_invalid_followup_envelope' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          SELECT * INTO f FROM zev.engineering_followups WHERE request_id=_request AND cycle_id=_id AND revision=_rev;
          IF NOT EXISTS(SELECT 1 FROM zev.engineering_cycles WHERE id=_id AND actor_id=actor)
            THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF f.request_id IS NULL THEN RAISE EXCEPTION 'zev_followup_conflict' USING ERRCODE='40001'; END IF;
          IF f.state<>'reserved' THEN RETURN zev.followup_row(_id,_rev); END IF;
          result:=zev.admin_finish_followup(_digest,_request,_id,_rev,'proposal',_hash);
          IF result->>'state'<>'proposal' OR result->>'bundle_sha256' IS DISTINCT FROM _hash THEN RETURN result; END IF;
          tick:=clock_timestamp();
          INSERT INTO zev.engineering_followup_builds(request_id,revision,bundle_sha256,key_sha256,state,queued_at,updated_at,envelope)
            VALUES(_request,_rev,_hash,_envelope->>'key_sha256','queued',tick,tick,_envelope);
          RETURN zev.followup_row(_id,_rev);
        END $finish$;

        CREATE FUNCTION zev.followup_build_live(_request uuid,_tick timestamptz) RETURNS boolean
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $live$
          SELECT EXISTS(SELECT 1 FROM zev.engineering_followup_builds d
            JOIN zev.engineering_followups f ON f.request_id=d.request_id
            JOIN zev.engineering_cycles c ON c.id=f.cycle_id
            WHERE d.request_id=_request AND f.state='proposal' AND d.revision=f.revision AND d.bundle_sha256=f.bundle_sha256
              AND zev.build_dispatch_live(c.id,c.revision,c.bundle_sha256)
              AND zev.followup_eligible(f.cycle_id,f.revision,f.head_sha,f.check_id,_tick));
        $live$;

        CREATE FUNCTION zev.followup_build_expire(_tick timestamptz) RETURNS void
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $expire$
        BEGIN
          UPDATE zev.engineering_followup_builds d SET state='cancelled',envelope=NULL,lease=NULL,lease_until=NULL,
            payload=NULL,signature=NULL,updated_at=greatest(d.updated_at,_tick)
            WHERE d.state IN ('queued','leased','submitted') AND NOT zev.followup_build_live(d.request_id,_tick);
          UPDATE zev.engineering_followup_builds d SET state='expired',envelope=NULL,lease=NULL,lease_until=NULL,
            payload=NULL,signature=NULL,updated_at=greatest(d.updated_at,_tick)
            WHERE (d.state='queued' AND d.queued_at<=_tick-interval '24 hours') OR
              (d.state='leased' AND d.lease_until<=_tick) OR (d.state='submitted' AND d.updated_at<=_tick-interval '24 hours');
        END $expire$;

        CREATE FUNCTION zev.followup_build_cancel_changed() RETURNS trigger
          LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $cancel$
        BEGIN
          IF OLD.revision<>NEW.revision OR NEW.state<>'awaiting_build' THEN
            UPDATE zev.engineering_followup_builds d SET state='cancelled',envelope=NULL,lease=NULL,lease_until=NULL,
              payload=NULL,signature=NULL,updated_at=greatest(d.updated_at,clock_timestamp())
              FROM zev.engineering_followups f WHERE d.request_id=f.request_id AND f.cycle_id=OLD.id
                AND f.revision=OLD.revision AND d.state IN ('queued','leased','submitted');
          END IF;
          RETURN NEW;
        END $cancel$;
        CREATE TRIGGER zev_followup_build_cancel AFTER UPDATE OF state,revision ON zev.engineering_cycles
          FOR EACH ROW EXECUTE FUNCTION zev.followup_build_cancel_changed();

        CREATE OR REPLACE FUNCTION zev.build_dispatch_claim(_key text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $claim$
        DECLARE selected zev.engineering_build_dispatches%ROWTYPE; owner_id uuid; tick timestamptz; token uuid;
        BEGIN
          IF _key IS NULL OR _key !~ '^[0-9a-f]{64}$' THEN RAISE EXCEPTION 'zev_invalid_runner_key' USING ERRCODE='22023'; END IF;
          SELECT d.* INTO selected FROM zev.engineering_build_dispatches d JOIN zev.engineering_cycles c ON c.id=d.cycle_id
            WHERE d.state='queued' AND d.key_sha256=_key AND d.queued_at>clock_timestamp()-interval '24 hours'
              AND zev.build_dispatch_live(d.cycle_id,d.revision,d.bundle_sha256)
            ORDER BY c.priority DESC,d.queued_at,d.cycle_id LIMIT 1;
          IF FOUND THEN
            SELECT actor_id INTO owner_id FROM zev.engineering_cycles WHERE id=selected.cycle_id;
            IF NOT zev.research_delegate_allowed(owner_id) THEN selected.cycle_id:=NULL; END IF;
          END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.build_dispatch_expire(tick);PERFORM zev.followup_build_expire(tick);
          IF selected.cycle_id IS NULL OR EXISTS(SELECT 1 FROM zev.engineering_build_dispatches WHERE state='leased') OR
             EXISTS(SELECT 1 FROM zev.engineering_followup_builds WHERE state='leased') OR
             (SELECT count(*) FROM zev.engineering_build_dispatches WHERE claimed_at>=date_trunc('day',tick,'UTC'))+
             (SELECT count(*) FROM zev.engineering_followup_builds WHERE claimed_at>=date_trunc('day',tick,'UTC'))>=4 THEN RETURN NULL; END IF;
          SELECT * INTO selected FROM zev.engineering_build_dispatches d
            WHERE d.cycle_id=selected.cycle_id AND d.revision=selected.revision AND d.state='queued' AND d.key_sha256=_key;
          IF NOT FOUND OR NOT zev.build_dispatch_live(selected.cycle_id,selected.revision,selected.bundle_sha256) THEN RETURN NULL; END IF;
          token:=gen_random_uuid();
          UPDATE zev.engineering_build_dispatches SET state='leased',envelope=NULL,lease=token,claimed_at=tick,
            lease_until=tick+interval '30 minutes',updated_at=tick WHERE cycle_id=selected.cycle_id AND revision=selected.revision;
          RETURN jsonb_build_object('lease',token,'envelope',selected.envelope);
        END $claim$;

        CREATE FUNCTION zev.followup_build_claim(_key text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $claim$
        DECLARE d zev.engineering_followup_builds%ROWTYPE; owner_id uuid; tick timestamptz; token uuid;
        BEGIN
          IF _key IS NULL OR _key !~ '^[0-9a-f]{64}$' THEN RAISE EXCEPTION 'zev_invalid_runner_key' USING ERRCODE='22023'; END IF;
          SELECT b.* INTO d FROM zev.engineering_followup_builds b WHERE b.state='queued' AND b.key_sha256=_key
            AND b.queued_at>clock_timestamp()-interval '24 hours' AND zev.followup_build_live(b.request_id,clock_timestamp())
            ORDER BY b.queued_at,b.request_id LIMIT 1;
          IF FOUND THEN
            SELECT c.actor_id INTO owner_id FROM zev.engineering_followups f JOIN zev.engineering_cycles c ON c.id=f.cycle_id
              WHERE f.request_id=d.request_id;
            IF NOT zev.research_delegate_allowed(owner_id) THEN d.request_id:=NULL; END IF;
          END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.build_dispatch_expire(tick);PERFORM zev.followup_build_expire(tick);
          IF d.request_id IS NULL OR EXISTS(SELECT 1 FROM zev.engineering_build_dispatches WHERE state='leased') OR
             EXISTS(SELECT 1 FROM zev.engineering_followup_builds WHERE state='leased') OR
             (SELECT count(*) FROM zev.engineering_build_dispatches WHERE claimed_at>=date_trunc('day',tick,'UTC'))+
             (SELECT count(*) FROM zev.engineering_followup_builds WHERE claimed_at>=date_trunc('day',tick,'UTC'))>=4 THEN RETURN NULL; END IF;
          SELECT * INTO d FROM zev.engineering_followup_builds b WHERE b.request_id=d.request_id AND b.state='queued' AND b.key_sha256=_key;
          IF NOT FOUND OR NOT zev.followup_build_live(d.request_id,tick) THEN RETURN NULL; END IF;
          token:=gen_random_uuid();
          UPDATE zev.engineering_followup_builds SET state='leased',envelope=NULL,lease=token,claimed_at=tick,
            lease_until=tick+interval '30 minutes',updated_at=tick WHERE request_id=d.request_id;
          RETURN jsonb_build_object('lease',token,'envelope',d.envelope);
        END $claim$;

        CREATE FUNCTION zev.followup_build_submit(_request uuid,_rev integer,_lease uuid,_payload text,_signature text) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $submit$
        DECLARE owner_id uuid; allowed boolean; tick timestamptz; d zev.engineering_followup_builds%ROWTYPE;
        BEGIN
          IF _request IS NULL OR _rev IS NULL OR _lease IS NULL OR (_payload IS NULL)<>(_signature IS NULL) OR
             (_payload IS NOT NULL AND (octet_length(_payload) NOT BETWEEN 1 AND 8192 OR _signature !~ '^[A-Za-z0-9+/]{86}==$'))
            THEN RAISE EXCEPTION 'zev_invalid_followup_report' USING ERRCODE='22023'; END IF;
          SELECT c.actor_id INTO owner_id FROM zev.engineering_followup_builds b JOIN zev.engineering_followups f ON f.request_id=b.request_id
            JOIN zev.engineering_cycles c ON c.id=f.cycle_id WHERE b.request_id=_request AND b.revision=_rev AND b.lease=_lease AND b.state='leased';
          IF NOT FOUND THEN RETURN false; END IF;
          allowed:=zev.research_delegate_allowed(owner_id);
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.followup_build_expire(tick);
          SELECT * INTO d FROM zev.engineering_followup_builds WHERE request_id=_request AND revision=_rev AND lease=_lease AND state='leased';
          IF NOT FOUND OR NOT allowed OR NOT zev.followup_build_live(_request,tick) THEN RETURN false; END IF;
          UPDATE zev.engineering_followup_builds SET state=CASE WHEN _payload IS NULL THEN 'failed' ELSE 'submitted' END,
            payload=_payload,signature=_signature,lease=NULL,lease_until=NULL,updated_at=tick WHERE request_id=_request;
          RETURN true;
        END $submit$;

        CREATE FUNCTION zev.followup_build_verify_next() RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $next$
        DECLARE d zev.engineering_followup_builds%ROWTYPE;
        BEGIN
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          PERFORM zev.followup_build_expire(clock_timestamp());
          SELECT * INTO d FROM zev.engineering_followup_builds WHERE state='submitted' ORDER BY updated_at,request_id LIMIT 1;
          IF NOT FOUND THEN RETURN NULL; END IF;
          RETURN jsonb_build_object('cycle_id',d.request_id,'revision',d.revision,'bundle_sha256',d.bundle_sha256,
            'report_sha256',encode(sha256(convert_to(d.payload||chr(10)||d.signature,'UTF8')),'hex'),'payload',d.payload,'signature',d.signature);
        END $next$;

        CREATE FUNCTION zev.followup_build_verify_finish(_request uuid,_rev integer,_report text,_signer text) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $verify$
        DECLARE owner_id uuid; allowed boolean; tick timestamptz; d zev.engineering_followup_builds%ROWTYPE;
          f zev.engineering_followups%ROWTYPE; prior zev.engineering_build_evidence%ROWTYPE; p jsonb; accepted boolean:=false; finished timestamptz;
        BEGIN
          IF _request IS NULL OR _rev IS NULL OR _report IS NULL OR _report !~ '^[0-9a-f]{64}$' OR
             (_signer IS NOT NULL AND _signer !~ '^[0-9a-f]{64}$') THEN RAISE EXCEPTION 'zev_invalid_followup_verification' USING ERRCODE='22023'; END IF;
          SELECT c.actor_id INTO owner_id FROM zev.engineering_followup_builds b JOIN zev.engineering_followups followup_row ON followup_row.request_id=b.request_id
            JOIN zev.engineering_cycles c ON c.id=followup_row.cycle_id WHERE b.request_id=_request AND b.revision=_rev AND b.state='submitted';
          IF NOT FOUND THEN RETURN false; END IF;
          allowed:=zev.research_delegate_allowed(owner_id);
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.followup_build_expire(tick);
          SELECT * INTO d FROM zev.engineering_followup_builds WHERE request_id=_request AND revision=_rev AND state='submitted';
          IF NOT FOUND OR NOT allowed OR NOT zev.followup_build_live(_request,tick) OR
             _report IS DISTINCT FROM encode(sha256(convert_to(d.payload||chr(10)||d.signature,'UTF8')),'hex') THEN RETURN false; END IF;
          SELECT * INTO STRICT f FROM zev.engineering_followups WHERE request_id=_request;
          SELECT * INTO STRICT prior FROM zev.engineering_build_evidence WHERE cycle_id=f.cycle_id AND revision=f.revision;
          -- Only the independent verifier role supplies the signer after checking
          -- the separate follow-up signature domain. SQL binds the report to
          -- the exact failed draft and the preceding candidate blob.
          IF _signer IS NOT NULL THEN
            BEGIN
              p:=d.payload::jsonb;finished:=(p->>'finished_at')::timestamptz;
              accepted:=coalesce(p->'schema_version'='1'::jsonb AND p->>'cycle_id'=_request::text AND
                p->'revision'=to_jsonb(_rev) AND p->>'bundle_sha256'=d.bundle_sha256 AND p->>'head_sha'=f.head_sha AND
                p->>'check_id'=f.check_id AND p->>'path'=prior.payload_text::jsonb->>'path' AND
                p->>'profile'=prior.payload_text::jsonb->>'profile' AND p->>'base_blob_sha'=prior.payload_text::jsonb->>'candidate_blob_sha' AND
                p->>'candidate_blob_sha' ~ '^[0-9a-f]{40}$' AND p->>'candidate_blob_sha'<>p->>'base_blob_sha' AND
                p->>'patch_sha256' ~ '^[0-9a-f]{64}$' AND p->>'receipt_sha256' ~ '^[0-9a-f]{64}$' AND
                p->>'image_id' ~ '^sha256:[0-9a-f]{64}$' AND
                (CASE WHEN p->>'state'='profile_passed' THEN p->'exit_code'='0'::jsonb
                  WHEN p->>'state'='profile_failed' THEN jsonb_typeof(p->'exit_code')='number' AND (p->>'exit_code')::integer BETWEEN 1 AND 255
                  WHEN p->>'state' IN ('timed_out','unconfirmed') THEN p->'exit_code'='null'::jsonb ELSE false END) AND
                p->'container_removed'='true'::jsonb AND p->'repository_modified'='false'::jsonb AND
                p->'full_ci_verified'='false'::jsonb AND p->'release_authorized'='false'::jsonb AND
                isfinite(finished) AND finished>=d.queued_at AND finished>=d.claimed_at AND finished<=tick+interval '5 minutes',false);
            EXCEPTION WHEN data_exception THEN accepted:=false;
            END;
          END IF;
          UPDATE zev.engineering_followup_builds SET state=CASE WHEN accepted THEN 'verified' ELSE 'rejected' END,
            payload=CASE WHEN accepted THEN d.payload ELSE NULL END,signature=CASE WHEN accepted THEN d.signature ELSE NULL END,
            signer_sha256=CASE WHEN accepted THEN _signer ELSE NULL END,updated_at=greatest(d.updated_at,tick) WHERE request_id=_request;
          RETURN true;
        END $verify$;

        REVOKE ALL ON FUNCTION zev.followup_build_row(uuid),zev.admin_finish_followup_with_build(text,uuid,uuid,integer,text,jsonb),
          zev.followup_build_live(uuid,timestamptz),zev.followup_build_expire(timestamptz),zev.followup_build_cancel_changed(),
          zev.followup_build_claim(text),zev.followup_build_submit(uuid,integer,uuid,text,text),
          zev.followup_build_verify_next(),zev.followup_build_verify_finish(uuid,integer,text,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.engineering_followup_builds IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.engineering_followup_builds) THEN RAISE EXCEPTION 'zev_followup_build_history_requires_forward_recovery'; END IF;
        END $protect$;
        CREATE OR REPLACE FUNCTION zev.build_dispatch_claim(_key text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $claim$
        DECLARE selected zev.engineering_build_dispatches%ROWTYPE; owner_id uuid; tick timestamptz; token uuid;
        BEGIN
          IF _key IS NULL OR _key !~ '^[0-9a-f]{64}$' THEN RAISE EXCEPTION 'zev_invalid_runner_key' USING ERRCODE='22023'; END IF;
          SELECT d.* INTO selected FROM zev.engineering_build_dispatches d JOIN zev.engineering_cycles c ON c.id=d.cycle_id
            WHERE d.state='queued' AND d.key_sha256=_key AND d.queued_at>clock_timestamp()-interval '24 hours'
              AND zev.build_dispatch_live(d.cycle_id,d.revision,d.bundle_sha256)
            ORDER BY c.priority DESC,d.queued_at,d.cycle_id LIMIT 1;
          IF FOUND THEN
            SELECT actor_id INTO owner_id FROM zev.engineering_cycles WHERE id=selected.cycle_id;
            IF NOT zev.research_delegate_allowed(owner_id) THEN selected.cycle_id:=NULL; END IF;
          END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.build_dispatch_expire(tick);
          IF selected.cycle_id IS NULL OR EXISTS(SELECT 1 FROM zev.engineering_build_dispatches WHERE state='leased') OR
             (SELECT count(*) FROM zev.engineering_build_dispatches WHERE claimed_at>=date_trunc('day',tick,'UTC'))>=4 THEN RETURN NULL; END IF;
          SELECT * INTO selected FROM zev.engineering_build_dispatches d
            WHERE d.cycle_id=selected.cycle_id AND d.revision=selected.revision AND d.state='queued' AND d.key_sha256=_key;
          IF NOT FOUND OR NOT zev.build_dispatch_live(selected.cycle_id,selected.revision,selected.bundle_sha256) THEN RETURN NULL; END IF;
          token:=gen_random_uuid();
          UPDATE zev.engineering_build_dispatches SET state='leased',envelope=NULL,lease=token,claimed_at=tick,
            lease_until=tick+interval '30 minutes',updated_at=tick WHERE cycle_id=selected.cycle_id AND revision=selected.revision;
          RETURN jsonb_build_object('lease',token,'envelope',selected.envelope);
        END $claim$;
        CREATE OR REPLACE FUNCTION zev.followup_row(_id uuid,_rev integer) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('request_id',f.request_id,'cycle_id',f.cycle_id,'revision',f.revision,
            'head_sha',f.head_sha,'check_id',f.check_id,
            'state',CASE WHEN f.state='reserved' AND f.lease_until<=statement_timestamp() THEN 'expired' ELSE f.state END,
            'requested_at',f.requested_at,'finished_at',CASE WHEN f.state='reserved' AND f.lease_until<=statement_timestamp()
              THEN f.lease_until ELSE f.finished_at END,'bundle_sha256',f.bundle_sha256)
          FROM zev.engineering_followups f WHERE f.cycle_id=_id AND f.revision=_rev;
        $row$;
        DROP TRIGGER zev_followup_build_cancel ON zev.engineering_cycles;
        DROP FUNCTION zev.followup_build_verify_finish(uuid,integer,text,text);
        DROP FUNCTION zev.followup_build_verify_next();
        DROP FUNCTION zev.followup_build_submit(uuid,integer,uuid,text,text);
        DROP FUNCTION zev.followup_build_claim(text);
        DROP FUNCTION zev.followup_build_cancel_changed();
        DROP FUNCTION zev.followup_build_expire(timestamptz);
        DROP FUNCTION zev.followup_build_live(uuid,timestamptz);
        DROP FUNCTION zev.admin_finish_followup_with_build(text,uuid,uuid,integer,text,jsonb);
        DROP FUNCTION zev.followup_build_row(uuid);
        DROP TABLE zev.engineering_followup_builds;
        """);
}
