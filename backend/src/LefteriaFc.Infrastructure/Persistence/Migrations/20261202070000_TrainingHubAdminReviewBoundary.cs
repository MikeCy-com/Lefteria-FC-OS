using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202070000_TrainingHubAdminReviewBoundary")]
public sealed class TrainingHubAdminReviewBoundary : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Independently approved safeguarding release gate. No row seeded,
      -- no application writer, no implicit activation by an admin request.
      CREATE TABLE hub.training_review_release (
        singleton boolean PRIMARY KEY CHECK(singleton),
        approved_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        approved_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        enabled boolean NOT NULL DEFAULT false
      );
      ALTER TABLE hub.training_review_release ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_review_release FROM PUBLIC;

      CREATE FUNCTION hub.admin_training_review(
        _digest text,_operation text,_identity uuid,_role text,_policy integer,
        _band text,_method text,_case uuid,_player text,_fingerprint text,_attested boolean
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $review$
      DECLARE v_actor uuid;v_admin_role text;v_phone text;v_player text;v_fan uuid;
        v_owner constant text:='lefteria_fc_academy';v_source jsonb;v_enabled boolean;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_admin_role
          FROM club.authorize_admin_football(_digest,v_owner);
        IF v_admin_role<>'super_admin' THEN RAISE EXCEPTION 'training_review_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_review_release g
          JOIN identity.admin_accounts a ON a.id=g.approved_by
          JOIN identity.admin_organization_grants ag ON ag.admin_account_id=a.id AND ag.organization_id=v_owner
          WHERE g.singleton AND g.enabled AND g.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF g,a,ag;
        v_enabled:=FOUND;
        IF _operation='availability' THEN
          IF _identity IS NOT NULL OR _role IS NOT NULL OR _policy IS NOT NULL OR _band IS NOT NULL
            OR _method IS NOT NULL OR _case IS NOT NULL OR _player IS NOT NULL OR _fingerprint IS NOT NULL OR _attested IS NOT NULL
          THEN RAISE EXCEPTION 'training_review_invalid' USING ERRCODE='22023'; END IF;
          RETURN jsonb_build_object('status',CASE WHEN v_enabled THEN 'available' ELSE 'disabled' END);
        END IF;
        IF NOT v_enabled THEN RAISE EXCEPTION 'training_review_disabled' USING ERRCODE='55000'; END IF;
        IF _identity IS NULL OR _identity='00000000-0000-0000-0000-000000000000'
          OR _operation IS NULL OR _operation NOT IN ('fan_read','fan_verify','fan_revoke','legacy_read','legacy_verify')
        THEN RAISE EXCEPTION 'training_review_invalid' USING ERRCODE='22023'; END IF;
        IF _operation IN ('fan_read','fan_verify','fan_revoke') THEN
          IF _role IS DISTINCT FROM 'fan' OR _policy IS NULL OR _policy<1
            OR _player IS NOT NULL OR _fingerprint IS NOT NULL
          THEN RAISE EXCEPTION 'training_review_invalid' USING ERRCODE='22023'; END IF;
          IF _operation='fan_read' THEN
            -- Do not enumerate unrelated or First Team-only Fans. Existing
            -- cases remain inspectable after expiry for withdrawal/review.
            IF NOT EXISTS(SELECT 1 FROM hub.training_fan_age_reviews r
              WHERE r.fan_identity_id=_identity AND r.policy_version=_policy) THEN
              SELECT i.normalized_phone INTO STRICT v_phone FROM identity.mobile_identities i
                WHERE i.id=_identity AND i.role='fan' AND i.is_active FOR SHARE;
              PERFORM hub.resolve_training_learner_candidate(_identity,v_phone,'fan',
                clock_timestamp()+interval '1 minute',v_owner);
            END IF;
            RETURN hub.admin_training_fan_age_review(_digest,'read',_identity,_policy,_band,NULL,_method,_case,_attested);
          ELSIF _operation='fan_revoke' THEN
            RETURN hub.admin_training_fan_age_review(_digest,'revoke',_identity,_policy,_band,NULL,_method,_case,_attested);
          END IF;
          -- Only independently reviewed guardian cases in this first UI.
          -- Adult eligibility awaits the separate approved adult policy.
          SELECT i.normalized_phone INTO STRICT v_phone FROM identity.mobile_identities i
            WHERE i.id=_identity AND i.role='fan' AND i.is_active FOR SHARE;
          PERFORM hub.resolve_training_learner_candidate(_identity,v_phone,'fan',
            clock_timestamp()+interval '1 minute',v_owner);
          RETURN hub.admin_training_fan_age_review(_digest,'verify',_identity,_policy,
            _band,'reviewed_guardian',_method,_case,_attested);
        END IF;
        IF _role IS NULL OR _role NOT IN ('player','fan') OR _policy IS NOT NULL OR _band IS NOT NULL OR _method IS NOT NULL
          THEN RAISE EXCEPTION 'training_review_invalid' USING ERRCODE='22023'; END IF;
        IF _operation='legacy_verify' THEN
          RETURN hub.admin_review_training_legacy(_digest,_identity,_role,_player,_fingerprint,_case,_attested);
        END IF;
        IF _player IS NOT NULL OR _fingerprint IS NOT NULL OR _case IS NOT NULL OR _attested IS NOT NULL
          THEN RAISE EXCEPTION 'training_review_invalid' USING ERRCODE='22023'; END IF;
        SELECT i.normalized_phone INTO STRICT v_phone FROM identity.mobile_identities i
          WHERE i.id=_identity AND i.role=_role AND i.is_active FOR SHARE;
        SELECT c.academy_player_id,c.fan_identity_id INTO STRICT v_player,v_fan
          FROM hub.resolve_training_learner_candidate(_identity,v_phone,_role,
            clock_timestamp()+interval '1 minute',v_owner) c;
        v_source:=hub.training_legacy_snapshot(_identity,_role);
        RETURN v_source||jsonb_build_object('status','snapshot','source_identity_id',_identity,
          'source_role',_role,'academy_player_id',v_player);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_review_denied' USING ERRCODE='42501';
      END $review$;
      REVOKE ALL ON FUNCTION hub.admin_training_review(text,text,uuid,text,integer,text,text,uuid,text,text,boolean) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_review_release)
          THEN RAISE EXCEPTION 'training_review_release_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.admin_training_review(text,text,uuid,text,integer,text,text,uuid,text,text,boolean);
      DROP TABLE hub.training_review_release;
      """);
}
