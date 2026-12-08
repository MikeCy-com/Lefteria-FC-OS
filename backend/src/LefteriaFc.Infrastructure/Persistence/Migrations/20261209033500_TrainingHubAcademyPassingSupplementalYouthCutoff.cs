using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209033500_TrainingHubAcademyPassingSupplementalYouthCutoff")]
public sealed class TrainingHubAcademyPassingSupplementalYouthCutoff : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Private current-session guard, no new feature switch or durable marker.
      CREATE FUNCTION hub.training_academy_passing_supplemental_cutoff(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY INVOKER
        SET search_path=pg_catalog,pg_temp AS $guard$
      DECLARE v_cutoff boolean;
      BEGIN
        IF _role IS DISTINCT FROM 'player' THEN RETURN false; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        BEGIN
          v_cutoff:=hub.training_academy_youth_cutoff_enabled();
        EXCEPTION WHEN object_not_in_prerequisite_state THEN
          RAISE EXCEPTION 'training_passing_supplemental_denied' USING ERRCODE='42501';
        END;
        IF v_cutoff THEN
          -- Acquire #884 shared DOB key before canonical classifier or learner locks.
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
        END IF;
        RETURN v_cutoff;
      END $guard$;
      REVOKE ALL ON FUNCTION hub.training_academy_passing_supplemental_cutoff(
        uuid,bigint,uuid,text,text,timestamptz) FROM PUBLIC;

      CREATE OR REPLACE FUNCTION hub.mobile_training_passing_recommendation(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $recommendation$
      DECLARE v_protected boolean;v_reply jsonb;
      BEGIN
        v_protected:=hub.training_academy_passing_supplemental_cutoff(
          _sid,_generation,_identity,_phone,_role,_expires);
        v_reply:=hub.read_training_passing_recommendation(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_protected THEN
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
          IF _expires<=clock_timestamp()
            THEN RAISE EXCEPTION 'training_passing_supplemental_denied' USING ERRCODE='42501'; END IF;
        END IF;
        RETURN v_reply;
      END $recommendation$;

      CREATE OR REPLACE FUNCTION hub.mobile_training_passing_material(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $material$
      DECLARE v_protected boolean;v_reply jsonb;
      BEGIN
        v_protected:=hub.training_academy_passing_supplemental_cutoff(
          _sid,_generation,_identity,_phone,_role,_expires);
        v_reply:=hub.read_training_passing_material(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_protected THEN
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
          IF _expires<=clock_timestamp()
            THEN RAISE EXCEPTION 'training_passing_supplemental_denied' USING ERRCODE='42501'; END IF;
        END IF;
        RETURN v_reply;
      END $material$;

      CREATE OR REPLACE FUNCTION hub.mobile_training_passing_material_acknowledgment(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_assignment uuid,_unit uuid,_revision uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $ack$
      DECLARE v_protected boolean;v_reply jsonb;
      BEGIN
        v_protected:=hub.training_academy_passing_supplemental_cutoff(
          _sid,_generation,_identity,_phone,_role,_expires);
        v_reply:=hub.training_passing_material_acknowledgment(_sid,_generation,_identity,_phone,_role,_expires,
          _operation,_assignment,_unit,_revision);
        IF v_protected THEN
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
          IF _expires<=clock_timestamp()
            THEN RAISE EXCEPTION 'training_passing_supplemental_denied' USING ERRCODE='42501'; END IF;
        END IF;
        RETURN v_reply;
      END $ack$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_delivery_release WHERE academy_youth_cutoff_enabled)
          THEN RAISE EXCEPTION 'training_academy_passing_supplemental_cutoff_disable_before_rollback';
        END IF;
      END $protect$;
      CREATE OR REPLACE FUNCTION hub.mobile_training_passing_recommendation(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $recommendation$
        SELECT hub.read_training_passing_recommendation(_sid,_generation,_identity,_phone,_role,_expires)
      $recommendation$;

      CREATE OR REPLACE FUNCTION hub.mobile_training_passing_material(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $material$
        SELECT hub.read_training_passing_material(_sid,_generation,_identity,_phone,_role,_expires)
      $material$;

      CREATE OR REPLACE FUNCTION hub.mobile_training_passing_material_acknowledgment(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_assignment uuid,_unit uuid,_revision uuid
      ) RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $ack$
        SELECT hub.training_passing_material_acknowledgment(_sid,_generation,_identity,_phone,_role,_expires,
          _operation,_assignment,_unit,_revision)
      $ack$;
      DROP FUNCTION hub.training_academy_passing_supplemental_cutoff(
        uuid,bigint,uuid,text,text,timestamptz);
      """);
}
