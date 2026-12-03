using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203080000_TrainingHubProspectiveClassification")]
public sealed class TrainingHubProspectiveClassification : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Enrollment(true));
        migrationBuilder.Sql(Transition);
        migrationBuilder.Sql(Delivery(true));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          DO $protect$ BEGIN
            IF EXISTS (
              SELECT 1 FROM hub.training_learner_units a
              JOIN hub.training_unit_versions v ON v.id=a.unit_version_id
              JOIN hub.training_enrollments e ON e.learner_id=a.learner_id
              WHERE (v.policy_version,v.age_band,v.position)<>(e.policy_version,e.age_band,e.position))
            THEN RAISE EXCEPTION 'training_classification_history_requires_forward_recovery'; END IF;
          END $protect$;
          """);
        migrationBuilder.Sql(Delivery(false));
        migrationBuilder.Sql(Enrollment(false));
        migrationBuilder.Sql("DROP FUNCTION hub.release_training_reclassified_unit(uuid,bigint,uuid,text,text,timestamptz,text)");
    }

    internal static string Enrollment(bool prospective) => EnrollmentTemplate.Replace("@@EFFECTIVE@@",
        prospective ? EffectiveClassification : "", StringComparison.Ordinal)
        .Replace("@@EFFECTIVE_DECLARATION@@",
            prospective ? "        v_effective_policy integer;v_effective_band text;v_effective_position text;" : "", StringComparison.Ordinal)
        .Replace("@@ENROLLED_POLICY@@",prospective ? "v_effective_policy" : "v_enrollment.policy_version",StringComparison.Ordinal)
        .Replace("@@ENROLLED_BAND@@",prospective ? "v_effective_band" : "v_enrollment.age_band",StringComparison.Ordinal)
        .Replace("@@ENROLLED_POSITION@@",prospective ? "v_effective_position" : "v_enrollment.position",StringComparison.Ordinal);

    internal static string Delivery(bool prospective) => DeliveryTemplate.Replace("@@TRANSITION@@",
        prospective ? "        IF _operation='release' THEN\n"
            + "          RETURN hub.release_training_reclassified_unit(_sid,_generation,_identity,_phone,_role,_expires,_locale);\n"
            + "        END IF;" : "", StringComparison.Ordinal);

    private const string EffectiveClassification = """
            -- The original enrollment is immutable. Classification effective
            -- at the latest released unit is derived from its pinned revision.
            SELECT v.policy_version,v.age_band,v.position
              INTO v_effective_policy,v_effective_band,v_effective_position
              FROM hub.training_learner_units a JOIN hub.training_unit_versions v ON v.id=a.unit_version_id
              WHERE a.learner_id=v_learner ORDER BY a.unit_number DESC LIMIT 1;
            IF NOT FOUND THEN
              v_effective_policy:=v_enrollment.policy_version;
              v_effective_band:=v_enrollment.age_band;
              v_effective_position:=v_enrollment.position;
            END IF;
""";

    internal const string Transition = """
      -- Only the default-closed mobile facade can call this helper.
      CREATE FUNCTION hub.release_training_reclassified_unit(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,_locale text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $transition$
      DECLARE v_before jsonb;v_after jsonb;v_learner uuid;
        v_previous hub.training_learner_units%ROWTYPE;v_old hub.training_unit_versions%ROWTYPE;
        v_next hub.training_unit_versions%ROWTYPE;v_policy integer;v_band text;v_position text;
        v_candidate uuid;v_now timestamptz;v_result jsonb;
      BEGIN
        v_before:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_before->>'status' IS DISTINCT FROM 'enrolled'
          THEN RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501'; END IF;
        IF (v_before->>'classification_changed')::boolean IS FALSE THEN
          RETURN hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,'release',_locale,NULL,NULL);
        END IF;
        v_learner:=(v_before->>'learner_id')::uuid;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-learner-unit:'||v_learner::text,0));
        v_after:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_after->>'status' IS DISTINCT FROM 'enrolled'
          OR (v_after->>'learner_id')::uuid IS DISTINCT FROM v_learner
          THEN RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501'; END IF;
        IF (v_after->>'classification_changed')::boolean IS FALSE THEN
          RETURN hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,'release',_locale,NULL,NULL);
        END IF;
        SELECT * INTO v_previous FROM hub.training_learner_units
          WHERE learner_id=v_learner ORDER BY unit_number DESC LIMIT 1;
        IF NOT FOUND THEN RETURN jsonb_build_object('status','classification_review_required'); END IF;
        SELECT * INTO STRICT v_old FROM hub.training_unit_versions WHERE id=v_previous.unit_version_id;
        IF _locale<>v_old.locale THEN RETURN jsonb_build_object('status','classification_review_required'); END IF;
        -- Never accept old-category submissions or expose its content. A
        -- reclassified in-flight unit remains held pending reviewed recovery.
        IF clock_timestamp()<v_previous.released_at+interval '168 hours'
          OR NOT EXISTS(SELECT 1 FROM hub.training_unit_lesson_completions c
            JOIN hub.training_unit_assessments g USING (assignment_id,unit_version_id)
            WHERE c.assignment_id=v_previous.id AND c.unit_version_id=v_old.id
              AND g.submitted_at<=clock_timestamp() AND c.completed_at<=g.submitted_at)
        THEN RETURN jsonb_build_object('status','locked'); END IF;
        IF v_previous.unit_number>=520 THEN RETURN jsonb_build_object('status','no_approved_next_unit'); END IF;
        IF _role='player' THEN
          SELECT c.policy_version,c.age_band,c.verified_position INTO STRICT v_policy,v_band,v_position
            FROM hub.resolve_training_academy_classification(_sid,_generation,_identity,_phone,_role,_expires,'lefteria_fc_academy') c;
        ELSIF _role='fan' THEN
          SELECT c.policy_version,c.age_band INTO STRICT v_policy,v_band
            FROM hub.resolve_training_fan_classification(_sid,_generation,_identity,_phone,_role,_expires,'lefteria_fc_academy') c;
          v_position:='all';
        ELSE RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501'; END IF;
        IF (v_policy,v_band,v_position)=(v_old.policy_version,v_old.age_band,v_old.position)
          THEN RAISE EXCEPTION 'training_classification_changed' USING ERRCODE='40001'; END IF;
        -- Match the standard release lock order: learner, legacy source, unit.
        PERFORM pg_advisory_xact_lock(hashtextextended(CASE WHEN _role='player'
          THEN 'training-academy-legacy-source:' ELSE 'training-fan-legacy-source:' END||_identity::text,0));
        PERFORM pg_advisory_xact_lock(hashtextextended('training-unit:'||v_policy||':'||v_band||':'||_locale||':'||
          v_position||':'||(v_previous.unit_number+1),0));
        v_candidate:=hub.current_training_unit_version(v_policy,v_band,_locale,v_position,v_previous.unit_number+1);
        IF v_candidate IS NULL THEN RETURN jsonb_build_object('status','no_approved_next_unit'); END IF;
        SELECT * INTO STRICT v_next FROM hub.training_unit_versions WHERE id=v_candidate;
        PERFORM 1 FROM hub.content WHERE id=v_next.lesson_content_id FOR SHARE;
        IF hub.current_training_unit_version(v_policy,v_band,_locale,v_position,v_previous.unit_number+1)
          IS DISTINCT FROM v_candidate THEN RETURN jsonb_build_object('status','no_approved_next_unit'); END IF;
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501'; END IF;
        INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
          VALUES(v_learner,v_candidate,v_previous.unit_number+1,v_now);
        -- Re-authorize through the same delivery path (including legacy
        -- cutover fences and exact revision checks). Any hold rolls back.
        v_result:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,'read',NULL,NULL,NULL);
        IF v_result->>'status' IS DISTINCT FROM 'released'
          OR (v_result->>'unit_version_id')::uuid IS DISTINCT FROM v_candidate
          THEN RAISE EXCEPTION 'training_classification_changed' USING ERRCODE='40001'; END IF;
        RETURN v_result;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501';
      END $transition$;
      REVOKE ALL ON FUNCTION hub.release_training_reclassified_unit(uuid,bigint,uuid,text,text,timestamptz,text) FROM PUBLIC;
""";

    private const string EnrollmentTemplate = """
      CREATE OR REPLACE FUNCTION hub.read_training_enrollment(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE v_owner constant text:='lefteria_fc_academy';
        v_player text;v_fan uuid;v_policy integer;v_band text;v_position text;
        v_learner uuid;v_enrollment hub.training_enrollments%ROWTYPE;v_legacy boolean;
@@EFFECTIVE_DECLARATION@@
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
@@EFFECTIVE@@
            RETURN jsonb_build_object('status','enrolled','created',false,
              'learner_id',v_learner,'started_at',v_enrollment.started_at,
              'policy_version',@@ENROLLED_POLICY@@,'age_band',@@ENROLLED_BAND@@,
              'verified_position',@@ENROLLED_POSITION@@,
              'classification_changed',@@ENROLLED_POLICY@@<>v_policy
                OR @@ENROLLED_BAND@@<>v_band OR @@ENROLLED_POSITION@@<>v_position);
          END IF;
        END IF;
        RETURN jsonb_build_object('status',CASE WHEN v_legacy THEN 'legacy_review_required'
          ELSE 'not_started' END,'created',false);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_enrollment_denied' USING ERRCODE='42501';
      END $read$;
""";

    private const string DeliveryTemplate = """
      CREATE OR REPLACE FUNCTION hub.mobile_training_delivery(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_locale text,_assignment uuid,_version uuid,_answers jsonb
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $delivery$
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS NULL OR _role NOT IN ('player','fan')
          THEN RAISE EXCEPTION 'training_delivery_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
            AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_delivery_disabled' USING ERRCODE='55000'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('read','release','complete','assessment','submit','advance')
          OR (_operation='release' AND (_locale IS NULL OR _locale NOT IN ('el','en')))
          OR (_operation<>'release' AND _locale IS NOT NULL)
          OR (_operation IN ('read','release') AND (_assignment IS NOT NULL OR _version IS NOT NULL))
          OR (_operation NOT IN ('read','release') AND (_assignment IS NULL OR _version IS NULL))
          OR (_operation<>'submit' AND _answers IS NOT NULL)
          OR (_operation='submit' AND jsonb_typeof(_answers) IS DISTINCT FROM 'array')
        THEN RAISE EXCEPTION 'training_delivery_invalid' USING ERRCODE='22023'; END IF;
@@TRANSITION@@
        IF _operation IN ('read','release','complete') THEN
          RETURN hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,
            _operation,_locale,_assignment,_version);
        ELSIF _operation IN ('assessment','submit') THEN
          RETURN hub.training_unit_assessment(_sid,_generation,_identity,_phone,_role,_expires,
            CASE WHEN _operation='assessment' THEN 'read' ELSE 'submit' END,_assignment,_version,_answers);
        END IF;
        RETURN hub.advance_training_unit(_sid,_generation,_identity,_phone,_role,_expires,_assignment,_version);
      END $delivery$;
""";
}
