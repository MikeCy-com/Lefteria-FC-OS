namespace LefteriaFc.Identity.IntegrationTests;

internal static partial class FootVersWorldScanChecks
{
    // The preceding scan fixture made a pair of reviewed adult fans, drained
    // pending scans and closed the site. No paid or business privileges exist.
    private const string ReconstructionChecks = """
      DO $checks$
      DECLARE
        a uuid:=(SELECT id FROM identity.mobile_identities WHERE normalized_phone='999000002' AND role='fan');
        b uuid:=(SELECT id FROM identity.mobile_identities WHERE normalized_phone='999000001' AND role='fan');
        expiry timestamptz:=now()+interval '1 hour'; scan uuid:=gen_random_uuid(); org text:='lefteria_fc';
        place text:='limassol-tsirion'; images_in bytea[]:=(SELECT images[1:3] FROM pg_temp.scan_inputs);
        snapshot jsonb; lease uuid; stale uuid; received bytea[];
        cloud jsonb:=(SELECT jsonb_agg(jsonb_build_array(i,0.5,-1,255,1,2)) FROM generate_series(1,32) AS i);
      BEGIN
        UPDATE footvers.world_scan_pilot SET enabled=true;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'submit',place,scan,true,images_in,true);
          RAISE EXCEPTION 'new processing flag open by default';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'submit',place,scan,true,images_in);
        UPDATE footvers.world_scan_pilot SET reconstruction_enabled=true;
        IF EXISTS(SELECT 1 FROM footvers_worker.claim(place)) THEN RAISE EXCEPTION 'legacy image claimed'; END IF;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'submit',place,scan,true,images_in,true);
          RAISE EXCEPTION 'legacy scan upgraded without new upload';
        EXCEPTION WHEN serialization_failure THEN NULL; END;
        snapshot:=club.footvers_world_scans(a,1,a,'999000002',expiry,org,'read',place,NULL,false,NULL,false);
        IF snapshot->>'can_reconstruct'<>'false' OR snapshot#>>'{items,0,reconstruction}' IS NOT NULL
          THEN RAISE EXCEPTION 'server gate ignored'; END IF;
        PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'withdraw',NULL,scan,false,NULL);
        FOR scenario IN 1..9 LOOP
          scan:=gen_random_uuid();
          UPDATE footvers.world_scan_pilot SET reconstruction_enabled=true;
          UPDATE club.fan_network_members SET reviewed_adult=true WHERE identity_id=a;
          snapshot:=club.footvers_world_scans(a,1,a,'999000002',expiry,org,'read',place,NULL,false,NULL,true);
          IF snapshot->>'can_reconstruct'<>'true' THEN RAISE EXCEPTION 'adult denied'; END IF;
          PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'submit',place,scan,true,images_in,true);
          PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'submit',place,scan,true,images_in,true);
          BEGIN
            PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'submit',place,scan,true,images_in);
            RAISE EXCEPTION 'processing consent removed on retry';
          EXCEPTION WHEN serialization_failure THEN NULL; END;
          snapshot:=club.footvers_world_scans(b,1,b,'999000001',expiry,org,'read',place,NULL,false,NULL,true);
          IF snapshot->'items'<>'[]'::jsonb THEN RAISE EXCEPTION 'job visible to another member'; END IF;
          IF EXISTS(SELECT 1 FROM footvers_worker.claim('another-site')) THEN RAISE EXCEPTION 'wrong site claimed'; END IF;
          IF scenario=9 THEN
            UPDATE club.fan_network_members SET reviewed_adult=false WHERE identity_id=a;
            IF EXISTS(SELECT 1 FROM footvers_worker.claim(place)) THEN RAISE EXCEPTION 'revoked member claimed'; END IF;
          ELSE
            SELECT token,frames INTO lease,received FROM footvers_worker.claim(place);
            IF lease IS NULL OR received IS DISTINCT FROM images_in OR EXISTS(SELECT 1 FROM footvers_worker.claim(place))
              THEN RAISE EXCEPTION 'invalid or overlapping lease'; END IF;
            IF footvers_worker.finish('wrong',lease,'insufficient',NULL)
              OR footvers_worker.finish(place,gen_random_uuid(),'insufficient',NULL)
              THEN RAISE EXCEPTION 'out-of-scope finish'; END IF;
          END IF;
          IF scenario=1 THEN
            BEGIN
              PERFORM footvers_worker.finish(place,lease,'ready',cloud-0);
              RAISE EXCEPTION 'tiny output accepted';
            EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
            BEGIN
              PERFORM footvers_worker.finish(place,lease,'ready',cloud||'[[0,0,0,256,1,2]]'::jsonb);
              RAISE EXCEPTION 'invalid channel accepted';
            EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
            IF NOT footvers_worker.finish(place,lease,'ready',cloud) OR footvers_worker.finish(place,lease,'ready',cloud)
              THEN RAISE EXCEPTION 'finish replay'; END IF;
            snapshot:=club.footvers_world_scans(a,1,a,'999000002',expiry,org,'read',place,NULL,false,NULL,true);
            IF snapshot#>>'{items,0,state}'<>'pending' OR snapshot#>>'{items,0,reconstruction}'<>'ready'
              OR snapshot#>>'{items,0,point_count}'<>'32'
              OR (snapshot#>'{items,0}')-ARRAY['id','state','created_at','reconstruction','point_count']<>'{}'::jsonb
              THEN RAISE EXCEPTION 'private cloud projection'; END IF;
            PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'withdraw',NULL,scan,false,NULL);
            IF EXISTS(SELECT 1 FROM footvers.world_reconstructions) THEN RAISE EXCEPTION 'output retained'; END IF;
          ELSIF scenario=2 THEN
            PERFORM club.footvers_world_scans(a,1,a,'999000002',expiry,org,'withdraw',NULL,scan,false,NULL,false);
            IF footvers_worker.finish(place,lease,'ready',cloud) THEN RAISE EXCEPTION 'withdrawn lease'; END IF;
          ELSIF scenario=3 THEN
            UPDATE club.fan_network_members SET reviewed_adult=false WHERE identity_id=a;
            IF footvers_worker.finish(place,lease,'ready',cloud) THEN RAISE EXCEPTION 'lost eligibility'; END IF;
          ELSIF scenario=4 THEN
            UPDATE footvers.world_scan_pilot SET reconstruction_enabled=false;
            UPDATE footvers.world_scan_pilot SET reconstruction_enabled=true;
            IF footvers_worker.finish(place,lease,'ready',cloud) THEN RAISE EXCEPTION 'closed lease'; END IF;
          ELSIF scenario=5 THEN
            UPDATE footvers.world_reconstructions SET lease_until=clock_timestamp()-interval '1 second';
            stale:=lease;
            SELECT token INTO lease FROM footvers_worker.claim(place);
            IF lease IS NULL OR stale=lease OR footvers_worker.finish(place,stale,'ready',cloud)
              THEN RAISE EXCEPTION 'old lease survived reassignment'; END IF;
            UPDATE footvers.world_reconstructions SET lease_until=clock_timestamp()-interval '1 second';
            IF EXISTS(SELECT 1 FROM footvers_worker.claim(place)) THEN RAISE EXCEPTION 'unbounded retries'; END IF;
          ELSIF scenario=6 THEN
            IF NOT footvers_worker.finish(place,lease,'insufficient',NULL) THEN RAISE EXCEPTION 'insufficient refused'; END IF;
          ELSIF scenario=7 THEN
            IF NOT footvers_worker.finish(place,lease,'failed',NULL) THEN RAISE EXCEPTION 'failure refused'; END IF;
          ELSIF scenario=8 THEN
            IF NOT footvers_worker.finish(place,lease,'ready',cloud) THEN RAISE EXCEPTION 'output refused'; END IF;
          END IF;
          IF scenario IN (3,4,5,7,9) AND NOT EXISTS(SELECT 1 FROM footvers.world_reconstructions
              WHERE state='failed' AND lease_token IS NULL AND points IS NULL)
            THEN RAISE EXCEPTION 'failed lease not cleared'; END IF;
          UPDATE footvers.world_scans SET created_at=created_at-interval '25 hours',
            expires_at=expires_at-interval '25 hours',withdrawn_at=withdrawn_at-interval '25 hours';
          PERFORM club.footvers_purge_scans();
          IF EXISTS(SELECT 1 FROM footvers.world_reconstructions) THEN RAISE EXCEPTION 'orphaned output'; END IF;
        END LOOP;
      END $checks$;
      """;
}
