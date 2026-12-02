using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261201233000_TrainingHubOtpSessionRegistration")]
public sealed class TrainingHubOtpSessionRegistration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- The OTP table retains only the current challenge for each phone.
      -- Store a unique proof ID, not a foreign key or the OTP digest.
      ALTER TABLE identity.training_mobile_sessions ADD COLUMN otp_challenge_id uuid UNIQUE;
      CREATE FUNCTION identity.register_training_otp_session(
        _challenge uuid,_digest bytea,_sid uuid,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS bigint LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $otp_session$
      DECLARE v_generation bigint;
      BEGIN
        IF _challenge IS NULL OR _digest IS NULL OR octet_length(_digest)<>32
          THEN RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM identity.otp_challenges c
          WHERE c.id=_challenge AND c.normalized_phone=_phone
            AND c.code_digest=_digest AND c.is_consumed
            AND c.created_at<=clock_timestamp() AND c.expires_at>clock_timestamp()
          FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501'; END IF;
        IF EXISTS(SELECT 1 FROM identity.training_mobile_sessions s WHERE s.otp_challenge_id=_challenge)
          THEN RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501'; END IF;
        v_generation:=identity.register_training_mobile_session(_sid,_identity,_phone,_role,_expires);
        UPDATE identity.training_mobile_sessions SET otp_challenge_id=_challenge WHERE device_session_id=_sid;
        RETURN v_generation;
      EXCEPTION WHEN unique_violation THEN
        RAISE EXCEPTION 'training_session_denied' USING ERRCODE='42501';
      END $otp_session$;
      REVOKE ALL ON FUNCTION identity.register_training_otp_session(
        uuid,bytea,uuid,uuid,text,text,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM identity.training_mobile_sessions WHERE otp_challenge_id IS NOT NULL)
          THEN RAISE EXCEPTION 'training_otp_session_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION identity.register_training_otp_session(uuid,bytea,uuid,uuid,text,text,timestamptz);
      ALTER TABLE identity.training_mobile_sessions DROP COLUMN otp_challenge_id;
      """);
}
