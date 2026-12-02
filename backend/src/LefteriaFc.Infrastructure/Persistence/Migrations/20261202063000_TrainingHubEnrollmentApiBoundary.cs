using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202063000_TrainingHubEnrollmentApiBoundary")]
public sealed class TrainingHubEnrollmentApiBoundary : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- The trusted application adapter passes only validated token claims.
      -- Both entrypoints independently reauthorize the current learner.
      CREATE FUNCTION hub.read_training_enrollment(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE v_owner constant text:='lefteria_fc_academy';
        v_player text;v_fan uuid;v_policy integer;v_band text;v_position text;
        v_learner uuid;v_enrollment hub.training_enrollments%ROWTYPE;v_legacy boolean;
      BEGIN
        IF _role='player' THEN
          SELECT c.player_id,c.policy_version,c.age_band,c.verified_position
            INTO STRICT v_player,v_policy,v_band,v_position
            FROM hub.resolve_training_academy_classification(_sid,_generation,_identity,
              _phone,_role,_expires,v_owner) c;
          SELECT l.id INTO v_learner FROM hub.training_learners l
            WHERE l.organization_id=v_owner AND l.kind='academy_player' AND l.academy_player_id=v_player FOR SHARE;
          v_legacy:=(hub.inspect_training_academy_legacy(_sid,_generation,_identity,_phone,_role,_expires,v_owner)
            ->>'review_required')::boolean;
        ELSIF _role='fan' THEN
          SELECT c.fan_identity_id,c.policy_version,c.age_band INTO STRICT v_fan,v_policy,v_band
            FROM hub.resolve_training_fan_classification(_sid,_generation,_identity,_phone,_role,_expires,v_owner) c;
          v_position:='all';
          SELECT l.id INTO v_learner FROM hub.training_learners l
            WHERE l.organization_id=v_owner AND l.kind='fan_player' AND l.fan_identity_id=v_fan FOR SHARE;
          v_legacy:=EXISTS(SELECT 1 FROM hub.fan_lesson_schedules s WHERE s.identity_id=v_fan
            AND s.organization_id=v_owner AND s.audience='player')
            OR EXISTS(SELECT 1 FROM hub.fan_learning_completions c WHERE c.identity_id=v_fan
            AND c.organization_id=v_owner AND c.audience='player');
        ELSE RAISE EXCEPTION 'training_enrollment_denied' USING ERRCODE='42501'; END IF;
        IF v_learner IS NOT NULL THEN
          SELECT e.* INTO v_enrollment FROM hub.training_enrollments e WHERE e.learner_id=v_learner FOR SHARE;
          IF FOUND THEN
            RETURN jsonb_build_object('status','enrolled','created',false,
              'learner_id',v_learner,'started_at',v_enrollment.started_at,
              'policy_version',v_enrollment.policy_version,'age_band',v_enrollment.age_band,
              'verified_position',v_enrollment.position,
              'classification_changed',v_enrollment.policy_version<>v_policy
                OR v_enrollment.age_band<>v_band OR v_enrollment.position<>v_position);
          END IF;
        END IF;
        RETURN jsonb_build_object('status',CASE WHEN v_legacy THEN 'legacy_review_required'
          ELSE 'not_started' END,'created',false);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_enrollment_denied' USING ERRCODE='42501';
      END $read$;

      CREATE FUNCTION hub.start_training_enrollment(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $start$
      BEGIN
        IF _role='player' THEN
          RETURN hub.start_training_academy_enrollment(_sid,_generation,_identity,
            _phone,_role,_expires,'lefteria_fc_academy');
        ELSIF _role='fan' THEN
          RETURN hub.start_training_fan_enrollment(_sid,_generation,_identity,
            _phone,_role,_expires,'lefteria_fc_academy');
        END IF;
        RAISE EXCEPTION 'training_enrollment_denied' USING ERRCODE='42501';
      END $start$;
      REVOKE ALL ON FUNCTION hub.read_training_enrollment(uuid,bigint,uuid,text,text,timestamptz),
        hub.start_training_enrollment(uuid,bigint,uuid,text,text,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION hub.start_training_enrollment(uuid,bigint,uuid,text,text,timestamptz);
      DROP FUNCTION hub.read_training_enrollment(uuid,bigint,uuid,text,text,timestamptz);
      """);
}
