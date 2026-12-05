using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204137000_TrainingHubFanMaterialPushRegistration")]
public sealed class TrainingHubFanMaterialPushRegistration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Dedicated educational-only endpoint store. Never register fans in
      -- the club announcement subscription table. Payload-free wakes need
      -- no browser encryption keys, and disabled rows retain no endpoint.
      CREATE TABLE hub.training_fan_material_push_devices(
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
        identity_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE RESTRICT,
        device_session_id uuid NOT NULL REFERENCES identity.training_mobile_sessions(device_session_id) ON DELETE RESTRICT,
        generation bigint NOT NULL CHECK(generation>0),
        endpoint_hash text COLLATE "C" NOT NULL UNIQUE CHECK(endpoint_hash ~ '^[0-9a-f]{64}$'),
        endpoint text CHECK(endpoint IS NULL OR length(endpoint) BETWEEN 24 AND 2048),
        changed_at timestamptz NOT NULL DEFAULT clock_timestamp() CHECK(isfinite(changed_at)),
        CHECK(endpoint IS NULL OR endpoint_hash=encode(sha256(convert_to(endpoint,'UTF8')),'hex'))
      );
      CREATE INDEX training_fan_material_push_owner
        ON hub.training_fan_material_push_devices(identity_id) WHERE endpoint IS NOT NULL;
      ALTER TABLE hub.training_fan_material_push_devices ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_fan_material_push_devices FROM PUBLIC;

      CREATE FUNCTION hub.training_fan_material_push_registration(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _hash text,_enabled boolean,_endpoint text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $registration$
      DECLARE v_device hub.training_fan_material_push_devices%ROWTYPE;v_active boolean;
      BEGIN
        IF _hash IS NULL OR _hash !~ '^[0-9a-f]{64}$'
          OR (_enabled IS DISTINCT FROM true AND _endpoint IS NOT NULL)
          OR (_enabled IS TRUE AND (_endpoint IS NULL OR length(_endpoint) NOT BETWEEN 24 AND 2048
            OR _endpoint !~ '^https://(fcm[.]googleapis[.]com|updates[.]push[.]services[.]mozilla[.]com|web[.]push[.]apple[.]com|[a-z0-9.-]+[.]push[.]apple[.]com|[a-z0-9.-]+[.]notify[.]windows[.]com)/[^[:space:]#]+$'
            OR _endpoint ~ '[[:cntrl:]]'
            OR _hash IS DISTINCT FROM encode(sha256(convert_to(_endpoint,'UTF8')),'hex')))
          THEN RAISE EXCEPTION 'training_fan_push_invalid' USING ERRCODE='22023'; END IF;
        IF _role IS DISTINCT FROM 'fan'
          THEN RAISE EXCEPTION 'training_fan_push_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _enabled IS DISTINCT FROM false THEN
          IF hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires)->>'status'
            IS DISTINCT FROM 'enrolled'
            THEN RAISE EXCEPTION 'training_fan_push_denied' USING ERRCODE='42501'; END IF;
          PERFORM 1 FROM identity.mobile_identities i WHERE i.id=_identity AND i.is_active
            AND NOT coalesce(i.notification_preferences @> '{"administrative":false}'::jsonb,false) FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'training_fan_push_denied' USING ERRCODE='42501'; END IF;
        END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-fan-push:'||_identity::text,0));
        IF _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_fan_push_denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO v_device FROM hub.training_fan_material_push_devices WHERE endpoint_hash=_hash FOR UPDATE;
        IF FOUND AND v_device.identity_id IS DISTINCT FROM _identity
          THEN RAISE EXCEPTION 'training_fan_push_denied' USING ERRCODE='42501'; END IF;
        IF _enabled IS TRUE THEN
          -- A future API must also apply the existing trusted provider URI
          -- policy. The educational service worker uses a separate scope.
          IF EXISTS(SELECT 1 FROM club.mobile_push_subscriptions WHERE endpoint_hash=_hash)
            THEN RAISE EXCEPTION 'training_fan_push_denied' USING ERRCODE='42501'; END IF;
          IF (v_device.id IS NULL OR v_device.endpoint IS NULL) AND
            (SELECT count(*) FROM hub.training_fan_material_push_devices
             WHERE identity_id=_identity AND endpoint IS NOT NULL)>=3
            THEN RAISE EXCEPTION 'training_fan_push_limit' USING ERRCODE='54000'; END IF;
          INSERT INTO hub.training_fan_material_push_devices AS d
            (identity_id,device_session_id,generation,endpoint_hash,endpoint)
          VALUES(_identity,_sid,_generation,_hash,_endpoint)
          ON CONFLICT(endpoint_hash) DO UPDATE SET device_session_id=EXCLUDED.device_session_id,
            generation=EXCLUDED.generation,endpoint=EXCLUDED.endpoint,changed_at=clock_timestamp()
          WHERE d.identity_id=_identity;
          IF NOT FOUND THEN RAISE EXCEPTION 'training_fan_push_denied' USING ERRCODE='42501'; END IF;
        ELSIF _enabled IS FALSE THEN
          -- Permit explicit opt-out even after entitlement/age-review loss.
          UPDATE hub.training_fan_material_push_devices SET endpoint=NULL,changed_at=clock_timestamp()
            WHERE endpoint_hash=_hash AND identity_id=_identity AND endpoint IS NOT NULL;
          RETURN '{"enabled":false}'::jsonb;
        END IF;
        SELECT EXISTS(SELECT 1 FROM hub.training_fan_material_push_devices d
          WHERE d.endpoint_hash=_hash AND d.identity_id=_identity AND d.device_session_id=_sid
            AND d.generation=_generation AND d.endpoint IS NOT NULL
            AND d.changed_at>clock_timestamp()-interval '30 days') INTO v_active;
        RETURN jsonb_build_object('enabled',v_active);
      END $registration$;

      CREATE FUNCTION hub.training_fan_material_push_eligible(_device uuid)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $eligible$
      DECLARE v_session record;v_ack jsonb;
      BEGIN
        SELECT d.identity_id,d.device_session_id,d.generation,s.expires_at,i.normalized_phone
          INTO v_session
          FROM hub.training_fan_material_push_devices d
          JOIN identity.training_mobile_sessions s ON s.device_session_id=d.device_session_id
            AND s.identity_id=d.identity_id AND s.generation=d.generation
          JOIN identity.mobile_identities i ON i.id=d.identity_id
          WHERE d.id=_device AND d.endpoint IS NOT NULL AND d.changed_at>clock_timestamp()-interval '30 days'
            AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp() AND i.is_active AND i.role='fan'
            AND NOT coalesce(i.notification_preferences @> '{"administrative":false}'::jsonb,false);
        IF NOT FOUND THEN RETURN false; END IF;
        v_ack:=hub.training_passing_material_acknowledgment(v_session.device_session_id,
          v_session.generation,v_session.identity_id,v_session.normalized_phone,'fan',v_session.expires_at,
          'read',NULL,NULL,NULL);
        IF v_ack->>'status' IS DISTINCT FROM 'available' OR v_ack->>'acknowledged' IS DISTINCT FROM 'false'
          THEN RETURN false; END IF;
        PERFORM 1 FROM hub.training_fan_material_push_devices d
          JOIN identity.training_mobile_sessions s ON s.device_session_id=d.device_session_id
            AND s.identity_id=d.identity_id AND s.generation=d.generation
          JOIN identity.mobile_identities i ON i.id=d.identity_id
          WHERE d.id=_device AND d.identity_id=v_session.identity_id
            AND d.device_session_id=v_session.device_session_id AND d.generation=v_session.generation
            AND d.endpoint IS NOT NULL AND d.changed_at>clock_timestamp()-interval '30 days'
            AND s.revoked_at IS NULL AND s.expires_at=v_session.expires_at AND s.expires_at>clock_timestamp()
            AND i.is_active AND i.role='fan'
            AND NOT coalesce(i.notification_preferences @> '{"administrative":false}'::jsonb,false)
          FOR SHARE OF d,s,i;
        RETURN FOUND;
      EXCEPTION WHEN insufficient_privilege THEN RETURN false;
      END $eligible$;
      REVOKE ALL ON FUNCTION hub.training_fan_material_push_registration(uuid,bigint,uuid,text,text,timestamptz,text,boolean,text),
        hub.training_fan_material_push_eligible(uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_fan_material_push_devices)
          THEN RAISE EXCEPTION 'training_fan_push_consent_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.training_fan_material_push_eligible(uuid),
        hub.training_fan_material_push_registration(uuid,bigint,uuid,text,text,timestamptz,text,boolean,text);
      DROP TABLE hub.training_fan_material_push_devices;
      """);
}
