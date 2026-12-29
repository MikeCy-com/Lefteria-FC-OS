using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228213000_FootVersScanAnchors")]
public sealed partial class FootVersScanAnchors : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Storage);
        builder.Sql(Intake);
        builder.Sql(Registration);
    }

    private const string Storage = """
      ALTER TABLE footvers.world_scan_pilot ADD COLUMN location_enabled boolean NOT NULL DEFAULT false;
      -- Same lifetime, RLS and revocation as the private reconstruction. No trajectory
      -- table, exposure times, automatic backfill or new data returned to the worker.
      ALTER TABLE footvers.world_reconstructions
        ADD COLUMN anchors float8[],
        ADD COLUMN anchor_receipt bytea,
        ADD COLUMN tile smallint CHECK(tile BETWEEN 0 AND 783),
        ADD COLUMN registration float8[],
        ADD COLUMN covered_tiles smallint[],
        ADD CONSTRAINT world_tile_shape CHECK((registration IS NULL)=(covered_tiles IS NULL)
          AND (covered_tiles IS NULL OR cardinality(covered_tiles) BETWEEN 1 AND 784)),
        ADD CONSTRAINT world_anchor_shape CHECK(
          (anchors IS NULL)=(anchor_receipt IS NULL) AND (anchors IS NULL)=(tile IS NULL)
          AND (anchors IS NULL OR (cardinality(anchors)=9 AND octet_length(anchor_receipt)=32))
          AND (registration IS NULL OR (state='ready' AND anchors IS NOT NULL AND cardinality(registration)=12)));
      -- Overlap queries use the cells of actual measured surfaces, not the
      -- cell the photographer happened to stand in.
      CREATE INDEX world_registered_tiles ON footvers.world_reconstructions USING gin(covered_tiles)
        WHERE covered_tiles IS NOT NULL;

      -- Keep the exact existing permission, quota, replay, lease and withdrawal
      -- decisions in private helpers. Restore their definitions in Down.
      DO $copy$
      DECLARE intake text:=pg_get_functiondef(
        'club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean)'::regprocedure);
        finish text:=pg_get_functiondef('footvers_worker.finish(text,uuid,text,jsonb)'::regprocedure);
      BEGIN
        IF strpos(intake,'CREATE OR REPLACE FUNCTION club.footvers_world_scans(')<>1
          OR strpos(intake,'footvers.world_scan_intake(')=0 OR strpos(intake,'INSERT INTO footvers.world_reconstructions')=0
          OR strpos(finish,'CREATE OR REPLACE FUNCTION footvers_worker.finish(')<>1
          OR strpos(finish,'footvers.reconstruction_eligible(')=0
          THEN RAISE EXCEPTION 'Unexpected reconstruction schema'; END IF;
        EXECUTE replace(intake,'CREATE OR REPLACE FUNCTION club.footvers_world_scans(',
          'CREATE FUNCTION footvers.unlocated_intake(');
        EXECUTE replace(finish,'CREATE OR REPLACE FUNCTION footvers_worker.finish(',
          'CREATE FUNCTION footvers.finish_relative(');
      END $copy$;
      REVOKE ALL ON FUNCTION footvers.unlocated_intake(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean),
        footvers.finish_relative(text,uuid,text,jsonb) FROM PUBLIC;
      """;

    private const string Intake = """
      CREATE FUNCTION club.footvers_world_scans(_sid uuid,_generation bigint,_id uuid,_phone text,_expires timestamptz,
        _club text,_kind text,_site text,_request uuid,_consent boolean,_frames bytea[],_reconstruct boolean,
        _fixes float8[]) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $located$
      DECLARE snapshot jsonb; enabled_here boolean; existing boolean; items jsonb; tick float8;
        receipt bytea; observations float8[]; east float8; north float8;
      BEGIN
        IF _fixes IS NOT NULL AND (_kind IS DISTINCT FROM 'submit' OR _reconstruct IS NOT TRUE)
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        IF _kind='submit' THEN
          PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,'fan',_expires);
          SELECT enabled AND reconstruction_enabled AND location_enabled INTO enabled_here
            FROM footvers.world_scan_pilot WHERE site=_site FOR UPDATE;
          existing:=EXISTS(SELECT 1 FROM footvers.world_scans WHERE id=_request AND owner_id=_id AND expires_at>clock_timestamp());
          IF _fixes IS NOT NULL THEN
            IF enabled_here IS NOT TRUE THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
            IF array_ndims(_fixes) IS DISTINCT FROM 1 OR array_lower(_fixes,1) IS DISTINCT FROM 1 OR
              cardinality(_fixes)<>15 OR array_position(_fixes,NULL) IS NOT NULL
              THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
            tick:=extract(epoch FROM clock_timestamp())*1000;
            FOR i IN 0..2 LOOP
              -- One bounded observation per original frame, in its original order.
              IF NOT (_fixes[5*i+3]>0 AND _fixes[5*i+3]<=10
                AND abs(_fixes[5*i+1])+_fixes[5*i+3]<=700 AND abs(_fixes[5*i+2])+_fixes[5*i+3]<=700
                AND _fixes[5*i+4] BETWEEN tick-600000 AND tick+30000
                AND _fixes[5*i+5] BETWEEN _fixes[5*i+4] AND least(tick+30000,_fixes[5*i+4]+3000,_fixes[5]+180000)
                AND trunc(_fixes[5*i+4])=_fixes[5*i+4] AND trunc(_fixes[5*i+5])=_fixes[5*i+5])
                OR (i>0 AND (_fixes[5*i+4]<=_fixes[5*i-1] OR _fixes[5*i+5]<=_fixes[5*i]))
                THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
              FOR j IN 0..i-1 LOOP
                IF (point(_fixes[5*i+1],_fixes[5*i+2]) <-> point(_fixes[5*j+1],_fixes[5*j+2]))>100
                  THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
              END LOOP;
            END LOOP;
            receipt:=sha256(array_send(_fixes));
            observations:=_fixes[1:3]||_fixes[6:8]||_fixes[11:13];
          END IF;
        END IF;
        snapshot:=footvers.unlocated_intake(_sid,_generation,_id,_phone,_expires,
          _club,_kind,_site,_request,_consent,_frames,_reconstruct);
        IF _kind='submit' AND _reconstruct THEN
          IF existing THEN
            IF NOT EXISTS(SELECT 1 FROM footvers.world_reconstructions WHERE scan_id=_request AND owner_id=_id
              AND site=_site AND anchor_receipt IS NOT DISTINCT FROM receipt)
              THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          ELSIF receipt IS NOT NULL THEN
            SELECT percentile_disc(.5) WITHIN GROUP (ORDER BY x),percentile_disc(.5) WITHIN GROUP (ORDER BY y)
              INTO east,north FROM (VALUES (_fixes[1],_fixes[2]),(_fixes[6],_fixes[7]),(_fixes[11],_fixes[12])) fixes(x,y);
            UPDATE footvers.world_reconstructions SET anchors=observations,anchor_receipt=receipt,
              tile=floor((north+700)/50)*28+floor((east+700)/50)
              WHERE scan_id=_request AND owner_id=_id AND site=_site;
            IF NOT FOUND THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          END IF;
        ELSIF _kind='read' AND _reconstruct THEN
          SELECT enabled AND reconstruction_enabled AND location_enabled INTO enabled_here
            FROM footvers.world_scan_pilot WHERE site=_site;
          IF enabled_here IS TRUE AND footvers.reconstruction_eligible(_id) THEN
            SELECT coalesce(jsonb_agg(CASE WHEN j.tile IS NULL THEN i.item ELSE i.item||
              jsonb_build_object('tile',j.tile,'registered',CASE WHEN j.state='ready' THEN j.registration IS NOT NULL END)
              END ORDER BY i.ord),'[]'::jsonb) INTO items
              FROM jsonb_array_elements(snapshot->'items') WITH ORDINALITY AS i(item,ord)
              JOIN footvers.world_scans s ON s.id=(i.item->>'id')::uuid AND s.owner_id=_id AND s.site=_site
                AND s.withdrawn_at IS NULL AND s.expires_at>clock_timestamp()
              LEFT JOIN footvers.world_reconstructions j ON j.scan_id=s.id AND j.owner_id=_id AND j.site=_site;
            RETURN snapshot||jsonb_build_object('items',items,'can_locate',snapshot->'can_reconstruct');
          END IF;
        END IF;
        RETURN snapshot;
      END $located$;
      REVOKE ALL ON FUNCTION club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean,float8[])
        FROM PUBLIC;

      CREATE OR REPLACE FUNCTION club.footvers_world_scans(_sid uuid,_generation bigint,_id uuid,_phone text,_expires timestamptz,
        _club text,_kind text,_site text,_request uuid,_consent boolean,_frames bytea[],_reconstruct boolean) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $legacy$
      BEGIN
        RETURN club.footvers_world_scans(_sid,_generation,_id,_phone,_expires,
          _club,_kind,_site,_request,_consent,_frames,_reconstruct,NULL);
      END $legacy$;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      LOCK TABLE footvers.world_scan_pilot,footvers.world_scans,footvers.world_reconstructions IN ACCESS EXCLUSIVE MODE;
      DO $restore$
      BEGIN
        IF EXISTS(SELECT 1 FROM footvers.world_reconstructions WHERE anchors IS NOT NULL)
          OR EXISTS(SELECT 1 FROM footvers.world_scan_pilot WHERE location_enabled)
          THEN RAISE EXCEPTION 'Close precise scans, allow private scans to expire and purge before downgrade'; END IF;
        EXECUTE replace(pg_get_functiondef(
          'footvers.unlocated_intake(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean)'::regprocedure),
          'CREATE OR REPLACE FUNCTION footvers.unlocated_intake(','CREATE OR REPLACE FUNCTION club.footvers_world_scans(');
        EXECUTE replace(pg_get_functiondef('footvers.finish_relative(text,uuid,text,jsonb)'::regprocedure),
          'CREATE OR REPLACE FUNCTION footvers.finish_relative(','CREATE OR REPLACE FUNCTION footvers_worker.finish(');
      END $restore$;
      DROP FUNCTION club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean,float8[]);
      DROP FUNCTION footvers.unlocated_intake(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean);
      DROP FUNCTION footvers.finish_relative(text,uuid,text,jsonb),footvers.fit_scan(float8[],jsonb),
        footvers.scan_coverage(jsonb,float8[]);
      ALTER TABLE footvers.world_reconstructions DROP COLUMN registration,DROP COLUMN covered_tiles,DROP COLUMN tile,
        DROP COLUMN anchors,DROP COLUMN anchor_receipt;
      ALTER TABLE footvers.world_scan_pilot DROP COLUMN location_enabled;
      """);
}
