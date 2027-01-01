using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Append-only history of independently signed ordinary-repair inspections.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270101120000_ZevCycleHistory")]
public sealed class ZevCycleHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.cycle_history_reports(
          report_id uuid PRIMARY KEY CHECK(report_id<>'00000000-0000-0000-0000-000000000000'),
          cycle_id uuid NOT NULL REFERENCES zev.engineering_cycles(id) ON DELETE RESTRICT,
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          revision integer NOT NULL CHECK(revision IN (2,5)),
          checked_at timestamptz NOT NULL CHECK(isfinite(checked_at)),
          payload_sha256 text NOT NULL UNIQUE CHECK(payload_sha256 ~ '^[0-9a-f]{64}$'),
          payload text NOT NULL CHECK(octet_length(payload) BETWEEN 1 AND 8192),
          signature text NOT NULL CHECK(signature ~ '^[A-Za-z0-9+/]{86}==$'),
          UNIQUE(cycle_id,revision,checked_at)
        );
        CREATE INDEX ix_zev_cycle_history_actor ON zev.cycle_history_reports(actor_id,checked_at DESC,report_id);
        ALTER TABLE zev.cycle_history_reports ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.cycle_history_reports FROM PUBLIC;

        CREATE FUNCTION zev.publish_cycle_history(_payload text,_signature text) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $publish$
        DECLARE p jsonb; dossier jsonb; rid uuid; cid uuid; rev integer; stamp timestamptz; tick timestamptz;
          owner_id uuid; digest text;
        BEGIN
          IF _payload IS NULL OR octet_length(_payload) NOT BETWEEN 1 AND 8192 OR
             _signature IS NULL OR _signature !~ '^[A-Za-z0-9+/]{86}==$' THEN
            RAISE EXCEPTION 'zev_invalid_cycle_history' USING ERRCODE='22023'; END IF;
          BEGIN
            p:=_payload::jsonb;
            IF jsonb_typeof(p) IS DISTINCT FROM 'object' OR (SELECT count(*) FROM jsonb_object_keys(p))<>23 OR
              NOT(p ?& ARRAY['schema_version','repository','environment','report_id','cycle_id','revision',
                'source_pull_number','draft_pull_number','source_head_sha','draft_head_sha','attestation_sha256',
                'candidate_sha','release_id','plan_sha256','state','reason','stages','checked_at','journal_revision',
                'observation_sha256','observed_at','deployment_authorized','production_authorized']) OR
              p->'schema_version' IS DISTINCT FROM '1'::jsonb OR
              p->>'repository' IS DISTINCT FROM 'MikeCy-com/Lefteria-FC-OS' OR
              p->>'environment' IS DISTINCT FROM 'preview' OR
              p->'deployment_authorized' IS DISTINCT FROM 'false'::jsonb OR
              p->'production_authorized' IS DISTINCT FROM 'false'::jsonb OR
              p->'revision' NOT IN ('2'::jsonb,'5'::jsonb) OR
              coalesce(p->>'state','') NOT IN ('blocked','waiting_runtime','verified_preview','recovered_previous') OR
              jsonb_typeof(p->'stages') IS DISTINCT FROM 'array' OR jsonb_array_length(p->'stages')>6 THEN
              RAISE EXCEPTION 'zev_invalid_cycle_history' USING ERRCODE='22023'; END IF;
            rid:=(p->>'report_id')::uuid;cid:=(p->>'cycle_id')::uuid;rev:=(p->>'revision')::integer;
            stamp:=(p->>'checked_at')::timestamptz;
            IF rid IS NULL OR rid='00000000-0000-0000-0000-000000000000' OR cid IS NULL OR
              cid='00000000-0000-0000-0000-000000000000' OR stamp IS NULL OR NOT isfinite(stamp) THEN
              RAISE EXCEPTION 'zev_invalid_cycle_history' USING ERRCODE='22023'; END IF;
          EXCEPTION WHEN data_exception THEN
            RAISE EXCEPTION 'zev_invalid_cycle_history' USING ERRCODE='22023';
          END;
          dossier:=zev.cycle_lineage_packet(cid,rev);
          IF dossier IS NULL OR EXISTS(
            SELECT 1 FROM unnest(ARRAY['source_pull_number','draft_pull_number','source_head_sha',
              'draft_head_sha','attestation_sha256']) AS k(name)
            WHERE p->k.name IS DISTINCT FROM dossier->k.name)
            THEN RAISE EXCEPTION 'zev_cycle_lineage_changed' USING ERRCODE='55000'; END IF;
          SELECT c.actor_id INTO owner_id FROM zev.engineering_cycles c
            WHERE c.id=cid AND c.revision=rev AND c.state='awaiting_build' FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_cycle_lineage_changed' USING ERRCODE='55000'; END IF;
          LOCK TABLE zev.cycle_history_reports IN SHARE ROW EXCLUSIVE MODE;
          tick:=clock_timestamp();
          IF stamp<tick-interval '2 minutes' OR stamp>tick+interval '30 seconds' THEN
            RAISE EXCEPTION 'zev_stale_cycle_history' USING ERRCODE='22023'; END IF;
          digest:=encode(sha256(convert_to(_payload,'UTF8')),'hex');
          IF EXISTS(SELECT 1 FROM zev.cycle_history_reports h WHERE h.report_id=rid OR h.payload_sha256=digest OR
            (h.cycle_id=cid AND h.revision=rev AND h.checked_at>=stamp)) THEN RETURN false; END IF;
          IF (SELECT count(*) FROM zev.cycle_history_reports)>=10000 OR
            (SELECT count(*) FROM zev.cycle_history_reports h WHERE h.cycle_id=cid AND h.checked_at>=tick-interval '1 hour')>=12 THEN
            RAISE EXCEPTION 'zev_cycle_history_capacity' USING ERRCODE='55000'; END IF;
          INSERT INTO zev.cycle_history_reports(report_id,cycle_id,actor_id,revision,checked_at,payload_sha256,payload,signature)
            VALUES(rid,cid,owner_id,rev,stamp,digest,_payload,_signature);
          RETURN true;
        END $publish$;

        CREATE FUNCTION zev.admin_read_cycle_history(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE actor uuid;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          RETURN coalesce((SELECT jsonb_agg(jsonb_build_object('report_id',h.report_id,'cycle_id',h.cycle_id,
            'revision',h.revision,'checked_at',h.checked_at,'payload_sha256',h.payload_sha256,'payload',h.payload,
            'signature',h.signature) ORDER BY h.checked_at DESC,h.report_id DESC)
            FROM (SELECT * FROM zev.cycle_history_reports WHERE actor_id=actor
              ORDER BY checked_at DESC,report_id DESC LIMIT 50) h),'[]'::jsonb);
        END $read$;
        REVOKE ALL ON FUNCTION zev.publish_cycle_history(text,text),zev.admin_read_cycle_history(text) FROM PUBLIC;
        """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.cycle_history_reports IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.cycle_history_reports) THEN
            RAISE EXCEPTION 'zev_cycle_history_requires_forward_recovery';
          END IF;
        END $protect$;
        DROP FUNCTION zev.admin_read_cycle_history(text);
        DROP FUNCTION zev.publish_cycle_history(text,text);
        DROP TABLE zev.cycle_history_reports;
        """);
}
