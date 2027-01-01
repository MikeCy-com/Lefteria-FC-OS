using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Owner-scoped immutable observations of retained native artifacts.
/// No build, publication, release, approval or deployment authority is added.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270101140000_ZevNativeEvidenceObservations")]
public sealed class ZevNativeEvidenceObservations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
        CREATE TABLE zev.native_evidence_observations(
          report_id uuid PRIMARY KEY CHECK(report_id<>'00000000-0000-0000-0000-000000000000'),
          cycle_id uuid NOT NULL REFERENCES zev.engineering_cycles(id) ON DELETE RESTRICT,
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          revision integer NOT NULL CHECK(revision IN (2,5)),
          observed_at timestamptz NOT NULL CHECK(isfinite(observed_at)),
          payload_sha256 text NOT NULL UNIQUE CHECK(payload_sha256 ~ '^[0-9a-f]{64}$'),
          payload text NOT NULL CHECK(octet_length(payload) BETWEEN 1 AND 8192),
          signature text NOT NULL CHECK(signature ~ '^[A-Za-z0-9+/]{86}==$'),
          UNIQUE(cycle_id,revision,observed_at)
        );
        CREATE INDEX ix_zev_native_evidence_actor ON zev.native_evidence_observations(actor_id,observed_at DESC,report_id);
        ALTER TABLE zev.native_evidence_observations ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.native_evidence_observations FROM PUBLIC;

        CREATE FUNCTION zev.native_evidence_matches(_p jsonb,_d jsonb) RETURNS boolean
          LANGUAGE sql IMMUTABLE SET search_path=pg_catalog,pg_temp SET TimeZone='UTC' AS $match$
          SELECT coalesce(_d IS NOT NULL AND
            _p->>'lineage_dossier_sha256'=encode(sha256(convert_to((SELECT '{'||string_agg(
              to_jsonb(e.key)::text||':'||e.value::text,',' ORDER BY e.key COLLATE "C")||'}' FROM jsonb_each(_d) e),'UTF8')),'hex') AND
            _p->'cycle_id'=_d->'cycle_id' AND _p->'revision'=_d->'revision' AND _p->'bundle_sha256'=_d->'bundle_sha256' AND
            _p->'source_pull_number'=_d->'source_pull_number' AND _p->'draft_pull_number'=_d->'draft_pull_number' AND
            _p->'base_commit_sha'=_d->'source_head_sha' AND _p->'candidate_commit_sha'=_d->'draft_head_sha' AND
            _p->'repaired_path'=_d->'path' AND _p->'build_attestation_payload_sha256'=_d->'attestation_sha256' AND
            _p->'build_signer_sha256'=_d->'signer_sha256' AND
            (_p->>'build_finished_at')::timestamptz=((_d->>'payload')::jsonb->>'finished_at')::timestamptz,false);
        $match$;
        REVOKE ALL ON FUNCTION zev.native_evidence_matches(jsonb,jsonb) FROM PUBLIC;

        CREATE FUNCTION zev.publish_native_evidence(_payload text,_signature text) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp SET lock_timeout='3s' SET TimeZone='UTC' AS $publish$
        DECLARE p jsonb; d jsonb; rid uuid; cid uuid; rev integer; stamp timestamptz; deadline timestamptz; tick timestamptz;
          built timestamptz; source_stamp timestamptz; source_end timestamptz; native_stamp timestamptz; native_end timestamptz;
          owner_id uuid; current_owner uuid; digest text;
        BEGIN
          IF current_setting('transaction_isolation')<>'read committed' THEN
            RAISE EXCEPTION 'zev_native_read_committed_required' USING ERRCODE='25000'; END IF;
          IF _payload IS NULL OR octet_length(_payload) NOT BETWEEN 1 AND 8192 OR
            NOT (_payload IS JSON OBJECT WITH UNIQUE KEYS) OR _signature IS NULL OR _signature !~ '^[A-Za-z0-9+/]{86}==$' THEN
            RAISE EXCEPTION 'zev_invalid_native_evidence' USING ERRCODE='22023'; END IF;
          BEGIN
            p:=_payload::jsonb;
            IF (SELECT count(*) FROM jsonb_object_keys(p))<>60 OR NOT(p ?& ARRAY[
              'schema_version','repository','environment','report_id','cycle_id','revision','bundle_sha256','lineage_dossier_sha256',
              'source_pull_number','draft_pull_number','base_commit_sha','candidate_commit_sha','candidate_tree_sha','repaired_path',
              'build_attestation_payload_sha256','build_attestation_file_sha256','build_signer_sha256','build_finished_at',
              'source_evidence_sha256','source_context_sha256','source_evidence_signer_sha256','source_path','source_blob_sha',
              'source_sha256','contract_path','contract_blob_sha','contract_sha256','verifier_sha256','solver_sha256','query_sha256',
              'source_checked_at','source_expires_at','native_evidence_sha256','native_build_context_sha256','native_build_signer_sha256',
              'native_built_at','native_expires_at','profile_id','artifact_kind','artifact_name','artifact_sha256','artifact_size',
              'compiler_version','compiler_sha256','recipe_sha256','target_os','target_arch','goamd64','import_path','language_version',
              'observed_at','valid_until','observation_signer_sha256','source_contract_verified','compilation_observed',
              'artifact_provenance_verified','compiler_correctness_verified','compiled_semantics_verified','repaired_source_verified','release_authorized']) OR
              p->'schema_version' IS DISTINCT FROM '1'::jsonb OR p->>'repository' IS DISTINCT FROM 'MikeCy-com/Lefteria-FC-OS' OR
              p->>'environment' IS DISTINCT FROM 'preview' OR coalesce(p->'revision','null'::jsonb) NOT IN ('2'::jsonb,'5'::jsonb) OR
              EXISTS(SELECT 1 FROM jsonb_each(p) a WHERE a.value='null'::jsonb) OR
              EXISTS(SELECT 1 FROM unnest(ARRAY['source_contract_verified','compilation_observed','artifact_provenance_verified']) k
                WHERE p->k IS DISTINCT FROM 'true'::jsonb) OR
              EXISTS(SELECT 1 FROM unnest(ARRAY['compiler_correctness_verified','compiled_semantics_verified','repaired_source_verified','release_authorized']) k
                WHERE p->k IS DISTINCT FROM 'false'::jsonb) OR
              EXISTS(SELECT 1 FROM unnest(ARRAY['source_pull_number','draft_pull_number','artifact_size']) k
                WHERE jsonb_typeof(p->k) IS DISTINCT FROM 'number' OR p->>k !~ '^[1-9][0-9]{0,9}$') OR
              EXISTS(SELECT 1 FROM jsonb_each(p) a WHERE a.key NOT IN ('schema_version','revision','source_pull_number','draft_pull_number',
                'artifact_size','source_contract_verified','compilation_observed','artifact_provenance_verified','compiler_correctness_verified',
                'compiled_semantics_verified','repaired_source_verified','release_authorized') AND jsonb_typeof(a.value)<>'string') OR
              EXISTS(SELECT 1 FROM unnest(ARRAY['bundle_sha256','lineage_dossier_sha256','build_attestation_payload_sha256','build_attestation_file_sha256',
                'build_signer_sha256','source_evidence_sha256','source_context_sha256','source_evidence_signer_sha256','source_sha256',
                'contract_sha256','verifier_sha256','solver_sha256','query_sha256','native_evidence_sha256','native_build_context_sha256',
                'native_build_signer_sha256','artifact_sha256','compiler_sha256','recipe_sha256','observation_signer_sha256']) k
                WHERE p->>k !~ '^[0-9a-f]{64}$') OR
              EXISTS(SELECT 1 FROM unnest(ARRAY['base_commit_sha','candidate_commit_sha','candidate_tree_sha','source_blob_sha','contract_blob_sha']) k
                WHERE p->>k !~ '^[0-9a-f]{40}$') OR
              EXISTS(SELECT 1 FROM unnest(ARRAY['report_id','cycle_id']) k WHERE p->>k !~ '^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$') OR
              p->>'base_commit_sha'=p->>'candidate_commit_sha' OR p->>'source_pull_number'=p->>'draft_pull_number' OR
              (p->>'source_pull_number')::bigint>2147483647 OR (p->>'draft_pull_number')::bigint>2147483647 OR
              (p->>'artifact_size')::integer NOT BETWEEN 256 AND 1048576 OR
              (SELECT count(DISTINCT p->>k) FROM unnest(ARRAY['build_signer_sha256','source_evidence_signer_sha256',
                'native_build_signer_sha256','observation_signer_sha256']) k)<>4 OR
              EXISTS(SELECT 1 FROM unnest(ARRAY['source_path','contract_path','repaired_path']) k WHERE length(p->>k)>512 OR
                p->>k !~ '^[A-Za-z0-9_][A-Za-z0-9._-]*(/[A-Za-z0-9_][A-Za-z0-9._-]*)*$') OR
              (SELECT count(DISTINCT p->>k) FROM unnest(ARRAY['source_path','contract_path','repaired_path']) k)<>3 OR
              right(p->>'source_path',3)<>'.go' OR right(p->>'contract_path',5)<>'.json' OR
              p->>'profile_id'<>'go1.27.5-linux-amd64-package-v1' OR p->>'compiler_version'<>'go1.27.5' OR
              p->>'compiler_sha256'<>'328e7d5a1f90e7d90b553255c1e45ba4196254b2b5fccab2f07bfb5f981faf1f' OR
              p->>'artifact_kind'<>'go_package_archive' OR p->>'artifact_name'<>'package.a' OR
              p->>'target_os'<>'linux' OR p->>'target_arch'<>'amd64' OR p->>'goamd64'<>'v1' OR
              p->>'import_path'<>'zev/verified-source' OR p->>'language_version'<>'go1.23' OR
              EXISTS(SELECT 1 FROM unnest(ARRAY['build_finished_at','source_checked_at','source_expires_at','native_built_at',
                'native_expires_at','observed_at','valid_until']) k WHERE p->>k !~
                '^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}([.][0-9]{1,7})?(Z|[+]00:00)$') THEN
              RAISE EXCEPTION 'zev_invalid_native_evidence' USING ERRCODE='22023'; END IF;
            rid:=(p->>'report_id')::uuid;cid:=(p->>'cycle_id')::uuid;rev:=(p->>'revision')::integer;
            stamp:=(p->>'observed_at')::timestamptz;deadline:=(p->>'valid_until')::timestamptz;
            built:=(p->>'build_finished_at')::timestamptz;source_stamp:=(p->>'source_checked_at')::timestamptz;
            source_end:=(p->>'source_expires_at')::timestamptz;native_stamp:=(p->>'native_built_at')::timestamptz;
            native_end:=(p->>'native_expires_at')::timestamptz;
            IF rid='00000000-0000-0000-0000-000000000000' OR cid='00000000-0000-0000-0000-000000000000' OR
              built<='1970-01-01T00:00:00Z'::timestamptz OR built>source_stamp OR source_stamp>native_stamp OR native_stamp>stamp OR
              source_end<=source_stamp OR source_end-source_stamp>interval '10 minutes' OR native_end<=native_stamp OR
              native_end-native_stamp>interval '10 minutes' OR native_end>source_end OR deadline<=stamp OR
              deadline<>least(source_end,native_end,built+interval '24 hours',stamp+interval '2 minutes') THEN
              RAISE EXCEPTION 'zev_invalid_native_evidence' USING ERRCODE='22023'; END IF;
          EXCEPTION WHEN data_exception THEN
            RAISE EXCEPTION 'zev_invalid_native_evidence' USING ERRCODE='22023';
          END;
          SELECT c.actor_id INTO owner_id FROM zev.engineering_cycles c WHERE c.id=cid;
          IF NOT FOUND OR NOT zev.research_delegate_allowed(owner_id) THEN
            RAISE EXCEPTION 'zev_native_lineage_changed' USING ERRCODE='55000'; END IF;
          -- Follow all existing engineering writers: account/grants, then the
          -- singleton. A cycle-row lock alone misses child updates and inserts.
          PERFORM singleton FROM zev.engineering_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_native_lineage_changed' USING ERRCODE='55000'; END IF;
          SELECT c.actor_id INTO current_owner FROM zev.engineering_cycles c
            WHERE c.id=cid AND c.revision=rev AND c.state='awaiting_build' FOR SHARE;
          IF NOT FOUND OR current_owner<>owner_id THEN
            RAISE EXCEPTION 'zev_native_lineage_changed' USING ERRCODE='55000'; END IF;
          d:=zev.cycle_lineage_packet(cid,rev);
          IF NOT zev.native_evidence_matches(p,d) THEN
            RAISE EXCEPTION 'zev_native_lineage_changed' USING ERRCODE='55000'; END IF;
          tick:=clock_timestamp();
          IF stamp>tick OR stamp<tick-interval '2 minutes' OR deadline<=tick THEN
            RAISE EXCEPTION 'zev_stale_native_evidence' USING ERRCODE='22023'; END IF;
          digest:=encode(sha256(convert_to(_payload,'UTF8')),'hex');
          IF EXISTS(SELECT 1 FROM zev.native_evidence_observations h WHERE h.report_id=rid OR h.payload_sha256=digest OR
            (h.cycle_id=cid AND h.revision=rev AND h.observed_at>=stamp)) THEN RETURN false; END IF;
          IF (SELECT count(*) FROM zev.native_evidence_observations)>=10000 OR
            (SELECT count(*) FROM zev.native_evidence_observations h WHERE h.cycle_id=cid AND h.observed_at>=tick-interval '1 hour')>=12 THEN
            RAISE EXCEPTION 'zev_native_evidence_capacity' USING ERRCODE='55000'; END IF;
          INSERT INTO zev.native_evidence_observations(report_id,cycle_id,actor_id,revision,observed_at,payload_sha256,payload,signature)
            VALUES(rid,cid,owner_id,rev,stamp,digest,_payload,_signature);
          RETURN true;
        END $publish$;

        CREATE FUNCTION zev.admin_read_native_evidence(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp SET lock_timeout='3s' SET TimeZone='UTC' AS $read$
        DECLARE actor uuid; tick timestamptz; rows jsonb;
        BEGIN
          IF current_setting('transaction_isolation')<>'read committed' THEN
            RAISE EXCEPTION 'zev_native_read_committed_required' USING ERRCODE='25000'; END IF;
          actor:=zev.assert_monitor_admin(_digest);
          IF NOT zev.research_delegate_allowed(actor) THEN
            RAISE EXCEPTION 'zev_denied' USING ERRCODE='42501'; END IF;
          PERFORM singleton FROM zev.engineering_control WHERE singleton FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_native_evidence_unavailable' USING ERRCODE='55000'; END IF;
          tick:=clock_timestamp();
          SELECT coalesce(jsonb_agg(jsonb_build_object('report_id',h.report_id,'cycle_id',h.cycle_id,'revision',h.revision,
            'observed_at',h.observed_at,'payload_sha256',h.payload_sha256,'payload',h.payload,'signature',h.signature,
            'current_binding',zev.native_evidence_matches(h.payload::jsonb,zev.cycle_lineage_packet(h.cycle_id,h.revision)))
            ORDER BY h.observed_at DESC,h.report_id DESC),'[]'::jsonb) INTO rows
            FROM (SELECT * FROM zev.native_evidence_observations WHERE actor_id=actor
              ORDER BY observed_at DESC,report_id DESC LIMIT 50) h;
          RETURN jsonb_build_object('read_at',tick,'reports',rows);
        END $read$;
        REVOKE ALL ON FUNCTION zev.publish_native_evidence(text,text),zev.admin_read_native_evidence(text) FROM PUBLIC;
        """);
    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
        LOCK TABLE zev.native_evidence_observations IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.native_evidence_observations) THEN
            RAISE EXCEPTION 'zev_native_evidence_requires_forward_recovery';
          END IF;
        END $protect$;
        DROP FUNCTION zev.admin_read_native_evidence(text);
        DROP FUNCTION zev.publish_native_evidence(text,text);
        DROP FUNCTION zev.native_evidence_matches(jsonb,jsonb);
        DROP TABLE zev.native_evidence_observations;
        """);
}
