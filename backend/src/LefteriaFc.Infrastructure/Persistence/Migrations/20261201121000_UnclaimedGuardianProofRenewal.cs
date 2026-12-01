using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Renew only never-claimed, expired or historically misnormalized original guardian reviews.
/// Preserve the prior proof snapshot, require new human attestation and fresh OTP, and fail closed
/// on historic phone mismatch. Previously activated and revoked cases remain excluded.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261201121000_UnclaimedGuardianProofRenewal")]
public sealed class UnclaimedGuardianProofRenewal : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE academy_intake.guardian_proof_review_history (
        registration_id uuid NOT NULL REFERENCES academy_intake.guardian_proof_reviews(registration_id) ON DELETE RESTRICT,
        version integer NOT NULL,
        request_id uuid NOT NULL UNIQUE,
        snapshot jsonb NOT NULL,
        archived_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY(registration_id,version)
      );
      ALTER TABLE academy_intake.guardian_proof_review_history ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON academy_intake.guardian_proof_review_history FROM PUBLIC;
      CREATE TRIGGER guardian_proof_history_immutable
        BEFORE UPDATE OR DELETE ON academy_intake.guardian_proof_review_history
        FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE OR REPLACE FUNCTION academy_intake.guardian_proof_immutable()
      RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $immutable$
      BEGIN
        IF TG_OP='DELETE' THEN
          RAISE EXCEPTION 'guardian_proof_history_immutable' USING ERRCODE='23514';
        END IF;
        -- A restricted renewal is allowed only before the FIRST OTP claim.
        -- Never reopen a revoked review or revive a previously activated lineage.
        IF OLD.status='verified_proof' AND NEW.status='verified_proof' THEN
          IF NEW.registration_id<>OLD.registration_id OR NEW.player_id<>OLD.player_id
            OR NEW.version<>OLD.version+1 OR OLD.version>=99999
            OR NEW.request_id=OLD.request_id OR NEW.case_reference=OLD.case_reference
            OR NEW.reviewed_at<=OLD.reviewed_at OR NEW.revoked_by IS NOT NULL OR NEW.revoked_at IS NOT NULL
            OR NOT EXISTS(SELECT 1 FROM academy_intake.registrations a
              WHERE a.id=OLD.registration_id AND a.status='approved'
                AND a.recorded_by IS NULL
                AND NEW.normalized_phone=identity.canonical_academy_guardian_phone(a.guardian_phone)
                AND (OLD.reviewed_at+interval '90 days'<=clock_timestamp()
                  OR OLD.normalized_phone IS DISTINCT FROM NEW.normalized_phone))
            OR EXISTS(SELECT 1 FROM identity.academy_guardian_otp_claims c
              WHERE c.registration_id=OLD.registration_id)
          THEN RAISE EXCEPTION 'guardian_renewal_not_eligible' USING ERRCODE='23514'; END IF;
          INSERT INTO academy_intake.guardian_proof_review_history(
            registration_id,version,request_id,snapshot)
          VALUES(OLD.registration_id,OLD.version,OLD.request_id,to_jsonb(OLD));
          RETURN NEW;
        END IF;
        IF NEW.registration_id<>OLD.registration_id
          OR NEW.player_id<>OLD.player_id
          OR NEW.normalized_phone<>OLD.normalized_phone
          OR NEW.proof_method<>OLD.proof_method
          OR NEW.case_reference<>OLD.case_reference
          OR NEW.request_id<>OLD.request_id
          OR NEW.reviewed_by<>OLD.reviewed_by
          OR NEW.reviewed_at<>OLD.reviewed_at
          OR OLD.status<>'verified_proof' OR NEW.status<>'revoked'
          OR NEW.version<>OLD.version+1
          OR NEW.revoked_by IS NULL OR NEW.revoked_at IS NULL
        THEN RAISE EXCEPTION 'guardian_proof_update_denied' USING ERRCODE='23514'; END IF;
        RETURN NEW;
      END $immutable$;

      CREATE OR REPLACE FUNCTION identity.admin_academy_guardian_proof(
        _digest text,_operation text,_body jsonb
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $guardian$
      DECLARE
        v_actor uuid; v_role text;
        v_registration uuid;
        v_player varchar(128);
        v_phone text;
        v_method text;
        v_case text;
        v_request uuid;
        v_version int;
        v_required integer;
        v_review academy_intake.guardian_proof_reviews%ROWTYPE;
        v_approval academy_intake.registrations%ROWTYPE;
      BEGIN
        IF _operation NOT IN ('read','verify','revoke')
          OR _body IS NULL OR jsonb_typeof(_body)<>'object'
          OR _body->>'registration_id' IS NULL
          OR _body->>'registration_id' !~*
            '^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$'
          OR (SELECT count(*) FROM jsonb_object_keys(_body))>7
        THEN RAISE EXCEPTION 'guardian_review_request_invalid' USING ERRCODE='22023'; END IF;

        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        -- Only a verified active Academy Super Admin is allowed to attest
        -- or see this restricted case review; managers cannot reach it.
        IF v_role<>'super_admin' THEN
          RAISE EXCEPTION 'guardian_proof_super_admin_only' USING ERRCODE='42501';
        END IF;
        v_registration:=(_body->>'registration_id')::uuid;
        IF v_registration='00000000-0000-0000-0000-000000000000'
        THEN RAISE EXCEPTION 'guardian_registration_invalid' USING ERRCODE='22023'; END IF;
        SELECT * INTO v_approval FROM academy_intake.registrations a
          WHERE a.id=v_registration AND a.organization_id='lefteria_fc_academy';
        IF NOT FOUND OR v_approval.status<>'approved'
          OR v_approval.recorded_by IS NOT NULL
          OR v_approval.onboarded_player_id IS NULL
        THEN RAISE EXCEPTION 'guardian_registration_not_onboarded'
          USING ERRCODE='42501'; END IF;
        SELECT rp.player_id INTO v_player
          FROM academy_intake.registration_placements rp
          JOIN club.players p ON p.id=rp.player_id
            AND p.organization_id=rp.organization_id
          WHERE rp.registration_id=v_registration
            AND rp.organization_id='lefteria_fc_academy'
            AND rp.player_id=v_approval.onboarded_player_id
            AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred;
        IF NOT FOUND THEN RAISE EXCEPTION 'guardian_roster_scope_denied'
          USING ERRCODE='42501'; END IF;

        IF _operation='read' THEN
          IF (SELECT count(*) FROM jsonb_object_keys(_body))<>1
          THEN RAISE EXCEPTION 'guardian_read_invalid' USING ERRCODE='22023'; END IF;
          SELECT * INTO v_review FROM academy_intake.guardian_proof_reviews
            WHERE registration_id=v_registration;
          IF NOT FOUND THEN RETURN jsonb_build_object('registration_id',v_registration,
            'player_id',v_player,'status','not_verified',
            'app_access_enabled',false); END IF;
          RETURN jsonb_build_object('registration_id',v_registration,
            'player_id',v_review.player_id,'status',v_review.status,
            'phone_hint','••••'||right(v_review.normalized_phone,4),
            'proof_method',v_review.proof_method,
            'reviewed_at',v_review.reviewed_at,
            'revoked_at',v_review.revoked_at,'version',v_review.version,
            'renewal_allowed',v_review.status='verified_proof' AND v_review.version<99999
              AND (v_review.reviewed_at+interval '90 days'<=clock_timestamp()
                OR v_review.normalized_phone IS DISTINCT FROM identity.canonical_academy_guardian_phone(v_approval.guardian_phone))
              AND identity.canonical_academy_guardian_phone(v_approval.guardian_phone) IS NOT NULL
              AND NOT EXISTS(SELECT 1 FROM identity.academy_guardian_otp_claims c WHERE c.registration_id=v_registration),
            'app_access_enabled',EXISTS(
              SELECT 1 FROM identity.current_academy_guardian_claims(v_review.normalized_phone) c
              JOIN identity.mobile_identities i ON i.normalized_phone=v_review.normalized_phone
                AND i.role='parent' AND i.is_active
              WHERE c.registration_id=v_registration AND c.player_id=v_player
                AND c.organization_id='lefteria_fc_academy'
                AND v_review.status='verified_proof'));
        END IF;

        IF _operation='verify' THEN
          IF (SELECT count(*) FROM jsonb_object_keys(_body))<>(CASE WHEN _body ? 'renewal_version' THEN 7 ELSE 6 END)
            OR (_body ? 'renewal_version' AND (jsonb_typeof(_body->'renewal_version') IS DISTINCT FROM 'number'
              OR coalesce(_body->>'renewal_version','') !~ '^[1-9][0-9]{0,4}$'))
            OR NOT (_body ?& ARRAY['registration_id','phone','proof_method',
              'case_reference','request_id','attested'])
            OR jsonb_typeof(_body->'attested')<>'boolean'
            OR _body->>'attested'<>'true'
            OR _body->>'request_id' IS NULL
            OR _body->>'request_id' !~*
              '^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$'
          THEN RAISE EXCEPTION 'guardian_review_attestation_required'
            USING ERRCODE='22023'; END IF;
          v_phone:=_body->>'phone';
          v_method:=_body->>'proof_method';
          v_case:=_body->>'case_reference';
          v_request:=(_body->>'request_id')::uuid;
          v_version:=(_body->>'renewal_version')::int;
          IF v_phone IS NULL OR v_phone !~ '^[1-9][0-9]{7,14}$'
            OR v_phone IS DISTINCT FROM identity.canonical_academy_guardian_phone(v_approval.guardian_phone)
            OR v_method NOT IN ('in_person_document','court_guardianship_order')
            OR v_case IS NULL
            OR v_case !~ '^[A-Za-z0-9][A-Za-z0-9_-]{7,63}$'
            OR v_request='00000000-0000-0000-0000-000000000000'
          THEN RAISE EXCEPTION 'guardian_review_identity_mismatch'
            USING ERRCODE='22023'; END IF;

          -- Never let a phone currently assigned to a child, coach or
          -- management identity receive a future guardian access claim.
          IF EXISTS(SELECT 1 FROM identity.mobile_identities i
              WHERE i.normalized_phone=v_phone AND i.is_active
                AND i.role IN ('player','coach','management'))
            OR EXISTS(SELECT 1 FROM identity.canonical_contact_bindings c
              WHERE c.normalized_phone=v_phone AND c.kind='player_own')
          THEN RAISE EXCEPTION 'guardian_phone_role_conflict' USING ERRCODE='23505'; END IF;

          IF NOT EXISTS(SELECT 1 FROM academy_intake.registration_sealed_evidence e
              WHERE e.registration_id=v_registration)
          THEN RAISE EXCEPTION 'guardian_application_evidence_missing'
            USING ERRCODE='42501'; END IF;
          SELECT count(DISTINCT c.consent_kind) INTO v_required
            FROM academy_intake.registration_consents c
            WHERE c.registration_id=v_registration AND c.granted
              AND c.consent_kind IN ('participation','medical_authorization',
                'privacy_notice','liability','financial')
              AND c.revision=(SELECT max(latest.revision)
                FROM academy_intake.registration_consents latest
                WHERE latest.registration_id=v_registration
                  AND latest.consent_kind=c.consent_kind);
          IF v_required<>5 THEN RAISE EXCEPTION 'guardian_current_consent_missing'
            USING ERRCODE='42501'; END IF;

          SELECT * INTO v_review FROM academy_intake.guardian_proof_reviews
            WHERE registration_id=v_registration FOR UPDATE;
          IF FOUND THEN
            IF v_review.request_id=v_request AND v_review.normalized_phone=v_phone
              AND v_review.proof_method=v_method AND v_review.case_reference=v_case
              AND v_review.status='verified_proof'
              AND ((v_version IS NULL AND v_review.version=1) OR v_version=v_review.version-1)
            THEN RETURN jsonb_build_object('registration_id',v_registration,
              'player_id',v_player,'status','verified_proof',
              'version',v_review.version,'app_access_enabled',false,
              'replay',true); END IF;
            IF v_version IS NULL OR v_review.version<>v_version
              OR v_review.status<>'verified_proof' OR v_review.version>=99999
              OR (v_review.reviewed_at+interval '90 days'>clock_timestamp()
                AND v_review.normalized_phone=v_phone)
              OR EXISTS(SELECT 1 FROM identity.academy_guardian_otp_claims c
                WHERE c.registration_id=v_registration)
              OR v_review.case_reference=v_case OR v_review.request_id=v_request
              OR EXISTS(SELECT 1 FROM academy_intake.guardian_proof_review_history h
                WHERE h.request_id=v_request)
            THEN RAISE EXCEPTION 'guardian_renewal_not_eligible' USING ERRCODE='23505'; END IF;
            UPDATE academy_intake.guardian_proof_reviews SET
              normalized_phone=v_phone,proof_method=v_method,case_reference=v_case,
              request_id=v_request,reviewed_by=v_actor,reviewed_at=clock_timestamp(),
              version=v_version+1
              WHERE registration_id=v_registration;
            INSERT INTO academy_intake.guardian_proof_review_events(
              id,registration_id,actor_id,event_type,version)
            VALUES(gen_random_uuid(),v_registration,v_actor,'verified_proof',v_version+1);
            INSERT INTO audit.security_events(
              id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
            VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,
              'admin.academy.guardian.proof.renew','succeeded','lefteria_fc_academy',v_method);
            RETURN jsonb_build_object('registration_id',v_registration,'player_id',v_player,
              'status','verified_proof','version',v_version+1,'app_access_enabled',false,'replay',false);
          END IF;
          IF v_version IS NOT NULL OR EXISTS(
            SELECT 1 FROM academy_intake.guardian_proof_review_history h WHERE h.request_id=v_request)
          THEN RAISE EXCEPTION 'guardian_renewal_not_eligible' USING ERRCODE='23505'; END IF;

          INSERT INTO academy_intake.guardian_proof_reviews(
            registration_id,player_id,normalized_phone,proof_method,case_reference,
            request_id,reviewed_by,status)
          VALUES(v_registration,v_player,v_phone,v_method,v_case,v_request,
            v_actor,'verified_proof');
          INSERT INTO academy_intake.guardian_proof_review_events(
            id,registration_id,actor_id,event_type,version)
          VALUES(gen_random_uuid(),v_registration,v_actor,'verified_proof',1);
          INSERT INTO audit.security_events(
            id,actor_realm,occurred_at,actor_identity_id,action,outcome,
            organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,
            'admin.academy.guardian.proof.verify','succeeded',
            'lefteria_fc_academy',v_method);
          RETURN jsonb_build_object('registration_id',v_registration,
            'player_id',v_player,'status','verified_proof','version',1,
            'app_access_enabled',false,'replay',false);
        END IF;

        IF _operation='revoke' THEN
          IF (SELECT count(*) FROM jsonb_object_keys(_body))<>2
            OR _body->>'version' IS NULL
            OR _body->>'version' !~ '^[0-9]{1,6}$'
          THEN RAISE EXCEPTION 'guardian_review_revocation_invalid'
            USING ERRCODE='22023'; END IF;
          v_version:=(_body->>'version')::int;
          SELECT * INTO v_review FROM academy_intake.guardian_proof_reviews
            WHERE registration_id=v_registration FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'guardian_proof_missing'
            USING ERRCODE='42501'; END IF;
          IF v_review.status<>'verified_proof' OR v_review.version<>v_version
          THEN RAISE EXCEPTION 'guardian_review_changed'
            USING ERRCODE='23505'; END IF;
          UPDATE academy_intake.guardian_proof_reviews
            SET status='revoked',version=v_version+1,
              revoked_at=clock_timestamp(),revoked_by=v_actor
            WHERE registration_id=v_registration;
          INSERT INTO academy_intake.guardian_proof_review_events(
            id,registration_id,actor_id,event_type,version)
          VALUES(gen_random_uuid(),v_registration,v_actor,'revoked',v_version+1);
          INSERT INTO audit.security_events(
            id,actor_realm,occurred_at,actor_identity_id,action,outcome,
            organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,
            'admin.academy.guardian.proof.revoke','succeeded',
            'lefteria_fc_academy','case_review');
          RETURN jsonb_build_object('registration_id',v_registration,
            'player_id',v_player,'status','revoked','version',v_version+1,
            'app_access_enabled',false);
        END IF;
        RAISE EXCEPTION 'guardian_operation_invalid' USING ERRCODE='22023';
      END $guardian$;

      CREATE OR REPLACE FUNCTION identity.has_pending_academy_guardian_proof(
        _phone text,_challenge uuid
      ) RETURNS boolean LANGUAGE sql SECURITY DEFINER STABLE
      SET search_path=pg_catalog,pg_temp AS $eligible$
        SELECT _phone ~ '^[1-9][0-9]{7,14}$'
          AND _challenge IS NOT NULL
          AND NOT EXISTS (
            SELECT 1 FROM identity.mobile_identities blocked
            WHERE blocked.normalized_phone=_phone AND (
              (blocked.role='parent' AND NOT blocked.is_active)
              OR (blocked.is_active AND blocked.role IN ('player','coach','management'))))
          AND NOT EXISTS(
            SELECT 1 FROM identity.canonical_contact_bindings blocked
            WHERE blocked.normalized_phone=_phone AND blocked.kind='player_own')
          AND EXISTS(
            SELECT 1 FROM identity.otp_challenges otp
            JOIN academy_intake.guardian_proof_reviews proof
              ON proof.normalized_phone=otp.normalized_phone
              AND proof.status='verified_proof'
              AND otp.created_at>=proof.reviewed_at
              AND proof.reviewed_at+interval '90 days'>statement_timestamp()
            JOIN academy_intake.registration_placements rp
              ON rp.registration_id=proof.registration_id
              AND rp.player_id=proof.player_id
              AND rp.organization_id='lefteria_fc_academy'
            JOIN academy_intake.registrations application
              ON application.id=proof.registration_id
              AND application.organization_id=rp.organization_id
              AND application.status='approved'
              AND application.onboarded_player_id=proof.player_id
              AND application.recorded_by IS NULL
              AND proof.normalized_phone=identity.canonical_academy_guardian_phone(application.guardian_phone)
            JOIN club.players player
              ON player.id=proof.player_id
              AND player.organization_id=rp.organization_id
              AND player.is_active AND NOT player.is_archived
              AND NOT player.is_transferred
            WHERE otp.id=_challenge AND otp.normalized_phone=_phone
              AND NOT otp.is_consumed
              AND otp.expires_at>statement_timestamp()
              AND EXISTS(SELECT 1 FROM club.roster_import_state WHERE id='initial')
              AND (SELECT count(DISTINCT c.consent_kind)
                FROM academy_intake.registration_consents c
                WHERE c.registration_id=proof.registration_id AND c.granted
                AND c.consent_kind IN ('participation','medical_authorization',
                   'privacy_notice','liability','financial')
                AND c.revision=(SELECT max(latest.revision)
                  FROM academy_intake.registration_consents latest
                  WHERE latest.registration_id=c.registration_id
                    AND latest.consent_kind=c.consent_kind))=5);
      $eligible$;

      CREATE OR REPLACE FUNCTION identity.confirm_academy_guardian_otp(
        _phone text,_challenge uuid,_code_digest bytea
      ) RETURNS integer LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $confirm$
      DECLARE
        v_otp identity.otp_challenges%ROWTYPE;
        v_review record;
        v_added int:=0;
        v_exists boolean;
      BEGIN
        IF _phone IS NULL OR _phone !~ '^[1-9][0-9]{7,14}$'
          OR _challenge IS NULL OR _challenge='00000000-0000-0000-0000-000000000000'
          OR _code_digest IS NULL OR octet_length(_code_digest)<>32
        THEN RAISE EXCEPTION 'guardian_otp_request_invalid' USING ERRCODE='22023'; END IF;
        SELECT * INTO v_otp FROM identity.otp_challenges
          WHERE id=_challenge AND normalized_phone=_phone
          FOR UPDATE;
        IF NOT FOUND OR v_otp.is_consumed OR
          v_otp.expires_at<=clock_timestamp()
          OR v_otp.created_at>clock_timestamp()
          OR v_otp.code_digest IS DISTINCT FROM _code_digest
        THEN RAISE EXCEPTION 'guardian_otp_invalid' USING ERRCODE='42501'; END IF;
        IF NOT identity.has_pending_academy_guardian_proof(_phone,_challenge)
        THEN RETURN 0; END IF;
        FOR v_review IN
          SELECT proof.registration_id,proof.reviewed_at
          FROM academy_intake.guardian_proof_reviews proof
          JOIN academy_intake.registration_placements rp
            ON rp.registration_id=proof.registration_id
            AND rp.player_id=proof.player_id
          WHERE proof.normalized_phone=_phone
            AND proof.status='verified_proof'
            AND proof.reviewed_at<=v_otp.created_at
            AND proof.reviewed_at+interval '90 days'>statement_timestamp()
            AND rp.organization_id='lefteria_fc_academy'
          ORDER BY proof.registration_id
          FOR SHARE OF proof,rp
        LOOP
          IF v_added>=20 THEN
            RAISE EXCEPTION 'guardian_otp_claim_limit' USING ERRCODE='54000'; END IF;
          -- Re-evaluate the exact child and latest consent under current
          -- transaction snapshot. Never broaden the guardian phone match.
          IF NOT EXISTS (
            SELECT 1 FROM academy_intake.registrations application
            JOIN club.players p ON p.id=application.onboarded_player_id
              AND p.organization_id=application.organization_id
            WHERE application.id=v_review.registration_id
              AND application.recorded_by IS NULL
              AND _phone=identity.canonical_academy_guardian_phone(application.guardian_phone)
              AND application.organization_id='lefteria_fc_academy'
              AND application.status='approved'
              AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
              AND (SELECT count(DISTINCT c.consent_kind)
                FROM academy_intake.registration_consents c
                WHERE c.registration_id=application.id AND c.granted
                  AND c.consent_kind IN ('participation','medical_authorization',
                    'privacy_notice','liability','financial')
                  AND c.revision=(SELECT max(last.revision)
                    FROM academy_intake.registration_consents last
                    WHERE last.registration_id=c.registration_id
                      AND last.consent_kind=c.consent_kind))=5)
          THEN CONTINUE; END IF;
          INSERT INTO identity.academy_guardian_otp_claims(
            registration_id,normalized_phone,challenge_id,confirmed_at,expires_at)
          VALUES(v_review.registration_id,_phone,_challenge,clock_timestamp(),
            LEAST(v_review.reviewed_at+interval '90 days',
              clock_timestamp()+interval '90 days'))
          ON CONFLICT (registration_id) DO NOTHING;
          IF FOUND THEN
            v_added:=v_added+1;
            INSERT INTO audit.security_events(
              id,actor_realm,occurred_at,action,outcome,organization_id,reason_code)
            VALUES(gen_random_uuid(),'mobile',clock_timestamp(),
              'mobile.academy.guardian.otp_confirmed','succeeded',
              'lefteria_fc_academy','reviewed_phone');
          END IF;
        END LOOP;
        RETURN v_added;
      END $confirm$;

      CREATE OR REPLACE FUNCTION identity.current_academy_guardian_claims(_phone text)
      RETURNS TABLE(registration_id uuid,player_id varchar(128),
        organization_id varchar(32),team_id varchar(128))
      LANGUAGE sql SECURITY DEFINER STABLE
      SET search_path=pg_catalog,pg_temp AS $current$
        SELECT rp.registration_id,p.id,p.organization_id,p.team_id
        FROM identity.academy_guardian_otp_claims claim
        JOIN academy_intake.guardian_proof_reviews proof
          ON proof.registration_id=claim.registration_id
          AND proof.normalized_phone=claim.normalized_phone
          AND proof.status='verified_proof'
        JOIN academy_intake.registration_placements rp
          ON rp.registration_id=claim.registration_id
          AND rp.player_id=proof.player_id
          AND rp.organization_id='lefteria_fc_academy'
        JOIN academy_intake.registrations application
          ON application.id=rp.registration_id
          AND application.organization_id=rp.organization_id
          AND application.onboarded_player_id=rp.player_id
          AND application.status='approved'
        JOIN club.players p ON p.id=rp.player_id
          AND p.organization_id=rp.organization_id
          AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
        WHERE _phone ~ '^[1-9][0-9]{7,14}$'
          AND claim.normalized_phone=_phone
          AND claim.expires_at>statement_timestamp()
          AND proof.reviewed_at+interval '90 days'>statement_timestamp()
          AND application.recorded_by IS NULL
          AND claim.normalized_phone=identity.canonical_academy_guardian_phone(application.guardian_phone)
          AND EXISTS(SELECT 1 FROM club.roster_import_state WHERE id='initial')
          AND NOT EXISTS(
            SELECT 1 FROM identity.mobile_identities blocked
            WHERE blocked.normalized_phone=_phone
              AND blocked.is_active AND blocked.role IN ('player','coach','management'))
          AND NOT EXISTS(
            SELECT 1 FROM identity.canonical_contact_bindings blocked
            WHERE blocked.normalized_phone=_phone AND blocked.kind='player_own')
          AND (SELECT count(DISTINCT c.consent_kind)
            FROM academy_intake.registration_consents c
            WHERE c.registration_id=rp.registration_id AND c.granted
              AND c.consent_kind IN ('participation','medical_authorization',
                'privacy_notice','liability','financial')
              AND c.revision=(SELECT max(last.revision)
                FROM academy_intake.registration_consents last
                WHERE last.registration_id=c.registration_id
                  AND last.consent_kind=c.consent_kind))=5;
      $current$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM academy_intake.guardian_proof_review_history)
          OR EXISTS(SELECT 1 FROM identity.academy_guardian_otp_claims c
            JOIN academy_intake.registrations a ON a.id=c.registration_id
            WHERE c.normalized_phone IS DISTINCT FROM identity.canonical_academy_guardian_phone(a.guardian_phone))
        THEN RAISE EXCEPTION 'guardian_proof_renewal_requires_forward_recovery'; END IF;
      END $guard$;

      CREATE OR REPLACE FUNCTION academy_intake.guardian_proof_immutable()
      RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $immutable$
      BEGIN
        IF TG_OP='DELETE' THEN
          RAISE EXCEPTION 'guardian_proof_history_immutable' USING ERRCODE='23514';
        END IF;
        IF NEW.registration_id<>OLD.registration_id
          OR NEW.player_id<>OLD.player_id
          OR NEW.normalized_phone<>OLD.normalized_phone
          OR NEW.proof_method<>OLD.proof_method
          OR NEW.case_reference<>OLD.case_reference
          OR NEW.request_id<>OLD.request_id
          OR NEW.reviewed_by<>OLD.reviewed_by
          OR NEW.reviewed_at<>OLD.reviewed_at
          OR OLD.status<>'verified_proof' OR NEW.status<>'revoked'
          OR NEW.version<>OLD.version+1
          OR NEW.revoked_by IS NULL OR NEW.revoked_at IS NULL
        THEN RAISE EXCEPTION 'guardian_proof_update_denied' USING ERRCODE='23514'; END IF;
        RETURN NEW;
      END $immutable$;

      CREATE OR REPLACE FUNCTION identity.admin_academy_guardian_proof(
        _digest text,_operation text,_body jsonb
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $guardian$
      DECLARE
        v_actor uuid; v_role text;
        v_registration uuid;
        v_player varchar(128);
        v_phone text;
        v_method text;
        v_case text;
        v_request uuid;
        v_version int;
        v_required integer;
        v_review academy_intake.guardian_proof_reviews%ROWTYPE;
        v_approval academy_intake.registrations%ROWTYPE;
      BEGIN
        IF _operation NOT IN ('read','verify','revoke')
          OR _body IS NULL OR jsonb_typeof(_body)<>'object'
          OR _body->>'registration_id' IS NULL
          OR _body->>'registration_id' !~*
            '^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$'
          OR (SELECT count(*) FROM jsonb_object_keys(_body))>6
        THEN RAISE EXCEPTION 'guardian_review_request_invalid' USING ERRCODE='22023'; END IF;

        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        -- Only a verified active Academy Super Admin is allowed to attest
        -- or see this restricted case review; managers cannot reach it.
        IF v_role<>'super_admin' THEN
          RAISE EXCEPTION 'guardian_proof_super_admin_only' USING ERRCODE='42501';
        END IF;
        v_registration:=(_body->>'registration_id')::uuid;
        IF v_registration='00000000-0000-0000-0000-000000000000'
        THEN RAISE EXCEPTION 'guardian_registration_invalid' USING ERRCODE='22023'; END IF;
        SELECT * INTO v_approval FROM academy_intake.registrations a
          WHERE a.id=v_registration AND a.organization_id='lefteria_fc_academy';
        IF NOT FOUND OR v_approval.status<>'approved'
          OR v_approval.recorded_by IS NOT NULL
          OR v_approval.onboarded_player_id IS NULL
        THEN RAISE EXCEPTION 'guardian_registration_not_onboarded'
          USING ERRCODE='42501'; END IF;
        SELECT rp.player_id INTO v_player
          FROM academy_intake.registration_placements rp
          JOIN club.players p ON p.id=rp.player_id
            AND p.organization_id=rp.organization_id
          WHERE rp.registration_id=v_registration
            AND rp.organization_id='lefteria_fc_academy'
            AND rp.player_id=v_approval.onboarded_player_id
            AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred;
        IF NOT FOUND THEN RAISE EXCEPTION 'guardian_roster_scope_denied'
          USING ERRCODE='42501'; END IF;

        IF _operation='read' THEN
          IF (SELECT count(*) FROM jsonb_object_keys(_body))<>1
          THEN RAISE EXCEPTION 'guardian_read_invalid' USING ERRCODE='22023'; END IF;
          SELECT * INTO v_review FROM academy_intake.guardian_proof_reviews
            WHERE registration_id=v_registration;
          IF NOT FOUND THEN RETURN jsonb_build_object('registration_id',v_registration,
            'player_id',v_player,'status','not_verified',
            'app_access_enabled',false); END IF;
          RETURN jsonb_build_object('registration_id',v_registration,
            'player_id',v_review.player_id,'status',v_review.status,
            'phone_hint','••••'||right(v_review.normalized_phone,4),
            'proof_method',v_review.proof_method,
            'reviewed_at',v_review.reviewed_at,
            'revoked_at',v_review.revoked_at,'version',v_review.version,
            'app_access_enabled',EXISTS(
              SELECT 1 FROM identity.current_academy_guardian_claims(v_review.normalized_phone) c
              JOIN identity.mobile_identities i ON i.normalized_phone=v_review.normalized_phone
                AND i.role='parent' AND i.is_active
              WHERE c.registration_id=v_registration AND c.player_id=v_player
                AND c.organization_id='lefteria_fc_academy'
                AND v_review.status='verified_proof'));
        END IF;

        IF _operation='verify' THEN
          IF (SELECT count(*) FROM jsonb_object_keys(_body))<>6
            OR NOT (_body ?& ARRAY['registration_id','phone','proof_method',
              'case_reference','request_id','attested'])
            OR jsonb_typeof(_body->'attested')<>'boolean'
            OR _body->>'attested'<>'true'
            OR _body->>'request_id' IS NULL
            OR _body->>'request_id' !~*
              '^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$'
          THEN RAISE EXCEPTION 'guardian_review_attestation_required'
            USING ERRCODE='22023'; END IF;
          v_phone:=_body->>'phone';
          v_method:=_body->>'proof_method';
          v_case:=_body->>'case_reference';
          v_request:=(_body->>'request_id')::uuid;
          IF v_phone IS NULL OR v_phone !~ '^[1-9][0-9]{7,14}$'
            OR v_phone IS DISTINCT FROM identity.canonical_academy_guardian_phone(v_approval.guardian_phone)
            OR v_method NOT IN ('in_person_document','court_guardianship_order')
            OR v_case IS NULL
            OR v_case !~ '^[A-Za-z0-9][A-Za-z0-9_-]{7,63}$'
            OR v_request='00000000-0000-0000-0000-000000000000'
          THEN RAISE EXCEPTION 'guardian_review_identity_mismatch'
            USING ERRCODE='22023'; END IF;

          -- Never let a phone currently assigned to a child, coach or
          -- management identity receive a future guardian access claim.
          IF EXISTS(SELECT 1 FROM identity.mobile_identities i
              WHERE i.normalized_phone=v_phone AND i.is_active
                AND i.role IN ('player','coach','management'))
            OR EXISTS(SELECT 1 FROM identity.canonical_contact_bindings c
              WHERE c.normalized_phone=v_phone AND c.kind='player_own')
          THEN RAISE EXCEPTION 'guardian_phone_role_conflict' USING ERRCODE='23505'; END IF;

          IF NOT EXISTS(SELECT 1 FROM academy_intake.registration_sealed_evidence e
              WHERE e.registration_id=v_registration)
          THEN RAISE EXCEPTION 'guardian_application_evidence_missing'
            USING ERRCODE='42501'; END IF;
          SELECT count(DISTINCT c.consent_kind) INTO v_required
            FROM academy_intake.registration_consents c
            WHERE c.registration_id=v_registration AND c.granted
              AND c.consent_kind IN ('participation','medical_authorization',
                'privacy_notice','liability','financial')
              AND c.revision=(SELECT max(latest.revision)
                FROM academy_intake.registration_consents latest
                WHERE latest.registration_id=v_registration
                  AND latest.consent_kind=c.consent_kind);
          IF v_required<>5 THEN RAISE EXCEPTION 'guardian_current_consent_missing'
            USING ERRCODE='42501'; END IF;

          SELECT * INTO v_review FROM academy_intake.guardian_proof_reviews
            WHERE registration_id=v_registration FOR UPDATE;
          IF FOUND THEN
            IF v_review.request_id=v_request AND v_review.normalized_phone=v_phone
              AND v_review.proof_method=v_method AND v_review.case_reference=v_case
              AND v_review.status='verified_proof'
            THEN RETURN jsonb_build_object('registration_id',v_registration,
              'player_id',v_player,'status','verified_proof',
              'version',v_review.version,'app_access_enabled',false,
              'replay',true); END IF;
            RAISE EXCEPTION 'guardian_review_already_recorded'
              USING ERRCODE='23505';
          END IF;

          INSERT INTO academy_intake.guardian_proof_reviews(
            registration_id,player_id,normalized_phone,proof_method,case_reference,
            request_id,reviewed_by,status)
          VALUES(v_registration,v_player,v_phone,v_method,v_case,v_request,
            v_actor,'verified_proof');
          INSERT INTO academy_intake.guardian_proof_review_events(
            id,registration_id,actor_id,event_type,version)
          VALUES(gen_random_uuid(),v_registration,v_actor,'verified_proof',1);
          INSERT INTO audit.security_events(
            id,actor_realm,occurred_at,actor_identity_id,action,outcome,
            organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,
            'admin.academy.guardian.proof.verify','succeeded',
            'lefteria_fc_academy',v_method);
          RETURN jsonb_build_object('registration_id',v_registration,
            'player_id',v_player,'status','verified_proof','version',1,
            'app_access_enabled',false,'replay',false);
        END IF;

        IF _operation='revoke' THEN
          IF (SELECT count(*) FROM jsonb_object_keys(_body))<>2
            OR _body->>'version' IS NULL
            OR _body->>'version' !~ '^[0-9]{1,6}$'
          THEN RAISE EXCEPTION 'guardian_review_revocation_invalid'
            USING ERRCODE='22023'; END IF;
          v_version:=(_body->>'version')::int;
          SELECT * INTO v_review FROM academy_intake.guardian_proof_reviews
            WHERE registration_id=v_registration FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'guardian_proof_missing'
            USING ERRCODE='42501'; END IF;
          IF v_review.status<>'verified_proof' OR v_review.version<>v_version
          THEN RAISE EXCEPTION 'guardian_review_changed'
            USING ERRCODE='23505'; END IF;
          UPDATE academy_intake.guardian_proof_reviews
            SET status='revoked',version=v_version+1,
              revoked_at=clock_timestamp(),revoked_by=v_actor
            WHERE registration_id=v_registration;
          INSERT INTO academy_intake.guardian_proof_review_events(
            id,registration_id,actor_id,event_type,version)
          VALUES(gen_random_uuid(),v_registration,v_actor,'revoked',v_version+1);
          INSERT INTO audit.security_events(
            id,actor_realm,occurred_at,actor_identity_id,action,outcome,
            organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,
            'admin.academy.guardian.proof.revoke','succeeded',
            'lefteria_fc_academy','case_review');
          RETURN jsonb_build_object('registration_id',v_registration,
            'player_id',v_player,'status','revoked','version',v_version+1,
            'app_access_enabled',false);
        END IF;
        RAISE EXCEPTION 'guardian_operation_invalid' USING ERRCODE='22023';
      END $guardian$;

      CREATE OR REPLACE FUNCTION identity.has_pending_academy_guardian_proof(
        _phone text,_challenge uuid
      ) RETURNS boolean LANGUAGE sql SECURITY DEFINER STABLE
      SET search_path=pg_catalog,pg_temp AS $eligible$
        SELECT _phone ~ '^[1-9][0-9]{7,14}$'
          AND _challenge IS NOT NULL
          AND NOT EXISTS (
            SELECT 1 FROM identity.mobile_identities blocked
            WHERE blocked.normalized_phone=_phone AND (
              (blocked.role='parent' AND NOT blocked.is_active)
              OR (blocked.is_active AND blocked.role IN ('player','coach','management'))))
          AND NOT EXISTS(
            SELECT 1 FROM identity.canonical_contact_bindings blocked
            WHERE blocked.normalized_phone=_phone AND blocked.kind='player_own')
          AND EXISTS(
            SELECT 1 FROM identity.otp_challenges otp
            JOIN academy_intake.guardian_proof_reviews proof
              ON proof.normalized_phone=otp.normalized_phone
              AND proof.status='verified_proof'
              AND otp.created_at>=proof.reviewed_at
              AND proof.reviewed_at+interval '90 days'>statement_timestamp()
            JOIN academy_intake.registration_placements rp
              ON rp.registration_id=proof.registration_id
              AND rp.player_id=proof.player_id
              AND rp.organization_id='lefteria_fc_academy'
            JOIN academy_intake.registrations application
              ON application.id=proof.registration_id
              AND application.organization_id=rp.organization_id
              AND application.status='approved'
              AND application.onboarded_player_id=proof.player_id
            JOIN club.players player
              ON player.id=proof.player_id
              AND player.organization_id=rp.organization_id
              AND player.is_active AND NOT player.is_archived
              AND NOT player.is_transferred
            WHERE otp.id=_challenge AND otp.normalized_phone=_phone
              AND NOT otp.is_consumed
              AND otp.expires_at>statement_timestamp()
              AND EXISTS(SELECT 1 FROM club.roster_import_state WHERE id='initial')
              AND (SELECT count(DISTINCT c.consent_kind)
                FROM academy_intake.registration_consents c
                WHERE c.registration_id=proof.registration_id AND c.granted
                AND c.consent_kind IN ('participation','medical_authorization',
                   'privacy_notice','liability','financial')
                AND c.revision=(SELECT max(latest.revision)
                  FROM academy_intake.registration_consents latest
                  WHERE latest.registration_id=c.registration_id
                    AND latest.consent_kind=c.consent_kind))=5);
      $eligible$;

      CREATE OR REPLACE FUNCTION identity.confirm_academy_guardian_otp(
        _phone text,_challenge uuid,_code_digest bytea
      ) RETURNS integer LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $confirm$
      DECLARE
        v_otp identity.otp_challenges%ROWTYPE;
        v_review record;
        v_added int:=0;
        v_exists boolean;
      BEGIN
        IF _phone IS NULL OR _phone !~ '^[1-9][0-9]{7,14}$'
          OR _challenge IS NULL OR _challenge='00000000-0000-0000-0000-000000000000'
          OR _code_digest IS NULL OR octet_length(_code_digest)<>32
        THEN RAISE EXCEPTION 'guardian_otp_request_invalid' USING ERRCODE='22023'; END IF;
        SELECT * INTO v_otp FROM identity.otp_challenges
          WHERE id=_challenge AND normalized_phone=_phone
          FOR UPDATE;
        IF NOT FOUND OR v_otp.is_consumed OR
          v_otp.expires_at<=clock_timestamp()
          OR v_otp.created_at>clock_timestamp()
          OR v_otp.code_digest IS DISTINCT FROM _code_digest
        THEN RAISE EXCEPTION 'guardian_otp_invalid' USING ERRCODE='42501'; END IF;
        IF NOT identity.has_pending_academy_guardian_proof(_phone,_challenge)
        THEN RETURN 0; END IF;
        FOR v_review IN
          SELECT proof.registration_id,proof.reviewed_at
          FROM academy_intake.guardian_proof_reviews proof
          JOIN academy_intake.registration_placements rp
            ON rp.registration_id=proof.registration_id
            AND rp.player_id=proof.player_id
          WHERE proof.normalized_phone=_phone
            AND proof.status='verified_proof'
            AND proof.reviewed_at<=v_otp.created_at
            AND proof.reviewed_at+interval '90 days'>statement_timestamp()
            AND rp.organization_id='lefteria_fc_academy'
          ORDER BY proof.registration_id
          FOR SHARE OF proof,rp
        LOOP
          IF v_added>=20 THEN
            RAISE EXCEPTION 'guardian_otp_claim_limit' USING ERRCODE='54000'; END IF;
          -- Re-evaluate the exact child and latest consent under current
          -- transaction snapshot. Never broaden the guardian phone match.
          IF NOT EXISTS (
            SELECT 1 FROM academy_intake.registrations application
            JOIN club.players p ON p.id=application.onboarded_player_id
              AND p.organization_id=application.organization_id
            WHERE application.id=v_review.registration_id
              AND application.recorded_by IS NULL
              AND application.organization_id='lefteria_fc_academy'
              AND application.status='approved'
              AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
              AND (SELECT count(DISTINCT c.consent_kind)
                FROM academy_intake.registration_consents c
                WHERE c.registration_id=application.id AND c.granted
                  AND c.consent_kind IN ('participation','medical_authorization',
                    'privacy_notice','liability','financial')
                  AND c.revision=(SELECT max(last.revision)
                    FROM academy_intake.registration_consents last
                    WHERE last.registration_id=c.registration_id
                      AND last.consent_kind=c.consent_kind))=5)
          THEN CONTINUE; END IF;
          INSERT INTO identity.academy_guardian_otp_claims(
            registration_id,normalized_phone,challenge_id,confirmed_at,expires_at)
          VALUES(v_review.registration_id,_phone,_challenge,clock_timestamp(),
            LEAST(v_review.reviewed_at+interval '90 days',
              clock_timestamp()+interval '90 days'))
          ON CONFLICT (registration_id) DO NOTHING;
          IF FOUND THEN
            v_added:=v_added+1;
            INSERT INTO audit.security_events(
              id,actor_realm,occurred_at,action,outcome,organization_id,reason_code)
            VALUES(gen_random_uuid(),'mobile',clock_timestamp(),
              'mobile.academy.guardian.otp_confirmed','succeeded',
              'lefteria_fc_academy','reviewed_phone');
          END IF;
        END LOOP;
        RETURN v_added;
      END $confirm$;

      CREATE OR REPLACE FUNCTION identity.current_academy_guardian_claims(_phone text)
      RETURNS TABLE(registration_id uuid,player_id varchar(128),
        organization_id varchar(32),team_id varchar(128))
      LANGUAGE sql SECURITY DEFINER STABLE
      SET search_path=pg_catalog,pg_temp AS $current$
        SELECT rp.registration_id,p.id,p.organization_id,p.team_id
        FROM identity.academy_guardian_otp_claims claim
        JOIN academy_intake.guardian_proof_reviews proof
          ON proof.registration_id=claim.registration_id
          AND proof.normalized_phone=claim.normalized_phone
          AND proof.status='verified_proof'
        JOIN academy_intake.registration_placements rp
          ON rp.registration_id=claim.registration_id
          AND rp.player_id=proof.player_id
          AND rp.organization_id='lefteria_fc_academy'
        JOIN academy_intake.registrations application
          ON application.id=rp.registration_id
          AND application.organization_id=rp.organization_id
          AND application.onboarded_player_id=rp.player_id
          AND application.status='approved'
        JOIN club.players p ON p.id=rp.player_id
          AND p.organization_id=rp.organization_id
          AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
        WHERE _phone ~ '^[1-9][0-9]{7,14}$'
          AND claim.normalized_phone=_phone
          AND claim.expires_at>statement_timestamp()
          AND proof.reviewed_at+interval '90 days'>statement_timestamp()
          AND application.recorded_by IS NULL
          AND EXISTS(SELECT 1 FROM club.roster_import_state WHERE id='initial')
          AND NOT EXISTS(
            SELECT 1 FROM identity.mobile_identities blocked
            WHERE blocked.normalized_phone=_phone
              AND blocked.is_active AND blocked.role IN ('player','coach','management'))
          AND NOT EXISTS(
            SELECT 1 FROM identity.canonical_contact_bindings blocked
            WHERE blocked.normalized_phone=_phone AND blocked.kind='player_own')
          AND (SELECT count(DISTINCT c.consent_kind)
            FROM academy_intake.registration_consents c
            WHERE c.registration_id=rp.registration_id AND c.granted
              AND c.consent_kind IN ('participation','medical_authorization',
                'privacy_notice','liability','financial')
              AND c.revision=(SELECT max(last.revision)
                FROM academy_intake.registration_consents last
                WHERE last.registration_id=c.registration_id
                  AND last.consent_kind=c.consent_kind))=5;
      $current$;

      DROP TABLE academy_intake.guardian_proof_review_history;
      """);
}
