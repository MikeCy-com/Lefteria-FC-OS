using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Align original registration guardian proof with mobile OTP canonical phone identity.
/// Preserve signed intake, proof history, existing grants and exact-child scope.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261201084000_AcademyGuardianCanonicalPhone")]
public sealed class AcademyGuardianCanonicalPhone : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          CREATE FUNCTION identity.canonical_academy_guardian_phone(_raw text)
          RETURNS text LANGUAGE plpgsql IMMUTABLE STRICT
          SET search_path=pg_catalog,pg_temp AS $phone$
          DECLARE v_digits text;
          BEGIN
            IF length(_raw)>80 OR _raw !~ '^[ ()-]*[+]?[0-9 ()-]+$'
              OR _raw ~ '[^0-9+ ()-]' THEN RETURN NULL; END IF;
            v_digits:=regexp_replace(_raw,'[^0-9]','','g');
            IF length(v_digits)>17 THEN RETURN NULL; END IF;
            IF left(v_digits,2)='00' THEN
              IF strpos(_raw,'+')>0 THEN RETURN NULL; END IF;
              v_digits:=substr(v_digits,3);
            END IF;
            IF length(v_digits)=8 THEN v_digits:='357'||v_digits; END IF;
            IF v_digits !~ '^[1-9][0-9]{7,14}$' THEN RETURN NULL; END IF;
            RETURN v_digits;
          END $phone$;
          REVOKE ALL ON FUNCTION identity.canonical_academy_guardian_phone(text) FROM PUBLIC;
          """);
        migrationBuilder.Sql(OriginalProofSql.Replace(
            "v_phone<>regexp_replace(v_approval.guardian_phone,'[^0-9]','','g')",
            "v_phone IS DISTINCT FROM identity.canonical_academy_guardian_phone(v_approval.guardian_phone)",
            StringComparison.Ordinal));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Never restore a comparison that would strand a newly reviewed local phone.
        migrationBuilder.Sql("""
          DO $guard$ BEGIN
            IF EXISTS (
              SELECT 1 FROM academy_intake.guardian_proof_reviews p
              JOIN academy_intake.registrations a ON a.id=p.registration_id
              WHERE p.normalized_phone IS DISTINCT FROM regexp_replace(a.guardian_phone,'[^0-9]','','g')
                AND p.normalized_phone=identity.canonical_academy_guardian_phone(a.guardian_phone))
            THEN RAISE EXCEPTION 'guardian_phone_normalization_requires_forward_recovery'; END IF;
          END $guard$;
          """);
        migrationBuilder.Sql(OriginalProofSql);
        migrationBuilder.Sql("DROP FUNCTION identity.canonical_academy_guardian_phone(text);");
    }

    // Frozen prior function: CREATE OR REPLACE preserves the reviewed EXECUTE ACL.
    private const string OriginalProofSql = """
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
            'app_access_enabled',false);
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
            OR v_phone<>regexp_replace(v_approval.guardian_phone,'[^0-9]','','g')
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
      """;
}
