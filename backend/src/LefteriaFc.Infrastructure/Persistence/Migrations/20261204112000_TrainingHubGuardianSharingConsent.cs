using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204112000_TrainingHubGuardianSharingConsent")]
public sealed class TrainingHubGuardianSharingConsent : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- This decision is separate from all registration, medical, family
      -- delegation and learning permissions. It never allows a child login
      -- to publish. Only a verified original guardian may opt into a future
      -- guardian-operated, privacy-minimized export workflow.
      CREATE TABLE hub.training_guardian_share_decisions (
        registration_id uuid NOT NULL REFERENCES identity.academy_guardian_otp_claims(registration_id) ON DELETE RESTRICT,
        guardian_identity_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE RESTRICT,
        revision integer NOT NULL CHECK(revision>0),
        policy_version integer NOT NULL CHECK(policy_version=1),
        claim_challenge_id uuid NOT NULL,
        granted boolean NOT NULL,
        request_id uuid NOT NULL UNIQUE CHECK(request_id<>'00000000-0000-0000-0000-000000000000'),
        decided_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY(registration_id,guardian_identity_id,revision)
      );
      ALTER TABLE hub.training_guardian_share_decisions ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_guardian_share_decisions FROM PUBLIC;
      CREATE TRIGGER training_guardian_share_decision_immutable
        BEFORE UPDATE OR DELETE ON hub.training_guardian_share_decisions
        FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.training_guardian_share_consent(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_player text,_operation text,_revision integer,_request uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $consent$
      DECLARE v_registration uuid;v_challenge uuid;
        v_latest hub.training_guardian_share_decisions%ROWTYPE;
        v_replay hub.training_guardian_share_decisions%ROWTYPE;
        v_revision integer;v_granted boolean;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS DISTINCT FROM 'parent' THEN
          RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
        IF _player IS NULL OR length(_player) NOT BETWEEN 1 AND 128
          OR _operation IS NULL OR _operation NOT IN ('read','grant','withdraw')
          OR (_operation='read' AND (_revision IS NOT NULL OR _request IS NOT NULL))
          OR (_operation<>'read' AND (_revision IS NULL OR _revision NOT BETWEEN 0 AND 2147483645 OR
            _request IS NULL OR _request='00000000-0000-0000-0000-000000000000'))
          THEN RAISE EXCEPTION 'training_guardian_share_invalid' USING ERRCODE='22023'; END IF;

        -- A delegated permission, matching surname, or registration phone
        -- alone is insufficient. Recheck the exact human-reviewed OTP claim.
        SELECT c.registration_id,claim.challenge_id INTO STRICT v_registration,v_challenge
          FROM identity.current_academy_guardian_claims(_phone) c
          JOIN identity.academy_guardian_otp_claims claim ON claim.registration_id=c.registration_id
            AND claim.normalized_phone=_phone
          JOIN academy_intake.guardian_proof_reviews proof ON proof.registration_id=c.registration_id
            AND proof.normalized_phone=_phone AND proof.status='verified_proof'
          JOIN club.players p ON p.id=c.player_id AND p.organization_id=c.organization_id
          WHERE c.player_id=_player AND c.organization_id='lefteria_fc_academy'
            AND p.team_type='Academy' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
          FOR SHARE OF claim,proof,p;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-guardian-share:'||v_registration::text||':'||_identity::text,0));
        -- Recheck after a potentially blocking lock; an expired or withdrawn
        -- proof cannot be used to record a new opt-in.
        IF _expires<=clock_timestamp() OR NOT EXISTS(
          SELECT 1 FROM identity.current_academy_guardian_claims(_phone) c
          JOIN identity.academy_guardian_otp_claims claim ON claim.registration_id=c.registration_id
          WHERE c.registration_id=v_registration AND c.player_id=_player
            AND c.organization_id='lefteria_fc_academy' AND claim.challenge_id=v_challenge
            AND claim.expires_at>clock_timestamp())
          THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;

        SELECT d.* INTO v_latest FROM hub.training_guardian_share_decisions d
          WHERE d.registration_id=v_registration AND d.guardian_identity_id=_identity
          ORDER BY d.revision DESC LIMIT 1;
        v_revision:=coalesce(v_latest.revision,0);
        v_granted:=coalesce(v_latest.granted AND v_latest.claim_challenge_id=v_challenge,false);

        IF _operation<>'read' THEN
          SELECT d.* INTO v_replay FROM hub.training_guardian_share_decisions d WHERE d.request_id=_request;
          IF FOUND THEN
            IF v_replay.registration_id<>v_registration OR v_replay.guardian_identity_id<>_identity
              OR v_replay.revision<>_revision+1 OR v_replay.granted<>(_operation='grant')
              OR v_replay.claim_challenge_id<>v_challenge
              THEN RAISE EXCEPTION 'training_guardian_share_conflict' USING ERRCODE='23505'; END IF;
            -- An old grant retry never restores a newer withdrawal.
          ELSE
            IF _revision<>v_revision OR v_revision>=2147483646 THEN
              RAISE EXCEPTION 'training_guardian_share_conflict' USING ERRCODE='23505'; END IF;
            v_revision:=v_revision+1;
            v_granted:=(_operation='grant');
            INSERT INTO hub.training_guardian_share_decisions(registration_id,guardian_identity_id,revision,
              policy_version,claim_challenge_id,granted,request_id)
              VALUES(v_registration,_identity,v_revision,1,v_challenge,v_granted,_request);
          END IF;
        END IF;
        RETURN jsonb_build_object('status',CASE WHEN v_granted THEN 'granted' ELSE 'not_granted' END,
          'revision',v_revision,'policy_version',1);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501';
      END $consent$;
      REVOKE ALL ON FUNCTION hub.training_guardian_share_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,uuid)
        FROM PUBLIC;
      -- No runtime grant, release switch, external sharing or new public API.
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_guardian_share_decisions)
          THEN RAISE EXCEPTION 'training_guardian_share_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.training_guardian_share_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,uuid);
      DROP TABLE hub.training_guardian_share_decisions;
      """);
}
