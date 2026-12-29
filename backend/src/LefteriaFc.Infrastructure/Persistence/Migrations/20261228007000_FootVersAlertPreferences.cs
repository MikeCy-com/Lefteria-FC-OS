using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228007000_FootVersAlertPreferences")]
public sealed class FootVersAlertPreferences : Migration
{
    protected override void Up(MigrationBuilder builder) => builder.Sql("""
      -- The previous opt-in explicitly covered both messages and meetup invitations.
      -- Carry that consent only on existing registrations, never on a new device.
      ALTER TABLE club.footvers_alert_devices
        ADD COLUMN allow_messages boolean NOT NULL DEFAULT false,
        ADD COLUMN allow_meetups boolean NOT NULL DEFAULT false,
        ADD COLUMN choice_revision uuid NOT NULL DEFAULT gen_random_uuid(),
        ALTER COLUMN provider_url DROP NOT NULL;
      UPDATE club.footvers_alert_devices SET allow_messages=true,allow_meetups=true
        WHERE provider_url IS NOT NULL;
      ALTER TABLE club.footvers_alert_devices ADD CONSTRAINT footvers_explicit_choices CHECK (
        (provider_url IS NOT NULL)=(allow_messages OR allow_meetups)
        AND (provider_url IS NOT NULL OR
          (lease IS NULL AND leased_until IS NULL AND through_at IS NULL AND attempts=0)));

      -- Remove the old unversioned write entry point, including previous grants.
      DROP FUNCTION club.footvers_alert_subscription(uuid,bigint,uuid,text,timestamptz,text,text);
      CREATE FUNCTION club.footvers_alert_preferences(
        _sid uuid,_generation bigint,_id uuid,_phone text,_expires timestamptz,_op text,
        _url text,_messages boolean,_meetups boolean,_revision uuid)
      RETURNS TABLE(enabled boolean,messages boolean,meetups boolean,revision uuid)
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE d club.footvers_alert_devices%ROWTYPE;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,'fan',_expires);
        IF _op IS NULL OR _op NOT IN ('status','subscribe','remove')
          THEN RAISE EXCEPTION 'operation' USING ERRCODE='22023'; END IF;
        enabled:=club.footvers_enabled('lefteria_fc','alerts') IS TRUE AND club.fan_network_active(_id) IS TRUE;

        -- The session check holds a shared lock on this exact identity and generation.
        -- An older generation on the same device cannot still be eligible.
        DELETE FROM club.footvers_alert_devices WHERE sid=_sid AND generation<>_generation;
        IF _op IN ('status','remove') AND enabled THEN
          -- A random revision binds the first consent to this session too. No endpoint
          -- is saved until a successful opt-in. The worker retires the row at expiry.
          INSERT INTO club.footvers_alert_devices(sid,generation,actor,club_id,next_check)
            VALUES(_sid,_generation,_id,'lefteria_fc',_expires) ON CONFLICT(sid) DO NOTHING;
        END IF;
        IF _op='status' THEN
          -- A read must not conflict with the worker's final shared lock.
          SELECT * INTO d FROM club.footvers_alert_devices WHERE sid=_sid AND generation=_generation
            AND actor=_id AND club_id='lefteria_fc';
        ELSE
          SELECT * INTO d FROM club.footvers_alert_devices WHERE sid=_sid AND generation=_generation
            AND actor=_id AND club_id='lefteria_fc' FOR UPDATE;
        END IF;

        IF _op='subscribe' THEN
          IF NOT enabled OR _url IS NULL OR _messages IS NULL OR _meetups IS NULL
            OR NOT (_messages OR _meetups) THEN RAISE EXCEPTION 'disabled' USING ERRCODE='42501'; END IF;
          IF d.sid IS NULL OR d.choice_revision IS DISTINCT FROM _revision
            THEN RAISE EXCEPTION 'stale_choices' USING ERRCODE='FV409'; END IF;
          -- Let uniqueness reject a URL still registered to another active session.
          DELETE FROM club.footvers_alert_devices prior WHERE prior.provider_url=_url AND prior.sid<>_sid
            AND NOT EXISTS(SELECT 1 FROM identity.training_mobile_sessions s
              WHERE s.device_session_id=prior.sid AND s.identity_id=prior.actor AND s.generation=prior.generation
                AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp());
        END IF;

        -- Removal does not require the feature, a browser permission or a matching
        -- revision. Erase the endpoint and fence off delayed PUTs and worker leases.
        IF _op<>'status' AND d.sid IS NOT NULL THEN
          UPDATE club.footvers_alert_devices SET
            provider_url=CASE WHEN _op='subscribe' THEN _url END,
            allow_messages=(_op='subscribe' AND _messages),allow_meetups=(_op='subscribe' AND _meetups),
            choice_revision=gen_random_uuid(),watermark=clock_timestamp(),
            next_check=CASE WHEN _op='remove' THEN _expires ELSE clock_timestamp() END,
            attempts=0,lease=NULL,leased_until=NULL,through_at=NULL
          WHERE sid=d.sid RETURNING * INTO d;
        END IF;
        messages:=coalesce(d.allow_messages,false);
        meetups:=coalesce(d.allow_meetups,false);
        revision:=coalesce(d.choice_revision,gen_random_uuid());
        RETURN NEXT;
      END $f$;

      -- Both passes consume the device's current choices, not a union across the account.
      CREATE FUNCTION club.footvers_alert_due(_device club.footvers_alert_devices,_until timestamptz)
      RETURNS boolean LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE _actor uuid:=_device.actor; _club text:=_device.club_id; _after timestamptz:=_device.watermark;
      BEGIN
        IF _device.provider_url IS NULL OR _club IS DISTINCT FROM 'lefteria_fc'
           OR club.footvers_enabled(_club,'alerts') IS DISTINCT FROM true
           OR club.fan_network_active(_actor) IS DISTINCT FROM true THEN RETURN false; END IF;
        RETURN (_device.allow_messages AND club.footvers_enabled(_club,'messages') AND EXISTS(
          SELECT 1 FROM club.fan_network_policy WHERE singleton AND messaging_enabled)
          AND EXISTS(SELECT 1 FROM club.fan_network_messages m
            WHERE m.recipient=_actor AND m.created_at>greatest(_after,clock_timestamp()-interval '10 minutes')
            AND m.created_at<=_until AND club.fan_social_chat_allowed(m.sender,_actor)
            AND NOT EXISTS(SELECT 1 FROM club.fan_social_message_sources x
              WHERE x.message_no=m.sequence AND (x.revoked OR NOT EXISTS(
                SELECT 1 FROM club.fan_community_posts p WHERE p.id=x.post_id AND
                  club.fan_social_reference_allowed(m.sender,_actor,x.kind,x.post_revision,p))))))
          OR (_device.allow_meetups AND club.footvers_enabled(_club,'meetups')
            AND club.footvers_enabled(_club,'paid_listings') AND EXISTS(
            SELECT 1 FROM club.footvers_meetups e
            WHERE e.recipient_id=_actor AND e.club_id=_club AND e.state='pending' AND e.starts_at>clock_timestamp()
            AND e.created_at>greatest(_after,clock_timestamp()-interval '10 minutes') AND e.created_at<=_until
            AND club.footvers_friends(e.sender_id,_actor) AND club.footvers_venue(_club,e.business_id,e.starts_at,_actor)
            AND club.footvers_venue(_club,e.business_id,e.starts_at,e.sender_id)));
      END $f$;

      CREATE OR REPLACE FUNCTION club.footvers_alert_claim() RETURNS TABLE(device uuid,token uuid)
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE d club.footvers_alert_devices%ROWTYPE; stamp timestamptz:=clock_timestamp(); emitted integer:=0;
      BEGIN
        FOR d IN SELECT * FROM club.footvers_alert_devices
          WHERE next_check<=stamp AND (lease IS NULL OR leased_until<=stamp)
          ORDER BY next_check,sid LIMIT 100 FOR UPDATE SKIP LOCKED
        LOOP
          IF d.provider_url IS NULL OR NOT EXISTS(SELECT 1 FROM identity.training_mobile_sessions s
            JOIN identity.mobile_identities i ON i.id=s.identity_id AND i.is_active AND i.role='fan'
            WHERE s.device_session_id=d.sid AND s.identity_id=d.actor AND s.generation=d.generation
            AND s.revoked_at IS NULL AND s.expires_at>stamp)
            OR club.fan_network_active(d.actor) IS DISTINCT FROM true THEN
            DELETE FROM club.footvers_alert_devices WHERE sid=d.sid;
          ELSIF d.attempts>=4 OR club.footvers_alert_due(d,coalesce(d.through_at,stamp)) IS DISTINCT FROM true THEN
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
      CREATE OR REPLACE FUNCTION club.footvers_alert_recheck(_sid uuid,_lease uuid) RETURNS text
      LANGUAGE sql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT d.provider_url FROM club.footvers_alert_devices d
        JOIN identity.training_mobile_sessions s ON s.device_session_id=d.sid AND s.identity_id=d.actor
          AND s.generation=d.generation AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
        JOIN identity.mobile_identities i ON i.id=d.actor AND i.is_active AND i.role='fan'
        WHERE d.sid=_sid AND d.lease=_lease AND d.leased_until>clock_timestamp()
          AND club.footvers_alert_due(d,d.through_at)
        -- Cancel a contested delivery rather than reading a pre-revocation snapshot.
        FOR SHARE OF d,s,i SKIP LOCKED
      $f$;
      DROP FUNCTION club.footvers_alert_due(uuid,text,timestamptz,timestamptz);
      REVOKE ALL ON FUNCTION club.footvers_alert_due(club.footvers_alert_devices,timestamptz),
        club.footvers_alert_preferences(uuid,bigint,uuid,text,timestamptz,text,text,boolean,boolean,uuid)
        FROM PUBLIC;
      """);

    // Reverting to bundled consent would silently re-enable a muted category.
    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'footvers_alert_preferences_require_forward_recovery'; END $protect$;
      """);
}
