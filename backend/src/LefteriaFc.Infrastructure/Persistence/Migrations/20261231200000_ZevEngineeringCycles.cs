using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Owner-scoped repair queue, durable dispatch receipts and limits.
/// Stores only identifiers, state and a digest; never code or execution authority.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261231200000_ZevEngineeringCycles")]
public sealed class ZevEngineeringCycles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.engineering_cycles(
          id uuid PRIMARY KEY CHECK(id<>'00000000-0000-0000-0000-000000000000'),
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          inspection_id uuid NOT NULL REFERENCES zev.engineering_inspections(id) ON DELETE RESTRICT,
          pull_number integer NOT NULL CHECK(pull_number>0),
          head_sha text NOT NULL CHECK(head_sha ~ '^[0-9a-f]{40}$'),
          check_id text NOT NULL CHECK(check_id ~ '^[1-9][0-9]{0,18}$' AND check_id::numeric<=9223372036854775807),
          location_index integer NOT NULL CHECK(location_index BETWEEN 0 AND 4),
          location jsonb NOT NULL CHECK(jsonb_typeof(location)='object'),
          priority integer NOT NULL CHECK(priority IN (0,1)),
          state text NOT NULL CHECK(state IN ('queued','drafting','awaiting_build','inconclusive','failed','cancelled')),
          revision integer NOT NULL DEFAULT 0 CHECK(revision BETWEEN 0 AND 6),
          attempts integer NOT NULL DEFAULT 0 CHECK(attempts BETWEEN 0 AND 2 AND revision>=attempts),
          created_at timestamptz NOT NULL CHECK(isfinite(created_at)),
          updated_at timestamptz NOT NULL CHECK(isfinite(updated_at) AND updated_at>=created_at),
          lease_until timestamptz,
          bundle_sha256 text CHECK(bundle_sha256 ~ '^[0-9a-f]{64}$'),
          CHECK ((state='drafting' AND attempts>0 AND lease_until IS NOT NULL AND isfinite(lease_until) AND lease_until>updated_at)
             OR (state<>'drafting' AND lease_until IS NULL)),
          CHECK ((state='awaiting_build' AND attempts>0 AND bundle_sha256 IS NOT NULL)
             OR (state<>'awaiting_build' AND bundle_sha256 IS NULL)),
          CHECK ((state='queued' AND attempts<2) OR state='cancelled' OR
                 (state IN ('drafting','awaiting_build','failed','inconclusive') AND attempts>0))
        );
        CREATE UNIQUE INDEX ix_zev_cycle_target ON zev.engineering_cycles
          (actor_id,head_sha,check_id,(location->>'path'),(location->>'start_line'),(location->>'end_line'));
        CREATE INDEX ix_zev_cycle_actor ON zev.engineering_cycles(actor_id,state,priority DESC,created_at,id);
        CREATE TABLE zev.engineering_cycle_attempts(
          dispatch_id uuid PRIMARY KEY CHECK(dispatch_id<>'00000000-0000-0000-0000-000000000000'),
          cycle_id uuid NOT NULL REFERENCES zev.engineering_cycles(id) ON DELETE RESTRICT,
          attempt integer NOT NULL CHECK(attempt BETWEEN 1 AND 2),
          started_at timestamptz NOT NULL CHECK(isfinite(started_at)),
          UNIQUE(cycle_id,attempt)
        );
        CREATE INDEX ix_zev_cycle_attempt_time ON zev.engineering_cycle_attempts(started_at);
        ALTER TABLE zev.engineering_cycles ENABLE ROW LEVEL SECURITY;
        ALTER TABLE zev.engineering_cycle_attempts ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.engineering_cycles,zev.engineering_cycle_attempts FROM PUBLIC;

        CREATE FUNCTION zev.cycle_row(_id uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT to_jsonb(c) FROM (SELECT id,inspection_id,pull_number,head_sha,check_id,location_index,location,
            priority,state,revision,attempts,created_at,updated_at,lease_until,bundle_sha256
            FROM zev.engineering_cycles WHERE id=_id) c;
        $row$;

        CREATE FUNCTION zev.cycle_expire(_tick timestamptz) RETURNS void
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $expire$
          UPDATE zev.engineering_cycles SET state='failed',revision=revision+1,updated_at=greatest(updated_at,_tick),lease_until=NULL
            WHERE state='drafting' AND lease_until<=_tick;
        $expire$;

        CREATE FUNCTION zev.admin_read_cycles(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE actor uuid; result jsonb;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          PERFORM zev.cycle_expire(clock_timestamp());
          SELECT coalesce(jsonb_agg(zev.cycle_row(id) ORDER BY CASE state WHEN 'drafting' THEN 0 WHEN 'queued' THEN 1 ELSE 2 END,
              priority DESC,created_at,id),'[]'::jsonb) INTO result FROM zev.engineering_cycles WHERE actor_id=actor;
          RETURN result;
        END $read$;

        CREATE FUNCTION zev.admin_enqueue_cycle(_digest text,_id uuid,_inspection uuid,_pull integer,_check text,_index integer,_priority integer) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $enqueue$
        DECLARE actor uuid; prior zev.engineering_cycles%ROWTYPE; observation jsonb; p jsonb; f jsonb; loc jsonb;
          head text; path text; first_line integer; last_line integer; tick timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL OR _id='00000000-0000-0000-0000-000000000000' OR _inspection IS NULL OR
             _pull IS NULL OR _pull<=0 OR _check IS NULL OR _check !~ '^[1-9][0-9]{0,18}$' OR _index IS NULL OR
             _index NOT BETWEEN 0 AND 4 OR _priority IS NULL OR _priority NOT IN (0,1)
            THEN RAISE EXCEPTION 'zev_invalid_cycle' USING ERRCODE='22023'; END IF;
          IF _check::numeric>9223372036854775807 THEN RAISE EXCEPTION 'zev_invalid_cycle' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          SELECT * INTO prior FROM zev.engineering_cycles WHERE id=_id;
          IF FOUND THEN
            IF prior.actor_id<>actor OR prior.inspection_id<>_inspection OR prior.pull_number<>_pull OR
               prior.check_id<>_check OR prior.location_index<>_index OR prior.priority<>_priority
              THEN RAISE EXCEPTION 'zev_cycle_id_conflict' USING ERRCODE='23505'; END IF;
            RETURN zev.cycle_row(prior.id);
          END IF;
          SELECT pulls INTO observation FROM (SELECT id,state,pulls FROM zev.engineering_inspections
              WHERE actor_id=actor ORDER BY requested_at DESC,id LIMIT 20) i WHERE id=_inspection AND state='completed';
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_cycle_evidence_unavailable' USING ERRCODE='22023'; END IF;
          SELECT value INTO p FROM jsonb_array_elements(observation) WHERE value->>'number'=_pull::text;
          SELECT value INTO f FROM jsonb_array_elements(CASE WHEN jsonb_typeof(p#>'{checks,failure_details}')='array'
              THEN p#>'{checks,failure_details}' ELSE '[]'::jsonb END)
            WHERE value->>'check_id'=_check AND value->>'conclusion'='failure';
          loc:=f->'locations'->_index;head:=p->>'head_sha';path:=loc->>'path';
          IF loc IS NULL OR jsonb_typeof(loc) IS DISTINCT FROM 'object' OR loc->>'level' IS DISTINCT FROM 'failure' OR
             head IS NULL OR head !~ '^[0-9a-f]{40}$' OR path IS NULL OR
             path !~ '^(backend/(src|tests)/|frontend/(src|tests)/)[A-Za-z0-9._/-]{1,200}$' OR length(path)>200 OR
             path ~ '(^|/)[.]|//|/$' OR path !~* '[.](cs|ts|tsx|svelte)$' OR
             path ~* '(auth|identity|security|secret|credential|password|token|apikey|privatekey|keystore|certificate|payment|billing|migration|config|generated|schema|zev)'
            THEN RAISE EXCEPTION 'zev_cycle_evidence_unavailable' USING ERRCODE='22023'; END IF;
          first_line:=(loc->>'start_line')::integer;last_line:=(loc->>'end_line')::integer;
          IF first_line IS NULL OR last_line IS NULL OR first_line<1 OR last_line<first_line OR last_line::bigint-first_line>=5
            THEN RAISE EXCEPTION 'zev_cycle_evidence_unavailable' USING ERRCODE='22023'; END IF;
          IF EXISTS(SELECT 1 FROM zev.engineering_cycles WHERE actor_id=actor AND head_sha=head AND check_id=_check AND
              location->>'path'=path AND location->>'start_line'=first_line::text AND location->>'end_line'=last_line::text)
            THEN RAISE EXCEPTION 'zev_cycle_target_exists' USING ERRCODE='23505'; END IF;
          IF (SELECT count(*) FROM zev.engineering_cycles)>=500 OR
             (SELECT count(*) FROM zev.engineering_cycles WHERE actor_id=actor)>=50
            THEN RAISE EXCEPTION 'zev_cycle_capacity' USING ERRCODE='55000'; END IF;
          tick:=clock_timestamp();
          INSERT INTO zev.engineering_cycles(id,actor_id,inspection_id,pull_number,head_sha,check_id,location_index,
             location,priority,state,created_at,updated_at)
            VALUES(_id,actor,_inspection,_pull,head,_check,_index,loc,_priority,'queued',tick,tick);
          RETURN zev.cycle_row(_id);
        END $enqueue$;

        CREATE FUNCTION zev.admin_claim_cycle(_digest text,_dispatch uuid,_expected uuid,_revision integer) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $claim$
        DECLARE actor uuid; prior zev.engineering_cycles%ROWTYPE; tick timestamptz; budget_start timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _dispatch IS NULL OR _dispatch='00000000-0000-0000-0000-000000000000' OR _expected IS NULL OR
             _revision IS NULL OR _revision NOT BETWEEN 0 AND 3
            THEN RAISE EXCEPTION 'zev_invalid_dispatch' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.cycle_expire(tick);
          SELECT c.* INTO prior FROM zev.engineering_cycles c JOIN zev.engineering_cycle_attempts a ON a.cycle_id=c.id
            WHERE a.dispatch_id=_dispatch;
          IF FOUND THEN
            IF prior.actor_id<>actor OR prior.id<>_expected THEN RAISE EXCEPTION 'zev_dispatch_conflict' USING ERRCODE='23505'; END IF;
            RETURN jsonb_build_object('claimed',false,'cycle',zev.cycle_row(prior.id));
          END IF;
          SELECT * INTO prior FROM zev.engineering_cycles WHERE actor_id=actor AND state='queued'
            ORDER BY priority DESC,created_at,id LIMIT 1;
          IF NOT FOUND OR prior.id<>_expected OR prior.revision<>_revision
            THEN RAISE EXCEPTION 'zev_cycle_revision_conflict' USING ERRCODE='40001'; END IF;
          budget_start:=date_trunc('day',tick,'UTC');
          IF EXISTS(SELECT 1 FROM zev.engineering_cycles WHERE state='drafting') OR
             (SELECT count(*) FROM zev.engineering_cycle_attempts WHERE started_at>=budget_start)>=4 OR
             (SELECT count(*) FROM zev.engineering_cycle_attempts a JOIN zev.engineering_cycles c ON c.id=a.cycle_id
                WHERE a.started_at>=budget_start AND c.actor_id=actor)>=2
            THEN RAISE EXCEPTION 'zev_dispatch_capacity' USING ERRCODE='55000'; END IF;
          INSERT INTO zev.engineering_cycle_attempts(dispatch_id,cycle_id,attempt,started_at)
            VALUES(_dispatch,prior.id,prior.attempts+1,tick);
          UPDATE zev.engineering_cycles SET state='drafting',revision=revision+1,attempts=attempts+1,
            updated_at=greatest(updated_at,tick),lease_until=greatest(updated_at,tick)+interval '90 seconds' WHERE id=prior.id;
          RETURN jsonb_build_object('claimed',true,'cycle',zev.cycle_row(prior.id));
        END $claim$;

        CREATE FUNCTION zev.admin_finish_cycle(_digest text,_id uuid,_revision integer,_dispatch uuid,_state text,_hash text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE actor uuid; prior zev.engineering_cycles%ROWTYPE; tick timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _state IS NULL OR _state NOT IN ('awaiting_build','inconclusive','failed') OR
            (_state='awaiting_build' AND (_hash IS NULL OR _hash !~ '^[0-9a-f]{64}$')) OR
            (_state<>'awaiting_build' AND _hash IS NOT NULL)
            THEN RAISE EXCEPTION 'zev_invalid_cycle_result' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.cycle_expire(tick);
          SELECT * INTO prior FROM zev.engineering_cycles WHERE id=_id AND actor_id=actor;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF prior.state<>'drafting' OR prior.revision IS DISTINCT FROM _revision THEN RETURN zev.cycle_row(_id); END IF;
          IF NOT EXISTS(SELECT 1 FROM zev.engineering_cycle_attempts WHERE dispatch_id=_dispatch AND cycle_id=_id AND attempt=prior.attempts)
            THEN RAISE EXCEPTION 'zev_dispatch_conflict' USING ERRCODE='23505'; END IF;
          UPDATE zev.engineering_cycles SET state=_state,revision=revision+1,lease_until=NULL,
            bundle_sha256=_hash,updated_at=greatest(updated_at,tick) WHERE id=_id;
          RETURN zev.cycle_row(_id);
        END $finish$;

        CREATE FUNCTION zev.admin_control_cycle(_digest text,_id uuid,_revision integer,_action text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $control$
        DECLARE actor uuid; prior zev.engineering_cycles%ROWTYPE; tick timestamptz; next_state text;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL OR _revision IS NULL OR _revision<0 OR _action IS NULL OR _action NOT IN ('cancel','retry')
            THEN RAISE EXCEPTION 'zev_invalid_cycle_control' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          tick:=clock_timestamp();PERFORM zev.cycle_expire(tick);
          SELECT * INTO prior FROM zev.engineering_cycles WHERE id=_id AND actor_id=actor;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF prior.revision<>_revision THEN RAISE EXCEPTION 'zev_cycle_revision_conflict' USING ERRCODE='40001'; END IF;
          IF _action='cancel' AND prior.state IN ('queued','drafting','awaiting_build') THEN next_state:='cancelled';
          ELSIF _action='retry' AND prior.state IN ('failed','inconclusive','awaiting_build') AND prior.attempts<2 THEN next_state:='queued';
          ELSE RAISE EXCEPTION 'zev_cycle_state_conflict' USING ERRCODE='55000'; END IF;
          UPDATE zev.engineering_cycles SET state=next_state,revision=revision+1,lease_until=NULL,bundle_sha256=NULL,
            updated_at=greatest(updated_at,tick) WHERE id=_id;
          RETURN zev.cycle_row(_id);
        END $control$;

        REVOKE ALL ON FUNCTION zev.cycle_row(uuid),zev.cycle_expire(timestamptz),zev.admin_read_cycles(text),
          zev.admin_enqueue_cycle(text,uuid,uuid,integer,text,integer,integer),zev.admin_claim_cycle(text,uuid,uuid,integer),
          zev.admin_finish_cycle(text,uuid,integer,uuid,text,text),zev.admin_control_cycle(text,uuid,integer,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.engineering_cycles,zev.engineering_cycle_attempts IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.engineering_cycles) THEN RAISE EXCEPTION 'zev_cycle_history_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.admin_control_cycle(text,uuid,integer,text);
        DROP FUNCTION zev.admin_finish_cycle(text,uuid,integer,uuid,text,text);
        DROP FUNCTION zev.admin_claim_cycle(text,uuid,uuid,integer);
        DROP FUNCTION zev.admin_enqueue_cycle(text,uuid,uuid,integer,text,integer,integer);
        DROP FUNCTION zev.admin_read_cycles(text);
        DROP FUNCTION zev.cycle_expire(timestamptz);
        DROP FUNCTION zev.cycle_row(uuid);
        DROP TABLE zev.engineering_cycle_attempts,zev.engineering_cycles;
        """);
}
