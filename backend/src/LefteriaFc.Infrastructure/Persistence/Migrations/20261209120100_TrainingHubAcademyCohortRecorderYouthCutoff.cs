using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209120100_TrainingHubAcademyCohortRecorderYouthCutoff")]
public sealed class TrainingHubAcademyCohortRecorderYouthCutoff : Migration
{
    // Rewrite the existing owner routine in place; preserve its ACL/OID and
    // the opaque public-facing wrapper. No change to queue or provider paths.
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE OR REPLACE FUNCTION hub.record_training_cohort_demand(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $demand$
      DECLARE v_rec jsonb;v_enrollment jsonb;v_unit hub.training_unit_versions%ROWTYPE;
        v_learner uuid;v_week date;v_cutoff boolean;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS DISTINCT FROM 'player'
          THEN RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_delivery_release d
          JOIN identity.admin_accounts a ON a.id=d.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE d.singleton AND d.enabled AND d.cohort_ai_demand_enabled AND d.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF d,a,g;
        IF NOT FOUND OR NOT hub.training_cohort_release_current() THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
        v_cutoff:=hub.training_academy_youth_cutoff_enabled();
        -- Gate the private producer before any recommender/classifier can
        -- take DOB-dependent locks or derive new activity from an adult.
        -- The canonical shared DOB lock remains held through the marker write.
        IF v_cutoff THEN
          IF hub.training_academy_youth_cutoff_adult(_sid,_generation,_identity,_phone,_role,_expires) THEN
            RETURN '{"status":"not_needed"}'::jsonb;
          END IF;
        END IF;
        v_rec:=hub.read_training_passing_recommendation(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_rec->>'status' IS DISTINCT FROM 'optional_practice' OR
          hub.read_training_passing_material(_sid,_generation,_identity,_phone,_role,_expires)->>'status' IS DISTINCT FROM 'no_material'
          THEN RETURN '{"status":"not_needed"}'::jsonb; END IF;
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          OR (v_enrollment->>'classification_changed')::boolean IS DISTINCT FROM false
          THEN RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        SELECT u.* INTO STRICT v_unit FROM hub.training_unit_versions u
          JOIN hub.training_learner_units a ON a.unit_version_id=u.id AND a.learner_id=v_learner
          WHERE a.id=(v_rec->>'assignment_id')::uuid AND u.id=(v_rec->>'unit_version_id')::uuid;
        IF v_unit.policy_version IS DISTINCT FROM (v_enrollment->>'policy_version')::integer
          OR v_unit.age_band IS DISTINCT FROM v_enrollment->>'age_band' OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501'; END IF;
        v_week:=date_trunc('week',clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        IF v_cutoff THEN
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
        END IF;
        -- One signal per learner/week, regardless of retries or topic changes.
        DELETE FROM hub.training_cohort_demand_signals WHERE week_start<v_week AND learner_id=v_learner;
        INSERT INTO hub.training_cohort_demand_signals(learner_id,week_start,policy_version,age_band,locale,focus)
          VALUES(v_learner,v_week,v_unit.policy_version,v_unit.age_band,v_unit.locale,v_rec->>'focus')
          ON CONFLICT(learner_id,week_start) DO NOTHING;
        IF v_cutoff THEN
          -- A lock wait across midnight must roll back both retention and
          -- insertion rather than commit a new signal for an adult.
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
          IF v_week IS DISTINCT FROM date_trunc('week',clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date
            THEN RAISE EXCEPTION 'training_cohort_demand_week_changed' USING ERRCODE='40001'; END IF;
        END IF;
        RETURN '{"status":"recorded"}'::jsonb;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501';
      END $demand$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_delivery_release WHERE academy_youth_cutoff_enabled)
          THEN RAISE EXCEPTION 'training_academy_youth_cutoff_disable_before_rollback';
        END IF;
      END $protect$;
      CREATE OR REPLACE FUNCTION hub.record_training_cohort_demand(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $demand$
      DECLARE v_rec jsonb;v_enrollment jsonb;v_unit hub.training_unit_versions%ROWTYPE;
        v_learner uuid;v_week date;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS DISTINCT FROM 'player'
          THEN RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_delivery_release d
          JOIN identity.admin_accounts a ON a.id=d.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE d.singleton AND d.enabled AND d.cohort_ai_demand_enabled AND d.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF d,a,g;
        IF NOT FOUND OR NOT hub.training_cohort_release_current() THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
        v_rec:=hub.read_training_passing_recommendation(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_rec->>'status' IS DISTINCT FROM 'optional_practice' OR
          hub.read_training_passing_material(_sid,_generation,_identity,_phone,_role,_expires)->>'status' IS DISTINCT FROM 'no_material'
          THEN RETURN '{"status":"not_needed"}'::jsonb; END IF;
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          OR (v_enrollment->>'classification_changed')::boolean IS DISTINCT FROM false
          THEN RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        SELECT u.* INTO STRICT v_unit FROM hub.training_unit_versions u
          JOIN hub.training_learner_units a ON a.unit_version_id=u.id AND a.learner_id=v_learner
          WHERE a.id=(v_rec->>'assignment_id')::uuid AND u.id=(v_rec->>'unit_version_id')::uuid;
        IF v_unit.policy_version IS DISTINCT FROM (v_enrollment->>'policy_version')::integer
          OR v_unit.age_band IS DISTINCT FROM v_enrollment->>'age_band' OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501'; END IF;
        v_week:=date_trunc('week',clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        -- One signal per learner/week, regardless of retries or topic changes.
        DELETE FROM hub.training_cohort_demand_signals WHERE week_start<v_week AND learner_id=v_learner;
        INSERT INTO hub.training_cohort_demand_signals(learner_id,week_start,policy_version,age_band,locale,focus)
          VALUES(v_learner,v_week,v_unit.policy_version,v_unit.age_band,v_unit.locale,v_rec->>'focus')
          ON CONFLICT(learner_id,week_start) DO NOTHING;
        RETURN '{"status":"recorded"}'::jsonb;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501';
      END $demand$;
      """);
}
