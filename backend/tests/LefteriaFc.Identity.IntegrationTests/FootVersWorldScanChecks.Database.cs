using LefteriaFc.Infrastructure.FootVersWorld;
using Npgsql;
using NpgsqlTypes;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal static partial class FootVersWorldScanChecks
{
    // Run only against the verified disposable fixture with migrations applied.
    // The test transaction rolls back every row, including the pilot switch.
    public static async Task RunDatabaseAsync(FixtureConfiguration fixture)
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var images = new SkiaFootVersScanSanitizer();
        var frames = new[] { SKColors.Blue, SKColors.Green, SKColors.Red, SKColors.Yellow, SKColors.White, SKColors.Black }
            .Select((color, i) => images.Sanitize(i % 2 == 0 ? Jpeg(3840, 2160, color) : Jpeg(2160, 3840, color), default))
            .ToArray();
        await using var setup = new NpgsqlCommand(
            "CREATE TEMP TABLE scan_inputs ON COMMIT DROP AS SELECT @frames AS images", connection, transaction);
        setup.Parameters.AddWithValue("frames", NpgsqlDbType.Array | NpgsqlDbType.Bytea, frames);
        await setup.ExecuteNonQueryAsync();
        await using var checks = new NpgsqlCommand(DatabaseChecks + "\n" + ReconstructionChecks + "\n" + LocationChecks, connection, transaction);
        await checks.ExecuteNonQueryAsync();
        await transaction.RollbackAsync();
        Console.WriteLine("PASS FootVers private scan gates, adult eligibility, isolation, replay, quota and reconstruction lifecycle.");
    }

    private const string DatabaseChecks = """
      DO $checks$
      DECLARE
        a uuid:=gen_random_uuid(); b uuid:=gen_random_uuid(); first_id uuid:=gen_random_uuid();
        second_id uuid:=gen_random_uuid(); expiry timestamptz:=now()+interval '1 hour';
        site_name text:='limassol-tsirion'; org text:='lefteria_fc'; result jsonb;
        photos bytea[]:=(SELECT images FROM pg_temp.scan_inputs);
      BEGIN
        IF EXISTS(SELECT 1 FROM footvers.world_scan_pilot WHERE enabled)
          OR EXISTS(SELECT 1 FROM footvers.world_scans)
          THEN RAISE EXCEPTION 'fixture must be empty with pilot disabled'; END IF;
        IF (SELECT count(*) FROM pg_class WHERE oid IN ('footvers.world_scans'::regclass,
          'footvers.world_scan_frames'::regclass,'footvers.world_scan_pilot'::regclass) AND relrowsecurity)<>3
          THEN RAISE EXCEPTION 'scan row security missing'; END IF;
        INSERT INTO identity.mobile_identities(id,platform,display_name,role,normalized_phone,created_at,is_active,birthday)
          VALUES(a,'android','Scan A','fan','999000001',now(),true,'1990-01-01'),
                (b,'ios','Scan B','fan','999000002',now(),true,'1990-01-01');
        INSERT INTO club.fan_community_profiles(identity_id,display_name,handle,revision)
          VALUES(a,'Scan A','scanperson1',1),(b,'Scan B','scanperson2',1);
        INSERT INTO club.fan_network_members(identity_id,state,reviewed_adult,submitted_handle,submitted_name,
          submitted_bio,submitted_profile_revision,revision)
          VALUES(a,'listed',true,'scanperson1','Scan A','',1,1),(b,'listed',true,'scanperson2','Scan B','',1,1);
        INSERT INTO identity.training_mobile_sessions(device_session_id,identity_id,generation,expires_at)
          VALUES(a,a,1,expiry),(b,b,1,expiry);
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'read',site_name,NULL,false,NULL);
          RAISE EXCEPTION 'unregistered session admitted';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        INSERT INTO audit.security_events(id,actor_realm,actor_identity_id,device_session_id,organization_id,
          occurred_at,action,outcome) VALUES
          (gen_random_uuid(),'mobile',a,a,org,clock_timestamp(),'mobile.footvers.login','success'),
          (gen_random_uuid(),'mobile',b,b,org,clock_timestamp(),'mobile.footvers.exchange','succeeded');
        result:=club.footvers_world_scans(a,1,a,'999000001',expiry,org,'read',site_name,NULL,false,NULL);
        IF result<>'{"enabled":false,"can_submit":false,"items":[]}'::jsonb THEN RAISE EXCEPTION 'enabled by default'; END IF;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'submit',site_name,first_id,true,photos[1:3]);
          RAISE EXCEPTION 'disabled write';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        UPDATE footvers.world_scan_pilot SET enabled=true;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,'other','prepare',site_name,NULL,false,NULL);
          RAISE EXCEPTION 'wrong club';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'submit','other',first_id,true,photos[1:3]);
          RAISE EXCEPTION 'wrong site';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        UPDATE identity.mobile_identities SET birthday=current_date-interval '17 years' WHERE id=a;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'submit',site_name,first_id,true,photos[1:3]);
          RAISE EXCEPTION 'underage write';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        UPDATE identity.mobile_identities SET birthday='1990-01-01' WHERE id=a;
        PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'prepare',site_name,NULL,false,NULL);
        UPDATE club.fan_network_members SET reviewed_adult=false WHERE identity_id=a;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'submit',site_name,first_id,true,photos[1:3]);
          RAISE EXCEPTION 'adult verification revoked during upload';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        UPDATE club.fan_network_members SET reviewed_adult=true WHERE identity_id=a;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'submit',site_name,first_id,false,photos[1:3]);
          RAISE EXCEPTION 'missing consent';
        EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'submit',site_name,first_id,true,photos[1:2]);
          RAISE EXCEPTION 'wrong count';
        EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'submit',site_name,first_id,true,
            ARRAY[photos[1],photos[2],photos[3]||decode('00','hex')]);
          RAISE EXCEPTION 'bad JPEG';
        EXCEPTION WHEN check_violation THEN NULL; END;
        IF EXISTS(SELECT 1 FROM footvers.world_scans) THEN RAISE EXCEPTION 'partial scan'; END IF;
        FOR i IN 1..2 LOOP
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'submit',site_name,first_id,true,photos[1:3]);
        END LOOP;
        IF (SELECT count(*) FROM footvers.world_scan_frames)<>3 THEN RAISE EXCEPTION 'retry duplicated frames'; END IF;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'submit',site_name,first_id,true,photos[2:4]);
          RAISE EXCEPTION 'changed retry';
        EXCEPTION WHEN serialization_failure THEN NULL; END;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'submit',site_name,second_id,true,photos[3:5]);
          RAISE EXCEPTION 'duplicate photo';
        EXCEPTION WHEN unique_violation THEN NULL; END;
        result:=club.footvers_world_scans(b,1,b,'999000002',expiry,org,'read',site_name,NULL,false,NULL);
        IF result<>'{"enabled":true,"can_submit":true,"items":[]}'::jsonb THEN RAISE EXCEPTION 'cross-owner read'; END IF;
        BEGIN
          PERFORM club.footvers_world_scans(b,1,b,'999000002',expiry,org,'withdraw',NULL,first_id,false,NULL);
          RAISE EXCEPTION 'cross-owner withdrawal';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'submit',site_name,second_id,true,photos[4:6]);
        result:=club.footvers_world_scans(a,1,a,'999000001',expiry,org,'read',site_name,NULL,false,NULL);
        IF result->>'can_submit'<>'false' OR jsonb_array_length(result->'items')<>2 OR
          result#>>'{items,0,id}'<>second_id::text OR result#>>'{items,0,state}'<>'pending'
          OR (result#>'{items,0}')-ARRAY['id','state','created_at']<>'{}'::jsonb THEN RAISE EXCEPTION 'unsafe summary'; END IF;
        UPDATE footvers.world_scan_pilot SET enabled=false;
        UPDATE club.fan_network_members SET reviewed_adult=false WHERE identity_id=a;
        FOR i IN 1..2 LOOP
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'withdraw',NULL,first_id,false,NULL);
        END LOOP;
        IF EXISTS(SELECT 1 FROM footvers.world_scan_frames WHERE scan_id=first_id)
          THEN RAISE EXCEPTION 'withdrawn image retained'; END IF;
        UPDATE footvers.world_scan_pilot SET enabled=true;
        UPDATE club.fan_network_members SET reviewed_adult=true WHERE identity_id=a;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'submit',site_name,gen_random_uuid(),true,photos[1:3]);
          RAISE EXCEPTION 'withdrawal bypassed quota';
        EXCEPTION WHEN SQLSTATE 'P0429' THEN NULL; END;
        UPDATE footvers.world_scans SET created_at=created_at-interval '25 hours',
          expires_at=expires_at-interval '25 hours',withdrawn_at=withdrawn_at-interval '25 hours';
        result:=club.footvers_world_scans(a,1,a,'999000001',expiry,org,'read',NULL,NULL,false,NULL);
        IF result<>'{"enabled":false,"can_submit":false,"items":[]}'::jsonb THEN RAISE EXCEPTION 'expired scan visible'; END IF;
        IF club.footvers_purge_scans()<>2 THEN RAISE EXCEPTION 'expiry failed'; END IF;
        IF EXISTS(SELECT 1 FROM footvers.world_scan_frames) THEN RAISE EXCEPTION 'expired image retained'; END IF;
        FOR i IN 1..5 LOOP
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'prepare',site_name,NULL,false,NULL);
        END LOOP;
        BEGIN
          PERFORM club.footvers_world_scans(a,1,a,'999000001',expiry,org,'prepare',site_name,NULL,false,NULL);
          RAISE EXCEPTION 'seventh upload attempt permitted';
        EXCEPTION WHEN SQLSTATE 'P0429' THEN NULL; END;
        BEGIN
          PERFORM club.footvers_world_scans(a,2,a,'999000001',expiry,org,'read',site_name,NULL,false,NULL);
          RAISE EXCEPTION 'stale generation accepted';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        INSERT INTO footvers.world_scans(id,site,owner_id,consent,created_at,expires_at,withdrawn_at)
          SELECT gen_random_uuid(),site_name,a,true,now(),now()+interval '24 hours',now() FROM generate_series(1,64);
        BEGIN
          PERFORM club.footvers_world_scans(b,1,b,'999000002',expiry,org,'submit',site_name,gen_random_uuid(),true,photos[1:3]);
          RAISE EXCEPTION 'site quota bypass';
        EXCEPTION WHEN SQLSTATE 'P0429' THEN NULL; END;
        UPDATE footvers.world_scan_pilot SET enabled=false;
        UPDATE footvers.world_scans SET created_at=created_at-interval '25 hours',
          expires_at=expires_at-interval '25 hours',withdrawn_at=withdrawn_at-interval '25 hours';
        IF club.footvers_purge_scans()<>64 THEN RAISE EXCEPTION 'closed site did not expire'; END IF;
        IF footvers.world_scan_jpeg(substring(photos[1],1,2)||decode('ffe10008010203040506','hex')||substring(photos[1],3))
          OR footvers.world_scan_jpeg(substring(photos[2],1,octet_length(photos[2])-2)||decode('fffe0008010203040506ffd9','hex'))
          THEN RAISE EXCEPTION 'unsafe metadata accepted'; END IF;
      END $checks$;
      """;
}
