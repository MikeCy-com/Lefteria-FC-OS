using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261201232000_TrainingHubSessionAuthority")]
public sealed class TrainingHubSessionAuthority : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Private foundation: only a future trusted OTP transaction may register
      -- a session. No runtime execution grant or legacy token backfill here.
      CREATE TABLE identity.training_mobile_sessions (
        device_session_id uuid PRIMARY KEY CHECK(device_session_id<>'00000000-0000-0000-0000-000000000000'),
        identity_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE RESTRICT,
        generation bigint NOT NULL CHECK(generation>0),
        expires_at timestamptz NOT NULL,
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        revoked_at timestamptz,
        CHECK(expires_at>created_at),
        CHECK(revoked_at IS NULL OR revoked_at>=created_at)
      );
      CREATE INDEX training_mobile_sessions_identity
        ON identity.training_mobile_sessions(identity_id,expires_at);
      ALTER TABLE identity.training_mobile_sessions ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON identity.training_mobile_sessions FROM PUBLIC;

      CREATE FUNCTION identity.register_training_mobile_session(
        _sid uuid,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS bigint LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $register$
      BEGIN
        IF _sid IS NULL OR _sid='00000000-0000-0000-0000-000000000000'
          OR _expires IS NULL OR NOT isfinite(_expires) OR _expires<=clock_timestamp()
          OR _expires<>date_trunc('second',_expires)
          OR _phone IS NULL OR _phone !~ '^[1-9][0-9]{7,14}$'
        THEN RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM identity.mobile_identities i
          WHERE i.id=_identity AND i.normalized_phone=_phone AND i.role=_role AND i.is_active
          FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501'; END IF;
        INSERT INTO identity.training_mobile_sessions(device_session_id,identity_id,generation,expires_at)
          VALUES(_sid,_identity,1,_expires);
        RETURN 1;
      EXCEPTION WHEN unique_violation THEN
        RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501';
      END $register$;

      CREATE FUNCTION identity.assert_training_mobile_session(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $assert$
      BEGIN
        IF _expires IS NULL OR NOT isfinite(_expires) OR _expires<=clock_timestamp()
          OR _generation IS NULL OR _generation<1
        THEN RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM identity.mobile_identities i
          WHERE i.id=_identity AND i.normalized_phone=_phone AND i.role=_role AND i.is_active
          FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM identity.training_mobile_sessions s
          WHERE s.device_session_id=_sid AND s.identity_id=_identity
            AND s.generation=_generation AND s.expires_at=_expires
            AND s.expires_at>clock_timestamp() AND s.revoked_at IS NULL
          FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501'; END IF;
      END $assert$;

      CREATE FUNCTION identity.rotate_training_mobile_session(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_target uuid,_target_role text
      ) RETURNS bigint LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $rotate$
      DECLARE v_generation bigint;
      BEGIN
        -- Both identities must belong to the same verified phone; only
        -- the currently selected generation can advance. No expiry extension.
        IF _target IS NULL OR _target=_identity OR _target_role IS NULL OR _target_role=_role
          OR _expires IS NULL OR NOT isfinite(_expires) OR _expires<=clock_timestamp()
        THEN RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM identity.mobile_identities i
          WHERE i.id=_identity AND i.normalized_phone=_phone AND i.role=_role
            AND (i.is_active OR _target_role='fan') FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM identity.mobile_identities i
          WHERE i.id=_target AND i.normalized_phone=_phone AND i.role=_target_role AND i.is_active
          FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501'; END IF;
        UPDATE identity.training_mobile_sessions s SET identity_id=_target,generation=s.generation+1
          WHERE s.device_session_id=_sid AND s.identity_id=_identity
            AND s.generation=_generation AND s.expires_at=_expires
            AND s.expires_at>clock_timestamp() AND s.revoked_at IS NULL
          RETURNING s.generation INTO v_generation;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501'; END IF;
        RETURN v_generation;
      END $rotate$;

      CREATE FUNCTION identity.revoke_training_mobile_session(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $revoke$
      BEGIN
        -- An inactive identity may still log out; a stale generation cannot
        -- revoke a different active selection on the same device.
        PERFORM 1 FROM identity.mobile_identities i
          WHERE i.id=_identity AND i.normalized_phone=_phone AND i.role=_role FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501'; END IF;
        -- Retrying the identical logout after a lost response is harmless.
        -- Never clear the revoked marker or revoke a different generation.
        UPDATE identity.training_mobile_sessions s
          SET revoked_at=coalesce(s.revoked_at,clock_timestamp())
          WHERE s.device_session_id=_sid AND s.identity_id=_identity
            AND s.generation=_generation AND s.expires_at=_expires;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501'; END IF;
      END $revoke$;

      -- Combine live session check and learner candidate resolution in one
      -- transaction. Not yet a complete group/age/enrollment authorization.
      CREATE FUNCTION hub.resolve_training_session_candidate(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_owner text
      ) RETURNS TABLE(kind text,academy_player_id text,fan_identity_id uuid)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $resolve$
      BEGIN
        PERFORM identity.assert_training_mobile_session(
          _sid,_generation,_identity,_phone,_role,_expires);
        RETURN QUERY SELECT c.kind,c.academy_player_id,c.fan_identity_id
          FROM hub.resolve_training_learner_candidate(_identity,_phone,_role,_expires,_owner) c;
      END $resolve$;
      REVOKE ALL ON FUNCTION
        identity.register_training_mobile_session(uuid,uuid,text,text,timestamptz),
        identity.assert_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz),
        identity.rotate_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz,uuid,text),
        identity.revoke_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz),
        hub.resolve_training_session_candidate(uuid,bigint,uuid,text,text,timestamptz,text)
        FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM identity.training_mobile_sessions)
          THEN RAISE EXCEPTION 'training_session_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.resolve_training_session_candidate(uuid,bigint,uuid,text,text,timestamptz,text);
      DROP FUNCTION identity.revoke_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz);
      DROP FUNCTION identity.rotate_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz,uuid,text);
      DROP FUNCTION identity.assert_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz);
      DROP FUNCTION identity.register_training_mobile_session(uuid,uuid,text,text,timestamptz);
      DROP TABLE identity.training_mobile_sessions;
      """);
}
