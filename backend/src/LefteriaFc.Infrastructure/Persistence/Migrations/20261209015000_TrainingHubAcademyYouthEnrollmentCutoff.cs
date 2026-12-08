using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209015000_TrainingHubAcademyYouthEnrollmentCutoff")]
public sealed class TrainingHubAcademyYouthEnrollmentCutoff : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE OR REPLACE FUNCTION hub.start_training_enrollment(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $start$
      DECLARE v_result jsonb;v_gate boolean:=false;
      BEGIN
        IF _role='player' THEN
          -- Use the existing tracked session before revealing whether the
          -- reviewed Academy policy is available. The gate is off by default.
          PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
          v_gate:=hub.training_academy_youth_cutoff_enabled();
          IF v_gate THEN
            IF current_setting('transaction_isolation')<>'read committed' THEN
              RAISE EXCEPTION 'training_academy_youth_cutoff_unavailable' USING ERRCODE='55000';
            END IF;
            -- Holds the shared #884 DOB key before classifier tuple locks.
            PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
          END IF;
          v_result:=hub.start_training_academy_enrollment(_sid,_generation,_identity,
            _phone,_role,_expires,'lefteria_fc_academy');
        ELSIF _role='fan' THEN
          v_result:=hub.start_training_fan_enrollment(_sid,_generation,_identity,
            _phone,_role,_expires,'lefteria_fc_academy');
        ELSE RAISE EXCEPTION 'training_enrollment_denied' USING ERRCODE='42501'; END IF;
        IF v_result->>'status'='legacy_review_required' THEN
          v_result:=hub.reconcile_training_legacy(_sid,_generation,_identity,_phone,_role,_expires);
        END IF;
        IF v_gate THEN
          -- Fresh post-classifier, post-reconciliation check. Raising here
          -- rolls back the enrollment, legacy links and cutover side effects
          -- when the request waits across the Cyprus-local birthday boundary.
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
        END IF;
        RETURN v_result;
      END $start$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
      DO $protect$ BEGIN
        IF EXISTS (SELECT 1 FROM hub.training_delivery_release WHERE academy_youth_cutoff_enabled)
          THEN RAISE EXCEPTION 'training_academy_youth_cutoff_disable_before_rollback';
        END IF;
      END $protect$;
      CREATE OR REPLACE FUNCTION hub.start_training_enrollment(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $start$
      DECLARE v_result jsonb;
      BEGIN
        IF _role='player' THEN
          v_result:=hub.start_training_academy_enrollment(_sid,_generation,_identity,
            _phone,_role,_expires,'lefteria_fc_academy');
        ELSIF _role='fan' THEN
          v_result:=hub.start_training_fan_enrollment(_sid,_generation,_identity,
            _phone,_role,_expires,'lefteria_fc_academy');
        ELSE RAISE EXCEPTION 'training_enrollment_denied' USING ERRCODE='42501'; END IF;
        IF v_result->>'status'='legacy_review_required' THEN
          RETURN hub.reconcile_training_legacy(_sid,_generation,_identity,_phone,_role,_expires);
        END IF;
        RETURN v_result;
      END $start$;
      """);
}
