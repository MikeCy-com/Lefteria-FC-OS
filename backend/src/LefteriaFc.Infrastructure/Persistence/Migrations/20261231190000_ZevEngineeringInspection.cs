using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Read-only repository observation receipts. No code, credentials,
/// workflow logs, arbitrary repository selection or repository-write authority.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261231190000_ZevEngineeringInspection")]
public sealed class ZevEngineeringInspection : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.engineering_control(singleton boolean PRIMARY KEY CHECK(singleton));
        INSERT INTO zev.engineering_control VALUES(true);
        CREATE TABLE zev.engineering_inspections(
          id uuid PRIMARY KEY CHECK(id<>'00000000-0000-0000-0000-000000000000'),
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          state text NOT NULL CHECK(state IN ('reserved','completed','failed')),
          requested_at timestamptz NOT NULL CHECK(isfinite(requested_at)),
          finished_at timestamptz,
          main_sha text CHECK(main_sha ~ '^[0-9a-f]{40}$'),
          pulls jsonb NOT NULL DEFAULT '[]'::jsonb CHECK(jsonb_typeof(pulls)='array' AND jsonb_array_length(pulls)<=5),
          CHECK ((state='reserved' AND finished_at IS NULL AND main_sha IS NULL AND pulls='[]'::jsonb)
            OR (state='failed' AND finished_at IS NOT NULL AND isfinite(finished_at)
                AND finished_at>=requested_at AND main_sha IS NULL AND pulls='[]'::jsonb)
            OR (state='completed' AND finished_at IS NOT NULL AND isfinite(finished_at)
                AND finished_at>=requested_at AND main_sha IS NOT NULL))
        );
        CREATE INDEX ix_zev_engineering_budget ON zev.engineering_inspections(requested_at,actor_id);
        CREATE INDEX ix_zev_engineering_actor_recent ON zev.engineering_inspections(actor_id,requested_at DESC,id);
        ALTER TABLE zev.engineering_control ENABLE ROW LEVEL SECURITY;
        ALTER TABLE zev.engineering_inspections ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.engineering_control,zev.engineering_inspections FROM PUBLIC;

        CREATE FUNCTION zev.engineering_row(_id uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT to_jsonb(i) FROM (SELECT id,state,requested_at,finished_at,main_sha,pulls
            FROM zev.engineering_inspections WHERE id=_id) i;
        $row$;

        CREATE FUNCTION zev.admin_read_engineering(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE actor uuid; result jsonb;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          SELECT jsonb_build_object('total',(SELECT count(*) FROM zev.engineering_inspections WHERE actor_id=actor),
            'inspections',coalesce((SELECT jsonb_agg(zev.engineering_row(id) ORDER BY requested_at DESC,id)
              FROM (SELECT id,requested_at FROM zev.engineering_inspections WHERE actor_id=actor
                    ORDER BY requested_at DESC,id LIMIT 20) rows),'[]'::jsonb)) INTO result;
          RETURN result;
        END $read$;

        CREATE FUNCTION zev.admin_reserve_engineering(_digest text,_id uuid) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $reserve$
        DECLARE actor uuid; prior zev.engineering_inspections%ROWTYPE; tick timestamptz; budget_start timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL OR _id='00000000-0000-0000-0000-000000000000'
            THEN RAISE EXCEPTION 'zev_invalid_engineering_id' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.engineering_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_engineering_control_missing'; END IF;
          SELECT * INTO prior FROM zev.engineering_inspections WHERE id=_id;
          IF FOUND THEN
            IF prior.actor_id<>actor THEN RAISE EXCEPTION 'zev_engineering_id_conflict' USING ERRCODE='23505'; END IF;
            RETURN jsonb_build_object('claimed',false,'inspection',zev.engineering_row(_id));
          END IF;
          tick:=clock_timestamp();budget_start:=date_trunc('day',tick,'UTC');
          IF (SELECT count(*) FROM zev.engineering_inspections)>=1000 OR
             (SELECT count(*) FROM zev.engineering_inspections WHERE requested_at>=budget_start)>=12 OR
             (SELECT count(*) FROM zev.engineering_inspections WHERE requested_at>=budget_start AND actor_id=actor)>=4
            THEN RAISE EXCEPTION 'zev_engineering_capacity' USING ERRCODE='55000'; END IF;
          INSERT INTO zev.engineering_inspections(id,actor_id,state,requested_at)
            VALUES(_id,actor,'reserved',tick);
          RETURN jsonb_build_object('claimed',true,'inspection',zev.engineering_row(_id));
        END $reserve$;

        CREATE FUNCTION zev.admin_finish_engineering(_digest text,_id uuid,_main text,_pulls jsonb) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE actor uuid; prior zev.engineering_inspections%ROWTYPE; item jsonb; checks jsonb;
          seen bigint[]:=ARRAY[]::bigint[]; n bigint; fields text[]; key text; value_num bigint;
          observed bigint; total bigint; classified bigint; previous_created timestamptz; created timestamptz; updated timestamptz;
          details jsonb; detail jsonb; locations jsonb; location jsonb; check_ids text[]; check_id text; source_path text;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL OR (_main IS NULL AND _pulls IS NOT NULL) OR (_main IS NOT NULL AND
            (_main !~ '^[0-9a-f]{40}$' OR jsonb_typeof(_pulls) IS DISTINCT FROM 'array'
             OR jsonb_array_length(_pulls)>5 OR octet_length(_pulls::text)>24000))
            THEN RAISE EXCEPTION 'zev_invalid_engineering_result' USING ERRCODE='22023'; END IF;
          IF _pulls IS NOT NULL THEN
            FOR item IN SELECT value FROM jsonb_array_elements(_pulls) LOOP
              IF jsonb_typeof(item) IS DISTINCT FROM 'object' OR NOT (item ?& ARRAY['number','title','head_sha','draft','created_at','updated_at','checks'])
                OR (SELECT count(*) FROM jsonb_object_keys(item))<>7 OR jsonb_typeof(item->'number') IS DISTINCT FROM 'number'
                OR item->>'number' !~ '^[1-9][0-9]{0,9}$'
                OR jsonb_typeof(item->'title') IS DISTINCT FROM 'string' OR length(item->>'title') NOT BETWEEN 1 AND 256
                OR item->>'title'<>btrim(item->>'title') OR item->>'title' ~ '[[:cntrl:]]'
                OR jsonb_typeof(item->'head_sha') IS DISTINCT FROM 'string' OR item->>'head_sha' !~ '^[0-9a-f]{40}$'
                OR jsonb_typeof(item->'draft') IS DISTINCT FROM 'boolean'
                OR jsonb_typeof(item->'created_at') IS DISTINCT FROM 'string' OR length(item->>'created_at')>40
                OR jsonb_typeof(item->'updated_at') IS DISTINCT FROM 'string' OR length(item->>'updated_at')>40
                THEN RAISE EXCEPTION 'zev_invalid_engineering_pull' USING ERRCODE='22023'; END IF;
              n:=(item->>'number')::bigint;
              IF n>2147483647 OR n=ANY(seen) THEN RAISE EXCEPTION 'zev_invalid_engineering_pull' USING ERRCODE='22023'; END IF;
              seen:=array_append(seen,n);
              created:=(item->>'created_at')::timestamptz;updated:=(item->>'updated_at')::timestamptz;
              IF NOT isfinite(created) OR NOT isfinite(updated) OR updated<created OR
                (previous_created IS NOT NULL AND created<previous_created)
                THEN RAISE EXCEPTION 'zev_invalid_engineering_time' USING ERRCODE='22023'; END IF;
              previous_created:=created;
              checks:=item->'checks';
              IF checks<>'null'::jsonb THEN
                fields:=ARRAY['total','observed','success','failure','pending','other'];
                IF jsonb_typeof(checks) IS DISTINCT FROM 'object' OR NOT (checks ?& fields)
                  OR (SELECT count(*) FROM jsonb_object_keys(checks))<>6+(CASE WHEN checks ? 'failure_details' THEN 1 ELSE 0 END)
                  THEN RAISE EXCEPTION 'zev_invalid_engineering_checks' USING ERRCODE='22023'; END IF;
                FOREACH key IN ARRAY fields LOOP
                  IF jsonb_typeof(checks->key) IS DISTINCT FROM 'number' OR checks->>key !~ '^(0|[1-9][0-9]{0,9})$'
                    THEN RAISE EXCEPTION 'zev_invalid_engineering_checks' USING ERRCODE='22023'; END IF;
                  value_num:=(checks->>key)::bigint;
                  IF value_num>2147483647 THEN RAISE EXCEPTION 'zev_invalid_engineering_checks' USING ERRCODE='22023'; END IF;
                END LOOP;
                total:=(checks->>'total')::bigint;observed:=(checks->>'observed')::bigint;
                classified:=(checks->>'success')::bigint+(checks->>'failure')::bigint+
                  (checks->>'pending')::bigint+(checks->>'other')::bigint;
                IF observed<>least(total,20) OR classified<>observed
                  THEN RAISE EXCEPTION 'zev_invalid_engineering_checks' USING ERRCODE='22023'; END IF;
                details:=checks->'failure_details';
                IF details IS NOT NULL AND details<>'null'::jsonb THEN
                  IF jsonb_typeof(details) IS DISTINCT FROM 'array' OR
                     jsonb_array_length(details)<>least((checks->>'failure')::bigint,5)
                    THEN RAISE EXCEPTION 'zev_invalid_engineering_failures' USING ERRCODE='22023'; END IF;
                  check_ids:=ARRAY[]::text[];
                  FOR detail IN SELECT value FROM jsonb_array_elements(details) LOOP
                    IF jsonb_typeof(detail) IS DISTINCT FROM 'object' OR NOT(detail ?& ARRAY['check_id','name','conclusion','locations'])
                       OR (SELECT count(*) FROM jsonb_object_keys(detail))<>4
                       OR jsonb_typeof(detail->'check_id') IS DISTINCT FROM 'string' OR detail->>'check_id' !~ '^[1-9][0-9]{0,18}$'
                       OR jsonb_typeof(detail->'conclusion') IS DISTINCT FROM 'string' OR
                          detail->>'conclusion' NOT IN ('failure','timed_out','action_required','startup_failure')
                       OR jsonb_typeof(detail->'name') NOT IN ('null','string')
                       OR (jsonb_typeof(detail->'name')='string' AND
                         (length(detail->>'name') NOT BETWEEN 1 AND 120 OR detail->>'name'<>btrim(detail->>'name') OR detail->>'name' ~ '[[:cntrl:]]'))
                      THEN RAISE EXCEPTION 'zev_invalid_engineering_failures' USING ERRCODE='22023'; END IF;
                    check_id:=detail->>'check_id';
                    IF check_id::numeric>9223372036854775807 OR check_id=ANY(check_ids)
                      THEN RAISE EXCEPTION 'zev_invalid_engineering_failures' USING ERRCODE='22023'; END IF;
                    check_ids:=array_append(check_ids,check_id);
                    locations:=detail->'locations';
                    IF locations<>'null'::jsonb THEN
                      IF jsonb_typeof(locations) IS DISTINCT FROM 'array' OR jsonb_array_length(locations)>5
                         OR (SELECT count(DISTINCT value) FROM jsonb_array_elements(locations))<>jsonb_array_length(locations)
                        THEN RAISE EXCEPTION 'zev_invalid_engineering_locations' USING ERRCODE='22023'; END IF;
                      FOR location IN SELECT value FROM jsonb_array_elements(locations) LOOP
                        IF jsonb_typeof(location) IS DISTINCT FROM 'object' OR NOT(location ?& ARRAY['path','start_line','end_line','level'])
                           OR (SELECT count(*) FROM jsonb_object_keys(location))<>4
                           OR jsonb_typeof(location->'path') IS DISTINCT FROM 'string'
                           OR jsonb_typeof(location->'level') IS DISTINCT FROM 'string' OR location->>'level' NOT IN ('failure','warning','notice')
                           OR jsonb_typeof(location->'start_line') IS DISTINCT FROM 'number' OR location->>'start_line' !~ '^[1-9][0-9]{0,9}$'
                           OR jsonb_typeof(location->'end_line') IS DISTINCT FROM 'number' OR location->>'end_line' !~ '^[1-9][0-9]{0,9}$'
                          THEN RAISE EXCEPTION 'zev_invalid_engineering_locations' USING ERRCODE='22023'; END IF;
                        source_path:=location->>'path';
                        IF source_path !~ '^[A-Za-z0-9._/-]{1,200}$' OR source_path ~ '(^/|/$|//|(^|/)([.]|[.][.])(/|$))'
                           OR (location->>'start_line')::bigint>2147483647 OR (location->>'end_line')::bigint>2147483647
                           OR (location->>'end_line')::bigint<(location->>'start_line')::bigint
                          THEN RAISE EXCEPTION 'zev_invalid_engineering_locations' USING ERRCODE='22023'; END IF;
                      END LOOP;
                    END IF;
                  END LOOP;
                END IF;
              END IF;
            END LOOP;
          END IF;
          SELECT * INTO prior FROM zev.engineering_inspections WHERE id=_id AND actor_id=actor FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF prior.state='reserved' THEN
            UPDATE zev.engineering_inspections SET state=CASE WHEN _main IS NULL THEN 'failed' ELSE 'completed' END,
              finished_at=greatest(clock_timestamp(),requested_at),main_sha=_main,pulls=coalesce(_pulls,'[]'::jsonb)
              WHERE id=_id;
          END IF;
          RETURN zev.engineering_row(_id);
        END $finish$;

        REVOKE ALL ON FUNCTION zev.engineering_row(uuid),zev.admin_read_engineering(text),
          zev.admin_reserve_engineering(text,uuid),zev.admin_finish_engineering(text,uuid,text,jsonb) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.engineering_control,zev.engineering_inspections IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.engineering_inspections)
            THEN RAISE EXCEPTION 'zev_engineering_history_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.admin_finish_engineering(text,uuid,text,jsonb);
        DROP FUNCTION zev.admin_reserve_engineering(text,uuid);
        DROP FUNCTION zev.admin_read_engineering(text);
        DROP FUNCTION zev.engineering_row(uuid);
        DROP TABLE zev.engineering_inspections,zev.engineering_control;
        """);
}
