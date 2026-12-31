using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Immutable, owner-bound build evidence. Signature verification is performed
/// by the trusted API; SQL independently binds it to the current queue revision.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261231210000_ZevEngineeringBuildEvidence")]
public sealed class ZevEngineeringBuildEvidence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.engineering_build_evidence(
          cycle_id uuid NOT NULL REFERENCES zev.engineering_cycles(id) ON DELETE RESTRICT,
          revision integer NOT NULL CHECK(revision IN (2,5)),
          bundle_sha256 text NOT NULL CHECK(bundle_sha256 ~ '^[0-9a-f]{64}$'),
          payload_text text NOT NULL CHECK(octet_length(payload_text) BETWEEN 1 AND 8192),
          signature text NOT NULL CHECK(length(signature)=88 AND signature ~ '^[A-Za-z0-9+/]{86}==$'),
          signer_sha256 text NOT NULL CHECK(signer_sha256 ~ '^[0-9a-f]{64}$'),
          attestation_sha256 text NOT NULL CHECK(attestation_sha256 ~ '^[0-9a-f]{64}$'),
          finished_at timestamptz NOT NULL CHECK(isfinite(finished_at)),
          recorded_at timestamptz NOT NULL CHECK(isfinite(recorded_at) AND finished_at<=recorded_at+interval '5 minutes'),
          PRIMARY KEY(cycle_id,revision)
        );
        ALTER TABLE zev.engineering_build_evidence ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.engineering_build_evidence FROM PUBLIC;

        CREATE FUNCTION zev.cycle_build_row(_id uuid,_revision integer) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('cycle_id',e.cycle_id,'revision',e.revision,'bundle_sha256',e.bundle_sha256,
            'state',p->>'state','exit_code',p->'exit_code','profile',p->>'profile','image_id',p->>'image_id',
            'candidate_blob_sha',p->>'candidate_blob_sha','patch_sha256',p->>'patch_sha256',
            'receipt_sha256',p->>'receipt_sha256','signer_sha256',e.signer_sha256,
            'attestation_sha256',e.attestation_sha256,'finished_at',e.finished_at,'recorded_at',e.recorded_at)
          FROM zev.engineering_build_evidence e CROSS JOIN LATERAL (SELECT e.payload_text::jsonb AS p) j
          WHERE e.cycle_id=_id AND e.revision=_revision;
        $row$;

        CREATE FUNCTION zev.admin_read_cycle_builds(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE actor uuid; result jsonb;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          SELECT coalesce(jsonb_agg(zev.cycle_build_row(e.cycle_id,e.revision) ORDER BY e.recorded_at DESC,e.cycle_id),'[]'::jsonb)
            INTO result FROM zev.engineering_build_evidence e JOIN zev.engineering_cycles c ON c.id=e.cycle_id
            WHERE c.actor_id=actor AND c.state='awaiting_build' AND c.revision=e.revision AND c.bundle_sha256=e.bundle_sha256;
          RETURN result;
        END $read$;

        CREATE FUNCTION zev.admin_record_cycle_build(_digest text,_payload text,_signature text,_signer text,_attestation text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $record$
        DECLARE actor uuid; p jsonb; job zev.engineering_cycles%ROWTYPE; prior zev.engineering_build_evidence%ROWTYPE;
          tick timestamptz; finished timestamptz; job_id uuid; rev integer; result_state text; exit_code integer;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _payload IS NULL OR octet_length(_payload) NOT BETWEEN 1 AND 8192 OR
             _signature IS NULL OR length(_signature)<>88 OR _signature !~ '^[A-Za-z0-9+/]{86}==$' OR
             _signer IS NULL OR _signer !~ '^[0-9a-f]{64}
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
             p->>'profile' IS DISTINCT FROM CASE WHEN job.location->>'path' LIKE 'backend/%' THEN 'backend' ELSE 'frontend' END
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

        REVOKE ALL ON FUNCTION zev.cycle_build_row(uuid,integer),zev.admin_read_cycle_builds(text),
          zev.admin_record_cycle_build(text,text,text,text,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.engineering_build_evidence IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.engineering_build_evidence) THEN RAISE EXCEPTION 'zev_build_history_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.admin_record_cycle_build(text,text,text,text,text);
        DROP FUNCTION zev.admin_read_cycle_builds(text);
        DROP FUNCTION zev.cycle_build_row(uuid,integer);
        DROP TABLE zev.engineering_build_evidence;
        """);
}
 OR _attestation IS NULL OR _attestation !~ '^[0-9a-f]{64}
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
             p->>'profile' IS DISTINCT FROM CASE WHEN job.location->>'path' LIKE 'backend/%' THEN 'backend' ELSE 'frontend' END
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

        REVOKE ALL ON FUNCTION zev.cycle_build_row(uuid,integer),zev.admin_read_cycle_builds(text),
          zev.admin_record_cycle_build(text,text,text,text,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.engineering_build_evidence IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.engineering_build_evidence) THEN RAISE EXCEPTION 'zev_build_history_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.admin_record_cycle_build(text,text,text,text,text);
        DROP FUNCTION zev.admin_read_cycle_builds(text);
        DROP FUNCTION zev.cycle_build_row(uuid,integer);
        DROP TABLE zev.engineering_build_evidence;
        """);
}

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
             p->>'profile' IS DISTINCT FROM CASE WHEN job.location->>'path' LIKE 'backend/%' THEN 'backend' ELSE 'frontend' END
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

        REVOKE ALL ON FUNCTION zev.cycle_build_row(uuid,integer),zev.admin_read_cycle_builds(text),
          zev.admin_record_cycle_build(text,text,text,text,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.engineering_build_evidence IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.engineering_build_evidence) THEN RAISE EXCEPTION 'zev_build_history_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.admin_record_cycle_build(text,text,text,text,text);
        DROP FUNCTION zev.admin_read_cycle_builds(text);
        DROP FUNCTION zev.cycle_build_row(uuid,integer);
        DROP TABLE zev.engineering_build_evidence;
        """);
}
