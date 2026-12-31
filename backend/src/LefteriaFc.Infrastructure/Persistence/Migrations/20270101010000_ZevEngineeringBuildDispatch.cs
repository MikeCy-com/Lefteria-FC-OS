using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Encrypted bounded mailbox between the owner-approved draft and a separate
/// runner. Signed submissions are not build evidence until independently verified.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270101010000_ZevEngineeringBuildDispatch")]
public sealed class ZevEngineeringBuildDispatchMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.engineering_build_dispatches(
          cycle_id uuid NOT NULL REFERENCES zev.engineering_cycles(id) ON DELETE RESTRICT,
          revision integer NOT NULL CHECK(revision IN (2,5)),
          bundle_sha256 text NOT NULL CHECK(bundle_sha256 ~ '^[0-9a-f]{64}$'),
          key_sha256 text NOT NULL CHECK(key_sha256 ~ '^[0-9a-f]{64}$'),
          state text NOT NULL CHECK(state IN ('queued','leased','submitted','verified','rejected','failed','expired','cancelled')),
          queued_at timestamptz NOT NULL CHECK(isfinite(queued_at)),
          claimed_at timestamptz CHECK(isfinite(claimed_at) AND claimed_at>=queued_at),
          updated_at timestamptz NOT NULL CHECK(isfinite(updated_at) AND updated_at>=queued_at),
          envelope jsonb,
          lease uuid UNIQUE,
          lease_until timestamptz CHECK(isfinite(lease_until)),
          payload text,
          signature text,
          PRIMARY KEY(cycle_id,revision),
          CHECK((state='queued')=(envelope IS NOT NULL)),
          CHECK(state NOT IN ('leased','submitted','verified','rejected','failed') OR claimed_at IS NOT NULL),
          CHECK((state='leased' AND lease IS NOT NULL AND lease_until IS NOT NULL AND lease_until>updated_at)
             OR (state<>'leased' AND lease IS NULL AND lease_until IS NULL)),
          CHECK((state='submitted' AND payload IS NOT NULL AND signature IS NOT NULL AND octet_length(payload) BETWEEN 1 AND 8192
             AND signature ~ '^[A-Za-z0-9+/]{86}==$') OR (state<>'submitted' AND payload IS NULL AND signature IS NULL))
        );
        CREATE UNIQUE INDEX zev_build_dispatch_one_lease ON zev.engineering_build_dispatches ((true)) WHERE state='leased';
        ALTER TABLE zev.engineering_build_dispatches ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.engineering_build_dispatches FROM PUBLIC;

        CREATE FUNCTION zev.record_cycle_build_for_actor(_actor uuid,_payload text,_signature text,_signer text,_attestation text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $record$
        DECLARE actor uuid; p jsonb; job zev.engineering_cycles%ROWTYPE; prior zev.engineering_build_evidence%ROWTYPE;
          tick timestamptz; finished timestamptz; job_id uuid; rev integer; result_state text; exit_code integer;
        BEGIN
          actor:=_actor;
          IF _payload IS NULL OR octet_length(_payload) NOT BETWEEN 1 AND 8192 OR
             _signature IS NULL OR length(_signature)<>88 OR _signature !~ '^[A-Za-z0-9+/]{86}==$' OR
             _signer IS NULL OR _signer !~ '^[0-9a-f]{64}$' OR
             _attestation IS NULL OR _attestation !~ '^[0-9a-f]{64}$'
             OR _attestation<>encode(sha256(convert_to(_payload,'UTF8')),'hex')
            THEN RAISE EXCEPTION 'zev_invalid_build_evidence' USING ERRCODE='22023'; END IF;
          p:=_payload::jsonb;
          IF jsonb_typeof(p) IS DISTINCT FROM 'object' OR NOT(p ?& ARRAY[
              'schema_version','cycle_id','revision','bundle_sha256','head_sha','check_id','path','profile','image_id',
              'base_blob_sha','candidate_blob_sha','patch_sha256','archive_sha256','receipt_sha256','state','exit_code',
              'container_removed','repository_modified','full_ci_verified','release_authorized','finished_at'])
             OR (SELECT count(*) FROM jsonb_object_keys(p))<>21
             OR p->'schema_version' IS DISTINCT FROM '1'::jsonb
             OR jsonb_typeof(p->'cycle_id') IS DISTINCT FROM 'string' OR jsonb_typeof(p->'revision') IS DISTINCT FROM 'number'
             OR p->>'revision' NOT IN ('2','5') OR p->'container_removed' IS DISTINCT FROM 'true'::jsonb
             OR p->'repository_modified' IS DISTINCT FROM 'false'::jsonb OR p->'full_ci_verified' IS DISTINCT FROM 'false'::jsonb
             OR p->'release_authorized' IS DISTINCT FROM 'false'::jsonb
             OR EXISTS(SELECT 1 FROM unnest(ARRAY['bundle_sha256','patch_sha256','archive_sha256','receipt_sha256']) k
                WHERE jsonb_typeof(p->k) IS DISTINCT FROM 'string' OR p->>k !~ '^[0-9a-f]{64}$')
             OR EXISTS(SELECT 1 FROM unnest(ARRAY['head_sha','base_blob_sha','candidate_blob_sha']) k
                WHERE jsonb_typeof(p->k) IS DISTINCT FROM 'string' OR p->>k !~ '^[0-9a-f]{40}$')
             OR p->>'base_blob_sha'=p->>'candidate_blob_sha'
             OR jsonb_typeof(p->'check_id') IS DISTINCT FROM 'string' OR p->>'check_id' !~ '^[1-9][0-9]{0,18}$'
             OR jsonb_typeof(p->'path') IS DISTINCT FROM 'string' OR length(p->>'path') NOT BETWEEN 1 AND 200
             OR jsonb_typeof(p->'profile') IS DISTINCT FROM 'string' OR p->>'profile' NOT IN ('backend','frontend')
             OR jsonb_typeof(p->'image_id') IS DISTINCT FROM 'string' OR p->>'image_id' !~ '^sha256:[0-9a-f]{64}$'
             OR jsonb_typeof(p->'state') IS DISTINCT FROM 'string' OR p->>'state' NOT IN ('profile_passed','profile_failed','timed_out','unconfirmed')
             OR jsonb_typeof(p->'finished_at') IS DISTINCT FROM 'string' OR length(p->>'finished_at')>40
            THEN RAISE EXCEPTION 'zev_invalid_build_evidence' USING ERRCODE='22023'; END IF;
          job_id:=(p->>'cycle_id')::uuid;rev:=(p->>'revision')::integer;finished:=(p->>'finished_at')::timestamptz;
          result_state:=p->>'state';
          IF result_state IN ('profile_passed','profile_failed') THEN
            IF jsonb_typeof(p->'exit_code') IS DISTINCT FROM 'number' OR p->>'exit_code' !~ '^[0-9]{1,3}$'
              THEN RAISE EXCEPTION 'zev_invalid_build_outcome' USING ERRCODE='22023'; END IF;
            exit_code:=(p->>'exit_code')::integer;
            IF (result_state='profile_passed' AND exit_code<>0) OR (result_state='profile_failed' AND exit_code NOT BETWEEN 1 AND 255)
              THEN RAISE EXCEPTION 'zev_invalid_build_outcome' USING ERRCODE='22023'; END IF;
          ELSIF p->'exit_code' IS DISTINCT FROM 'null'::jsonb THEN
            RAISE EXCEPTION 'zev_invalid_build_outcome' USING ERRCODE='22023';
          END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          SELECT * INTO job FROM zev.engineering_cycles WHERE id=job_id AND actor_id=actor;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF job.state<>'awaiting_build' OR job.revision<>rev OR job.bundle_sha256 IS DISTINCT FROM p->>'bundle_sha256' OR
             job.head_sha IS DISTINCT FROM p->>'head_sha' OR job.check_id IS DISTINCT FROM p->>'check_id' OR
             job.location->>'path' IS DISTINCT FROM p->>'path' OR
             p->>'profile' IS DISTINCT FROM (CASE WHEN job.location->>'path' LIKE 'backend/%' THEN 'backend' ELSE 'frontend' END)
            THEN RAISE EXCEPTION 'zev_stale_build_evidence' USING ERRCODE='40001'; END IF;
          SELECT * INTO prior FROM zev.engineering_build_evidence WHERE cycle_id=job_id AND revision=rev;
          IF FOUND THEN
            IF prior.payload_text<>_payload OR prior.signature<>_signature OR prior.signer_sha256<>_signer OR prior.attestation_sha256<>_attestation
              THEN RAISE EXCEPTION 'zev_build_evidence_conflict' USING ERRCODE='23505'; END IF;
            RETURN zev.cycle_build_row(job_id,rev);
          END IF;
          tick:=clock_timestamp();
          IF NOT isfinite(finished) OR finished<job.updated_at OR finished>tick+interval '5 minutes' OR finished<tick-interval '24 hours'
            THEN RAISE EXCEPTION 'zev_build_evidence_expired' USING ERRCODE='22023'; END IF;
          INSERT INTO zev.engineering_build_evidence(cycle_id,revision,bundle_sha256,payload_text,signature,
              signer_sha256,attestation_sha256,finished_at,recorded_at)
            VALUES(job_id,rev,job.bundle_sha256,_payload,_signature,_signer,_attestation,finished,tick);
          RETURN zev.cycle_build_row(job_id,rev);
        END $record$;

        CREATE OR REPLACE FUNCTION zev.admin_record_cycle_build(_digest text,_payload text,_signature text,_signer text,_attestation text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $record$
        BEGIN
          RETURN zev.record_cycle_build_for_actor(zev.assert_monitor_admin(_digest),_payload,_signature,_signer,_attestation);
        END $record$;

        CREATE FUNCTION zev.admin_finish_cycle_with_build(_digest text,_id uuid,_revision integer,_dispatch uuid,_hash text,_envelope jsonb) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE actor uuid; prior zev.engineering_cycles%ROWTYPE; result jsonb; tick timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL OR _revision IS NULL OR _revision NOT IN (1,4) OR _hash IS NULL OR _hash !~ '^[0-9a-f]{64}$' OR
             jsonb_typeof(_envelope) IS DISTINCT FROM 'object' OR NOT(_envelope ?& ARRAY[
               'schema_version','cycle_id','revision','bundle_sha256','key_sha256','wrapped_key','nonce','tag','ciphertext']) OR
             (SELECT count(*) FROM jsonb_object_keys(_envelope))<>9 OR
             _envelope->'schema_version' IS DISTINCT FROM '1'::jsonb OR
             _envelope->>'cycle_id' IS DISTINCT FROM _id::text OR
             _envelope->'revision' IS DISTINCT FROM to_jsonb(_revision+1) OR
             _envelope->>'bundle_sha256' IS DISTINCT FROM _hash OR
             EXISTS(SELECT 1 FROM unnest(ARRAY['bundle_sha256','key_sha256','wrapped_key','nonce','tag','ciphertext']) k
               WHERE jsonb_typeof(_envelope->k) IS DISTINCT FROM 'string') OR
             _envelope->>'key_sha256' !~ '^[0-9a-f]{64}$' OR
             length(_envelope->>'wrapped_key')<>512 OR _envelope->>'wrapped_key' !~ '^[A-Za-z0-9+/]+ OR
             _envelope->>'nonce' !~ '^[A-Za-z0-9+/]{16}$' OR
             _envelope->>'tag' !~ '^[A-Za-z0-9+/]{22}==$' OR
             length(_envelope->>'ciphertext') NOT BETWEEN 4 AND 43692 OR
             length(_envelope->>'ciphertext')%4<>0 OR _envelope->>'ciphertext' !~ '^[A-Za-z0-9+/]+={0,2}$'
            THEN RAISE EXCEPTION 'zev_invalid_build_envelope' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          SELECT * INTO prior FROM zev.engineering_cycles WHERE id=_id AND actor_id=actor;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF prior.state<>'drafting' OR prior.revision<>_revision THEN RETURN zev.cycle_row(_id); END IF;
          result:=zev.admin_finish_cycle(_digest,_id,_revision,_dispatch,'awaiting_build',_hash);
          IF result->>'state'<>'awaiting_build' OR result->'revision' IS DISTINCT FROM to_jsonb(_revision+1) OR
             result->>'bundle_sha256' IS DISTINCT FROM _hash THEN RETURN result; END IF;
          tick:=clock_timestamp();
          INSERT INTO zev.engineering_build_dispatches(cycle_id,revision,bundle_sha256,key_sha256,state,queued_at,updated_at,envelope)
            VALUES(_id,_revision+1,_hash,_envelope->>'key_sha256','queued',tick,tick,_envelope);
          RETURN result;
        END $finish$;

        CREATE FUNCTION zev.admin_read_build_dispatches(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE actor uuid; result jsonb;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          SELECT coalesce(jsonb_agg(jsonb_build_object('cycle_id',d.cycle_id,'revision',d.revision,
            'bundle_sha256',d.bundle_sha256,'state',d.state,'queued_at',d.queued_at,'updated_at',d.updated_at,'lease_until',d.lease_until)
            ORDER BY d.queued_at DESC,d.cycle_id),'[]'::jsonb) INTO result
          FROM zev.engineering_build_dispatches d JOIN zev.engineering_cycles c ON c.id=d.cycle_id
          WHERE c.actor_id=actor AND ((c.state='awaiting_build' AND c.revision=d.revision) OR
             (c.state='cancelled' AND c.revision=d.revision+1));
          RETURN result;
        END $read$;

        CREATE FUNCTION zev.build_dispatch_live(_id uuid,_revision integer,_hash text) RETURNS boolean
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $live$
          SELECT EXISTS(SELECT 1 FROM zev.engineering_cycles c JOIN identity.admin_accounts a ON a.id=c.actor_id
            WHERE c.id=_id AND c.revision=_revision AND c.state='awaiting_build' AND c.bundle_sha256=_hash
              AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
              AND EXISTS(SELECT 1 FROM identity.admin_organization_grants g WHERE g.admin_account_id=a.id AND g.organization_id='lefteria_fc')
              AND EXISTS(SELECT 1 FROM identity.admin_organization_grants g WHERE g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'));
        $live$;

        CREATE FUNCTION zev.build_dispatch_expire(_tick timestamptz) RETURNS void
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $expire$
        BEGIN
          UPDATE zev.engineering_build_dispatches d SET state='cancelled',envelope=NULL,lease=NULL,lease_until=NULL,
            payload=NULL,signature=NULL,updated_at=greatest(d.updated_at,_tick)
            WHERE d.state IN ('queued','leased','submitted') AND
             (NOT zev.build_dispatch_live(d.cycle_id,d.revision,d.bundle_sha256) OR
              EXISTS(SELECT 1 FROM zev.engineering_build_evidence b WHERE b.cycle_id=d.cycle_id AND b.revision=d.revision));
          UPDATE zev.engineering_build_dispatches d SET state='expired',envelope=NULL,lease=NULL,lease_until=NULL,
            payload=NULL,signature=NULL,updated_at=greatest(d.updated_at,_tick)
            WHERE (d.state='queued' AND d.queued_at<=_tick-interval '24 hours') OR
              (d.state='leased' AND d.lease_until<=_tick) OR
              (d.state='submitted' AND d.updated_at<=_tick-interval '24 hours');
        END $expire$;

        CREATE FUNCTION zev.build_dispatch_cancel_changed() RETURNS trigger
          LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $cancel$
        BEGIN
          IF OLD.revision<>NEW.revision OR NEW.state<>'awaiting_build' THEN
            UPDATE zev.engineering_build_dispatches SET state='cancelled',envelope=NULL,lease=NULL,lease_until=NULL,
              payload=NULL,signature=NULL,updated_at=greatest(updated_at,clock_timestamp())
              WHERE cycle_id=OLD.id AND revision=OLD.revision AND state IN ('queued','leased','submitted');
          END IF;
          RETURN NEW;
        END $cancel$;
        CREATE TRIGGER zev_build_dispatch_cancel AFTER UPDATE OF state,revision ON zev.engineering_cycles
          FOR EACH ROW EXECUTE FUNCTION zev.build_dispatch_cancel_changed();

        CREATE FUNCTION zev.build_dispatch_claim(_key text) RETURNS jsonb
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

        CREATE FUNCTION zev.build_dispatch_submit(_id uuid,_revision integer,_lease uuid,_payload text,_signature text) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $submit$
        DECLARE owner_id uuid; allowed boolean; tick timestamptz; current_job zev.engineering_build_dispatches%ROWTYPE;
        BEGIN
          IF _id IS NULL OR _revision IS NULL OR _lease IS NULL OR
             (_payload IS NULL)<>(_signature IS NULL) OR (_payload IS NOT NULL AND
                (octet_length(_payload) NOT BETWEEN 1 AND 8192 OR _signature !~ '^[A-Za-z0-9+/]{86}==$'))
            THEN RAISE EXCEPTION 'zev_invalid_runner_report' USING ERRCODE='22023'; END IF;
          SELECT c.actor_id INTO owner_id FROM zev.engineering_build_dispatches d JOIN zev.engineering_cycles c ON c.id=d.cycle_id
            WHERE d.cycle_id=_id AND d.revision=_revision AND d.lease=_lease AND d.state='leased';
          IF NOT FOUND THEN RETURN false; END IF;
          allowed:=zev.research_delegate_allowed(owner_id);
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.build_dispatch_expire(tick);
          SELECT * INTO current_job FROM zev.engineering_build_dispatches
            WHERE cycle_id=_id AND revision=_revision AND lease=_lease AND state='leased';
          IF NOT FOUND OR NOT allowed OR NOT zev.build_dispatch_live(_id,_revision,current_job.bundle_sha256) THEN RETURN false; END IF;
          UPDATE zev.engineering_build_dispatches SET state=CASE WHEN _payload IS NULL THEN 'failed' ELSE 'submitted' END,
            payload=_payload,signature=_signature,lease=NULL,lease_until=NULL,updated_at=tick WHERE cycle_id=_id AND revision=_revision;
          RETURN true;
        END $submit$;

        CREATE FUNCTION zev.build_verify_next() RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $next$
        DECLARE tick timestamptz; d zev.engineering_build_dispatches%ROWTYPE;
        BEGIN
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.build_dispatch_expire(tick);
          SELECT * INTO d FROM zev.engineering_build_dispatches WHERE state='submitted' ORDER BY updated_at,cycle_id LIMIT 1;
          IF NOT FOUND THEN RETURN NULL; END IF;
          RETURN jsonb_build_object('cycle_id',d.cycle_id,'revision',d.revision,'bundle_sha256',d.bundle_sha256,
            'report_sha256',encode(sha256(convert_to(d.payload||chr(10)||d.signature,'UTF8')),'hex'),'payload',d.payload,'signature',d.signature);
        END $next$;

        CREATE FUNCTION zev.build_verify_finish(_id uuid,_revision integer,_report text,_signer text) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $verify$
        DECLARE owner_id uuid; allowed boolean; tick timestamptz; d zev.engineering_build_dispatches%ROWTYPE; accepted boolean:=false;
        BEGIN
          IF _id IS NULL OR _revision IS NULL OR _report IS NULL OR _report !~ '^[0-9a-f]{64}$' OR
             (_signer IS NOT NULL AND _signer !~ '^[0-9a-f]{64}$') THEN RAISE EXCEPTION 'zev_invalid_verification' USING ERRCODE='22023'; END IF;
          SELECT c.actor_id INTO owner_id FROM zev.engineering_build_dispatches j JOIN zev.engineering_cycles c ON c.id=j.cycle_id
            WHERE j.cycle_id=_id AND j.revision=_revision AND j.state='submitted';
          IF NOT FOUND THEN RETURN false; END IF;
          allowed:=zev.research_delegate_allowed(owner_id);
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.build_dispatch_expire(tick);
          SELECT * INTO d FROM zev.engineering_build_dispatches WHERE cycle_id=_id AND revision=_revision AND state='submitted';
          IF NOT FOUND OR NOT allowed OR NOT zev.build_dispatch_live(_id,_revision,d.bundle_sha256) OR
             _report IS DISTINCT FROM encode(sha256(convert_to(d.payload||chr(10)||d.signature,'UTF8')),'hex') THEN RETURN false; END IF;
          -- Only the separate verifier identity may assert cryptographic acceptance.
          IF _signer IS NOT NULL THEN
            BEGIN
              IF (d.payload::jsonb->>'cycle_id') IS DISTINCT FROM _id::text OR
                 (d.payload::jsonb->'revision') IS DISTINCT FROM to_jsonb(_revision) OR
                 (d.payload::jsonb->>'bundle_sha256') IS DISTINCT FROM d.bundle_sha256 THEN
                RAISE EXCEPTION 'zev_report_mismatch' USING ERRCODE='22023';
              END IF;
              PERFORM zev.record_cycle_build_for_actor(owner_id,d.payload,d.signature,_signer,
                encode(sha256(convert_to(d.payload,'UTF8')),'hex'));
              accepted:=true;
            EXCEPTION WHEN data_exception OR integrity_constraint_violation OR serialization_failure OR insufficient_privilege THEN
              accepted:=false;
            END;
          END IF;
          UPDATE zev.engineering_build_dispatches SET state=CASE WHEN accepted THEN 'verified' ELSE 'rejected' END,
            payload=NULL,signature=NULL,updated_at=greatest(updated_at,tick) WHERE cycle_id=_id AND revision=_revision;
          RETURN true;
        END $verify$;

        REVOKE ALL ON FUNCTION zev.record_cycle_build_for_actor(uuid,text,text,text,text),
          zev.admin_finish_cycle_with_build(text,uuid,integer,uuid,text,jsonb),zev.admin_read_build_dispatches(text),
          zev.build_dispatch_live(uuid,integer,text),zev.build_dispatch_expire(timestamptz),zev.build_dispatch_cancel_changed(),
          zev.build_dispatch_claim(text),zev.build_dispatch_submit(uuid,integer,uuid,text,text),
          zev.build_verify_next(),zev.build_verify_finish(uuid,integer,text,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.engineering_build_dispatches IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.engineering_build_dispatches) THEN RAISE EXCEPTION 'zev_build_dispatch_history_requires_forward_recovery'; END IF;
        END $protect$;
        CREATE OR REPLACE FUNCTION zev.admin_record_cycle_build(_digest text,_payload text,_signature text,_signer text,_attestation text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $record$
        DECLARE actor uuid; p jsonb; job zev.engineering_cycles%ROWTYPE; prior zev.engineering_build_evidence%ROWTYPE;
          tick timestamptz; finished timestamptz; job_id uuid; rev integer; result_state text; exit_code integer;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _payload IS NULL OR octet_length(_payload) NOT BETWEEN 1 AND 8192 OR
             _signature IS NULL OR length(_signature)<>88 OR _signature !~ '^[A-Za-z0-9+/]{86}==$' OR
             _signer IS NULL OR _signer !~ '^[0-9a-f]{64}$' OR
             _attestation IS NULL OR _attestation !~ '^[0-9a-f]{64}$'
             OR _attestation<>encode(sha256(convert_to(_payload,'UTF8')),'hex')
            THEN RAISE EXCEPTION 'zev_invalid_build_evidence' USING ERRCODE='22023'; END IF;
          p:=_payload::jsonb;
          IF jsonb_typeof(p) IS DISTINCT FROM 'object' OR NOT(p ?& ARRAY[
              'schema_version','cycle_id','revision','bundle_sha256','head_sha','check_id','path','profile','image_id',
              'base_blob_sha','candidate_blob_sha','patch_sha256','archive_sha256','receipt_sha256','state','exit_code',
              'container_removed','repository_modified','full_ci_verified','release_authorized','finished_at'])
             OR (SELECT count(*) FROM jsonb_object_keys(p))<>21
             OR p->'schema_version' IS DISTINCT FROM '1'::jsonb
             OR jsonb_typeof(p->'cycle_id') IS DISTINCT FROM 'string' OR jsonb_typeof(p->'revision') IS DISTINCT FROM 'number'
             OR p->>'revision' NOT IN ('2','5') OR p->'container_removed' IS DISTINCT FROM 'true'::jsonb
             OR p->'repository_modified' IS DISTINCT FROM 'false'::jsonb OR p->'full_ci_verified' IS DISTINCT FROM 'false'::jsonb
             OR p->'release_authorized' IS DISTINCT FROM 'false'::jsonb
             OR EXISTS(SELECT 1 FROM unnest(ARRAY['bundle_sha256','patch_sha256','archive_sha256','receipt_sha256']) k
                WHERE jsonb_typeof(p->k) IS DISTINCT FROM 'string' OR p->>k !~ '^[0-9a-f]{64}$')
             OR EXISTS(SELECT 1 FROM unnest(ARRAY['head_sha','base_blob_sha','candidate_blob_sha']) k
                WHERE jsonb_typeof(p->k) IS DISTINCT FROM 'string' OR p->>k !~ '^[0-9a-f]{40}$')
             OR p->>'base_blob_sha'=p->>'candidate_blob_sha'
             OR jsonb_typeof(p->'check_id') IS DISTINCT FROM 'string' OR p->>'check_id' !~ '^[1-9][0-9]{0,18}$'
             OR jsonb_typeof(p->'path') IS DISTINCT FROM 'string' OR length(p->>'path') NOT BETWEEN 1 AND 200
             OR jsonb_typeof(p->'profile') IS DISTINCT FROM 'string' OR p->>'profile' NOT IN ('backend','frontend')
             OR jsonb_typeof(p->'image_id') IS DISTINCT FROM 'string' OR p->>'image_id' !~ '^sha256:[0-9a-f]{64}$'
             OR jsonb_typeof(p->'state') IS DISTINCT FROM 'string' OR p->>'state' NOT IN ('profile_passed','profile_failed','timed_out','unconfirmed')
             OR jsonb_typeof(p->'finished_at') IS DISTINCT FROM 'string' OR length(p->>'finished_at')>40
            THEN RAISE EXCEPTION 'zev_invalid_build_evidence' USING ERRCODE='22023'; END IF;
          job_id:=(p->>'cycle_id')::uuid;rev:=(p->>'revision')::integer;finished:=(p->>'finished_at')::timestamptz;
          result_state:=p->>'state';
          IF result_state IN ('profile_passed','profile_failed') THEN
            IF jsonb_typeof(p->'exit_code') IS DISTINCT FROM 'number' OR p->>'exit_code' !~ '^[0-9]{1,3}$'
              THEN RAISE EXCEPTION 'zev_invalid_build_outcome' USING ERRCODE='22023'; END IF;
            exit_code:=(p->>'exit_code')::integer;
            IF (result_state='profile_passed' AND exit_code<>0) OR (result_state='profile_failed' AND exit_code NOT BETWEEN 1 AND 255)
              THEN RAISE EXCEPTION 'zev_invalid_build_outcome' USING ERRCODE='22023'; END IF;
          ELSIF p->'exit_code' IS DISTINCT FROM 'null'::jsonb THEN
            RAISE EXCEPTION 'zev_invalid_build_outcome' USING ERRCODE='22023';
          END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          SELECT * INTO job FROM zev.engineering_cycles WHERE id=job_id AND actor_id=actor;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF job.state<>'awaiting_build' OR job.revision<>rev OR job.bundle_sha256 IS DISTINCT FROM p->>'bundle_sha256' OR
             job.head_sha IS DISTINCT FROM p->>'head_sha' OR job.check_id IS DISTINCT FROM p->>'check_id' OR
             job.location->>'path' IS DISTINCT FROM p->>'path' OR
             p->>'profile' IS DISTINCT FROM (CASE WHEN job.location->>'path' LIKE 'backend/%' THEN 'backend' ELSE 'frontend' END)
            THEN RAISE EXCEPTION 'zev_stale_build_evidence' USING ERRCODE='40001'; END IF;
          SELECT * INTO prior FROM zev.engineering_build_evidence WHERE cycle_id=job_id AND revision=rev;
          IF FOUND THEN
            IF prior.payload_text<>_payload OR prior.signature<>_signature OR prior.signer_sha256<>_signer OR prior.attestation_sha256<>_attestation
              THEN RAISE EXCEPTION 'zev_build_evidence_conflict' USING ERRCODE='23505'; END IF;
            RETURN zev.cycle_build_row(job_id,rev);
          END IF;
          tick:=clock_timestamp();
          IF NOT isfinite(finished) OR finished<job.updated_at OR finished>tick+interval '5 minutes' OR finished<tick-interval '24 hours'
            THEN RAISE EXCEPTION 'zev_build_evidence_expired' USING ERRCODE='22023'; END IF;
          INSERT INTO zev.engineering_build_evidence(cycle_id,revision,bundle_sha256,payload_text,signature,
              signer_sha256,attestation_sha256,finished_at,recorded_at)
            VALUES(job_id,rev,job.bundle_sha256,_payload,_signature,_signer,_attestation,finished,tick);
          RETURN zev.cycle_build_row(job_id,rev);
        END $record$;
        DROP TRIGGER zev_build_dispatch_cancel ON zev.engineering_cycles;
        DROP FUNCTION zev.build_verify_finish(uuid,integer,text,text);
        DROP FUNCTION zev.build_verify_next();
        DROP FUNCTION zev.build_dispatch_submit(uuid,integer,uuid,text,text);
        DROP FUNCTION zev.build_dispatch_claim(text);
        DROP FUNCTION zev.build_dispatch_cancel_changed();
        DROP FUNCTION zev.build_dispatch_expire(timestamptz);
        DROP FUNCTION zev.build_dispatch_live(uuid,integer,text);
        DROP FUNCTION zev.admin_read_build_dispatches(text);
        DROP FUNCTION zev.admin_finish_cycle_with_build(text,uuid,integer,uuid,text,jsonb);
        DROP FUNCTION zev.record_cycle_build_for_actor(uuid,text,text,text,text);
        DROP TABLE zev.engineering_build_dispatches;
        """);
}
 OR
             _envelope->>'nonce' !~ '^[A-Za-z0-9+/]{16}$' OR
             _envelope->>'tag' !~ '^[A-Za-z0-9+/]{22}==$' OR
             length(_envelope->>'ciphertext') NOT BETWEEN 4 AND 43692 OR
             length(_envelope->>'ciphertext')%4<>0 OR _envelope->>'ciphertext' !~ '^[A-Za-z0-9+/]+={0,2}$'
            THEN RAISE EXCEPTION 'zev_invalid_build_envelope' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          SELECT * INTO prior FROM zev.engineering_cycles WHERE id=_id AND actor_id=actor;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF prior.state<>'drafting' OR prior.revision<>_revision THEN RETURN zev.cycle_row(_id); END IF;
          result:=zev.admin_finish_cycle(_digest,_id,_revision,_dispatch,'awaiting_build',_hash);
          IF result->>'state'<>'awaiting_build' OR result->'revision' IS DISTINCT FROM to_jsonb(_revision+1) OR
             result->>'bundle_sha256' IS DISTINCT FROM _hash THEN RETURN result; END IF;
          tick:=clock_timestamp();
          INSERT INTO zev.engineering_build_dispatches(cycle_id,revision,bundle_sha256,key_sha256,state,queued_at,updated_at,envelope)
            VALUES(_id,_revision+1,_hash,_envelope->>'key_sha256','queued',tick,tick,_envelope);
          RETURN result;
        END $finish$;

        CREATE FUNCTION zev.admin_read_build_dispatches(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE actor uuid; result jsonb;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          SELECT coalesce(jsonb_agg(jsonb_build_object('cycle_id',d.cycle_id,'revision',d.revision,
            'bundle_sha256',d.bundle_sha256,'state',d.state,'queued_at',d.queued_at,'updated_at',d.updated_at,'lease_until',d.lease_until)
            ORDER BY d.queued_at DESC,d.cycle_id),'[]'::jsonb) INTO result
          FROM zev.engineering_build_dispatches d JOIN zev.engineering_cycles c ON c.id=d.cycle_id
          WHERE c.actor_id=actor AND ((c.state='awaiting_build' AND c.revision=d.revision) OR
             (c.state='cancelled' AND c.revision=d.revision+1));
          RETURN result;
        END $read$;

        CREATE FUNCTION zev.build_dispatch_live(_id uuid,_revision integer,_hash text) RETURNS boolean
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $live$
          SELECT EXISTS(SELECT 1 FROM zev.engineering_cycles c JOIN identity.admin_accounts a ON a.id=c.actor_id
            WHERE c.id=_id AND c.revision=_revision AND c.state='awaiting_build' AND c.bundle_sha256=_hash
              AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
              AND EXISTS(SELECT 1 FROM identity.admin_organization_grants g WHERE g.admin_account_id=a.id AND g.organization_id='lefteria_fc')
              AND EXISTS(SELECT 1 FROM identity.admin_organization_grants g WHERE g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'));
        $live$;

        CREATE FUNCTION zev.build_dispatch_expire(_tick timestamptz) RETURNS void
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $expire$
        BEGIN
          UPDATE zev.engineering_build_dispatches d SET state='cancelled',envelope=NULL,lease=NULL,lease_until=NULL,
            payload=NULL,signature=NULL,updated_at=greatest(d.updated_at,_tick)
            WHERE d.state IN ('queued','leased','submitted') AND
             (NOT zev.build_dispatch_live(d.cycle_id,d.revision,d.bundle_sha256) OR
              EXISTS(SELECT 1 FROM zev.engineering_build_evidence b WHERE b.cycle_id=d.cycle_id AND b.revision=d.revision));
          UPDATE zev.engineering_build_dispatches d SET state='expired',envelope=NULL,lease=NULL,lease_until=NULL,
            payload=NULL,signature=NULL,updated_at=greatest(d.updated_at,_tick)
            WHERE (d.state='queued' AND d.queued_at<=_tick-interval '24 hours') OR
              (d.state='leased' AND d.lease_until<=_tick) OR
              (d.state='submitted' AND d.updated_at<=_tick-interval '24 hours');
        END $expire$;

        CREATE FUNCTION zev.build_dispatch_cancel_changed() RETURNS trigger
          LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $cancel$
        BEGIN
          IF OLD.revision<>NEW.revision OR NEW.state<>'awaiting_build' THEN
            UPDATE zev.engineering_build_dispatches SET state='cancelled',envelope=NULL,lease=NULL,lease_until=NULL,
              payload=NULL,signature=NULL,updated_at=greatest(updated_at,clock_timestamp())
              WHERE cycle_id=OLD.id AND revision=OLD.revision AND state IN ('queued','leased','submitted');
          END IF;
          RETURN NEW;
        END $cancel$;
        CREATE TRIGGER zev_build_dispatch_cancel AFTER UPDATE OF state,revision ON zev.engineering_cycles
          FOR EACH ROW EXECUTE FUNCTION zev.build_dispatch_cancel_changed();

        CREATE FUNCTION zev.build_dispatch_claim(_key text) RETURNS jsonb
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

        CREATE FUNCTION zev.build_dispatch_submit(_id uuid,_revision integer,_lease uuid,_payload text,_signature text) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $submit$
        DECLARE owner_id uuid; allowed boolean; tick timestamptz; current_job zev.engineering_build_dispatches%ROWTYPE;
        BEGIN
          IF _id IS NULL OR _revision IS NULL OR _lease IS NULL OR
             (_payload IS NULL)<>(_signature IS NULL) OR (_payload IS NOT NULL AND
                (octet_length(_payload) NOT BETWEEN 1 AND 8192 OR _signature !~ '^[A-Za-z0-9+/]{86}==$'))
            THEN RAISE EXCEPTION 'zev_invalid_runner_report' USING ERRCODE='22023'; END IF;
          SELECT c.actor_id INTO owner_id FROM zev.engineering_build_dispatches d JOIN zev.engineering_cycles c ON c.id=d.cycle_id
            WHERE d.cycle_id=_id AND d.revision=_revision AND d.lease=_lease AND d.state='leased';
          IF NOT FOUND THEN RETURN false; END IF;
          allowed:=zev.research_delegate_allowed(owner_id);
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.build_dispatch_expire(tick);
          SELECT * INTO current_job FROM zev.engineering_build_dispatches
            WHERE cycle_id=_id AND revision=_revision AND lease=_lease AND state='leased';
          IF NOT FOUND OR NOT allowed OR NOT zev.build_dispatch_live(_id,_revision,current_job.bundle_sha256) THEN RETURN false; END IF;
          UPDATE zev.engineering_build_dispatches SET state=CASE WHEN _payload IS NULL THEN 'failed' ELSE 'submitted' END,
            payload=_payload,signature=_signature,lease=NULL,lease_until=NULL,updated_at=tick WHERE cycle_id=_id AND revision=_revision;
          RETURN true;
        END $submit$;

        CREATE FUNCTION zev.build_verify_next() RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $next$
        DECLARE tick timestamptz; d zev.engineering_build_dispatches%ROWTYPE;
        BEGIN
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.build_dispatch_expire(tick);
          SELECT * INTO d FROM zev.engineering_build_dispatches WHERE state='submitted' ORDER BY updated_at,cycle_id LIMIT 1;
          IF NOT FOUND THEN RETURN NULL; END IF;
          RETURN jsonb_build_object('cycle_id',d.cycle_id,'revision',d.revision,'bundle_sha256',d.bundle_sha256,
            'report_sha256',encode(sha256(convert_to(d.payload||chr(10)||d.signature,'UTF8')),'hex'),'payload',d.payload,'signature',d.signature);
        END $next$;

        CREATE FUNCTION zev.build_verify_finish(_id uuid,_revision integer,_report text,_signer text) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $verify$
        DECLARE owner_id uuid; allowed boolean; tick timestamptz; d zev.engineering_build_dispatches%ROWTYPE; accepted boolean:=false;
        BEGIN
          IF _id IS NULL OR _revision IS NULL OR _report IS NULL OR _report !~ '^[0-9a-f]{64}$' OR
             (_signer IS NOT NULL AND _signer !~ '^[0-9a-f]{64}$') THEN RAISE EXCEPTION 'zev_invalid_verification' USING ERRCODE='22023'; END IF;
          SELECT c.actor_id INTO owner_id FROM zev.engineering_build_dispatches j JOIN zev.engineering_cycles c ON c.id=j.cycle_id
            WHERE j.cycle_id=_id AND j.revision=_revision AND j.state='submitted';
          IF NOT FOUND THEN RETURN false; END IF;
          allowed:=zev.research_delegate_allowed(owner_id);
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.build_dispatch_expire(tick);
          SELECT * INTO d FROM zev.engineering_build_dispatches WHERE cycle_id=_id AND revision=_revision AND state='submitted';
          IF NOT FOUND OR NOT allowed OR NOT zev.build_dispatch_live(_id,_revision,d.bundle_sha256) OR
             _report IS DISTINCT FROM encode(sha256(convert_to(d.payload||chr(10)||d.signature,'UTF8')),'hex') THEN RETURN false; END IF;
          -- Only the separate verifier identity may assert cryptographic acceptance.
          IF _signer IS NOT NULL THEN
            BEGIN
              IF (d.payload::jsonb->>'cycle_id') IS DISTINCT FROM _id::text OR
                 (d.payload::jsonb->'revision') IS DISTINCT FROM to_jsonb(_revision) OR
                 (d.payload::jsonb->>'bundle_sha256') IS DISTINCT FROM d.bundle_sha256 THEN
                RAISE EXCEPTION 'zev_report_mismatch' USING ERRCODE='22023';
              END IF;
              PERFORM zev.record_cycle_build_for_actor(owner_id,d.payload,d.signature,_signer,
                encode(sha256(convert_to(d.payload,'UTF8')),'hex'));
              accepted:=true;
            EXCEPTION WHEN data_exception OR integrity_constraint_violation OR serialization_failure OR insufficient_privilege THEN
              accepted:=false;
            END;
          END IF;
          UPDATE zev.engineering_build_dispatches SET state=CASE WHEN accepted THEN 'verified' ELSE 'rejected' END,
            payload=NULL,signature=NULL,updated_at=greatest(updated_at,tick) WHERE cycle_id=_id AND revision=_revision;
          RETURN true;
        END $verify$;

        REVOKE ALL ON FUNCTION zev.record_cycle_build_for_actor(uuid,text,text,text,text),
          zev.admin_finish_cycle_with_build(text,uuid,integer,uuid,text,jsonb),zev.admin_read_build_dispatches(text),
          zev.build_dispatch_live(uuid,integer,text),zev.build_dispatch_expire(timestamptz),zev.build_dispatch_cancel_changed(),
          zev.build_dispatch_claim(text),zev.build_dispatch_submit(uuid,integer,uuid,text,text),
          zev.build_verify_next(),zev.build_verify_finish(uuid,integer,text,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.engineering_build_dispatches IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.engineering_build_dispatches) THEN RAISE EXCEPTION 'zev_build_dispatch_history_requires_forward_recovery'; END IF;
        END $protect$;
        CREATE OR REPLACE FUNCTION zev.admin_record_cycle_build(_digest text,_payload text,_signature text,_signer text,_attestation text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $record$
        DECLARE actor uuid; p jsonb; job zev.engineering_cycles%ROWTYPE; prior zev.engineering_build_evidence%ROWTYPE;
          tick timestamptz; finished timestamptz; job_id uuid; rev integer; result_state text; exit_code integer;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _payload IS NULL OR octet_length(_payload) NOT BETWEEN 1 AND 8192 OR
             _signature IS NULL OR length(_signature)<>88 OR _signature !~ '^[A-Za-z0-9+/]{86}==$' OR
             _signer IS NULL OR _signer !~ '^[0-9a-f]{64}$' OR
             _attestation IS NULL OR _attestation !~ '^[0-9a-f]{64}$'
             OR _attestation<>encode(sha256(convert_to(_payload,'UTF8')),'hex')
            THEN RAISE EXCEPTION 'zev_invalid_build_evidence' USING ERRCODE='22023'; END IF;
          p:=_payload::jsonb;
          IF jsonb_typeof(p) IS DISTINCT FROM 'object' OR NOT(p ?& ARRAY[
              'schema_version','cycle_id','revision','bundle_sha256','head_sha','check_id','path','profile','image_id',
              'base_blob_sha','candidate_blob_sha','patch_sha256','archive_sha256','receipt_sha256','state','exit_code',
              'container_removed','repository_modified','full_ci_verified','release_authorized','finished_at'])
             OR (SELECT count(*) FROM jsonb_object_keys(p))<>21
             OR p->'schema_version' IS DISTINCT FROM '1'::jsonb
             OR jsonb_typeof(p->'cycle_id') IS DISTINCT FROM 'string' OR jsonb_typeof(p->'revision') IS DISTINCT FROM 'number'
             OR p->>'revision' NOT IN ('2','5') OR p->'container_removed' IS DISTINCT FROM 'true'::jsonb
             OR p->'repository_modified' IS DISTINCT FROM 'false'::jsonb OR p->'full_ci_verified' IS DISTINCT FROM 'false'::jsonb
             OR p->'release_authorized' IS DISTINCT FROM 'false'::jsonb
             OR EXISTS(SELECT 1 FROM unnest(ARRAY['bundle_sha256','patch_sha256','archive_sha256','receipt_sha256']) k
                WHERE jsonb_typeof(p->k) IS DISTINCT FROM 'string' OR p->>k !~ '^[0-9a-f]{64}$')
             OR EXISTS(SELECT 1 FROM unnest(ARRAY['head_sha','base_blob_sha','candidate_blob_sha']) k
                WHERE jsonb_typeof(p->k) IS DISTINCT FROM 'string' OR p->>k !~ '^[0-9a-f]{40}$')
             OR p->>'base_blob_sha'=p->>'candidate_blob_sha'
             OR jsonb_typeof(p->'check_id') IS DISTINCT FROM 'string' OR p->>'check_id' !~ '^[1-9][0-9]{0,18}$'
             OR jsonb_typeof(p->'path') IS DISTINCT FROM 'string' OR length(p->>'path') NOT BETWEEN 1 AND 200
             OR jsonb_typeof(p->'profile') IS DISTINCT FROM 'string' OR p->>'profile' NOT IN ('backend','frontend')
             OR jsonb_typeof(p->'image_id') IS DISTINCT FROM 'string' OR p->>'image_id' !~ '^sha256:[0-9a-f]{64}$'
             OR jsonb_typeof(p->'state') IS DISTINCT FROM 'string' OR p->>'state' NOT IN ('profile_passed','profile_failed','timed_out','unconfirmed')
             OR jsonb_typeof(p->'finished_at') IS DISTINCT FROM 'string' OR length(p->>'finished_at')>40
            THEN RAISE EXCEPTION 'zev_invalid_build_evidence' USING ERRCODE='22023'; END IF;
          job_id:=(p->>'cycle_id')::uuid;rev:=(p->>'revision')::integer;finished:=(p->>'finished_at')::timestamptz;
          result_state:=p->>'state';
          IF result_state IN ('profile_passed','profile_failed') THEN
            IF jsonb_typeof(p->'exit_code') IS DISTINCT FROM 'number' OR p->>'exit_code' !~ '^[0-9]{1,3}$'
              THEN RAISE EXCEPTION 'zev_invalid_build_outcome' USING ERRCODE='22023'; END IF;
            exit_code:=(p->>'exit_code')::integer;
            IF (result_state='profile_passed' AND exit_code<>0) OR (result_state='profile_failed' AND exit_code NOT BETWEEN 1 AND 255)
              THEN RAISE EXCEPTION 'zev_invalid_build_outcome' USING ERRCODE='22023'; END IF;
          ELSIF p->'exit_code' IS DISTINCT FROM 'null'::jsonb THEN
            RAISE EXCEPTION 'zev_invalid_build_outcome' USING ERRCODE='22023';
          END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          SELECT * INTO job FROM zev.engineering_cycles WHERE id=job_id AND actor_id=actor;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF job.state<>'awaiting_build' OR job.revision<>rev OR job.bundle_sha256 IS DISTINCT FROM p->>'bundle_sha256' OR
             job.head_sha IS DISTINCT FROM p->>'head_sha' OR job.check_id IS DISTINCT FROM p->>'check_id' OR
             job.location->>'path' IS DISTINCT FROM p->>'path' OR
             p->>'profile' IS DISTINCT FROM (CASE WHEN job.location->>'path' LIKE 'backend/%' THEN 'backend' ELSE 'frontend' END)
            THEN RAISE EXCEPTION 'zev_stale_build_evidence' USING ERRCODE='40001'; END IF;
          SELECT * INTO prior FROM zev.engineering_build_evidence WHERE cycle_id=job_id AND revision=rev;
          IF FOUND THEN
            IF prior.payload_text<>_payload OR prior.signature<>_signature OR prior.signer_sha256<>_signer OR prior.attestation_sha256<>_attestation
              THEN RAISE EXCEPTION 'zev_build_evidence_conflict' USING ERRCODE='23505'; END IF;
            RETURN zev.cycle_build_row(job_id,rev);
          END IF;
          tick:=clock_timestamp();
          IF NOT isfinite(finished) OR finished<job.updated_at OR finished>tick+interval '5 minutes' OR finished<tick-interval '24 hours'
            THEN RAISE EXCEPTION 'zev_build_evidence_expired' USING ERRCODE='22023'; END IF;
          INSERT INTO zev.engineering_build_evidence(cycle_id,revision,bundle_sha256,payload_text,signature,
              signer_sha256,attestation_sha256,finished_at,recorded_at)
            VALUES(job_id,rev,job.bundle_sha256,_payload,_signature,_signer,_attestation,finished,tick);
          RETURN zev.cycle_build_row(job_id,rev);
        END $record$;
        DROP TRIGGER zev_build_dispatch_cancel ON zev.engineering_cycles;
        DROP FUNCTION zev.build_verify_finish(uuid,integer,text,text);
        DROP FUNCTION zev.build_verify_next();
        DROP FUNCTION zev.build_dispatch_submit(uuid,integer,uuid,text,text);
        DROP FUNCTION zev.build_dispatch_claim(text);
        DROP FUNCTION zev.build_dispatch_cancel_changed();
        DROP FUNCTION zev.build_dispatch_expire(timestamptz);
        DROP FUNCTION zev.build_dispatch_live(uuid,integer,text);
        DROP FUNCTION zev.admin_read_build_dispatches(text);
        DROP FUNCTION zev.admin_finish_cycle_with_build(text,uuid,integer,uuid,text,jsonb);
        DROP FUNCTION zev.record_cycle_build_for_actor(uuid,text,text,text,text);
        DROP TABLE zev.engineering_build_dispatches;
        """);
}
