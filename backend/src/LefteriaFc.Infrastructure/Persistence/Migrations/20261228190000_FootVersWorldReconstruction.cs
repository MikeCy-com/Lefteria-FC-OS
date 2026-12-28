using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228190000_FootVersWorldReconstruction")]
public sealed class FootVersWorldReconstruction : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Storage);
        builder.Sql(Consent);
        builder.Sql(Worker);
    }

    private const string Storage = """
      ALTER TABLE footvers.world_scan_pilot ADD COLUMN reconstruction_enabled boolean NOT NULL DEFAULT false;
      ALTER TABLE footvers.world_scans ADD CONSTRAINT world_scans_identity UNIQUE(id,owner_id,site);

      CREATE FUNCTION footvers.world_points_valid(_points jsonb) RETURNS boolean
      LANGUAGE plpgsql IMMUTABLE STRICT SET search_path=pg_catalog,pg_temp AS $points$
      DECLARE point jsonb; value numeric;
      BEGIN
        IF jsonb_typeof(_points)<>'array' THEN RETURN false; END IF;
        IF jsonb_array_length(_points) NOT BETWEEN 32 AND 4096 OR octet_length(_points::text)>1048576
          THEN RETURN false; END IF;
        FOR point IN SELECT jsonb_array_elements(_points) LOOP
          IF jsonb_typeof(point)<>'array' THEN RETURN false; END IF;
          IF jsonb_array_length(point)<>6 THEN RETURN false; END IF;
          FOR i IN 0..5 LOOP
            IF jsonb_typeof(point->i)<>'number' THEN RETURN false; END IF;
            value:=(point->>i)::numeric;
            IF (i<3 AND abs(value)>10000) OR (i>=3 AND (value NOT BETWEEN 0 AND 255 OR trunc(value)<>value))
              THEN RETURN false; END IF;
          END LOOP;
        END LOOP;
        RETURN true;
      END $points$;

      -- A row is the record of separate, explicit processing consent. Do not
      -- backfill: every pre-existing scan remains a storage-only contribution.
      CREATE TABLE footvers.world_reconstructions(
        scan_id uuid PRIMARY KEY, owner_id uuid NOT NULL, site text NOT NULL CHECK(site='limassol-tsirion'),
        FOREIGN KEY(scan_id,owner_id,site) REFERENCES footvers.world_scans(id,owner_id,site) ON DELETE CASCADE,
        state text NOT NULL DEFAULT 'queued' CHECK(state IN ('queued','processing','ready','insufficient','failed')),
        attempts smallint NOT NULL DEFAULT 0 CHECK(attempts BETWEEN 0 AND 2),
        lease_token uuid UNIQUE, lease_until timestamptz, leased_by oid,
        CHECK((state='processing')=(lease_token IS NOT NULL)),
        CHECK((state='processing')=(lease_until IS NOT NULL)),
        CHECK((state='processing')=(leased_by IS NOT NULL)),
        CHECK(lease_until IS NULL OR isfinite(lease_until)),
        points jsonb CHECK(footvers.world_points_valid(points)),
        point_count integer GENERATED ALWAYS AS (jsonb_array_length(points)) STORED,
        CHECK((state='ready')=(points IS NOT NULL))
      );
      CREATE UNIQUE INDEX world_reconstruction_one_lease ON footvers.world_reconstructions(site) WHERE state='processing';
      ALTER TABLE footvers.world_reconstructions ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON TABLE footvers.world_reconstructions FROM PUBLIC;

      CREATE FUNCTION footvers.forget_reconstruction() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $forget$
      BEGIN
        DELETE FROM footvers.world_reconstructions WHERE scan_id=NEW.id;
        RETURN NULL;
      END $forget$;
      CREATE TRIGGER world_scan_forget AFTER UPDATE OF withdrawn_at ON footvers.world_scans
        FOR EACH ROW WHEN (NEW.withdrawn_at IS NOT NULL) EXECUTE FUNCTION footvers.forget_reconstruction();

      CREATE FUNCTION footvers.close_reconstruction() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $close$
      BEGIN
        -- A brief closure must invalidate outstanding leases, even after reopening.
        UPDATE footvers.world_reconstructions SET state='failed',lease_token=NULL,lease_until=NULL,leased_by=NULL
          WHERE site=NEW.site AND state IN ('queued','processing');
        RETURN NULL;
      END $close$;
      CREATE TRIGGER world_scan_close AFTER UPDATE OF enabled,reconstruction_enabled ON footvers.world_scan_pilot
        FOR EACH ROW WHEN (NOT NEW.enabled OR NOT NEW.reconstruction_enabled)
        EXECUTE FUNCTION footvers.close_reconstruction();
      REVOKE ALL ON FUNCTION footvers.world_points_valid(jsonb),footvers.forget_reconstruction(),
        footvers.close_reconstruction() FROM PUBLIC;
      """;

    private const string Consent = """
      -- Keep the previous intake as a private routine. Both signatures continue
      -- through the original issuer, age, quota, withdrawal and image checks.
      DO $copy$
      DECLARE source text:=pg_get_functiondef(
        'club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[])'::regprocedure);
      BEGIN
        IF strpos(source,'CREATE OR REPLACE FUNCTION club.footvers_world_scans(')<>1
          OR strpos(source,'identity.assert_training_mobile_session(')=0 OR strpos(source,'club.fan_network_active(')=0
          OR strpos(source,'INSERT INTO footvers.world_scan_frames')=0
          THEN RAISE EXCEPTION 'unexpected private scan intake'; END IF;
        EXECUTE replace(source,'CREATE OR REPLACE FUNCTION club.footvers_world_scans(',
          'CREATE FUNCTION footvers.world_scan_intake(');
      END $copy$;
      REVOKE ALL ON FUNCTION footvers.world_scan_intake(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[])
        FROM PUBLIC;

      CREATE FUNCTION club.footvers_world_scans(_sid uuid,_generation bigint,_id uuid,_phone text,_expires timestamptz,
        _club text,_kind text,_site text,_request uuid,_consent boolean,_frames bytea[],_reconstruct boolean) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $scans$
      DECLARE snapshot jsonb; permitted boolean; existing boolean; items jsonb;
      BEGIN
        IF _reconstruct IS NULL OR (_reconstruct AND _kind NOT IN ('read','submit'))
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        IF _kind='submit' THEN
          PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,'fan',_expires);
          -- Serialize the first decision and every retry on the same row used
          -- by the intake function. No later retry may add or remove consent.
          SELECT enabled AND reconstruction_enabled INTO permitted
            FROM footvers.world_scan_pilot WHERE site=_site FOR UPDATE;
          IF _reconstruct AND permitted IS NOT TRUE THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          existing:=EXISTS(SELECT 1 FROM footvers.world_scans WHERE id=_request AND owner_id=_id AND expires_at>clock_timestamp());
        END IF;
        snapshot:=footvers.world_scan_intake(_sid,_generation,_id,_phone,_expires,
          _club,_kind,_site,_request,_consent,_frames);
        IF _kind='submit' THEN
          IF existing THEN
            IF _reconstruct IS DISTINCT FROM EXISTS(SELECT 1 FROM footvers.world_reconstructions
              WHERE scan_id=_request AND owner_id=_id AND site=_site)
              THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          ELSIF _reconstruct THEN
            INSERT INTO footvers.world_reconstructions(scan_id,owner_id,site) VALUES(_request,_id,_site);
          END IF;
        ELSIF _kind='read' THEN
          SELECT enabled AND reconstruction_enabled INTO permitted FROM footvers.world_scan_pilot WHERE site=_site;
          SELECT coalesce(jsonb_agg(i.item||jsonb_build_object('reconstruction',j.state,'point_count',j.point_count)
            ORDER BY i.ord),'[]'::jsonb) INTO items
            FROM jsonb_array_elements(snapshot->'items') WITH ORDINALITY AS i(item,ord)
            JOIN footvers.world_scans s ON s.id=(i.item->>'id')::uuid AND s.owner_id=_id
              AND s.withdrawn_at IS NULL AND s.expires_at>clock_timestamp()
            LEFT JOIN footvers.world_reconstructions j ON j.scan_id=s.id AND j.owner_id=_id AND j.site=s.site;
          RETURN snapshot||jsonb_build_object('items',items,'can_reconstruct',
            _reconstruct AND permitted IS TRUE AND (snapshot->>'can_submit')::boolean);
        END IF;
        RETURN snapshot;
      END $scans$;
      REVOKE ALL ON FUNCTION club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean)
        FROM PUBLIC;

      -- A mixed-rollout API keeps its original response and cannot upgrade
      -- a prior contribution or retry a processing request without its consent.
      CREATE OR REPLACE FUNCTION club.footvers_world_scans(_sid uuid,_generation bigint,_id uuid,_phone text,
        _expires timestamptz,_club text,_kind text,_site text,_request uuid,_consent boolean,_frames bytea[]) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $legacy$
      BEGIN
        IF _kind='submit' THEN
          RETURN club.footvers_world_scans(_sid,_generation,_id,_phone,_expires,
            _club,_kind,_site,_request,_consent,_frames,false);
        END IF;
        RETURN footvers.world_scan_intake(_sid,_generation,_id,_phone,_expires,
          _club,_kind,_site,_request,_consent,_frames);
      END $legacy$;
      """;

    private const string Worker = """
      CREATE SCHEMA footvers_worker;
      REVOKE ALL ON SCHEMA footvers_worker FROM PUBLIC;

      CREATE FUNCTION footvers.reconstruction_eligible(_owner uuid) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $eligible$
      DECLARE phone text;
      BEGIN
        SELECT i.normalized_phone INTO phone FROM identity.mobile_identities i
          JOIN club.fan_network_members n ON n.identity_id=i.id
          JOIN club.fan_community_profiles p ON p.identity_id=i.id
          WHERE i.id=_owner AND i.is_active AND i.role='fan' FOR SHARE OF i,n,p;
        RETURN phone IS NOT NULL AND club.fan_network_active(_owner) IS TRUE
          AND identity.has_current_guardian_phone_grant(phone) IS FALSE;
      END $eligible$;
      REVOKE ALL ON FUNCTION footvers.reconstruction_eligible(uuid) FROM PUBLIC;

      -- The worker cannot choose a scan or owner. Exactly one opaque lease and
      -- three already sanitized frames can leave a site during a claim.
      CREATE FUNCTION footvers_worker.claim(_site text) RETURNS TABLE(token uuid,frames bytea[])
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $claim$
      DECLARE job record; tick timestamptz;
      BEGIN
        PERFORM 1 FROM footvers.world_scan_pilot
          WHERE site=_site AND enabled AND reconstruction_enabled FOR UPDATE;
        IF NOT FOUND THEN RETURN; END IF;
        PERFORM club.footvers_purge_scans();
        tick:=clock_timestamp();
        UPDATE footvers.world_reconstructions SET state=CASE WHEN attempts<2 THEN 'queued' ELSE 'failed' END,
          lease_token=NULL,lease_until=NULL,leased_by=NULL
          WHERE site=_site AND state='processing' AND lease_until<=tick;
        IF EXISTS(SELECT 1 FROM footvers.world_reconstructions WHERE site=_site AND state='processing')
          THEN RETURN; END IF;
        FOR job IN SELECT s.id,s.owner_id,s.expires_at FROM footvers.world_scans s
          JOIN footvers.world_reconstructions j ON j.scan_id=s.id AND j.owner_id=s.owner_id AND j.site=s.site
          WHERE s.site=_site AND s.consent AND s.withdrawn_at IS NULL AND s.expires_at>tick
            AND j.state='queued' AND j.attempts<2 ORDER BY s.created_at,s.id FOR UPDATE OF s,j SKIP LOCKED
        LOOP
          IF NOT footvers.reconstruction_eligible(job.owner_id) THEN
            UPDATE footvers.world_reconstructions SET state='failed' WHERE scan_id=job.id;
            CONTINUE;
          END IF;
          SELECT array_agg(f.jpeg ORDER BY f.ordinal) INTO frames
            FROM footvers.world_scan_frames f WHERE f.scan_id=job.id;
          IF cardinality(frames) IS DISTINCT FROM 3 OR job.expires_at<=clock_timestamp() THEN
            UPDATE footvers.world_reconstructions SET state='failed' WHERE scan_id=job.id;
            CONTINUE;
          END IF;
          token:=gen_random_uuid();
          UPDATE footvers.world_reconstructions SET state='processing',attempts=attempts+1,
            lease_token=token,lease_until=least(job.expires_at,clock_timestamp()+interval '3 minutes'),
            leased_by=(SELECT oid FROM pg_roles WHERE rolname=session_user) WHERE scan_id=job.id;
          RETURN NEXT;
          RETURN;
        END LOOP;
      END $claim$;

      CREATE FUNCTION footvers_worker.finish(_site text,_token uuid,_status text,_points jsonb) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
      DECLARE job record;
      BEGIN
        PERFORM 1 FROM footvers.world_scan_pilot
          WHERE site=_site AND enabled AND reconstruction_enabled FOR UPDATE;
        IF NOT FOUND THEN RETURN false; END IF;
        SELECT s.id,s.owner_id,s.expires_at,j.lease_until INTO job
          FROM footvers.world_scans s JOIN footvers.world_reconstructions j
            ON j.scan_id=s.id AND j.owner_id=s.owner_id AND j.site=s.site
          WHERE s.site=_site AND s.consent AND s.withdrawn_at IS NULL
            AND j.lease_token=_token AND j.state='processing'
            AND j.leased_by=(SELECT oid FROM pg_roles WHERE rolname=session_user) FOR UPDATE OF s,j;
        IF NOT FOUND OR job.lease_until<=clock_timestamp() THEN RETURN false; END IF;
        IF NOT footvers.reconstruction_eligible(job.owner_id) THEN
          UPDATE footvers.world_reconstructions SET state='failed',lease_token=NULL,lease_until=NULL,leased_by=NULL
            WHERE scan_id=job.id;
          RETURN false;
        END IF;
        IF _status IS NULL OR _status NOT IN ('ready','insufficient','failed')
          OR (_status='ready') IS DISTINCT FROM (_points IS NOT NULL)
          OR (_points IS NOT NULL AND NOT footvers.world_points_valid(_points))
          THEN RAISE EXCEPTION 'invalid reconstruction' USING ERRCODE='22023'; END IF;
        IF job.expires_at<=clock_timestamp() OR job.lease_until<=clock_timestamp() THEN RETURN false; END IF;
        UPDATE footvers.world_reconstructions SET state=_status,points=_points,
          lease_token=NULL,lease_until=NULL,leased_by=NULL WHERE scan_id=job.id;
        RETURN true;
      END $finish$;
      REVOKE ALL ON FUNCTION footvers_worker.claim(text),footvers_worker.finish(text,uuid,text,jsonb) FROM PUBLIC;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      LOCK TABLE footvers.world_scan_pilot,footvers.world_scans,footvers.world_reconstructions IN ACCESS EXCLUSIVE MODE;
      DO $restore$
      DECLARE source text:=pg_get_functiondef(
        'footvers.world_scan_intake(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[])'::regprocedure);
      BEGIN
        IF EXISTS(SELECT 1 FROM footvers.world_scan_pilot WHERE reconstruction_enabled)
          OR EXISTS(SELECT 1 FROM footvers.world_reconstructions)
          THEN RAISE EXCEPTION 'close reconstruction and wait for scan expiry or withdrawal before rollback'; END IF;
        IF strpos(source,'CREATE OR REPLACE FUNCTION footvers.world_scan_intake(')<>1
          THEN RAISE EXCEPTION 'unexpected private intake'; END IF;
        EXECUTE replace(source,'CREATE OR REPLACE FUNCTION footvers.world_scan_intake(',
          'CREATE OR REPLACE FUNCTION club.footvers_world_scans(');
      END $restore$;
      DROP FUNCTION club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean);
      DROP FUNCTION footvers.world_scan_intake(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[]);
      DROP FUNCTION footvers_worker.claim(text),footvers_worker.finish(text,uuid,text,jsonb);
      DROP SCHEMA footvers_worker;
      DROP TRIGGER world_scan_close ON footvers.world_scan_pilot;
      DROP TRIGGER world_scan_forget ON footvers.world_scans;
      DROP FUNCTION footvers.close_reconstruction(),footvers.forget_reconstruction(),footvers.reconstruction_eligible(uuid);
      DROP TABLE footvers.world_reconstructions;
      DROP FUNCTION footvers.world_points_valid(jsonb);
      ALTER TABLE footvers.world_scans DROP CONSTRAINT world_scans_identity;
      ALTER TABLE footvers.world_scan_pilot DROP COLUMN reconstruction_enabled;
      """);
}
