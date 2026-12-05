using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204135000_TrainingHubMaterialPushAuthority")]
public sealed class TrainingHubMaterialPushAuthority : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- A device's announcement opt-in is NOT consent to educational push.
      -- Bind separate explicit consent to an existing owned subscription and
      -- exact current Training Hub device session/generation. No URLs stored
      -- here, no sender/lease or runtime grant in this migration.
      CREATE TABLE hub.training_material_push_preferences(
        subscription_id uuid PRIMARY KEY REFERENCES club.mobile_push_subscriptions(id) ON DELETE RESTRICT,
        device_session_id uuid NOT NULL REFERENCES identity.training_mobile_sessions(device_session_id) ON DELETE RESTRICT,
        generation bigint NOT NULL CHECK(generation>0),
        identity_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE RESTRICT,
        enabled boolean NOT NULL,
        changed_at timestamptz NOT NULL DEFAULT clock_timestamp() CHECK(isfinite(changed_at))
      );
      ALTER TABLE hub.training_material_push_preferences ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_material_push_preferences FROM PUBLIC;

      CREATE FUNCTION hub.training_material_push_preference(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _hash text,_enabled boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $pref$
      DECLARE v_sub uuid;v_enabled boolean;
      BEGIN
        IF _hash IS NULL OR _hash !~ '^[0-9a-f]{64}$'
          THEN RAISE EXCEPTION 'training_material_push_invalid' USING ERRCODE='22023'; END IF;
        IF _role IS NULL OR _role NOT IN ('player','fan')
          THEN RAISE EXCEPTION 'training_material_push_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _enabled IS DISTINCT FROM false THEN
          IF hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires)->>'status'
            IS DISTINCT FROM 'enrolled'
            THEN RAISE EXCEPTION 'training_material_push_denied' USING ERRCODE='42501'; END IF;
        END IF;
        SELECT s.id INTO v_sub FROM club.mobile_push_subscriptions s
          JOIN identity.mobile_identities i ON i.id=s.identity_id
          WHERE s.endpoint_hash=_hash AND s.identity_id=_identity
            AND (_enabled IS FALSE OR (s.revoked_at IS NULL
              AND s.last_seen_at>clock_timestamp()-interval '30 days'
              AND NOT coalesce(i.notification_preferences @> '{"administrative":false}'::jsonb,false)))
          FOR SHARE OF s,i;
        IF NOT FOUND OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_material_push_denied' USING ERRCODE='42501'; END IF;
        IF _enabled IS NOT NULL THEN
          -- A fresh explicit opt-in may replace a stale device generation.
          -- Opt-out disables the owned subscription even if eligibility ended.
          INSERT INTO hub.training_material_push_preferences AS p
            (subscription_id,device_session_id,generation,identity_id,enabled)
          VALUES(v_sub,_sid,_generation,_identity,_enabled)
          ON CONFLICT(subscription_id) DO UPDATE SET device_session_id=EXCLUDED.device_session_id,
            generation=EXCLUDED.generation,identity_id=EXCLUDED.identity_id,
            enabled=EXCLUDED.enabled,changed_at=clock_timestamp()
          WHERE (p.device_session_id,p.generation,p.identity_id,p.enabled)
            IS DISTINCT FROM (EXCLUDED.device_session_id,EXCLUDED.generation,EXCLUDED.identity_id,EXCLUDED.enabled);
        END IF;
        SELECT p.enabled INTO v_enabled FROM hub.training_material_push_preferences p
          WHERE p.subscription_id=v_sub AND p.device_session_id=_sid AND p.generation=_generation
            AND p.identity_id=_identity;
        RETURN jsonb_build_object('enabled',coalesce(v_enabled,false));
      END $pref$;

      -- Owner-only candidate check. Does not expose a session credential,
      -- endpoint, learner identity, title, focus or article content. A future
      -- separately approved worker may use this to gate payload-free wakes.
      CREATE FUNCTION hub.training_material_push_eligible(_subscription uuid)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $eligible$
      DECLARE v_session record;v_ack jsonb;
      BEGIN
        SELECT p.device_session_id,p.generation,p.identity_id,i.normalized_phone,i.role,s.expires_at
          INTO v_session
          FROM hub.training_material_push_preferences p
          JOIN identity.training_mobile_sessions s ON s.device_session_id=p.device_session_id
            AND s.identity_id=p.identity_id AND s.generation=p.generation
          JOIN identity.mobile_identities i ON i.id=p.identity_id
          JOIN club.mobile_push_subscriptions d ON d.id=p.subscription_id AND d.identity_id=p.identity_id
          WHERE p.subscription_id=_subscription AND p.enabled AND s.revoked_at IS NULL
            AND s.expires_at>clock_timestamp() AND i.is_active AND i.role IN ('player','fan')
            AND d.revoked_at IS NULL AND d.last_seen_at>clock_timestamp()-interval '30 days'
            AND NOT coalesce(i.notification_preferences @> '{"administrative":false}'::jsonb,false);
        IF NOT FOUND THEN RETURN false; END IF;
        v_ack:=hub.training_passing_material_acknowledgment(v_session.device_session_id,
          v_session.generation,v_session.identity_id,v_session.normalized_phone,v_session.role,v_session.expires_at,
          'read',NULL,NULL,NULL);
        IF v_ack->>'status' IS DISTINCT FROM 'available' OR v_ack->>'acknowledged' IS DISTINCT FROM 'false'
          THEN RETURN false; END IF;
        -- Recheck binding and subscription after the existing live learner
        -- and material authority, including opt-out during selection.
        PERFORM 1 FROM hub.training_material_push_preferences p
          JOIN identity.training_mobile_sessions s ON s.device_session_id=p.device_session_id
            AND s.identity_id=p.identity_id AND s.generation=p.generation
          JOIN identity.mobile_identities i ON i.id=p.identity_id
          JOIN club.mobile_push_subscriptions d ON d.id=p.subscription_id AND d.identity_id=p.identity_id
          WHERE p.subscription_id=_subscription AND p.enabled
            AND p.device_session_id=v_session.device_session_id AND p.generation=v_session.generation
            AND p.identity_id=v_session.identity_id AND s.expires_at=v_session.expires_at
            AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
            AND i.is_active AND i.role=v_session.role
            AND d.revoked_at IS NULL AND d.last_seen_at>clock_timestamp()-interval '30 days'
            AND NOT coalesce(i.notification_preferences @> '{"administrative":false}'::jsonb,false)
          FOR SHARE OF p,s,i,d;
        RETURN FOUND;
      EXCEPTION WHEN insufficient_privilege THEN RETURN false;
      END $eligible$;
      REVOKE ALL ON FUNCTION hub.training_material_push_preference(uuid,bigint,uuid,text,text,timestamptz,text,boolean),
        hub.training_material_push_eligible(uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_material_push_preferences)
          THEN RAISE EXCEPTION 'training_material_push_consent_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.training_material_push_eligible(uuid),
        hub.training_material_push_preference(uuid,bigint,uuid,text,text,timestamptz,text,boolean);
      DROP TABLE hub.training_material_push_preferences;
      """);
}
