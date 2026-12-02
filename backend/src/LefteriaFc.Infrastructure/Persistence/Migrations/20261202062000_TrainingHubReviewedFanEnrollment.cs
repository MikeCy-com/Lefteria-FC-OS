using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202062000_TrainingHubReviewedFanEnrollment")]
public sealed class TrainingHubReviewedFanEnrollment : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- A separate, explicit owner decision is needed for fan onboarding.
      -- No policy or review case is seeded, and no runtime can insert one.
      ALTER TABLE hub.training_age_policies
        ADD COLUMN fan_enrollment_enabled boolean NOT NULL DEFAULT false;
      CREATE TABLE hub.training_fan_age_reviews (
        fan_identity_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE RESTRICT,
        policy_version integer NOT NULL REFERENCES hub.training_age_policies(version) ON DELETE RESTRICT,
        age_band text NOT NULL CHECK(age_band IN ('U6','U8','U10','U12','U14','U16','U18')),
        authorization_kind text NOT NULL CHECK(authorization_kind IN ('reviewed_guardian','reviewed_adult')),
        -- Opaque reference to a separately verified review case, not a document,
        -- guardian phone, identity card, birth date, or self-attested age.
        evidence_reference uuid NOT NULL UNIQUE CHECK(evidence_reference<> '00000000-0000-0000-0000-000000000000'),
        reviewed_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        reviewed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        valid_until timestamptz NOT NULL,
        revoked_at timestamptz,
        PRIMARY KEY(fan_identity_id,policy_version),
        CHECK(isfinite(valid_until) AND valid_until>reviewed_at),
        CHECK(revoked_at IS NULL OR revoked_at>=reviewed_at),
        CHECK(authorization_kind<>'reviewed_adult' OR age_band='U18')
      );
      CREATE TABLE hub.training_fan_review_events (
        id uuid PRIMARY KEY,
        fan_identity_id uuid NOT NULL,
        policy_version integer NOT NULL,
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        event_type text NOT NULL CHECK(event_type IN ('verified','revoked')),
        proof_method text NOT NULL CHECK(proof_method IN ('in_person_document','court_guardianship_order')),
        evidence_reference uuid NOT NULL,
        occurred_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        FOREIGN KEY(fan_identity_id,policy_version)
          REFERENCES hub.training_fan_age_reviews(fan_identity_id,policy_version) ON DELETE RESTRICT,
        UNIQUE(fan_identity_id,policy_version,event_type)
      );
      CREATE TRIGGER training_fan_review_event_immutable
        BEFORE UPDATE OR DELETE ON hub.training_fan_review_events
        FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      ALTER TABLE hub.training_fan_age_reviews ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_fan_review_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_fan_age_reviews,hub.training_fan_review_events FROM PUBLIC;

      -- This consumes only a reviewed eligibility decision. Actual human
      -- age/guardian proof review and withdrawal integration are separate
      -- release blockers; an arbitrary UUID is NOT verification by itself.
      CREATE FUNCTION hub.resolve_training_fan_classification(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_owner text
      ) RETURNS TABLE(fan_identity_id uuid,policy_version integer,age_band text)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $classify$
      DECLARE v_fan uuid;v_policy integer;v_band text;
        v_today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
      BEGIN
        IF _role IS DISTINCT FROM 'fan' THEN
          RAISE EXCEPTION 'training_fan_classification_denied' USING ERRCODE='42501';
        END IF;
        SELECT c.fan_identity_id INTO STRICT v_fan
          FROM hub.resolve_training_session_candidate(_sid,_generation,_identity,
            _phone,_role,_expires,_owner) c
          WHERE c.kind='fan_player' AND c.academy_player_id IS NULL;
        SELECT p.version,r.age_band INTO STRICT v_policy,v_band
          FROM hub.training_age_policies p
          JOIN hub.training_fan_age_reviews r ON r.policy_version=p.version
            AND r.fan_identity_id=v_fan
          JOIN identity.admin_accounts policy_admin ON policy_admin.id=p.reviewed_by
          JOIN identity.admin_organization_grants policy_grant
            ON policy_grant.admin_account_id=policy_admin.id AND policy_grant.organization_id=_owner
          JOIN identity.admin_accounts review_admin ON review_admin.id=r.reviewed_by
          JOIN identity.admin_organization_grants review_grant
            ON review_grant.admin_account_id=review_admin.id AND review_grant.organization_id=_owner
          WHERE p.enabled AND p.fan_enrollment_enabled
            AND v_today BETWEEN p.season_start AND p.season_end
            AND p.reviewed_at<=clock_timestamp()
            AND r.revoked_at IS NULL AND r.reviewed_at<=clock_timestamp()
            AND r.valid_until>clock_timestamp()
            AND EXISTS(SELECT 1 FROM hub.training_fan_review_events e
              WHERE e.fan_identity_id=r.fan_identity_id AND e.policy_version=r.policy_version
                AND e.event_type='verified' AND e.actor_id=r.reviewed_by
                AND e.evidence_reference=r.evidence_reference)
            AND NOT EXISTS(SELECT 1 FROM hub.training_fan_review_events e
              WHERE e.fan_identity_id=r.fan_identity_id AND e.policy_version=r.policy_version
                AND e.event_type='revoked')
            AND policy_admin.is_active AND policy_admin.role='super_admin' AND NOT policy_admin.invite_pending
            AND review_admin.is_active AND review_admin.role='super_admin' AND NOT review_admin.invite_pending
          FOR SHARE OF p,r,policy_admin,policy_grant,review_admin,review_grant;
        PERFORM 1 FROM hub.training_age_policy_bands b WHERE b.policy_version=v_policy FOR SHARE;
        IF (SELECT count(*) FROM hub.training_age_policy_bands b WHERE b.policy_version=v_policy)<>13
          OR NOT EXISTS(SELECT 1 FROM hub.training_age_policy_bands b
            WHERE b.policy_version=v_policy AND b.age_band=v_band)
        THEN RAISE EXCEPTION 'training_fan_classification_denied' USING ERRCODE='42501'; END IF;
        RETURN QUERY SELECT v_fan,v_policy,v_band;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_fan_classification_denied' USING ERRCODE='42501';
      END $classify$;

      CREATE FUNCTION hub.start_training_fan_enrollment(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_owner text
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $enroll$
      DECLARE v_fan uuid;v_policy integer;v_band text;v_learner uuid;
        v_enrollment hub.training_enrollments%ROWTYPE;v_created boolean;
      BEGIN
        -- Always recheck the paid player/both track and age review before
        -- returning even a previously enrolled learner. Renewal cannot
        -- create a new identity or reset an existing Start.
        SELECT c.fan_identity_id,c.policy_version,c.age_band INTO STRICT v_fan,v_policy,v_band
          FROM hub.resolve_training_fan_classification(_sid,_generation,_identity,
            _phone,_role,_expires,_owner) c;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-fan:'||v_fan::text,0));
        SELECT l.id INTO v_learner FROM hub.training_learners l
          WHERE l.organization_id=_owner AND l.kind='fan_player'
            AND l.fan_identity_id=v_fan FOR SHARE;
        IF v_learner IS NOT NULL THEN
          SELECT e.* INTO v_enrollment FROM hub.training_enrollments e
            WHERE e.learner_id=v_learner FOR SHARE;
          IF FOUND THEN
            RETURN jsonb_build_object('status','enrolled','created',false,
              'learner_id',v_learner,'started_at',v_enrollment.started_at,
              'policy_version',v_enrollment.policy_version,'age_band',v_enrollment.age_band,
              'verified_position','all','classification_changed',
              v_enrollment.policy_version<>v_policy OR v_enrollment.age_band<>v_band);
          END IF;
        END IF;
        -- Legacy fan player-track history remains in its existing workflow
        -- pending reconciliation. Parent-only history never enters this track.
        PERFORM 1 FROM hub.fan_lesson_schedules s
          WHERE s.identity_id=v_fan AND s.organization_id=_owner AND s.audience='player' FOR SHARE;
        IF FOUND OR EXISTS(SELECT 1 FROM hub.fan_learning_completions c
          WHERE c.identity_id=v_fan AND c.organization_id=_owner AND c.audience='player')
        THEN RETURN jsonb_build_object('status','legacy_review_required','created',false); END IF;
        IF v_learner IS NULL THEN
          INSERT INTO hub.training_learners(id,organization_id,kind,fan_identity_id)
            VALUES(gen_random_uuid(),_owner,'fan_player',v_fan)
            ON CONFLICT(organization_id,fan_identity_id) DO NOTHING;
          SELECT l.id INTO STRICT v_learner FROM hub.training_learners l
            WHERE l.organization_id=_owner AND l.kind='fan_player' AND l.fan_identity_id=v_fan;
        END IF;
        -- A fan has no verified football position; preference is a later,
        -- separate optional field and cannot become a roster assertion.
        INSERT INTO hub.training_enrollments(learner_id,policy_version,age_band,position)
          VALUES(v_learner,v_policy,v_band,'all') ON CONFLICT(learner_id) DO NOTHING;
        v_created:=FOUND;
        SELECT e.* INTO STRICT v_enrollment FROM hub.training_enrollments e WHERE e.learner_id=v_learner;
        RETURN jsonb_build_object('status','enrolled','created',v_created,
          'learner_id',v_learner,'started_at',v_enrollment.started_at,
          'policy_version',v_enrollment.policy_version,'age_band',v_enrollment.age_band,
          'verified_position','all','classification_changed',false);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_fan_enrollment_denied' USING ERRCODE='42501';
      END $enroll$;
      REVOKE ALL ON FUNCTION
        hub.resolve_training_fan_classification(uuid,bigint,uuid,text,text,timestamptz,text),
        hub.start_training_fan_enrollment(uuid,bigint,uuid,text,text,timestamptz,text)
        FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_fan_age_reviews)
          OR EXISTS(SELECT 1 FROM hub.training_age_policies WHERE fan_enrollment_enabled)
          THEN RAISE EXCEPTION 'training_fan_review_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.start_training_fan_enrollment(uuid,bigint,uuid,text,text,timestamptz,text);
      DROP FUNCTION hub.resolve_training_fan_classification(uuid,bigint,uuid,text,text,timestamptz,text);
      DROP TABLE hub.training_fan_review_events;
      DROP TABLE hub.training_fan_age_reviews;
      ALTER TABLE hub.training_age_policies DROP COLUMN fan_enrollment_enabled;
      """);
}
