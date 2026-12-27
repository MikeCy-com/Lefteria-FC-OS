using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228006000_FootVersAlerts")]
public sealed class FootVersAlerts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- A device belongs to one current FootVers session. No payload, contact,
      -- location, peer or message body is ever copied to the notification queue.
      CREATE TABLE club.footvers_alert_devices (
        sid uuid PRIMARY KEY REFERENCES identity.training_mobile_sessions(device_session_id) ON DELETE CASCADE,
        generation bigint NOT NULL CHECK(generation>0),
        actor uuid NOT NULL REFERENCES identity.mobile_identities(id),
        club_id text NOT NULL REFERENCES club.organizations(id) CHECK(club_id='lefteria_fc'),
        provider_url text NOT NULL UNIQUE CHECK(length(provider_url) BETWEEN 24 AND 2048 AND provider_url LIKE 'https://%'),
        watermark timestamptz NOT NULL DEFAULT clock_timestamp(),
        next_check timestamptz NOT NULL DEFAULT clock_timestamp(),
        through_at timestamptz, lease uuid, leased_until timestamptz,
        attempts integer NOT NULL DEFAULT 0 CHECK(attempts BETWEEN 0 AND 4)
      );
      ALTER TABLE club.footvers_alert_devices ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.footvers_alert_devices FROM PUBLIC;
      CREATE INDEX footvers_alert_schedule ON club.footvers_alert_devices(next_check,sid);
      CREATE INDEX footvers_mail_recency ON club.fan_network_messages(recipient,created_at DESC);
      CREATE INDEX footvers_meetup_recency ON club.footvers_meetups(recipient_id,created_at DESC);

      CREATE FUNCTION club.footvers_alert_subscription(_sid uuid,_generation bigint,_id uuid,_phone text,
        _expires timestamptz,_op text,_url text) RETURNS boolean
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,'fan',_expires);
        IF _op='remove' THEN
          DELETE FROM club.footvers_alert_devices WHERE sid=_sid AND actor=_id AND generation=_generation;
          RETURN false;
        ELSIF _op='subscribe' THEN
          IF club.footvers_enabled('lefteria_fc','alerts') IS DISTINCT FROM true OR
            club.fan_network_active(_id) IS DISTINCT FROM true OR _url IS NULL
          THEN RAISE EXCEPTION 'disabled' USING ERRCODE='42501'; END IF;
          -- Do not let a new actor take over another user's endpoint.
          DELETE FROM club.footvers_alert_devices d WHERE (d.sid=_sid OR d.provider_url=_url)
            AND NOT EXISTS(SELECT 1 FROM identity.training_mobile_sessions s
              WHERE s.device_session_id=d.sid AND s.identity_id=d.actor AND s.generation=d.generation
              AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp());
          INSERT INTO club.footvers_alert_devices(sid,generation,actor,club_id,provider_url)
            VALUES(_sid,_generation,_id,'lefteria_fc',_url)
            ON CONFLICT(sid) DO UPDATE SET provider_url=EXCLUDED.provider_url,watermark=clock_timestamp(),
              next_check=clock_timestamp(),lease=NULL,leased_until=NULL,through_at=NULL,attempts=0
            WHERE club.footvers_alert_devices.actor=_id AND club.footvers_alert_devices.generation=_generation;
        ELSIF _op IS DISTINCT FROM 'status' THEN RAISE EXCEPTION 'operation' USING ERRCODE='22023';
        END IF;
        RETURN EXISTS(SELECT 1 FROM club.footvers_alert_devices WHERE sid=_sid AND actor=_id AND generation=_generation);
      END $f$;

      -- Reuse the current underlying authorization. Only wake a device for a
      -- still-reachable conversation or pending invitation, never for a location.
      CREATE FUNCTION club.footvers_alert_due(_actor uuid,_club text,_after timestamptz,_until timestamptz)
      RETURNS boolean LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        IF club.footvers_enabled(_club,'alerts') IS DISTINCT FROM true
           OR club.fan_network_active(_actor) IS DISTINCT FROM true THEN RETURN false; END IF;
        RETURN (club.footvers_enabled(_club,'messages') AND EXISTS(
          SELECT 1 FROM club.fan_network_policy WHERE singleton AND messaging_enabled)
          AND EXISTS(SELECT 1 FROM club.fan_network_messages m
            WHERE m.recipient=_actor AND m.created_at>greatest(_after,clock_timestamp()-interval '10 minutes')
            AND m.created_at<=_until AND club.fan_social_chat_allowed(m.sender,_actor)
            AND NOT EXISTS(SELECT 1 FROM club.fan_social_message_sources x
              WHERE x.message_no=m.sequence AND (x.revoked OR NOT EXISTS(
                SELECT 1 FROM club.fan_community_posts p WHERE p.id=x.post_id AND
                  club.fan_social_reference_allowed(m.sender,_actor,x.kind,x.post_revision,p))))))
          OR (club.footvers_enabled(_club,'meetups') AND club.footvers_enabled(_club,'paid_listings') AND EXISTS(
            SELECT 1 FROM club.footvers_meetups e
            WHERE e.recipient_id=_actor AND e.club_id=_club AND e.state='pending' AND e.starts_at>clock_timestamp()
            AND e.created_at>greatest(_after,clock_timestamp()-interval '10 minutes') AND e.created_at<=_until
            AND club.footvers_friends(e.sender_id,_actor) AND club.footvers_venue(_club,e.business_id,e.starts_at,_actor)
            AND club.footvers_venue(_club,e.business_id,e.starts_at,e.sender_id)));
      END $f$;

      CREATE FUNCTION club.footvers_alert_claim() RETURNS TABLE(device uuid,token uuid)
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE d club.footvers_alert_devices%ROWTYPE; stamp timestamptz:=clock_timestamp(); emitted integer:=0;
      BEGIN
        FOR d IN SELECT * FROM club.footvers_alert_devices
          WHERE next_check<=stamp AND (lease IS NULL OR leased_until<=stamp)
          ORDER BY next_check,sid LIMIT 100 FOR UPDATE SKIP LOCKED
        LOOP
          IF NOT EXISTS(SELECT 1 FROM identity.training_mobile_sessions s WHERE s.device_session_id=d.sid
            AND s.identity_id=d.actor AND s.generation=d.generation AND s.revoked_at IS NULL AND s.expires_at>stamp)
            OR club.fan_network_active(d.actor) IS DISTINCT FROM true THEN
            DELETE FROM club.footvers_alert_devices WHERE sid=d.sid;
          ELSIF d.attempts>=4 OR club.footvers_alert_due(d.actor,d.club_id,d.watermark,
            coalesce(d.through_at,stamp)) IS DISTINCT FROM true THEN
            UPDATE club.footvers_alert_devices SET next_check=stamp+interval '20 seconds',
              attempts=0,lease=NULL,leased_until=NULL,through_at=NULL,
              watermark=greatest(d.watermark,coalesce(d.through_at,stamp-interval '2 seconds')) WHERE sid=d.sid;
          ELSE
            device:=d.sid; token:=gen_random_uuid();
            UPDATE club.footvers_alert_devices SET attempts=attempts+1,lease=token,
              leased_until=stamp+interval '2 minutes',through_at=coalesce(through_at,stamp) WHERE sid=d.sid;
            RETURN NEXT;
            emitted:=emitted+1;
            EXIT WHEN emitted>=5;
          END IF;
        END LOOP;
      END $f$;
      CREATE FUNCTION club.footvers_alert_recheck(_sid uuid,_lease uuid) RETURNS text
      LANGUAGE sql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT d.provider_url FROM club.footvers_alert_devices d
        JOIN identity.training_mobile_sessions s ON s.device_session_id=d.sid AND s.identity_id=d.actor
          AND s.generation=d.generation AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
        WHERE d.sid=_sid AND d.lease=_lease AND d.leased_until>clock_timestamp()
          AND club.footvers_alert_due(d.actor,d.club_id,d.watermark,d.through_at)
      $f$;
      CREATE FUNCTION club.footvers_alert_finish(_sid uuid,_lease uuid,_outcome text) RETURNS void
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        IF _outcome IN ('gone','rejected') THEN
          DELETE FROM club.footvers_alert_devices WHERE sid=_sid AND lease=_lease AND leased_until>clock_timestamp();
        ELSIF _outcome='retry' THEN
          UPDATE club.footvers_alert_devices SET lease=NULL,leased_until=NULL,
            next_check=clock_timestamp()+interval '20 seconds'*(1<<attempts)
            WHERE sid=_sid AND lease=_lease AND leased_until>clock_timestamp();
        ELSIF _outcome IN ('accepted','cancelled') THEN
          UPDATE club.footvers_alert_devices SET lease=NULL,leased_until=NULL,attempts=0,
            watermark=through_at,through_at=NULL,next_check=clock_timestamp()+interval '30 seconds'
            WHERE sid=_sid AND lease=_lease AND leased_until>clock_timestamp();
        END IF;
      END $f$;
      REVOKE ALL ON FUNCTION club.footvers_alert_due(uuid,text,timestamptz,timestamptz),
        club.footvers_alert_subscription(uuid,bigint,uuid,text,timestamptz,text,text),
        club.footvers_alert_claim(),club.footvers_alert_recheck(uuid,uuid),
        club.footvers_alert_finish(uuid,uuid,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM club.footvers_alert_devices)
          THEN RAISE EXCEPTION 'retained devices require forward recovery'; END IF;
      END $protect$;
      DROP FUNCTION club.footvers_alert_recheck(uuid,uuid),club.footvers_alert_finish(uuid,uuid,text),
        club.footvers_alert_subscription(uuid,bigint,uuid,text,timestamptz,text,text),club.footvers_alert_claim();
      DROP FUNCTION club.footvers_alert_due(uuid,text,timestamptz,timestamptz);
      DROP TABLE club.footvers_alert_devices;
      DROP INDEX club.footvers_mail_recency,club.footvers_meetup_recency;
      """);
}
