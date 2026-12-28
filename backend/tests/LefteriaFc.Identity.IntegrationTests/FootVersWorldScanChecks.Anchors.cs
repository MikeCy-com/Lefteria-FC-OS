namespace LefteriaFc.Identity.IntegrationTests;

internal static partial class FootVersWorldScanChecks
{
    private const string LocationChecks = """
      DO $check$
      DECLARE
        a uuid:=(SELECT id FROM identity.mobile_identities WHERE normalized_phone='999000002' AND role='fan');
        b uuid:=(SELECT id FROM identity.mobile_identities WHERE normalized_phone='999000001' AND role='fan');
        expiry timestamptz:=now()+interval '1 hour'; scan uuid:=gen_random_uuid(); org text:='lefteria_fc';
        place text:='limassol-tsirion'; imgs bytea[]:=(SELECT images[1:3] FROM pg_temp.scan_inputs);
        snapshot jsonb; lease uuid; changed float8[]; t float8:=floor(extract(epoch FROM clock_timestamp())*1000)-15000;
        fixes float8[]:=ARRAY[10,20,1,t,t+100,10,30,1,t+4000,t+4300,2,24,1,t+8200,t+8300];
        gps float8[]:=ARRAY[10,20,1,10,30,1,2,24,1]; matrix float8[]; coords jsonb:='[0,0,0,1,0,0,0.4,0,0.8]';
        cloud jsonb:=(SELECT jsonb_agg(jsonb_build_array(i,0.5,-1,255,1,2)) FROM generate_series(1,32) AS i);
      BEGIN
        -- A ninety degree turn at ten metres per model unit. Up in camera frame is negative Y.
        matrix:=footvers.fit_scan(gps,coords);
        IF matrix IS NULL OR EXISTS(SELECT 1 FROM unnest(matrix,ARRAY[0,0,-10,10,10,0,0,20,0,-10,0,0]::float8[]) m(x,y)
            WHERE abs(m.x-m.y)>.0001 OR x IS NULL OR y IS NULL)
          THEN RAISE EXCEPTION 'wrong map transform'; END IF;
        IF footvers.scan_coverage('[[0,0,0],[0,0,0],[0,0,0],[71,0,0],[72,0,0],[73,0,0]]',matrix) IS NOT NULL
          THEN RAISE EXCEPTION 'out-of-bounds or repeated points counted as coverage'; END IF;
        IF footvers.fit_scan(gps,'[0,0,0,1,0,0,0.4,0,0]') IS NOT NULL
          OR footvers.fit_scan(gps,'[0,0,0,1,0,0,0.4,0,-0.8]') IS NOT NULL
          OR footvers.fit_scan(gps,'[0,0,0,1,0,0,0.4,0.8,0]') IS NOT NULL
          OR footvers.fit_scan(gps,'[0,0,0,1,0,0,1.8,0,0.2]') IS NOT NULL
          OR footvers.fit_scan(ARRAY[10,20,1,10,30,1,10,24,1]::float8[],coords) IS NOT NULL
          OR footvers.fit_scan(ARRAY[10,20,1,10,30,1,2,24,8]::float8[],coords) IS NOT NULL
          THEN RAISE EXCEPTION 'ambiguous alignment accepted'; END IF;
        UPDATE footvers.world_scan_pilot SET enabled=true,reconstruction_enabled=true;
        UPDATE club.fan_network_members SET reviewed_adult=true WHERE identity_id=a;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'submit',place,scan,true,imgs,true,fixes);
          RAISE EXCEPTION 'location pilot open by default';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        UPDATE footvers.world_scan_pilot SET location_enabled=true;
        snapshot:=club.footvers_world_scans(a,1,a,'999000002',expiry,org,'read',place,NULL,false,NULL,true);
        IF snapshot->>'can_locate' IS DISTINCT FROM 'true' THEN RAISE EXCEPTION 'capability missing'; END IF;
        FOR i IN 1..10 LOOP
          changed:=fixes;
          CASE i
            WHEN 1 THEN changed[1]:=700;
            WHEN 2 THEN changed[3]:=11;
            WHEN 3 THEN changed[2]:='NaN';
            WHEN 4 THEN changed[4]:=t-4000;
            WHEN 5 THEN changed[5]:=t-1;
            WHEN 6 THEN changed[14]:=t;
            WHEN 7 THEN changed[9]:=NULL;
            WHEN 8 THEN changed[11]:=150;
            WHEN 9 THEN changed:=fixes[1:10];
            WHEN 10 THEN changed[4]:=t-610000; changed[5]:=t-610000;
          END CASE;
          BEGIN
            PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'submit',place,scan,true,imgs,true,changed);
            RAISE EXCEPTION 'invalid observation accepted';
          EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
        END LOOP;
        FOR i IN 1..2 LOOP
          PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'submit',place,scan,true,imgs,true,fixes);
        END LOOP;
        changed:=fixes; changed[4]:=t-50;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'submit',place,scan,true,imgs,true,changed);
          RAISE EXCEPTION 'retry changed timestamp';
        EXCEPTION WHEN serialization_failure THEN NULL; END;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'submit',place,scan,true,imgs,true);
          RAISE EXCEPTION 'legacy retry removed location';
        EXCEPTION WHEN serialization_failure THEN NULL; END;
        SELECT token INTO lease FROM footvers_worker.claim(place);
        IF lease IS NULL OR NOT footvers_worker.finish(place,lease,'ready',jsonb_build_object('points',cloud,'cameras',coords))
          THEN RAISE EXCEPTION 'registered lease failed'; END IF;
        IF NOT EXISTS(SELECT 1 FROM footvers.world_reconstructions
          WHERE scan_id=scan AND anchors=gps AND registration=matrix AND tile=406
          AND covered_tiles=ARRAY[434,462,490,518,546,574]::smallint[])
          THEN RAISE EXCEPTION 'registered map location missing'; END IF;
        snapshot:=club.footvers_world_scans(a,1,a,'999000002',expiry,org,'read',place,NULL,false,NULL,true);
        IF snapshot#>>'{items,0,tile}' IS DISTINCT FROM '406' OR snapshot#>>'{items,0,registered}' IS DISTINCT FROM 'true'
          OR (snapshot#>'{items,0}')-ARRAY['id','state','created_at','tile','registered','reconstruction','point_count']<>'{}'::jsonb
          THEN RAISE EXCEPTION 'private measurement disclosure'; END IF;
        snapshot:=club.footvers_world_scans(b,1,b,'999000001',expiry,org,'read',place,NULL,false,NULL,true);
        IF snapshot->'items'<>'[]'::jsonb THEN RAISE EXCEPTION 'another member saw a tile'; END IF;
        UPDATE footvers.world_scan_pilot SET location_enabled=false;
        snapshot:=club.footvers_world_scans(a,1,a,'999000002',expiry,org,'read',place,NULL,false,NULL,true);
        IF snapshot#>>'{items,0,tile}' IS NOT NULL THEN RAISE EXCEPTION 'closed site leaked tile'; END IF;
        PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'withdraw',NULL,scan,false,NULL);
        IF EXISTS(SELECT 1 FROM footvers.world_reconstructions WHERE scan_id=scan)
          THEN RAISE EXCEPTION 'withdrawn anchors retained'; END IF;
        scan:=gen_random_uuid();
        UPDATE footvers.world_scan_pilot SET location_enabled=true;
        PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'submit',place,scan,true,imgs,true,fixes);
        UPDATE footvers.world_scans SET created_at=created_at-interval '25 hours', expires_at=expires_at-interval '25 hours'
          WHERE id=scan;
        PERFORM club.footvers_purge_scans();
        IF EXISTS(SELECT 1 FROM footvers.world_reconstructions WHERE scan_id=scan)
          THEN RAISE EXCEPTION 'expired anchors retained'; END IF;
      END $check$;
      """;
}
