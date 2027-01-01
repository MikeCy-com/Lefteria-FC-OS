using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Bind one bounded compiler-failure target to the exact observed draft.
/// No raw logs, source, model calls, retry authorization or GitHub writes.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270101040000_ZevEngineeringCiFailureIntake")]
public sealed class ZevEngineeringCiFailureIntake : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE zev.engineering_ci_attempts ADD COLUMN failure_target jsonb;
        ALTER TABLE zev.engineering_ci_attempts ADD CONSTRAINT zev_ci_failure_target_state
          CHECK(failure_target IS NULL OR (state='observed' AND failure>0 AND jsonb_typeof(failure_target)='object'));

        CREATE FUNCTION zev.ci_failure_target_valid(_target jsonb,_path text) RETURNS boolean
          LANGUAGE plpgsql IMMUTABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $valid$
        DECLARE path text; code text; check_id text; first_line bigint; last_line bigint;
        BEGIN
          IF jsonb_typeof(_target) IS DISTINCT FROM 'object' OR NOT(_target ?& ARRAY['check_id','path','start_line','end_line','error_code'])
            THEN RETURN false; END IF;
          IF (SELECT count(*) FROM jsonb_object_keys(_target))<>5 OR
             EXISTS(SELECT 1 FROM unnest(ARRAY['check_id','path','error_code']) k WHERE jsonb_typeof(_target->k) IS DISTINCT FROM 'string') OR
             EXISTS(SELECT 1 FROM unnest(ARRAY['start_line','end_line']) k WHERE jsonb_typeof(_target->k) IS DISTINCT FROM 'number' OR
               _target->>k !~ '^[1-9][0-9]{0,9}$')
            THEN RETURN false; END IF;
          path:=_target->>'path';code:=_target->>'error_code';check_id:=_target->>'check_id';
          IF path IS DISTINCT FROM _path OR length(path)>200 OR
             path !~ '^(backend/(src|tests)/|frontend/(src|tests)/)[A-Za-z0-9._/-]+$' OR path ~ '(^|/)[.]|//|/$' OR
             path !~* '[.](cs|ts|tsx|svelte)$' OR
             path ~* '(auth|identity|security|secret|credential|password|token|apikey|privatekey|keystore|certificate|payment|billing|migration|config|generated|schema|zev)' OR
             check_id !~ '^[1-9][0-9]{0,18}$'
            THEN RETURN false; END IF;
          IF check_id::numeric>9223372036854775807 THEN RETURN false; END IF;
          first_line:=(_target->>'start_line')::bigint;last_line:=(_target->>'end_line')::bigint;
          IF first_line>2147483647 OR last_line>2147483647 OR last_line<first_line OR last_line-first_line>=5
            THEN RETURN false; END IF;
          RETURN (CASE WHEN path ~* '[.]cs$' THEN code IN ('CS0712','CS0103','CS0246','CS0029','CS1503','CS0120','CS0117','CS1061','CS8602')
            ELSE code IN ('TS2322','TS2307','TS2339','TS2345','TS2554','TS7006') END);
        END $valid$;

        CREATE OR REPLACE FUNCTION zev.engineering_ci_claim() RETURNS jsonb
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
            'draft_pull_number',p.draft_pull_number,'draft_head_sha',p.draft_head_sha,'base_branch',p.base_branch,'branch',p.branch,
            'repair_path',j.location->>'path');
        END $claim$;

        -- Keep the previous finish function for existing fixtures and internal
        -- use; the restricted worker role is granted only the new entry point.
        CREATE FUNCTION zev.engineering_ci_finish_with_failure(_id uuid,_lease uuid,_state text,_total integer,_success integer,
          _failure integer,_pending integer,_other integer,_target jsonb) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE path text;
        BEGIN
          IF _target IS NOT NULL THEN
            SELECT c.location->>'path' INTO path FROM zev.engineering_ci_attempts a
              JOIN zev.engineering_cycles c ON c.id=a.cycle_id
              WHERE a.id=_id AND a.lease=_lease AND a.state='reserved';
            IF NOT FOUND THEN RETURN false; END IF;
            IF _state IS DISTINCT FROM 'observed' OR _failure IS NULL OR _failure<=0 OR
               NOT zev.ci_failure_target_valid(_target,path)
              THEN RAISE EXCEPTION 'zev_invalid_ci_failure_target' USING ERRCODE='22023'; END IF;
          END IF;
          IF NOT zev.engineering_ci_finish(_id,_lease,_state,_total,_success,_failure,_pending,_other)
            THEN RETURN false; END IF;
          IF _target IS NOT NULL THEN
            UPDATE zev.engineering_ci_attempts SET failure_target=_target WHERE id=_id AND lease=_lease AND state='observed';
          END IF;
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
                'total',a.total,'success',a.success,'failure',a.failure,'pending',a.pending,'other',a.other,'failure_target',a.failure_target)
              FROM zev.engineering_ci_attempts a WHERE a.cycle_id=p.cycle_id AND a.revision=p.revision
              ORDER BY a.attempt DESC LIMIT 1))
          FROM zev.engineering_publication_evidence p JOIN zev.engineering_cycles c ON c.id=p.cycle_id
          JOIN zev.engineering_build_evidence b ON b.cycle_id=p.cycle_id AND b.revision=p.revision
          WHERE p.cycle_id=_id AND p.revision=_rev;
        $row$;

        REVOKE ALL ON FUNCTION zev.ci_failure_target_valid(jsonb,text),
          zev.engineering_ci_finish_with_failure(uuid,uuid,text,integer,integer,integer,integer,integer,jsonb) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.engineering_ci_attempts IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.engineering_ci_attempts WHERE failure_target IS NOT NULL)
            THEN RAISE EXCEPTION 'zev_ci_failure_history_requires_forward_recovery'; END IF;
        END $protect$;
        CREATE OR REPLACE FUNCTION zev.engineering_ci_claim() RETURNS jsonb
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
        DROP FUNCTION zev.engineering_ci_finish_with_failure(uuid,uuid,text,integer,integer,integer,integer,integer,jsonb);
        DROP FUNCTION zev.ci_failure_target_valid(jsonb,text);
        ALTER TABLE zev.engineering_ci_attempts DROP CONSTRAINT zev_ci_failure_target_state;
        ALTER TABLE zev.engineering_ci_attempts DROP COLUMN failure_target;
        """);
}
