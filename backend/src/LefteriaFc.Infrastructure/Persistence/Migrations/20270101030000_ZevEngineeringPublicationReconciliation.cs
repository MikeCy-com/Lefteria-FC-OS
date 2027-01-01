using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Independently observe reported drafts using a separately restricted
/// read-only worker. A publisher report alone is never evidence.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270101030000_ZevEngineeringPublicationReconciliation")]
public sealed class ZevEngineeringPublicationReconciliation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.engineering_publication_reconciliations(
          id uuid PRIMARY KEY,
          cycle_id uuid NOT NULL,
          revision integer NOT NULL,
          attempt integer NOT NULL CHECK(attempt BETWEEN 1 AND 4),
          lease uuid NOT NULL UNIQUE,
          requested_at timestamptz NOT NULL CHECK(isfinite(requested_at)),
          lease_until timestamptz NOT NULL CHECK(isfinite(lease_until) AND lease_until>requested_at),
          finished_at timestamptz CHECK(isfinite(finished_at) AND finished_at>=requested_at),
          state text NOT NULL CHECK(state IN ('reserved','verified','unconfirmed','cancelled')),
          UNIQUE(cycle_id,revision,attempt),
          FOREIGN KEY(cycle_id,revision) REFERENCES zev.engineering_publication_dispatches(cycle_id,revision) ON DELETE RESTRICT,
          CHECK((state='reserved')=(finished_at IS NULL))
        );
        CREATE UNIQUE INDEX zev_publication_reconciliation_one_lease ON zev.engineering_publication_reconciliations ((true)) WHERE state='reserved';
        CREATE INDEX zev_publication_reconciliation_day ON zev.engineering_publication_reconciliations(requested_at);
        ALTER TABLE zev.engineering_publication_reconciliations ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.engineering_publication_reconciliations FROM PUBLIC;

        CREATE FUNCTION zev.record_cycle_publication_for_actor(_actor uuid,_id uuid,_rev integer,_draft integer,
          _head text,_base text,_branch text,_attestation text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $record$
        DECLARE actor uuid; job zev.engineering_cycles%ROWTYPE; build zev.engineering_build_evidence%ROWTYPE;
          prior zev.engineering_publication_evidence%ROWTYPE; p jsonb;
        BEGIN
          actor:=_actor;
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

        CREATE OR REPLACE FUNCTION zev.admin_record_cycle_publication(_digest text,_id uuid,_rev integer,_draft integer,
          _head text,_base text,_branch text,_attestation text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $record$
        BEGIN
          RETURN zev.record_cycle_publication_for_actor(zev.assert_monitor_admin(_digest),_id,_rev,_draft,_head,_base,_branch,_attestation);
        END $record$;

        CREATE FUNCTION zev.publication_reconcile_eligible(_id uuid,_rev integer,_tick timestamptz) RETURNS boolean
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $eligible$
          SELECT EXISTS(SELECT 1 FROM zev.engineering_publication_dispatches d
            WHERE d.cycle_id=_id AND d.revision=_rev AND d.state='reported' AND d.updated_at>_tick-interval '24 hours'
              AND zev.publication_dispatch_build_matches(d.cycle_id,d.revision,d.report_sha256,d.approved_attestation_sha256)
              AND NOT EXISTS(SELECT 1 FROM zev.engineering_publication_evidence p WHERE p.cycle_id=d.cycle_id AND p.revision=d.revision));
        $eligible$;

        CREATE FUNCTION zev.publication_reconcile_expire(_tick timestamptz) RETURNS void
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $expire$
          UPDATE zev.engineering_publication_reconciliations r SET
            state=CASE WHEN zev.build_dispatch_live(r.cycle_id,r.revision,d.bundle_sha256) THEN 'unconfirmed' ELSE 'cancelled' END,
            finished_at=greatest(r.requested_at,_tick)
          FROM zev.engineering_publication_dispatches d
          WHERE r.cycle_id=d.cycle_id AND r.revision=d.revision AND r.state='reserved' AND
            (r.lease_until<=_tick OR NOT zev.build_dispatch_live(r.cycle_id,r.revision,d.bundle_sha256)
              OR EXISTS(SELECT 1 FROM zev.engineering_publication_evidence p WHERE p.cycle_id=r.cycle_id AND p.revision=r.revision));
        $expire$;

        CREATE FUNCTION zev.publication_reconcile_claim() RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $claim$
        DECLARE d zev.engineering_publication_dispatches%ROWTYPE; owner_id uuid; tick timestamptz; job uuid; token uuid; sequence integer;
        BEGIN
          SELECT p.* INTO d FROM zev.engineering_publication_dispatches p
            WHERE zev.publication_reconcile_eligible(p.cycle_id,p.revision,clock_timestamp())
              AND (SELECT count(*) FROM zev.engineering_publication_reconciliations r WHERE r.cycle_id=p.cycle_id AND r.revision=p.revision)<4
              AND NOT EXISTS(SELECT 1 FROM zev.engineering_publication_reconciliations r WHERE r.cycle_id=p.cycle_id AND r.revision=p.revision
                AND (r.requested_at>clock_timestamp()-interval '5 minutes' OR r.state='verified'))
            ORDER BY p.updated_at,p.cycle_id LIMIT 1;
          IF FOUND THEN
            SELECT actor_id INTO owner_id FROM zev.engineering_cycles WHERE id=d.cycle_id;
            IF NOT zev.research_delegate_allowed(owner_id) THEN d.cycle_id:=NULL; END IF;
          END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.publication_reconcile_expire(tick);
          IF d.cycle_id IS NULL OR NOT zev.publication_reconcile_eligible(d.cycle_id,d.revision,tick) OR
             EXISTS(SELECT 1 FROM zev.engineering_publication_reconciliations WHERE state='reserved') OR
             (SELECT count(*) FROM zev.engineering_publication_reconciliations WHERE requested_at>=date_trunc('day',tick,'UTC'))>=12 OR
             EXISTS(SELECT 1 FROM zev.engineering_publication_reconciliations r WHERE r.cycle_id=d.cycle_id AND r.revision=d.revision
               AND (r.requested_at>tick-interval '5 minutes' OR r.state='verified')) THEN RETURN NULL; END IF;
          SELECT count(*)::integer+1 INTO sequence FROM zev.engineering_publication_reconciliations
            WHERE cycle_id=d.cycle_id AND revision=d.revision;
          IF sequence>4 THEN RETURN NULL; END IF;
          job:=gen_random_uuid();token:=gen_random_uuid();
          INSERT INTO zev.engineering_publication_reconciliations(id,cycle_id,revision,attempt,lease,requested_at,lease_until,state)
            VALUES(job,d.cycle_id,d.revision,sequence,token,tick,tick+interval '2 minutes','reserved');
          RETURN jsonb_build_object('id',job,'lease',token,'cycle',zev.cycle_row(d.cycle_id),
            'build',zev.cycle_build_row(d.cycle_id,d.revision),'draft_pull_number',d.draft_pull_number,'draft_head_sha',d.draft_head_sha);
        END $claim$;

        CREATE FUNCTION zev.publication_reconcile_finish(_id uuid,_lease uuid,_head text,_base text,_branch text) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE r zev.engineering_publication_reconciliations%ROWTYPE; d zev.engineering_publication_dispatches%ROWTYPE;
          owner_id uuid; allowed boolean; tick timestamptz; accepted boolean:=false;
        BEGIN
          IF _id IS NULL OR _lease IS NULL OR
             (_head IS NULL AND (_base IS NOT NULL OR _branch IS NOT NULL)) OR
             (_head IS NOT NULL AND (_head !~ '^[0-9a-f]{40}$' OR _base IS NULL OR _branch IS NULL OR
               length(_base) NOT BETWEEN 1 AND 120 OR length(_branch) NOT BETWEEN 1 AND 120))
            THEN RAISE EXCEPTION 'zev_invalid_reconciliation' USING ERRCODE='22023'; END IF;
          SELECT * INTO r FROM zev.engineering_publication_reconciliations WHERE id=_id AND lease=_lease AND state='reserved';
          IF NOT FOUND THEN RETURN false; END IF;
          SELECT actor_id INTO owner_id FROM zev.engineering_cycles WHERE id=r.cycle_id;
          allowed:=zev.research_delegate_allowed(owner_id);
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.publication_reconcile_expire(tick);
          SELECT * INTO r FROM zev.engineering_publication_reconciliations WHERE id=_id AND lease=_lease AND state='reserved';
          IF NOT FOUND THEN RETURN false; END IF;
          IF NOT allowed OR NOT zev.publication_reconcile_eligible(r.cycle_id,r.revision,tick) THEN
            UPDATE zev.engineering_publication_reconciliations SET state='cancelled',finished_at=greatest(requested_at,tick) WHERE id=_id;
            RETURN false;
          END IF;
          SELECT * INTO STRICT d FROM zev.engineering_publication_dispatches WHERE cycle_id=r.cycle_id AND revision=r.revision;
          IF _head IS NOT NULL AND _head=d.draft_head_sha THEN
            BEGIN
              PERFORM zev.record_cycle_publication_for_actor(owner_id,r.cycle_id,r.revision,d.draft_pull_number,
                _head,_base,_branch,d.approved_attestation_sha256);
              accepted:=true;
            EXCEPTION WHEN data_exception OR integrity_constraint_violation OR serialization_failure OR insufficient_privilege OR object_not_in_prerequisite_state THEN
              accepted:=false;
            END;
          END IF;
          UPDATE zev.engineering_publication_reconciliations SET state=CASE WHEN accepted THEN 'verified' ELSE 'unconfirmed' END,
            finished_at=greatest(requested_at,tick) WHERE id=_id;
          RETURN true;
        END $finish$;

        CREATE OR REPLACE FUNCTION zev.publication_dispatch_row(_id uuid,_rev integer) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('cycle_id',d.cycle_id,'revision',d.revision,'bundle_sha256',d.bundle_sha256,
            'key_sha256',d.key_sha256,'state',d.state,'queued_at',d.queued_at,'updated_at',d.updated_at,
            'claimed_at',d.claimed_at,'lease_until',d.lease_until,'approved_attestation_sha256',d.approved_attestation_sha256,
            'draft_pull_number',d.draft_pull_number,'draft_head_sha',d.draft_head_sha,'reconciliation',(
              SELECT jsonb_build_object('attempt',a.attempt,'state',a.state,'checked_at',coalesce(a.finished_at,a.requested_at))
              FROM zev.engineering_publication_reconciliations a WHERE a.cycle_id=d.cycle_id AND a.revision=d.revision
              ORDER BY a.attempt DESC LIMIT 1))
          FROM zev.engineering_publication_dispatches d WHERE d.cycle_id=_id AND d.revision=_rev;
        $row$;

        REVOKE ALL ON FUNCTION zev.record_cycle_publication_for_actor(uuid,uuid,integer,integer,text,text,text,text),
          zev.publication_reconcile_eligible(uuid,integer,timestamptz),zev.publication_reconcile_expire(timestamptz),
          zev.publication_reconcile_claim(),zev.publication_reconcile_finish(uuid,uuid,text,text,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.engineering_publication_reconciliations IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.engineering_publication_reconciliations) THEN RAISE EXCEPTION 'zev_reconciliation_history_requires_forward_recovery'; END IF;
        END $protect$;
        CREATE OR REPLACE FUNCTION zev.admin_record_cycle_publication(_digest text,_id uuid,_rev integer,_draft integer,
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
        CREATE OR REPLACE FUNCTION zev.publication_dispatch_row(_id uuid,_rev integer) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('cycle_id',d.cycle_id,'revision',d.revision,'bundle_sha256',d.bundle_sha256,
            'key_sha256',d.key_sha256,'state',d.state,'queued_at',d.queued_at,'updated_at',d.updated_at,
            'claimed_at',d.claimed_at,'lease_until',d.lease_until,'approved_attestation_sha256',d.approved_attestation_sha256,
            'draft_pull_number',d.draft_pull_number,'draft_head_sha',d.draft_head_sha)
          FROM zev.engineering_publication_dispatches d WHERE d.cycle_id=_id AND d.revision=_rev;
        $row$;
        DROP FUNCTION zev.publication_reconcile_finish(uuid,uuid,text,text,text);
        DROP FUNCTION zev.publication_reconcile_claim();
        DROP FUNCTION zev.publication_reconcile_expire(timestamptz);
        DROP FUNCTION zev.publication_reconcile_eligible(uuid,integer,timestamptz);
        DROP FUNCTION zev.record_cycle_publication_for_actor(uuid,uuid,integer,integer,text,text,text,text);
        DROP TABLE zev.engineering_publication_reconciliations;
        """);
}
