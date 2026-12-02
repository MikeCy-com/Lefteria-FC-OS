using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202064000_TrainingHubFanHumanReview")]
public sealed class TrainingHubFanHumanReview : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Restricted operator workflow, not an automatic identity check.
      -- The reviewer must inspect original evidence independently and attest
      -- that it binds the exact Fan identity to an eligible learner/guardian.
      -- Store only the opaque case reference, band and decision, not documents.
      CREATE FUNCTION hub.admin_training_fan_age_review(
        _digest text,_operation text,_fan uuid,_policy integer,_band text,
        _authorization text,_method text,_case uuid,_attested boolean
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $review$
      DECLARE v_actor uuid;v_role text;
        v_owner constant text:='lefteria_fc_academy';
        v_today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        v_end date;v_review hub.training_fan_age_reviews%ROWTYPE;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,v_owner);
        IF v_role<>'super_admin' THEN
          RAISE EXCEPTION 'training_fan_review_denied' USING ERRCODE='42501';
        END IF;
        IF _operation IS NULL OR _operation NOT IN ('read','verify','revoke')
          OR _fan IS NULL OR _fan='00000000-0000-0000-0000-000000000000'
          OR _policy IS NULL OR _policy<1
        THEN RAISE EXCEPTION 'training_fan_review_invalid' USING ERRCODE='22023'; END IF;
        -- Revocation remains possible for a disabled Fan or closed season.
        -- No new approval for an inactive/non-Fan identity.
        PERFORM 1 FROM identity.mobile_identities i
          WHERE i.id=_fan AND i.role='fan' AND (_operation<>'verify' OR i.is_active)
          FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_fan_review_denied' USING ERRCODE='42501'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-fan-review:'||_fan::text||':'||_policy::text,0));
        SELECT r.* INTO v_review FROM hub.training_fan_age_reviews r
          WHERE r.fan_identity_id=_fan AND r.policy_version=_policy FOR UPDATE;
        IF _operation='read' THEN
          IF _band IS NOT NULL OR _authorization IS NOT NULL OR _method IS NOT NULL
            OR _case IS NOT NULL OR _attested IS NOT NULL
          THEN RAISE EXCEPTION 'training_fan_review_invalid' USING ERRCODE='22023'; END IF;
          IF v_review.fan_identity_id IS NULL THEN
            RETURN jsonb_build_object('status','not_reviewed');
          END IF;
        ELSIF _operation='verify' THEN
          IF _attested IS DISTINCT FROM true OR _case IS NULL
            OR _case='00000000-0000-0000-0000-000000000000'
            OR _band IS NULL OR _band NOT IN ('U6','U8','U10','U12','U14','U16','U18')
            OR _authorization IS NULL OR _authorization NOT IN ('reviewed_guardian','reviewed_adult')
            OR _method IS NULL OR _method NOT IN ('in_person_document','court_guardianship_order')
            OR (_authorization='reviewed_adult' AND (_band<>'U18' OR _method<>'in_person_document'))
          THEN RAISE EXCEPTION 'training_fan_review_attestation_required' USING ERRCODE='22023'; END IF;
          SELECT p.season_end INTO STRICT v_end FROM hub.training_age_policies p
            WHERE p.version=_policy AND p.enabled AND p.fan_enrollment_enabled
              AND v_today BETWEEN p.season_start AND p.season_end FOR SHARE;
          IF NOT EXISTS(SELECT 1 FROM hub.training_age_policy_bands b WHERE b.policy_version=_policy AND b.age_band=_band)
            OR (SELECT count(*) FROM hub.training_age_policy_bands b WHERE b.policy_version=_policy)<>13
          THEN RAISE EXCEPTION 'training_fan_review_denied' USING ERRCODE='42501'; END IF;
          IF v_review.fan_identity_id IS NOT NULL THEN
            -- Only an identical, still-current case may be retried.
            -- Revoked decisions cannot be reactivated or overwritten.
            IF v_review.revoked_at IS NOT NULL OR v_review.valid_until<=clock_timestamp()
              OR v_review.evidence_reference<>_case OR v_review.age_band<>_band
              OR v_review.authorization_kind<>_authorization
              OR NOT EXISTS(SELECT 1 FROM hub.training_fan_review_events e
                WHERE e.fan_identity_id=_fan AND e.policy_version=_policy
                  AND e.event_type='verified' AND e.proof_method=_method
                  AND e.evidence_reference=_case)
            THEN RAISE EXCEPTION 'training_fan_review_changed' USING ERRCODE='23505'; END IF;
          ELSE
            INSERT INTO hub.training_fan_age_reviews(fan_identity_id,policy_version,age_band,
              authorization_kind,evidence_reference,reviewed_by,valid_until)
            VALUES(_fan,_policy,_band,_authorization,_case,v_actor,
              ((v_end+1)::timestamp AT TIME ZONE 'Asia/Nicosia'))
            RETURNING * INTO v_review;
            INSERT INTO hub.training_fan_review_events(id,fan_identity_id,policy_version,actor_id,event_type,proof_method,evidence_reference)
            VALUES(gen_random_uuid(),_fan,_policy,v_actor,'verified',_method,_case);
            INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
            VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,
              'admin.training.fan.age.verify','succeeded',v_owner,_method);
          END IF;
        ELSE
          -- Exact case reference prevents stale withdrawal of another case.
          IF _case IS NULL OR _band IS NOT NULL OR _authorization IS NOT NULL
            OR _method IS NOT NULL OR _attested IS NOT NULL
          THEN RAISE EXCEPTION 'training_fan_review_invalid' USING ERRCODE='22023'; END IF;
          IF v_review.fan_identity_id IS NULL OR v_review.evidence_reference<>_case
          THEN RAISE EXCEPTION 'training_fan_review_changed' USING ERRCODE='23505'; END IF;
          IF v_review.revoked_at IS NULL THEN
            UPDATE hub.training_fan_age_reviews r SET revoked_at=clock_timestamp()
              WHERE r.fan_identity_id=_fan AND r.policy_version=_policy RETURNING * INTO v_review;
            INSERT INTO hub.training_fan_review_events(id,fan_identity_id,policy_version,actor_id,event_type,proof_method,evidence_reference)
              SELECT gen_random_uuid(),_fan,_policy,v_actor,'revoked',e.proof_method,_case
              FROM hub.training_fan_review_events e
              WHERE e.fan_identity_id=_fan AND e.policy_version=_policy AND e.event_type='verified';
            IF NOT FOUND THEN RAISE EXCEPTION 'training_fan_review_missing_evidence' USING ERRCODE='42501'; END IF;
            INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
            VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,
              'admin.training.fan.age.revoke','succeeded',v_owner,'withdrawn');
          END IF;
        END IF;
        RETURN jsonb_build_object('status',CASE WHEN v_review.revoked_at IS NOT NULL THEN 'revoked'
          WHEN v_review.valid_until<=clock_timestamp() THEN 'expired' ELSE 'reviewed' END,
          'policy_version',v_review.policy_version,'age_band',v_review.age_band,
          'authorization_kind',v_review.authorization_kind,'reviewed_at',v_review.reviewed_at,
          'valid_until',v_review.valid_until,'revoked_at',v_review.revoked_at);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_fan_review_denied' USING ERRCODE='42501';
      END $review$;
      REVOKE ALL ON FUNCTION hub.admin_training_fan_age_review(text,text,uuid,integer,text,text,text,uuid,boolean) FROM PUBLIC;
      -- No role grants, automatic evidence collection or app activation.
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION hub.admin_training_fan_age_review(text,text,uuid,integer,text,text,text,uuid,boolean);
      """);
}
