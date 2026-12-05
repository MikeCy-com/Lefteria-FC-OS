using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261205163000_TrainingHubMaterialPushQuietPreference")]
public sealed class TrainingHubMaterialPushQuietPreference : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Academy player only. The client supplies a hash to identify its
      -- existing device, not a destination, recipient, or consent override.
      CREATE FUNCTION hub.mobile_training_material_push_quiet_preference(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _hash text,_operation text,_timezone_name text,_quiet_start_minute integer,_quiet_end_minute integer
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $quiet$
      DECLARE v_subscription uuid;v_last_seen timestamptz;v_enrollment jsonb;
        v_timezone text;v_start integer;v_end integer;v_configured boolean:=false;
      BEGIN
        IF _role IS DISTINCT FROM 'player'
          THEN RAISE EXCEPTION 'training_material_push_quiet_denied' USING ERRCODE='42501'; END IF;
        IF _hash IS NULL OR _hash COLLATE "C" !~ '^[0-9a-f]{64}$'
          OR _operation IS NULL OR _operation NOT IN ('read','set','clear')
          OR (_operation<>'set' AND (_timezone_name IS NOT NULL
            OR _quiet_start_minute IS NOT NULL OR _quiet_end_minute IS NOT NULL))
          OR (_operation='set' AND (NOT hub.training_material_push_timezone_valid(_timezone_name)
            OR _quiet_start_minute IS NULL OR _quiet_start_minute NOT BETWEEN 0 AND 1439
            OR _quiet_end_minute IS NULL OR _quiet_end_minute NOT BETWEEN 0 AND 1439
            OR _quiet_start_minute=_quiet_end_minute))
          THEN RAISE EXCEPTION 'training_material_push_quiet_invalid' USING ERRCODE='22023'; END IF;

        -- The assertion holds the exact currently active identity/session
        -- rows stable through the update. Never require available material:
        -- learners may choose quiet hours before receiving their first item.
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _operation<>'clear' THEN
          v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
          IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
            OR v_enrollment->>'classification_changed' IS DISTINCT FROM 'false'
            THEN RAISE EXCEPTION 'training_material_push_quiet_denied' USING ERRCODE='42501'; END IF;
        END IF;

        -- Existing Academy announcement capability and separate education
        -- consent are both required to read/set. Clear deliberately allows
        -- stale or revoked device capability but never another binding.
        SELECT s.id,s.last_seen_at INTO v_subscription,v_last_seen
          FROM club.mobile_push_subscriptions s JOIN identity.mobile_identities i ON i.id=s.identity_id
          WHERE s.endpoint_hash=_hash AND s.identity_id=_identity
            AND (_operation='clear' OR (s.revoked_at IS NULL
              AND s.last_seen_at>clock_timestamp()-interval '30 days'
              AND NOT coalesce(i.notification_preferences @> '{"administrative":false}'::jsonb,false)))
          FOR SHARE OF s;
        IF NOT FOUND
          THEN RAISE EXCEPTION 'training_material_push_quiet_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_material_push_preferences p
          WHERE p.subscription_id=v_subscription AND p.identity_id=_identity
            AND p.device_session_id=_sid AND p.generation=_generation
            AND (_operation='clear' OR p.enabled) FOR SHARE OF p;
        IF NOT FOUND OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_material_push_quiet_denied' USING ERRCODE='42501'; END IF;

        IF _operation='clear' THEN
          DELETE FROM hub.training_material_push_quiet_hours q
            WHERE q.device_kind='player' AND q.device_id=v_subscription
              AND q.device_session_id=_sid AND q.generation=_generation;
        ELSIF _operation='set' THEN
          INSERT INTO hub.training_material_push_quiet_hours AS q
            (device_kind,device_id,device_session_id,generation,timezone_name,quiet_start_minute,quiet_end_minute)
          VALUES('player',v_subscription,_sid,_generation,_timezone_name,_quiet_start_minute,_quiet_end_minute)
          ON CONFLICT(device_kind,device_id,device_session_id,generation) DO UPDATE SET
            timezone_name=EXCLUDED.timezone_name,quiet_start_minute=EXCLUDED.quiet_start_minute,
            quiet_end_minute=EXCLUDED.quiet_end_minute
          WHERE (q.timezone_name,q.quiet_start_minute,q.quiet_end_minute)
            IS DISTINCT FROM (EXCLUDED.timezone_name,EXCLUDED.quiet_start_minute,EXCLUDED.quiet_end_minute);
          v_timezone:=_timezone_name;v_start:=_quiet_start_minute;v_end:=_quiet_end_minute;v_configured:=true;
        ELSE
          SELECT q.timezone_name,q.quiet_start_minute,q.quiet_end_minute INTO v_timezone,v_start,v_end
            FROM hub.training_material_push_quiet_hours q
            WHERE q.device_kind='player' AND q.device_id=v_subscription
              AND q.device_session_id=_sid AND q.generation=_generation FOR SHARE OF q;
          v_configured:=FOUND;
        END IF;

        -- Fail and roll back any write if waiting for policy crossed the
        -- checked session/device deadline rather than committing stale state.
        IF _expires<=clock_timestamp() OR (_operation<>'clear' AND v_last_seen<=clock_timestamp()-interval '30 days')
          THEN RAISE EXCEPTION 'training_material_push_quiet_denied' USING ERRCODE='42501'; END IF;
        IF NOT v_configured THEN RETURN '{"configured":false}'::jsonb; END IF;
        RETURN jsonb_build_object('configured',true,'timezone_name',v_timezone,
          'quiet_start_minute',v_start,'quiet_end_minute',v_end);
      END $quiet$;
      REVOKE ALL ON FUNCTION hub.mobile_training_material_push_quiet_preference(
        uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Keep configured policy rows; this migration only adds a facade.
      DROP FUNCTION hub.mobile_training_material_push_quiet_preference(
        uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer);
      """);
}
