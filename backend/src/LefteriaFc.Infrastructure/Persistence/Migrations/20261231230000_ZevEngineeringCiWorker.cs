using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Bounded read-only CI reconciliation. No GitHub writes, stored sessions,
/// model calls, code execution or release decisions.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261231230000_ZevEngineeringCiWorker")]
public sealed class ZevEngineeringCiWorkerMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.engineering_ci_attempts(
          id uuid PRIMARY KEY,
          cycle_id uuid NOT NULL,
          revision integer NOT NULL,
          attempt integer NOT NULL CHECK(attempt BETWEEN 1 AND 12),
          lease uuid NOT NULL UNIQUE,
          requested_at timestamptz NOT NULL CHECK(isfinite(requested_at)),
          lease_until timestamptz NOT NULL CHECK(isfinite(lease_until) AND lease_until>requested_at),
          finished_at timestamptz CHECK(isfinite(finished_at) AND finished_at>=requested_at),
          state text NOT NULL CHECK(state IN ('reserved','observed','unconfirmed','stale')),
          total integer,success integer,failure integer,pending integer,other integer,
          UNIQUE(cycle_id,revision,attempt),
          FOREIGN KEY(cycle_id,revision) REFERENCES zev.engineering_publication_evidence(cycle_id,revision) ON DELETE RESTRICT,
          CHECK((state='reserved')=(finished_at IS NULL)),
          CHECK((state='observed' AND total IS NOT NULL AND success IS NOT NULL AND failure IS NOT NULL AND pending IS NOT NULL AND other IS NOT NULL
            AND total BETWEEN 0 AND 100 AND success BETWEEN 0 AND 100 AND failure BETWEEN 0 AND 100 AND pending BETWEEN 0 AND 100
            AND other BETWEEN 0 AND 100 AND success+failure+pending+other=total)
            OR (state<>'observed' AND total IS NULL AND success IS NULL AND failure IS NULL AND pending IS NULL AND other IS NULL))
        );
        CREATE UNIQUE INDEX zev_engineering_ci_one_lease ON zev.engineering_ci_attempts ((true)) WHERE state='reserved';
        CREATE INDEX zev_engineering_ci_day ON zev.engineering_ci_attempts(requested_at);
        ALTER TABLE zev.engineering_ci_attempts ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.engineering_ci_attempts FROM PUBLIC;

        CREATE FUNCTION zev.engineering_ci_next(_tick timestamptz) RETURNS uuid
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $next$
          SELECT c.id FROM zev.engineering_publication_evidence p JOIN zev.engineering_cycles c ON c.id=p.cycle_id
          JOIN identity.admin_accounts a ON a.id=c.actor_id
          WHERE c.state='awaiting_build' AND c.revision=p.revision AND p.recorded_at>=_tick-interval '7 days'
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
            AND EXISTS(SELECT 1 FROM identity.admin_organization_grants g WHERE g.admin_account_id=a.id AND g.organization_id='lefteria_fc')
            AND EXISTS(SELECT 1 FROM identity.admin_organization_grants g WHERE g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy')
            AND (SELECT count(*) FROM zev.engineering_ci_attempts t WHERE t.cycle_id=c.id AND t.revision=p.revision)<12
            AND NOT EXISTS(SELECT 1 FROM zev.engineering_ci_attempts t WHERE t.cycle_id=c.id AND t.revision=p.revision AND
                (t.requested_at>_tick-interval '15 minutes' OR t.state='stale' OR
                 (t.state='observed' AND (t.failure>0 OR (t.total>0 AND t.success=t.total)))))
          ORDER BY p.recorded_at,c.id LIMIT 1;
        $next$;

        CREATE FUNCTION zev.engineering_ci_claim() RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $claim$
        DECLARE selected uuid; owner_id uuid; tick timestamptz; j zev.engineering_cycles%ROWTYPE;
          p zev.engineering_publication_evidence%ROWTYPE; job uuid; token uuid; sequence integer;
        BEGIN
          selected:=zev.engineering_ci_next(clock_timestamp());
          IF selected IS NOT NULL THEN
            SELECT actor_id INTO owner_id FROM zev.engineering_cycles WHERE id=selected;
            IF NOT zev.research_delegate_allowed(owner_id) THEN selected:=NULL; END IF;
          END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();
          UPDATE zev.engineering_ci_attempts SET state='unconfirmed',finished_at=greatest(tick,requested_at)
            WHERE state='reserved' AND lease_until<=tick;
          IF selected IS NULL OR zev.engineering_ci_next(tick) IS DISTINCT FROM selected OR
             EXISTS(SELECT 1 FROM zev.engineering_ci_attempts WHERE state='reserved') OR
             (SELECT count(*) FROM zev.engineering_ci_attempts WHERE requested_at>=date_trunc('day',tick,'UTC'))>=24
            THEN RETURN NULL; END IF;
          SELECT * INTO STRICT j FROM zev.engineering_cycles WHERE id=selected;
          SELECT * INTO STRICT p FROM zev.engineering_publication_evidence WHERE cycle_id=selected AND revision=j.revision;
          SELECT count(*)::integer+1 INTO sequence FROM zev.engineering_ci_attempts WHERE cycle_id=selected AND revision=j.revision;
          job:=gen_random_uuid();token:=gen_random_uuid();
          INSERT INTO zev.engineering_ci_attempts(id,cycle_id,revision,attempt,lease,requested_at,lease_until,state)
            VALUES(job,selected,j.revision,sequence,token,tick,tick+interval '2 minutes','reserved');
          RETURN jsonb_build_object('id',job,'lease',token,'source_pull_number',j.pull_number,'source_head_sha',j.head_sha,
            'draft_pull_number',p.draft_pull_number,'draft_head_sha',p.draft_head_sha,'base_branch',p.base_branch,'branch',p.branch);
        END $claim$;

        CREATE FUNCTION zev.engineering_ci_finish(_id uuid,_lease uuid,_state text,_total integer,_success integer,
          _failure integer,_pending integer,_other integer) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE initial zev.engineering_ci_attempts%ROWTYPE; current_attempt zev.engineering_ci_attempts%ROWTYPE;
          owner_id uuid; allowed boolean; tick timestamptz;
        BEGIN
          IF _id IS NULL OR _lease IS NULL OR _state IS NULL OR _state NOT IN ('observed','unconfirmed','stale') OR
             (_state='observed' AND (_total IS NULL OR _success IS NULL OR _failure IS NULL OR _pending IS NULL OR _other IS NULL OR
              _total NOT BETWEEN 0 AND 100 OR _success NOT BETWEEN 0 AND 100 OR _failure NOT BETWEEN 0 AND 100 OR
              _pending NOT BETWEEN 0 AND 100 OR _other NOT BETWEEN 0 AND 100 OR
              _success::bigint+_failure+_pending+_other<>_total)) OR
             (_state<>'observed' AND (_total IS NOT NULL OR _success IS NOT NULL OR _failure IS NOT NULL OR _pending IS NOT NULL OR _other IS NOT NULL))
            THEN RAISE EXCEPTION 'zev_invalid_ci_observation' USING ERRCODE='22023'; END IF;
          SELECT * INTO initial FROM zev.engineering_ci_attempts WHERE id=_id AND lease=_lease AND state='reserved';
          IF NOT FOUND THEN RETURN false; END IF;
          SELECT actor_id INTO owner_id FROM zev.engineering_cycles WHERE id=initial.cycle_id;
          allowed:=zev.research_delegate_allowed(owner_id);
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          SELECT * INTO current_attempt FROM zev.engineering_ci_attempts WHERE id=_id AND lease=_lease AND state='reserved';
          IF NOT FOUND THEN RETURN false; END IF;
          tick:=clock_timestamp();
          IF NOT allowed OR current_attempt.lease_until<=tick OR NOT EXISTS(
             SELECT 1 FROM zev.engineering_cycles c WHERE c.id=current_attempt.cycle_id
               AND c.revision=current_attempt.revision AND c.state='awaiting_build')
          THEN
            UPDATE zev.engineering_ci_attempts SET state='unconfirmed',finished_at=greatest(tick,requested_at) WHERE id=_id;
            RETURN false;
          END IF;
          UPDATE zev.engineering_ci_attempts SET state=_state,total=_total,success=_success,failure=_failure,
            pending=_pending,other=_other,finished_at=greatest(tick,requested_at) WHERE id=_id;
          RETURN true;
        END $finish$;

        CREATE OR REPLACE FUNCTION zev.cycle_publication_row(_id uuid,_rev integer) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('cycle_id',p.cycle_id,'revision',p.revision,'bundle_sha256',b.bundle_sha256,
            'source_pull_number',c.pull_number,'source_head_sha',c.head_sha,'draft_pull_number',p.draft_pull_number,
            'draft_head_sha',p.draft_head_sha,'base_branch',p.base_branch,'branch',p.branch,
            'candidate_blob_sha',b.payload_text::jsonb->>'candidate_blob_sha','attestation_sha256',p.attestation_sha256,
            'recorded_at',p.recorded_at,'ci_observation',(
              SELECT jsonb_build_object('attempt',a.attempt,'state',a.state,'checked_at',coalesce(a.finished_at,a.requested_at),
                'total',a.total,'success',a.success,'failure',a.failure,'pending',a.pending,'other',a.other)
              FROM zev.engineering_ci_attempts a WHERE a.cycle_id=p.cycle_id AND a.revision=p.revision
              ORDER BY a.attempt DESC LIMIT 1))
          FROM zev.engineering_publication_evidence p JOIN zev.engineering_cycles c ON c.id=p.cycle_id
          JOIN zev.engineering_build_evidence b ON b.cycle_id=p.cycle_id AND b.revision=p.revision
          WHERE p.cycle_id=_id AND p.revision=_rev;
        $row$;

        REVOKE ALL ON FUNCTION zev.engineering_ci_next(timestamptz),zev.engineering_ci_claim(),
          zev.engineering_ci_finish(uuid,uuid,text,integer,integer,integer,integer,integer) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.engineering_ci_attempts IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.engineering_ci_attempts) THEN RAISE EXCEPTION 'zev_ci_history_requires_forward_recovery'; END IF;
        END $protect$;
        CREATE OR REPLACE FUNCTION zev.cycle_publication_row(_id uuid,_rev integer) RETURNS jsonb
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
        DROP FUNCTION zev.engineering_ci_finish(uuid,uuid,text,integer,integer,integer,integer,integer);
        DROP FUNCTION zev.engineering_ci_claim();
        DROP FUNCTION zev.engineering_ci_next(timestamptz);
        DROP TABLE zev.engineering_ci_attempts;
        """);
}
