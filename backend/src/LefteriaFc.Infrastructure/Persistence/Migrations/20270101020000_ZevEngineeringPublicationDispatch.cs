using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Separate encrypted publication mailbox. Runner submits artifacts;
/// owner approves an independently verified build; publisher only reports a draft.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270101020000_ZevEngineeringPublicationDispatch")]
public sealed class ZevEngineeringPublicationDispatchMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.engineering_publication_dispatches(
          cycle_id uuid NOT NULL,
          revision integer NOT NULL CHECK(revision IN (2,5)),
          bundle_sha256 text NOT NULL CHECK(bundle_sha256 ~ '^[0-9a-f]{64}$'),
          report_sha256 text NOT NULL CHECK(report_sha256 ~ '^[0-9a-f]{64}$'),
          key_sha256 text NOT NULL CHECK(key_sha256 ~ '^[0-9a-f]{64}$'),
          state text NOT NULL CHECK(state IN ('staged','approved','leased','reported','unconfirmed','expired','cancelled')),
          queued_at timestamptz NOT NULL CHECK(isfinite(queued_at)),
          updated_at timestamptz NOT NULL CHECK(isfinite(updated_at) AND updated_at>=queued_at),
          approved_attestation_sha256 text CHECK(approved_attestation_sha256 ~ '^[0-9a-f]{64}$'),
          claimed_at timestamptz CHECK(isfinite(claimed_at) AND claimed_at BETWEEN queued_at AND updated_at),
          envelope jsonb,lease uuid UNIQUE,lease_until timestamptz CHECK(isfinite(lease_until)),
          draft_pull_number integer CHECK(draft_pull_number>0),
          draft_head_sha text CHECK(draft_head_sha ~ '^[0-9a-f]{40}$'),
          PRIMARY KEY(cycle_id,revision),
          FOREIGN KEY(cycle_id,revision) REFERENCES zev.engineering_build_dispatches(cycle_id,revision) ON DELETE RESTRICT,
          CHECK((state IN ('staged','approved'))=(envelope IS NOT NULL)),
          CHECK(state NOT IN ('approved','leased','reported','unconfirmed') OR approved_attestation_sha256 IS NOT NULL),
          CHECK(state NOT IN ('leased','reported','unconfirmed') OR claimed_at IS NOT NULL),
          CHECK((state='leased' AND lease IS NOT NULL AND lease_until IS NOT NULL AND lease_until>updated_at)
             OR (state<>'leased' AND lease IS NULL AND lease_until IS NULL)),
          CHECK((state='reported' AND draft_pull_number IS NOT NULL AND draft_head_sha IS NOT NULL)
             OR (state<>'reported' AND draft_pull_number IS NULL AND draft_head_sha IS NULL))
        );
        CREATE UNIQUE INDEX zev_publication_one_lease ON zev.engineering_publication_dispatches ((true)) WHERE state='leased';
        ALTER TABLE zev.engineering_publication_dispatches ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.engineering_publication_dispatches FROM PUBLIC;

        CREATE FUNCTION zev.publication_dispatch_row(_id uuid,_rev integer) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('cycle_id',d.cycle_id,'revision',d.revision,'bundle_sha256',d.bundle_sha256,
            'key_sha256',d.key_sha256,'state',d.state,'queued_at',d.queued_at,'updated_at',d.updated_at,
            'claimed_at',d.claimed_at,'lease_until',d.lease_until,'approved_attestation_sha256',d.approved_attestation_sha256,
            'draft_pull_number',d.draft_pull_number,'draft_head_sha',d.draft_head_sha)
          FROM zev.engineering_publication_dispatches d WHERE d.cycle_id=_id AND d.revision=_rev;
        $row$;

        -- The runner can submit the signed report alone or atomically stage a
        -- ciphertext addressed to a separately provisioned publication host.
        CREATE FUNCTION zev.build_dispatch_submit_with_artifacts(_id uuid,_rev integer,_lease uuid,
          _payload text,_signature text,_artifact jsonb) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $submit$
        DECLARE d zev.engineering_build_dispatches%ROWTYPE; report_hash text; tick timestamptz;
        BEGIN
          IF _artifact IS NULL THEN RETURN zev.build_dispatch_submit(_id,_rev,_lease,_payload,_signature); END IF;
          IF _payload IS NULL OR _signature IS NULL OR octet_length(_payload) NOT BETWEEN 1 AND 8192 OR
             jsonb_typeof(_artifact) IS DISTINCT FROM 'object' OR NOT(_artifact ?& ARRAY[
               'schema_version','cycle_id','revision','bundle_sha256','report_sha256','key_sha256','wrapped_key','nonce','tag','ciphertext']) OR
             (SELECT count(*) FROM jsonb_object_keys(_artifact))<>10 OR
             _artifact->'schema_version' IS DISTINCT FROM '1'::jsonb OR
             _artifact->>'cycle_id' IS DISTINCT FROM _id::text OR _artifact->'revision' IS DISTINCT FROM to_jsonb(_rev) OR
             EXISTS(SELECT 1 FROM unnest(ARRAY['bundle_sha256','report_sha256','key_sha256','wrapped_key','nonce','tag','ciphertext']) k
               WHERE jsonb_typeof(_artifact->k) IS DISTINCT FROM 'string') OR
             _artifact->>'bundle_sha256' !~ '^[0-9a-f]{64}$' OR _artifact->>'report_sha256' !~ '^[0-9a-f]{64}$' OR
             _artifact->>'key_sha256' !~ '^[0-9a-f]{64}$' OR length(_artifact->>'wrapped_key')<>512 OR
             _artifact->>'wrapped_key' !~ '^[A-Za-z0-9+/]+$' OR _artifact->>'nonce' !~ '^[A-Za-z0-9+/]{16}$' OR
             _artifact->>'tag' !~ '^[A-Za-z0-9+/]{22}==$' OR length(_artifact->>'ciphertext') NOT BETWEEN 4 AND 174764 OR
             length(_artifact->>'ciphertext')%4<>0 OR _artifact->>'ciphertext' !~ '^[A-Za-z0-9+/]+={0,2}$'
            THEN RAISE EXCEPTION 'zev_invalid_publication_artifact' USING ERRCODE='22023'; END IF;
          report_hash:=encode(sha256(convert_to(_payload||chr(10)||_signature,'UTF8')),'hex');
          IF _artifact->>'report_sha256' IS DISTINCT FROM report_hash OR
             (_payload::jsonb->>'state') IS DISTINCT FROM 'profile_passed' OR
             (_payload::jsonb->'exit_code') IS DISTINCT FROM '0'::jsonb
            THEN RAISE EXCEPTION 'zev_publication_report_mismatch' USING ERRCODE='22023'; END IF;
          IF NOT zev.build_dispatch_submit(_id,_rev,_lease,_payload,_signature) THEN RETURN false; END IF;
          SELECT * INTO STRICT d FROM zev.engineering_build_dispatches WHERE cycle_id=_id AND revision=_rev;
          IF d.state<>'submitted' OR d.bundle_sha256 IS DISTINCT FROM _artifact->>'bundle_sha256'
            THEN RAISE EXCEPTION 'zev_publication_bundle_mismatch' USING ERRCODE='40001'; END IF;
          tick:=clock_timestamp();
          INSERT INTO zev.engineering_publication_dispatches(cycle_id,revision,bundle_sha256,report_sha256,key_sha256,
            state,queued_at,updated_at,envelope)
            VALUES(_id,_rev,d.bundle_sha256,report_hash,_artifact->>'key_sha256','staged',tick,tick,_artifact);
          RETURN true;
        END $submit$;

        CREATE FUNCTION zev.publication_dispatch_build_matches(_id uuid,_rev integer,_report text,_attestation text) RETURNS boolean
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $matches$
          SELECT EXISTS(SELECT 1 FROM zev.engineering_build_evidence b
            JOIN zev.engineering_build_dispatches d ON d.cycle_id=b.cycle_id AND d.revision=b.revision
            WHERE b.cycle_id=_id AND b.revision=_rev AND d.state='verified' AND b.bundle_sha256=d.bundle_sha256
              AND b.payload_text::jsonb->>'state'='profile_passed' AND b.payload_text::jsonb->'exit_code'='0'::jsonb
              AND b.attestation_sha256=_attestation AND b.finished_at>clock_timestamp()-interval '24 hours'
              AND _report=encode(sha256(convert_to(b.payload_text||chr(10)||b.signature,'UTF8')),'hex')
              AND zev.build_dispatch_live(_id,_rev,b.bundle_sha256));
        $matches$;

        CREATE FUNCTION zev.publication_dispatch_expire(_tick timestamptz) RETURNS void
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $expire$
        BEGIN
          UPDATE zev.engineering_publication_dispatches d SET state='cancelled',envelope=NULL,lease=NULL,lease_until=NULL,
            updated_at=greatest(d.updated_at,_tick)
            WHERE d.state IN ('staged','approved','leased') AND
              (NOT zev.build_dispatch_live(d.cycle_id,d.revision,d.bundle_sha256) OR
               EXISTS(SELECT 1 FROM zev.engineering_publication_evidence p WHERE p.cycle_id=d.cycle_id AND p.revision=d.revision) OR
               NOT EXISTS(SELECT 1 FROM zev.engineering_build_dispatches b WHERE b.cycle_id=d.cycle_id AND b.revision=d.revision
                 AND b.state IN ('submitted','verified')));
          UPDATE zev.engineering_publication_dispatches d SET state='expired',envelope=NULL,lease=NULL,lease_until=NULL,
            updated_at=greatest(d.updated_at,_tick)
            WHERE (d.state IN ('staged','approved') AND d.queued_at<=_tick-interval '24 hours') OR
                  (d.state='leased' AND d.lease_until<=_tick);
        END $expire$;

        CREATE FUNCTION zev.publication_dispatch_cancel_changed() RETURNS trigger
          LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $cancel$
        BEGIN
          IF OLD.revision<>NEW.revision OR NEW.state<>'awaiting_build' THEN
            UPDATE zev.engineering_publication_dispatches SET state='cancelled',envelope=NULL,lease=NULL,lease_until=NULL,
              updated_at=greatest(updated_at,clock_timestamp())
              WHERE cycle_id=OLD.id AND revision=OLD.revision AND state IN ('staged','approved','leased');
          END IF;
          RETURN NEW;
        END $cancel$;
        CREATE TRIGGER zev_publication_dispatch_cancel AFTER UPDATE OF state,revision ON zev.engineering_cycles
          FOR EACH ROW EXECUTE FUNCTION zev.publication_dispatch_cancel_changed();
        CREATE FUNCTION zev.protect_dispatched_publication_retry() RETURNS trigger
          LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $guard$
        BEGIN
          IF OLD.state='awaiting_build' AND NEW.state='queued' AND EXISTS(
              SELECT 1 FROM zev.engineering_publication_dispatches WHERE cycle_id=OLD.id AND revision=OLD.revision AND claimed_at IS NOT NULL)
            THEN RAISE EXCEPTION 'zev_publication_requires_remote_reconciliation' USING ERRCODE='55000'; END IF;
          RETURN NEW;
        END $guard$;
        CREATE TRIGGER zev_publication_dispatch_retry_guard BEFORE UPDATE OF state ON zev.engineering_cycles
          FOR EACH ROW EXECUTE FUNCTION zev.protect_dispatched_publication_retry();

        CREATE FUNCTION zev.admin_read_publication_dispatches(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE actor uuid; result jsonb;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          SELECT coalesce(jsonb_agg(zev.publication_dispatch_row(d.cycle_id,d.revision) ORDER BY d.queued_at DESC,d.cycle_id),'[]'::jsonb) INTO result
            FROM zev.engineering_publication_dispatches d JOIN zev.engineering_cycles c ON c.id=d.cycle_id
            WHERE c.actor_id=actor AND ((c.state='awaiting_build' AND c.revision=d.revision) OR
               (c.state='cancelled' AND c.revision=d.revision+1));
          RETURN result;
        END $read$;

        CREATE FUNCTION zev.admin_approve_publication_dispatch(_digest text,_id uuid,_rev integer,_attestation text,_key text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $approve$
        DECLARE actor uuid; job zev.engineering_cycles%ROWTYPE; d zev.engineering_publication_dispatches%ROWTYPE; tick timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL OR _rev IS NULL OR _rev NOT IN (2,5) OR _attestation IS NULL OR _attestation !~ '^[0-9a-f]{64}$' OR
             _key IS NULL OR _key !~ '^[0-9a-f]{64}$' THEN RAISE EXCEPTION 'zev_invalid_publication_approval' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.publication_dispatch_expire(tick);
          SELECT * INTO job FROM zev.engineering_cycles WHERE id=_id AND actor_id=actor;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          SELECT * INTO d FROM zev.engineering_publication_dispatches WHERE cycle_id=_id AND revision=_rev;
          IF NOT FOUND OR d.state NOT IN ('staged','approved') OR d.key_sha256<>_key OR
             NOT zev.publication_dispatch_build_matches(_id,_rev,d.report_sha256,_attestation) OR
             EXISTS(SELECT 1 FROM zev.engineering_publication_evidence p WHERE p.cycle_id=_id AND p.revision=_rev)
            THEN RAISE EXCEPTION 'zev_publication_not_eligible' USING ERRCODE='55000'; END IF;
          IF d.state='approved' THEN
            IF d.approved_attestation_sha256<>_attestation THEN RAISE EXCEPTION 'zev_approval_conflict' USING ERRCODE='23505'; END IF;
            RETURN zev.publication_dispatch_row(_id,_rev);
          END IF;
          UPDATE zev.engineering_publication_dispatches SET state='approved',approved_attestation_sha256=_attestation,updated_at=tick
            WHERE cycle_id=_id AND revision=_rev;
          RETURN zev.publication_dispatch_row(_id,_rev);
        END $approve$;

        CREATE FUNCTION zev.publication_dispatch_claim(_key text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $claim$
        DECLARE d zev.engineering_publication_dispatches%ROWTYPE; job zev.engineering_cycles%ROWTYPE;
          build zev.engineering_build_evidence%ROWTYPE; owner_id uuid; tick timestamptz; token uuid;
        BEGIN
          IF _key IS NULL OR _key !~ '^[0-9a-f]{64}$' THEN RAISE EXCEPTION 'zev_invalid_publisher_key' USING ERRCODE='22023'; END IF;
          SELECT p.* INTO d FROM zev.engineering_publication_dispatches p JOIN zev.engineering_cycles c ON c.id=p.cycle_id
            WHERE p.state='approved' AND p.key_sha256=_key AND p.queued_at>clock_timestamp()-interval '24 hours'
              AND zev.publication_dispatch_build_matches(p.cycle_id,p.revision,p.report_sha256,p.approved_attestation_sha256)
            ORDER BY c.priority DESC,p.updated_at,p.cycle_id LIMIT 1;
          IF FOUND THEN
            SELECT actor_id INTO owner_id FROM zev.engineering_cycles WHERE id=d.cycle_id;
            IF NOT zev.research_delegate_allowed(owner_id) THEN d.cycle_id:=NULL; END IF;
          END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.publication_dispatch_expire(tick);
          IF d.cycle_id IS NULL OR EXISTS(SELECT 1 FROM zev.engineering_publication_dispatches WHERE state='leased') OR
             (SELECT count(*) FROM zev.engineering_publication_dispatches WHERE claimed_at>=date_trunc('day',tick,'UTC'))>=4 THEN RETURN NULL; END IF;
          SELECT * INTO d FROM zev.engineering_publication_dispatches p WHERE p.cycle_id=d.cycle_id AND p.revision=d.revision
            AND p.state='approved' AND p.key_sha256=_key;
          IF NOT FOUND OR NOT zev.publication_dispatch_build_matches(d.cycle_id,d.revision,d.report_sha256,d.approved_attestation_sha256)
            THEN RETURN NULL; END IF;
          SELECT * INTO STRICT job FROM zev.engineering_cycles WHERE id=d.cycle_id;
          SELECT * INTO STRICT build FROM zev.engineering_build_evidence WHERE cycle_id=d.cycle_id AND revision=d.revision;
          token:=gen_random_uuid();
          UPDATE zev.engineering_publication_dispatches SET state='leased',envelope=NULL,lease=token,claimed_at=tick,
            lease_until=tick+interval '10 minutes',updated_at=tick WHERE cycle_id=d.cycle_id AND revision=d.revision;
          RETURN jsonb_build_object('lease',token,'envelope',d.envelope,'source_pull_number',job.pull_number,
            'source_head_sha',job.head_sha,'attestation_sha256',build.attestation_sha256,'signer_sha256',build.signer_sha256,
            'candidate_blob_sha',build.payload_text::jsonb->>'candidate_blob_sha','receipt_sha256',build.payload_text::jsonb->>'receipt_sha256');
        END $claim$;

        CREATE FUNCTION zev.publication_dispatch_check(_id uuid,_rev integer,_lease uuid) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $check$
        DECLARE owner_id uuid; allowed boolean; tick timestamptz; d zev.engineering_publication_dispatches%ROWTYPE;
        BEGIN
          SELECT c.actor_id INTO owner_id FROM zev.engineering_publication_dispatches p JOIN zev.engineering_cycles c ON c.id=p.cycle_id
            WHERE p.cycle_id=_id AND p.revision=_rev AND p.lease=_lease AND p.state='leased';
          IF NOT FOUND THEN RETURN false; END IF;
          allowed:=zev.research_delegate_allowed(owner_id);
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.publication_dispatch_expire(tick);
          SELECT * INTO d FROM zev.engineering_publication_dispatches
            WHERE cycle_id=_id AND revision=_rev AND lease=_lease AND state='leased';
          IF NOT FOUND OR NOT allowed THEN RETURN false; END IF;
          RETURN zev.publication_dispatch_build_matches(_id,_rev,d.report_sha256,d.approved_attestation_sha256);
        END $check$;

        CREATE FUNCTION zev.publication_dispatch_finish(_id uuid,_rev integer,_lease uuid,_draft integer,_head text) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE job zev.engineering_cycles%ROWTYPE; tick timestamptz;
        BEGIN
          IF (_draft IS NULL)<>(_head IS NULL) OR (_draft IS NOT NULL AND (_draft<=0 OR _head !~ '^[0-9a-f]{40}$'))
            THEN RAISE EXCEPTION 'zev_invalid_publisher_report' USING ERRCODE='22023'; END IF;
          IF NOT zev.publication_dispatch_check(_id,_rev,_lease) THEN RETURN false; END IF;
          SELECT * INTO STRICT job FROM zev.engineering_cycles WHERE id=_id;
          IF _draft=job.pull_number OR _head=job.head_sha THEN RAISE EXCEPTION 'zev_invalid_publisher_report' USING ERRCODE='22023'; END IF;
          tick:=clock_timestamp();
          UPDATE zev.engineering_publication_dispatches SET state=CASE WHEN _draft IS NULL THEN 'unconfirmed' ELSE 'reported' END,
            draft_pull_number=_draft,draft_head_sha=_head,lease=NULL,lease_until=NULL,updated_at=tick
            WHERE cycle_id=_id AND revision=_rev AND lease=_lease AND state='leased';
          RETURN FOUND;
        END $finish$;

        REVOKE ALL ON FUNCTION zev.publication_dispatch_row(uuid,integer),
          zev.build_dispatch_submit_with_artifacts(uuid,integer,uuid,text,text,jsonb),
          zev.publication_dispatch_build_matches(uuid,integer,text,text),zev.publication_dispatch_expire(timestamptz),
          zev.publication_dispatch_cancel_changed(),zev.protect_dispatched_publication_retry(),
          zev.admin_read_publication_dispatches(text),zev.admin_approve_publication_dispatch(text,uuid,integer,text,text),
          zev.publication_dispatch_claim(text),zev.publication_dispatch_check(uuid,integer,uuid),
          zev.publication_dispatch_finish(uuid,integer,uuid,integer,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.engineering_publication_dispatches IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.engineering_publication_dispatches) THEN RAISE EXCEPTION 'zev_publication_dispatch_history_requires_forward_recovery'; END IF;
        END $protect$;
        DROP TRIGGER zev_publication_dispatch_retry_guard ON zev.engineering_cycles;
        DROP TRIGGER zev_publication_dispatch_cancel ON zev.engineering_cycles;
        DROP FUNCTION zev.publication_dispatch_finish(uuid,integer,uuid,integer,text);
        DROP FUNCTION zev.publication_dispatch_check(uuid,integer,uuid);
        DROP FUNCTION zev.publication_dispatch_claim(text);
        DROP FUNCTION zev.admin_approve_publication_dispatch(text,uuid,integer,text,text);
        DROP FUNCTION zev.admin_read_publication_dispatches(text);
        DROP FUNCTION zev.protect_dispatched_publication_retry();
        DROP FUNCTION zev.publication_dispatch_cancel_changed();
        DROP FUNCTION zev.publication_dispatch_expire(timestamptz);
        DROP FUNCTION zev.publication_dispatch_build_matches(uuid,integer,text,text);
        DROP FUNCTION zev.build_dispatch_submit_with_artifacts(uuid,integer,uuid,text,text,jsonb);
        DROP FUNCTION zev.publication_dispatch_row(uuid,integer);
        DROP TABLE zev.engineering_publication_dispatches;
        """);
}
