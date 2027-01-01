using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Bounded preview status transport; no deployment or approval authority.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270101080000_ZevPreviewReleaseStatus")]
public sealed class ZevPreviewReleaseStatus : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.preview_release_latest(
          singleton boolean PRIMARY KEY DEFAULT true CHECK(singleton),
          sequence bigint NOT NULL CHECK(sequence BETWEEN 1 AND 9007199254740991),
          release_id uuid NOT NULL CHECK(release_id<>'00000000-0000-0000-0000-000000000000'),
          plan_sha256 text NOT NULL CHECK(plan_sha256 ~ '^[0-9a-f]{64}$'),
          revision bigint CHECK(revision BETWEEN 0 AND 9007199254740991),
          state text NOT NULL CHECK(state IN ('not_prepared','ready','deployment_in_progress','monitoring','healthy','rollback_required','rollback_in_progress','rolled_back','hold')),
          reported_at timestamptz NOT NULL CHECK(isfinite(reported_at)),
          payload text NOT NULL CHECK(octet_length(payload) BETWEEN 1 AND 8192),
          signature text NOT NULL CHECK(signature ~ '^[A-Za-z0-9+/]{86}==$')
        );
        CREATE TABLE zev.preview_release_events(
          sequence bigint PRIMARY KEY CHECK(sequence BETWEEN 1 AND 9007199254740991),
          payload text NOT NULL CHECK(octet_length(payload) BETWEEN 1 AND 8192),
          signature text NOT NULL CHECK(signature ~ '^[A-Za-z0-9+/]{86}==$')
        );
        ALTER TABLE zev.preview_release_latest ENABLE ROW LEVEL SECURITY;
        ALTER TABLE zev.preview_release_events ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.preview_release_latest,zev.preview_release_events FROM PUBLIC;

        CREATE FUNCTION zev.publish_preview_release_status(_payload text,_signature text) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $publish$
        DECLARE p jsonb; seq bigint; rev bigint; rid uuid; stamp timestamptz;
          prior zev.preview_release_latest%ROWTYPE; tick timestamptz; changed boolean;
        BEGIN
          IF _payload IS NULL OR octet_length(_payload) NOT BETWEEN 1 AND 8192 OR
             _signature IS NULL OR _signature !~ '^[A-Za-z0-9+/]{86}==$' THEN
            RAISE EXCEPTION 'zev_invalid_release_status' USING ERRCODE='22023'; END IF;
          BEGIN
            p:=_payload::jsonb;
            IF jsonb_typeof(p) IS DISTINCT FROM 'object' OR (SELECT count(*) FROM jsonb_object_keys(p))<>20 OR
              NOT(p ?& ARRAY['schema_version','repository','environment','target_id','release_id','source_sha','previous_sha',
                'plan_sha256','revision','state','execution_enabled','auto_rollback','rollback_attempted','approval_expires_at',
                'rollback_until','reported_at','sequence','observation','production_authorized','monitor_enabled']) OR
              p->'schema_version' IS DISTINCT FROM '1'::jsonb OR
              p->>'repository' IS DISTINCT FROM 'MikeCy-com/Lefteria-FC-OS' OR
              p->>'environment' IS DISTINCT FROM 'preview' OR p->>'target_id' IS DISTINCT FROM 'lefteria-os-preview' OR
              p->'production_authorized' IS DISTINCT FROM 'false'::jsonb OR
              coalesce(p->>'plan_sha256','') !~ '^[0-9a-f]{64}$' OR coalesce(p->>'source_sha','') !~ '^[0-9a-f]{40}$' OR
              coalesce(p->>'previous_sha','') !~ '^[0-9a-f]{40}$' OR p->>'source_sha'=p->>'previous_sha' OR
              jsonb_typeof(p->'sequence') IS DISTINCT FROM 'number' OR coalesce(p->>'sequence','') !~ '^[1-9][0-9]{0,15}$' OR
              jsonb_typeof(p->'revision') NOT IN ('number','null') OR
              (p->'revision'<>'null'::jsonb AND coalesce(p->>'revision','') !~ '^(0|[1-9][0-9]{0,15})$') OR
              coalesce(p->>'state','') NOT IN ('not_prepared','ready','deployment_in_progress','monitoring','healthy','rollback_required','rollback_in_progress','rolled_back','hold') OR
              (p->>'state'='not_prepared') IS DISTINCT FROM (p->'revision'='null'::jsonb) OR
              EXISTS(SELECT 1 FROM unnest(ARRAY['execution_enabled','auto_rollback','rollback_attempted','monitor_enabled']) AS k(name)
                WHERE jsonb_typeof(p->k.name) IS DISTINCT FROM 'boolean') OR
              jsonb_typeof(p->'observation') NOT IN ('object','null') THEN
              RAISE EXCEPTION 'zev_invalid_release_status' USING ERRCODE='22023'; END IF;
            seq:=(p->>'sequence')::bigint;rev:=(p->>'revision')::bigint;
            rid:=(p->>'release_id')::uuid;stamp:=(p->>'reported_at')::timestamptz;
            IF seq>9007199254740991 OR rev>9007199254740991 OR rid IS NULL OR rid='00000000-0000-0000-0000-000000000000'
              OR stamp IS NULL OR NOT isfinite(stamp) THEN
              RAISE EXCEPTION 'zev_invalid_release_status' USING ERRCODE='22023'; END IF;
          EXCEPTION WHEN data_exception THEN
            RAISE EXCEPTION 'zev_invalid_release_status' USING ERRCODE='22023';
          END;
          LOCK TABLE zev.preview_release_latest IN SHARE ROW EXCLUSIVE MODE;
          tick:=clock_timestamp();
          IF stamp<tick-interval '2 minutes' OR stamp>tick+interval '30 seconds' THEN
            RAISE EXCEPTION 'zev_stale_release_status' USING ERRCODE='22023'; END IF;
          SELECT * INTO prior FROM zev.preview_release_latest WHERE singleton;
          IF FOUND THEN
            IF seq<=prior.sequence OR stamp<prior.reported_at THEN RETURN false; END IF;
            IF rid=prior.release_id AND (p->>'plan_sha256'<>prior.plan_sha256 OR
              (prior.revision IS NOT NULL AND (rev IS NULL OR rev<prior.revision)) OR
              (rev IS NOT DISTINCT FROM prior.revision AND p->>'state'<>prior.state)) THEN RETURN false; END IF;
            changed:=rid<>prior.release_id OR p->>'state'<>prior.state;
          ELSE changed:=true;
          END IF;
          IF changed THEN
            IF (SELECT count(*) FROM zev.preview_release_events)>=10000 THEN
              RAISE EXCEPTION 'zev_release_history_capacity' USING ERRCODE='55000'; END IF;
            INSERT INTO zev.preview_release_events(sequence,payload,signature) VALUES(seq,_payload,_signature);
          END IF;
          INSERT INTO zev.preview_release_latest(singleton,sequence,release_id,plan_sha256,revision,state,reported_at,payload,signature)
            VALUES(true,seq,rid,p->>'plan_sha256',rev,p->>'state',stamp,_payload,_signature)
          ON CONFLICT(singleton) DO UPDATE SET sequence=excluded.sequence,release_id=excluded.release_id,
            plan_sha256=excluded.plan_sha256,revision=excluded.revision,state=excluded.state,reported_at=excluded.reported_at,
            payload=excluded.payload,signature=excluded.signature;
          RETURN true;
        END $publish$;

        CREATE FUNCTION zev.admin_read_preview_release_status(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE actor uuid; result jsonb;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          SELECT jsonb_build_object('latest',(SELECT jsonb_build_object('payload',l.payload,'signature',l.signature)
            FROM zev.preview_release_latest l WHERE singleton),
            'history',coalesce((SELECT jsonb_agg(jsonb_build_object('payload',e.payload,'signature',e.signature) ORDER BY e.sequence DESC)
              FROM (SELECT * FROM zev.preview_release_events ORDER BY sequence DESC LIMIT 50) e),'[]'::jsonb)) INTO result;
          RETURN result;
        END $read$;
        REVOKE ALL ON FUNCTION zev.publish_preview_release_status(text,text),zev.admin_read_preview_release_status(text) FROM PUBLIC;
        """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.preview_release_latest,zev.preview_release_events IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.preview_release_latest) OR EXISTS(SELECT 1 FROM zev.preview_release_events)
            THEN RAISE EXCEPTION 'zev_release_status_history_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.admin_read_preview_release_status(text);
        DROP FUNCTION zev.publish_preview_release_status(text,text);
        DROP TABLE zev.preview_release_events,zev.preview_release_latest;
        """);
}
