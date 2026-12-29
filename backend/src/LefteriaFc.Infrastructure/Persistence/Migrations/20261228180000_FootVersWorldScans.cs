using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228180000_FootVersWorldScans")]
public sealed class FootVersWorldScans : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Storage);
        builder.Sql(Operations);
    }

    private const string Storage = """
      -- No publication state, asset URL, location, campaign or billing linkage.
      -- Runtime roles have no schema/table access and receive only the functions in club.
      CREATE TABLE footvers.world_scan_pilot(
        site text PRIMARY KEY CHECK(site='limassol-tsirion'),
        enabled boolean NOT NULL DEFAULT false
      );
      INSERT INTO footvers.world_scan_pilot(site) VALUES ('limassol-tsirion');
      CREATE TABLE footvers.world_scans(
        id uuid PRIMARY KEY CHECK(id<>'00000000-0000-0000-0000-000000000000'),
        site text NOT NULL REFERENCES footvers.world_scan_pilot(site),
        owner_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        consent boolean NOT NULL CHECK(consent),
        created_at timestamptz NOT NULL CHECK(isfinite(created_at)),
        expires_at timestamptz NOT NULL CHECK(expires_at=created_at+interval '24 hours'),
        withdrawn_at timestamptz CHECK(withdrawn_at>=created_at AND withdrawn_at<expires_at)
      );
      CREATE INDEX world_scans_owner ON footvers.world_scans(owner_id,created_at DESC);
      CREATE INDEX world_scans_expiry ON footvers.world_scans(expires_at);
      CREATE INDEX footvers_scan_attempts ON audit.security_events(actor_identity_id,occurred_at DESC)
        WHERE action='mobile.footvers.scan' AND reason_code='prepare';

      -- Defense in depth for the canonical, baseline JPEG produced by the native
      -- decoder/encoder. Only a thumbnail-free JFIF header may precede the tables.
      CREATE FUNCTION footvers.world_scan_jpeg(_jpeg bytea) RETURNS boolean
      LANGUAGE plpgsql IMMUTABLE STRICT SET search_path=pg_catalog,pg_temp AS $jpeg$
      DECLARE size int:=octet_length(_jpeg); pos int:=2; marker int; len int;
        frame boolean:=false; quant boolean:=false; huff boolean:=false; entropy bytea;
      BEGIN
        IF size NOT BETWEEN 64 AND 3145728 OR substring(_jpeg,1,2)<>decode('ffd8','hex')
          OR substring(_jpeg,size-1,2)<>decode('ffd9','hex') THEN RETURN false; END IF;
        FOR segment IN 1..32 LOOP
          IF pos+4>size OR get_byte(_jpeg,pos)<>255 THEN RETURN false; END IF;
          marker:=get_byte(_jpeg,pos+1);
          len:=get_byte(_jpeg,pos+2)*256+get_byte(_jpeg,pos+3);
          IF len<2 OR pos+2+len>size-2 THEN RETURN false; END IF;
          IF marker=224 AND segment=1 THEN
            IF len<>16 OR substring(_jpeg,pos+5,5)<>decode('4a46494600','hex')
              OR get_byte(_jpeg,pos+16)<>0 OR get_byte(_jpeg,pos+17)<>0 THEN RETURN false; END IF;
          ELSIF marker=219 THEN quant:=true;
          ELSIF marker=196 THEN huff:=true;
          ELSIF marker=192 THEN
            IF frame OR len<>17 OR get_byte(_jpeg,pos+4)<>8 OR get_byte(_jpeg,pos+9)<>3
              OR substring(_jpeg,pos+6,4) NOT IN (decode('08700f00','hex'),decode('0f000870','hex'))
              THEN RETURN false; END IF;
            frame:=true;
          ELSIF marker=218 THEN
            IF NOT (quant AND huff AND frame) OR len<>12 OR pos+2+len>=size-2 THEN RETURN false; END IF;
            entropy:=substring(_jpeg,pos+3+len,size-pos-len-4);
            -- Canonical output contains a single scan without restart markers.
            -- After removing escaped FF bytes, no marker may remain before EOI.
            RETURN position($oct$\377$oct$ in replace(replace(encode(entropy,'escape'),
              $oct$\\$oct$,'_'),$oct$\377\000$oct$,'_'))=0;
          ELSE RETURN false;
          END IF;
          pos:=pos+2+len;
        END LOOP;
        RETURN false;
      END $jpeg$;
      REVOKE ALL ON FUNCTION footvers.world_scan_jpeg(bytea) FROM PUBLIC;

      CREATE TABLE footvers.world_scan_frames(
        scan_id uuid NOT NULL REFERENCES footvers.world_scans(id) ON DELETE CASCADE,
        ordinal smallint NOT NULL CHECK(ordinal BETWEEN 1 AND 3),
        jpeg bytea NOT NULL CHECK(footvers.world_scan_jpeg(jpeg)),
        digest bytea GENERATED ALWAYS AS (sha256(jpeg)) STORED UNIQUE,
        PRIMARY KEY(scan_id,ordinal)
      );
      ALTER TABLE footvers.world_scan_pilot ENABLE ROW LEVEL SECURITY;
      ALTER TABLE footvers.world_scans ENABLE ROW LEVEL SECURITY;
      ALTER TABLE footvers.world_scan_frames ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON TABLE footvers.world_scan_pilot,footvers.world_scans,footvers.world_scan_frames FROM PUBLIC;

      CREATE FUNCTION club.footvers_purge_scans() RETURNS integer
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $purge$
      DECLARE removed integer; cutoff timestamptz:=clock_timestamp();
      BEGIN
        DELETE FROM footvers.world_scans WHERE expires_at<=cutoff;
        GET DIAGNOSTICS removed=ROW_COUNT;
        RETURN removed;
      END $purge$;
      REVOKE ALL ON FUNCTION club.footvers_purge_scans() FROM PUBLIC;
      """;

    private const string Operations = """
      CREATE FUNCTION club.footvers_world_scans(_sid uuid,_generation bigint,_id uuid,_phone text,_expires timestamptz,
        _club text,_kind text,_site text,_request uuid,_consent boolean,_frames bytea[]) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $scans$
      DECLARE active boolean; eligible boolean; limited boolean; quota boolean; tick timestamptz;
        existing footvers.world_scans%ROWTYPE; ack jsonb:=jsonb_build_object('updated',true);
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,'fan',_expires);
        IF _club IS DISTINCT FROM 'lefteria_fc' OR NOT EXISTS(
          SELECT 1 FROM audit.security_events WHERE actor_realm='mobile' AND device_session_id=_sid
            AND actor_identity_id=_id AND ((action='mobile.footvers.login' AND outcome='success') OR
            (action='mobile.footvers.exchange' AND outcome='succeeded')))
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF _kind IS NULL OR _kind NOT IN ('read','prepare','submit','withdraw')
          OR (_kind IN ('read','prepare')) IS DISTINCT FROM (_request IS NULL)
          OR _request='00000000-0000-0000-0000-000000000000'
          OR _consent IS DISTINCT FROM (_kind='submit')
          OR (_kind='submit') IS DISTINCT FROM (_frames IS NOT NULL)
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;

        IF _kind='withdraw' THEN
          SELECT * INTO existing FROM footvers.world_scans
            WHERE owner_id=_id AND id=_request FOR UPDATE;
          tick:=clock_timestamp();
          IF NOT FOUND OR existing.expires_at<=tick THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          IF existing.withdrawn_at IS NOT NULL THEN RETURN ack; END IF;
          -- Delete pixels and digests now. Retain the request ID for replay/quota
          -- checks only until its original expiry.
          DELETE FROM footvers.world_scan_frames WHERE scan_id=existing.id;
          UPDATE footvers.world_scans SET withdrawn_at=tick WHERE id=existing.id;
        ELSE
          -- The single site row serializes all writers, including owner changes to
          -- the pilot gate. Quotas count withdrawn requests as well as pending ones.
          IF _kind='read' THEN
            SELECT enabled INTO active FROM footvers.world_scan_pilot WHERE site=_site;
          ELSE
            SELECT enabled INTO active FROM footvers.world_scan_pilot WHERE site=_site FOR UPDATE;
            IF active IS NOT TRUE THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
            PERFORM 1 FROM club.fan_network_members n JOIN club.fan_community_profiles p ON p.identity_id=n.identity_id
              WHERE n.identity_id=_id FOR SHARE OF n,p;
          END IF;
          tick:=clock_timestamp();
          IF _expires<=tick THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          eligible:=active IS TRUE AND club.fan_network_active(_id) IS TRUE
            AND identity.has_current_guardian_phone_grant(_phone) IS FALSE;
          SELECT count(*)>=6 INTO limited FROM audit.security_events
            WHERE action='mobile.footvers.scan' AND reason_code='prepare'
              AND actor_identity_id=_id AND occurred_at>tick-interval '1 hour';
          SELECT count(*)>=64 OR count(*) FILTER(WHERE owner_id=_id)>=2 INTO quota
            FROM footvers.world_scans WHERE expires_at>tick;
          IF _kind='read' THEN
            RETURN jsonb_build_object('enabled',active IS TRUE,'can_submit',eligible AND NOT quota AND NOT limited,
              'items',coalesce((SELECT jsonb_agg(jsonb_build_object('id',id,'state','pending','created_at',created_at)
                ORDER BY created_at DESC,id) FROM footvers.world_scans
                WHERE owner_id=_id AND withdrawn_at IS NULL AND expires_at>tick),'[]'::jsonb));
          END IF;
          IF NOT eligible THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          IF _kind='prepare' THEN
            IF limited THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
          ELSE
            IF array_ndims(_frames) IS DISTINCT FROM 1 OR array_lower(_frames,1) IS DISTINCT FROM 1
              OR cardinality(_frames)<>3 OR EXISTS(SELECT 1 FROM unnest(_frames) f
                WHERE f IS NULL OR octet_length(f) NOT BETWEEN 64 AND 3145728)
              THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
            PERFORM club.footvers_purge_scans();
            SELECT * INTO existing FROM footvers.world_scans WHERE id=_request FOR UPDATE;
            IF FOUND THEN
              IF existing.owner_id=_id AND existing.withdrawn_at IS NULL AND
                (SELECT array_agg(digest ORDER BY ordinal) FROM footvers.world_scan_frames WHERE scan_id=_request)
                  =ARRAY[sha256(_frames[1]),sha256(_frames[2]),sha256(_frames[3])]
                THEN RETURN ack; END IF;
              RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
            END IF;
            IF quota THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
            INSERT INTO footvers.world_scans(id,site,owner_id,consent,created_at,expires_at)
              VALUES(_request,_site,_id,true,tick,tick+interval '24 hours');
            INSERT INTO footvers.world_scan_frames(scan_id,ordinal,jpeg)
              SELECT _request,n,_frames[n] FROM generate_series(1,3) AS n;
          END IF;
        END IF;
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
          organization_id,action,outcome,reason_code)
          VALUES(gen_random_uuid(),'mobile',tick,_id,_sid,_club,'mobile.footvers.scan','succeeded',_kind);
        RETURN ack;
      END $scans$;
      REVOKE ALL ON FUNCTION club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[])
        FROM PUBLIC;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      -- Close the pilot first. Let pending requests expire or be withdrawn, then
      -- purge expired rows. Never destroy a live contribution on rollback.
      LOCK TABLE footvers.world_scan_pilot,footvers.world_scans IN ACCESS EXCLUSIVE MODE;
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM footvers.world_scan_pilot WHERE enabled)
          OR EXISTS(SELECT 1 FROM footvers.world_scans WHERE expires_at>clock_timestamp())
          THEN RAISE EXCEPTION 'close pilot and wait for scan expiry before rollback'; END IF;
      END $guard$;
      DROP FUNCTION club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[]);
      DROP FUNCTION club.footvers_purge_scans();
      DROP TABLE footvers.world_scan_frames,footvers.world_scans,footvers.world_scan_pilot;
      DROP FUNCTION footvers.world_scan_jpeg(bytea);
      DROP INDEX audit.footvers_scan_attempts;
      """);
}
