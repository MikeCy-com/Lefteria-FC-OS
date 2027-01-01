using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>One explicitly requested follow-up draft on an observed failed head.
/// Only bounded metadata and a bundle digest survive the request.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270101050000_ZevEngineeringFollowup")]
public sealed class ZevEngineeringFollowup : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.engineering_followups(
          request_id uuid PRIMARY KEY CHECK(request_id<>'00000000-0000-0000-0000-000000000000'),
          cycle_id uuid NOT NULL,
          revision integer NOT NULL,
          head_sha text NOT NULL CHECK(head_sha ~ '^[0-9a-f]{40}$'),
          check_id text NOT NULL CHECK(check_id ~ '^[1-9][0-9]{0,18}$' AND check_id::numeric<=9223372036854775807),
          state text NOT NULL CHECK(state IN ('reserved','proposal','inconclusive','failed','expired','cancelled')),
          requested_at timestamptz NOT NULL CHECK(isfinite(requested_at)),
          lease_until timestamptz NOT NULL CHECK(isfinite(lease_until) AND lease_until>requested_at),
          finished_at timestamptz CHECK(isfinite(finished_at) AND finished_at>=requested_at),
          bundle_sha256 text CHECK(bundle_sha256 ~ '^[0-9a-f]{64}$'),
          UNIQUE(cycle_id,revision),
          FOREIGN KEY(cycle_id,revision) REFERENCES zev.engineering_publication_evidence(cycle_id,revision) ON DELETE RESTRICT,
          CHECK((state='reserved')=(finished_at IS NULL)),
          CHECK((state='proposal')=(bundle_sha256 IS NOT NULL))
        );
        CREATE UNIQUE INDEX zev_followup_one_reservation ON zev.engineering_followups ((true)) WHERE state='reserved';
        CREATE INDEX zev_followup_day ON zev.engineering_followups(requested_at);
        ALTER TABLE zev.engineering_followups ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.engineering_followups FROM PUBLIC;

        CREATE FUNCTION zev.followup_row(_id uuid,_rev integer) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('request_id',f.request_id,'cycle_id',f.cycle_id,'revision',f.revision,
            'head_sha',f.head_sha,'check_id',f.check_id,
            'state',CASE WHEN f.state='reserved' AND f.lease_until<=statement_timestamp() THEN 'expired' ELSE f.state END,
            'requested_at',f.requested_at,'finished_at',CASE WHEN f.state='reserved' AND f.lease_until<=statement_timestamp()
              THEN f.lease_until ELSE f.finished_at END,'bundle_sha256',f.bundle_sha256)
          FROM zev.engineering_followups f WHERE f.cycle_id=_id AND f.revision=_rev;
        $row$;

        CREATE FUNCTION zev.followup_eligible(_id uuid,_rev integer,_head text,_check text,_tick timestamptz) RETURNS boolean
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $eligible$
          SELECT EXISTS(SELECT 1 FROM zev.engineering_publication_evidence p JOIN zev.engineering_cycles c ON c.id=p.cycle_id
            JOIN LATERAL(SELECT a.state,a.failure,a.failure_target,a.finished_at FROM zev.engineering_ci_attempts a
              WHERE a.cycle_id=p.cycle_id AND a.revision=p.revision ORDER BY a.attempt DESC LIMIT 1) a ON true
            WHERE p.cycle_id=_id AND p.revision=_rev AND p.draft_head_sha=_head AND c.state='awaiting_build' AND c.revision=_rev
              AND a.state='observed' AND a.failure>0 AND a.finished_at>=_tick-interval '24 hours'
              AND a.failure_target->>'check_id'=_check AND zev.ci_failure_target_valid(a.failure_target,c.location->>'path'));
        $eligible$;

        CREATE FUNCTION zev.admin_claim_followup(_digest text,_request uuid,_id uuid,_rev integer,_head text,_check text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $claim$
        DECLARE actor uuid; f zev.engineering_followups%ROWTYPE; tick timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _request IS NULL OR _request='00000000-0000-0000-0000-000000000000' OR _id IS NULL OR _rev IS NULL OR _rev NOT IN (2,5) OR
             _head IS NULL OR _head !~ '^[0-9a-f]{40}$' OR _check IS NULL OR _check !~ '^[1-9][0-9]{0,18}$'
            THEN RAISE EXCEPTION 'zev_invalid_followup' USING ERRCODE='22023'; END IF;
          IF _check::numeric>9223372036854775807 THEN RAISE EXCEPTION 'zev_invalid_followup' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();
          UPDATE zev.engineering_followups SET state='expired',finished_at=lease_until WHERE state='reserved' AND lease_until<=tick;
          IF NOT EXISTS(SELECT 1 FROM zev.engineering_cycles WHERE id=_id AND actor_id=actor)
            THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          SELECT * INTO f FROM zev.engineering_followups WHERE cycle_id=_id AND revision=_rev;
          IF FOUND THEN
            IF f.request_id<>_request OR f.head_sha<>_head OR f.check_id<>_check
              THEN RAISE EXCEPTION 'zev_followup_already_claimed' USING ERRCODE='23505'; END IF;
            RETURN jsonb_build_object('claimed',false,'status',zev.followup_row(_id,_rev));
          END IF;
          IF NOT zev.followup_eligible(_id,_rev,_head,_check,tick) THEN
            RAISE EXCEPTION 'zev_followup_not_eligible' USING ERRCODE='55000'; END IF;
          IF EXISTS(SELECT 1 FROM zev.engineering_followups WHERE state='reserved' OR requested_at>=date_trunc('day',tick,'UTC'))
            THEN RAISE EXCEPTION 'zev_followup_budget' USING ERRCODE='55000'; END IF;
          INSERT INTO zev.engineering_followups(request_id,cycle_id,revision,head_sha,check_id,state,requested_at,lease_until)
            VALUES(_request,_id,_rev,_head,_check,'reserved',tick,tick+interval '90 seconds');
          RETURN jsonb_build_object('claimed',true,'status',zev.followup_row(_id,_rev));
        END $claim$;

        CREATE FUNCTION zev.admin_finish_followup(_digest text,_request uuid,_id uuid,_rev integer,_state text,_hash text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE actor uuid; f zev.engineering_followups%ROWTYPE; tick timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _request IS NULL OR _id IS NULL OR _rev IS NULL OR _state IS NULL OR _state NOT IN ('proposal','inconclusive','failed') OR
            (_state='proposal' AND (_hash IS NULL OR _hash !~ '^[0-9a-f]{64}$')) OR (_state<>'proposal' AND _hash IS NOT NULL)
            THEN RAISE EXCEPTION 'zev_invalid_followup_result' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          IF NOT EXISTS(SELECT 1 FROM zev.engineering_cycles WHERE id=_id AND actor_id=actor)
            THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          SELECT * INTO f FROM zev.engineering_followups WHERE cycle_id=_id AND revision=_rev AND request_id=_request;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_followup_conflict' USING ERRCODE='40001'; END IF;
          IF f.state<>'reserved' THEN RETURN zev.followup_row(_id,_rev); END IF;
          tick:=clock_timestamp();
          IF f.lease_until<=tick THEN _state:='expired';_hash:=NULL;
          ELSIF NOT zev.followup_eligible(_id,_rev,f.head_sha,f.check_id,tick) THEN _state:='cancelled';_hash:=NULL;
          END IF;
          UPDATE zev.engineering_followups SET state=_state,bundle_sha256=_hash,finished_at=greatest(requested_at,tick)
            WHERE request_id=_request;
          RETURN zev.followup_row(_id,_rev);
        END $finish$;

        CREATE FUNCTION zev.followup_cancel_changed() RETURNS trigger
          LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $cancel$
        BEGIN
          IF OLD.revision<>NEW.revision OR NEW.state<>'awaiting_build' THEN
            UPDATE zev.engineering_followups SET state='cancelled',finished_at=greatest(requested_at,clock_timestamp())
              WHERE cycle_id=OLD.id AND revision=OLD.revision AND state='reserved';
          END IF;
          RETURN NEW;
        END $cancel$;
        CREATE TRIGGER zev_followup_cancel AFTER UPDATE OF state,revision ON zev.engineering_cycles
          FOR EACH ROW EXECUTE FUNCTION zev.followup_cancel_changed();

        CREATE OR REPLACE FUNCTION zev.cycle_publication_row(_id uuid,_rev integer) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('cycle_id',p.cycle_id,'revision',p.revision,'bundle_sha256',b.bundle_sha256,
            'source_pull_number',c.pull_number,'source_head_sha',c.head_sha,'draft_pull_number',p.draft_pull_number,
            'draft_head_sha',p.draft_head_sha,'base_branch',p.base_branch,'branch',p.branch,
            'candidate_blob_sha',b.payload_text::jsonb->>'candidate_blob_sha','attestation_sha256',p.attestation_sha256,
            'recorded_at',p.recorded_at,'ci_observation',(
              SELECT jsonb_build_object('attempt',a.attempt,'state',a.state,'checked_at',coalesce(a.finished_at,a.requested_at),
                'total',a.total,'success',a.success,'failure',a.failure,'pending',a.pending,'other',a.other,'failure_target',a.failure_target)
              FROM zev.engineering_ci_attempts a WHERE a.cycle_id=p.cycle_id AND a.revision=p.revision
              ORDER BY a.attempt DESC LIMIT 1),'followup',zev.followup_row(p.cycle_id,p.revision))
          FROM zev.engineering_publication_evidence p JOIN zev.engineering_cycles c ON c.id=p.cycle_id
          JOIN zev.engineering_build_evidence b ON b.cycle_id=p.cycle_id AND b.revision=p.revision
          WHERE p.cycle_id=_id AND p.revision=_rev;
        $row$;

        REVOKE ALL ON FUNCTION zev.followup_row(uuid,integer),zev.followup_eligible(uuid,integer,text,text,timestamptz),
          zev.admin_claim_followup(text,uuid,uuid,integer,text,text),zev.admin_finish_followup(text,uuid,uuid,integer,text,text),
          zev.followup_cancel_changed() FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.engineering_followups IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.engineering_followups) THEN RAISE EXCEPTION 'zev_followup_history_requires_forward_recovery'; END IF;
        END $protect$;
        CREATE OR REPLACE FUNCTION zev.cycle_publication_row(_id uuid,_rev integer) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('cycle_id',p.cycle_id,'revision',p.revision,'bundle_sha256',b.bundle_sha256,
            'source_pull_number',c.pull_number,'source_head_sha',c.head_sha,'draft_pull_number',p.draft_pull_number,
            'draft_head_sha',p.draft_head_sha,'base_branch',p.base_branch,'branch',p.branch,
            'candidate_blob_sha',b.payload_text::jsonb->>'candidate_blob_sha','attestation_sha256',p.attestation_sha256,
            'recorded_at',p.recorded_at,'ci_observation',(
              SELECT jsonb_build_object('attempt',a.attempt,'state',a.state,'checked_at',coalesce(a.finished_at,a.requested_at),
                'total',a.total,'success',a.success,'failure',a.failure,'pending',a.pending,'other',a.other,'failure_target',a.failure_target)
              FROM zev.engineering_ci_attempts a WHERE a.cycle_id=p.cycle_id AND a.revision=p.revision
              ORDER BY a.attempt DESC LIMIT 1))
          FROM zev.engineering_publication_evidence p JOIN zev.engineering_cycles c ON c.id=p.cycle_id
          JOIN zev.engineering_build_evidence b ON b.cycle_id=p.cycle_id AND b.revision=p.revision
          WHERE p.cycle_id=_id AND p.revision=_rev;
        $row$;
        DROP TRIGGER zev_followup_cancel ON zev.engineering_cycles;
        DROP FUNCTION zev.followup_cancel_changed();
        DROP FUNCTION zev.admin_finish_followup(text,uuid,uuid,integer,text,text);
        DROP FUNCTION zev.admin_claim_followup(text,uuid,uuid,integer,text,text);
        DROP FUNCTION zev.followup_eligible(uuid,integer,text,text,timestamptz);
        DROP FUNCTION zev.followup_row(uuid,integer);
        DROP TABLE zev.engineering_followups;
        """);
}
