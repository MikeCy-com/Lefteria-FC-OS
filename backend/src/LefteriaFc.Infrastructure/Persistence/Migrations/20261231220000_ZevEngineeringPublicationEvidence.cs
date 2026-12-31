using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Owner-scoped immutable observations of a verified, stacked draft PR.
/// The read-only GitHub adapter verifies remote identity and content before recording.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261231220000_ZevEngineeringPublicationEvidence")]
public sealed class ZevEngineeringPublicationEvidence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.engineering_publication_evidence(
          cycle_id uuid NOT NULL,
          revision integer NOT NULL CHECK(revision IN (2,5)),
          draft_pull_number integer NOT NULL UNIQUE CHECK(draft_pull_number>0),
          draft_head_sha text NOT NULL CHECK(draft_head_sha ~ '^[0-9a-f]{40}$'),
          base_branch text NOT NULL CHECK(length(base_branch) BETWEEN 1 AND 120),
          branch text NOT NULL CHECK(length(branch) BETWEEN 1 AND 120),
          attestation_sha256 text NOT NULL CHECK(attestation_sha256 ~ '^[0-9a-f]{64}$'),
          recorded_at timestamptz NOT NULL CHECK(isfinite(recorded_at)),
          PRIMARY KEY(cycle_id,revision),
          FOREIGN KEY(cycle_id,revision) REFERENCES zev.engineering_build_evidence(cycle_id,revision) ON DELETE RESTRICT
        );
        ALTER TABLE zev.engineering_publication_evidence ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.engineering_publication_evidence FROM PUBLIC;

        CREATE FUNCTION zev.cycle_publication_row(_id uuid,_rev integer) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('cycle_id',p.cycle_id,'revision',p.revision,'bundle_sha256',b.bundle_sha256,
            'source_pull_number',c.pull_number,'source_head_sha',c.head_sha,'draft_pull_number',p.draft_pull_number,
            'draft_head_sha',p.draft_head_sha,'base_branch',p.base_branch,'branch',p.branch,
            'candidate_blob_sha',b.payload_text::jsonb->>'candidate_blob_sha','attestation_sha256',p.attestation_sha256,
            'recorded_at',p.recorded_at)
          FROM zev.engineering_publication_evidence p JOIN zev.engineering_cycles c ON c.id=p.cycle_id
          JOIN zev.engineering_build_evidence b ON b.cycle_id=p.cycle_id AND b.revision=p.revision
          WHERE p.cycle_id=_id AND p.revision=_rev;
        $row$;

        CREATE FUNCTION zev.admin_read_cycle_publications(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE actor uuid; result jsonb;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          SELECT coalesce(jsonb_agg(zev.cycle_publication_row(p.cycle_id,p.revision) ORDER BY p.recorded_at DESC,p.cycle_id),'[]'::jsonb)
            INTO result FROM zev.engineering_publication_evidence p JOIN zev.engineering_cycles c ON c.id=p.cycle_id
            WHERE c.actor_id=actor AND ((c.state='awaiting_build' AND c.revision=p.revision)
              OR (c.state='cancelled' AND c.revision=p.revision+1));
          RETURN result;
        END $read$;

        CREATE FUNCTION zev.admin_record_cycle_publication(_digest text,_id uuid,_rev integer,_draft integer,
          _head text,_base text,_branch text,_attestation text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $record$
        DECLARE actor uuid; job zev.engineering_cycles%ROWTYPE; build zev.engineering_build_evidence%ROWTYPE;
          prior zev.engineering_publication_evidence%ROWTYPE; p jsonb;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL OR _rev IS NULL OR _rev NOT IN (2,5) OR _draft IS NULL OR _draft<=0 OR
             _head IS NULL OR _head !~ '^[0-9a-f]{40}$' OR _attestation IS NULL OR _attestation !~ '^[0-9a-f]{64}$' OR
             _base IS NULL OR length(_base)>120 OR _base !~ '^(feat|fix|rewrite)/[A-Za-z0-9._/-]+$' OR
             _base LIKE 'fix/zev-repair/%' OR strpos(_base,'..')>0 OR
             EXISTS(SELECT 1 FROM unnest(string_to_array(_base,'/')) AS s(segment)
               WHERE segment='' OR left(segment,1)='.' OR right(segment,1)='.' OR right(segment,5)='.lock') OR
             _branch IS NULL OR length(_branch)>120
            THEN RAISE EXCEPTION 'zev_invalid_publication' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          SELECT * INTO job FROM zev.engineering_cycles WHERE id=_id AND actor_id=actor;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF job.state<>'awaiting_build' OR job.revision<>_rev OR job.pull_number=_draft OR job.head_sha=_head
            THEN RAISE EXCEPTION 'zev_stale_publication' USING ERRCODE='40001'; END IF;
          SELECT * INTO build FROM zev.engineering_build_evidence WHERE cycle_id=_id AND revision=_rev;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_missing_build' USING ERRCODE='55000'; END IF;
          p:=build.payload_text::jsonb;
          IF build.bundle_sha256 IS DISTINCT FROM job.bundle_sha256 OR build.attestation_sha256<>_attestation OR
             p->>'state' IS DISTINCT FROM 'profile_passed' OR p->'exit_code' IS DISTINCT FROM '0'::jsonb OR
             _branch IS DISTINCT FROM ('fix/zev-repair/pr-'||job.pull_number::text||'-'||left(job.head_sha,12)||'-'||left(p->>'candidate_blob_sha',12))
            THEN RAISE EXCEPTION 'zev_publication_build_mismatch' USING ERRCODE='40001'; END IF;
          SELECT * INTO prior FROM zev.engineering_publication_evidence WHERE cycle_id=_id AND revision=_rev;
          IF FOUND THEN
            IF prior.draft_pull_number<>_draft OR prior.draft_head_sha<>_head OR prior.base_branch<>_base OR
               prior.branch<>_branch OR prior.attestation_sha256<>_attestation
              THEN RAISE EXCEPTION 'zev_publication_conflict' USING ERRCODE='23505'; END IF;
            RETURN zev.cycle_publication_row(_id,_rev);
          END IF;
          INSERT INTO zev.engineering_publication_evidence(cycle_id,revision,draft_pull_number,draft_head_sha,
              base_branch,branch,attestation_sha256,recorded_at)
            VALUES(_id,_rev,_draft,_head,_base,_branch,_attestation,clock_timestamp());
          RETURN zev.cycle_publication_row(_id,_rev);
        END $record$;

        -- The existing control function takes the same global lock. A published
        -- revision must not be requeued; cancellation retains its remote evidence.
        CREATE FUNCTION zev.protect_published_cycle_retry() RETURNS trigger
          LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $guard$
        BEGIN
          IF OLD.state='awaiting_build' AND NEW.state='queued' AND EXISTS(
              SELECT 1 FROM zev.engineering_publication_evidence WHERE cycle_id=OLD.id AND revision=OLD.revision)
            THEN RAISE EXCEPTION 'zev_published_cycle_cannot_retry' USING ERRCODE='55000'; END IF;
          RETURN NEW;
        END $guard$;
        CREATE TRIGGER zev_published_cycle_retry_guard BEFORE UPDATE OF state ON zev.engineering_cycles
          FOR EACH ROW EXECUTE FUNCTION zev.protect_published_cycle_retry();

        REVOKE ALL ON FUNCTION zev.cycle_publication_row(uuid,integer),zev.admin_read_cycle_publications(text),
          zev.admin_record_cycle_publication(text,uuid,integer,integer,text,text,text,text),
          zev.protect_published_cycle_retry() FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.engineering_publication_evidence IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.engineering_publication_evidence) THEN RAISE EXCEPTION 'zev_publication_history_requires_forward_recovery'; END IF;
        END $protect$;
        DROP TRIGGER zev_published_cycle_retry_guard ON zev.engineering_cycles;
        DROP FUNCTION zev.protect_published_cycle_retry();
        DROP FUNCTION zev.admin_record_cycle_publication(text,uuid,integer,integer,text,text,text,text);
        DROP FUNCTION zev.admin_read_cycle_publications(text);
        DROP FUNCTION zev.cycle_publication_row(uuid,integer);
        DROP TABLE zev.engineering_publication_evidence;
        """);
}
