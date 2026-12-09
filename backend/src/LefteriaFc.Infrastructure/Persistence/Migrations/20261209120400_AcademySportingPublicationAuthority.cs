using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Separate, revocable permission for publication of official sporting
/// aggregates. No public API or runtime grant is introduced by this migration.
/// The original verified guardian and a scoped administrator must both agree.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209120400_AcademySportingPublicationAuthority")]
public sealed class AcademySportingPublicationAuthority : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.academy_sporting_publication_consents (
        registration_id uuid NOT NULL REFERENCES identity.academy_guardian_otp_claims(registration_id) ON DELETE RESTRICT,
        guardian_identity_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE RESTRICT,
        claim_challenge_id uuid NOT NULL,
        revision integer NOT NULL CHECK(revision>0),
        policy_version integer NOT NULL CHECK(policy_version=1),
        granted boolean NOT NULL,
        request_id uuid NOT NULL UNIQUE CHECK(request_id<>'00000000-0000-0000-0000-000000000000'),
        decided_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY(registration_id,revision)
      );
      CREATE TABLE club.academy_sporting_publication_reviews (
        player_id varchar(128) COLLATE "C" NOT NULL REFERENCES club.players(id) ON DELETE RESTRICT,
        revision integer NOT NULL CHECK(revision>0),
        consent_request_id uuid REFERENCES club.academy_sporting_publication_consents(request_id) ON DELETE RESTRICT,
        approved_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        request_id uuid NOT NULL UNIQUE CHECK(request_id<>'00000000-0000-0000-0000-000000000000'),
        decided_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY(player_id,revision)
      );
      ALTER TABLE club.academy_sporting_publication_consents ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.academy_sporting_publication_reviews ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.academy_sporting_publication_consents,club.academy_sporting_publication_reviews FROM PUBLIC;
      CREATE TRIGGER sporting_consent_immutable BEFORE UPDATE OR DELETE
        ON club.academy_sporting_publication_consents FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER sporting_consent_no_truncate BEFORE TRUNCATE
        ON club.academy_sporting_publication_consents FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER sporting_review_immutable BEFORE UPDATE OR DELETE
        ON club.academy_sporting_publication_reviews FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER sporting_review_no_truncate BEFORE TRUNCATE
        ON club.academy_sporting_publication_reviews FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- Current original guardian proof, not a delegated calendar/family grant.
      -- Bind the latest decision to the exact original challenge and identity.
      CREATE FUNCTION club.current_academy_sporting_consent(_player text)
      RETURNS uuid LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $current$
        WITH roots AS MATERIALIZED (
          SELECT x.registration_id,c.challenge_id,i.id AS guardian_id
          FROM academy_intake.registration_placements x
          JOIN identity.academy_guardian_otp_claims c ON c.registration_id=x.registration_id
          JOIN identity.mobile_identities i ON i.normalized_phone=c.normalized_phone AND i.role='parent' AND i.is_active
          JOIN club.players p ON p.id=x.player_id AND p.organization_id=x.organization_id
          WHERE x.player_id=_player AND x.organization_id='lefteria_fc_academy'
            AND p.team_type='Academy' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
            AND EXISTS(SELECT 1 FROM identity.current_academy_guardian_claims(c.normalized_phone) g
              WHERE g.registration_id=x.registration_id AND g.player_id=x.player_id AND g.organization_id=x.organization_id)
        )
        SELECT CASE WHEN count(*)=1 THEN
          (array_agg(CASE WHEN decision.granted AND decision.policy_version=1
            AND decision.guardian_identity_id=r.guardian_id AND decision.claim_challenge_id=r.challenge_id
            THEN decision.request_id END))[1] END
        FROM roots r
        LEFT JOIN LATERAL (
          SELECT d.* FROM club.academy_sporting_publication_consents d
          WHERE d.registration_id=r.registration_id ORDER BY d.revision DESC LIMIT 1
        ) decision ON true
      $current$;
      REVOKE ALL ON FUNCTION club.current_academy_sporting_consent(text) FROM PUBLIC;

      CREATE FUNCTION club.academy_sporting_guardian_consent(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _player text,_operation text,_policy integer,_expected integer,_request uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $consent$
      DECLARE v_registration uuid;v_challenge uuid;
        v_latest club.academy_sporting_publication_consents%ROWTYPE;
        v_replay club.academy_sporting_publication_consents%ROWTYPE;
        v_revision integer;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS DISTINCT FROM 'parent' THEN RAISE EXCEPTION 'sporting_consent_denied' USING ERRCODE='42501'; END IF;
        IF _player IS NULL OR length(_player) NOT BETWEEN 1 AND 128
          OR _operation IS NULL OR _operation NOT IN ('read','grant','withdraw')
          OR (_operation='read' AND (_policy IS NOT NULL OR _expected IS NOT NULL OR _request IS NOT NULL))
          OR (_operation<>'read' AND (_policy IS DISTINCT FROM 1 OR _expected IS NULL
            OR _expected NOT BETWEEN 0 AND 2147483645 OR _request IS NULL
            OR _request='00000000-0000-0000-0000-000000000000'))
          THEN RAISE EXCEPTION 'sporting_consent_invalid' USING ERRCODE='22023'; END IF;

        -- The same per-player lock serializes independent staff approval and
        -- guardian withdrawal. Check live authority again after locking.
        PERFORM pg_advisory_xact_lock(hashtextextended('academy-sporting-publication:'||_player,0));
        SELECT g.registration_id,c.challenge_id INTO STRICT v_registration,v_challenge
          FROM identity.current_academy_guardian_claims(_phone) g
          JOIN identity.academy_guardian_otp_claims c ON c.registration_id=g.registration_id AND c.normalized_phone=_phone
          JOIN academy_intake.guardian_proof_reviews proof ON proof.registration_id=g.registration_id
            AND proof.normalized_phone=_phone AND proof.status='verified_proof'
          JOIN club.players p ON p.id=g.player_id AND p.organization_id=g.organization_id
          WHERE g.player_id=_player AND g.organization_id='lefteria_fc_academy'
            AND p.team_type='Academy' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
          FOR SHARE OF c,proof,p;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _expires<=clock_timestamp() OR NOT EXISTS(
          SELECT 1 FROM identity.current_academy_guardian_claims(_phone) g
          JOIN identity.academy_guardian_otp_claims c ON c.registration_id=g.registration_id
          WHERE g.registration_id=v_registration AND g.player_id=_player
            AND g.organization_id='lefteria_fc_academy' AND c.challenge_id=v_challenge
            AND c.expires_at>clock_timestamp())
          THEN RAISE EXCEPTION 'sporting_consent_denied' USING ERRCODE='42501'; END IF;
        SELECT d.* INTO v_latest FROM club.academy_sporting_publication_consents d
          WHERE d.registration_id=v_registration ORDER BY d.revision DESC LIMIT 1;
        v_revision:=coalesce(v_latest.revision,0);
        IF _operation<>'read' THEN
          SELECT d.* INTO v_replay FROM club.academy_sporting_publication_consents d WHERE d.request_id=_request;
          IF FOUND THEN
            IF v_replay.registration_id<>v_registration OR v_replay.guardian_identity_id<>_identity
              OR v_replay.claim_challenge_id<>v_challenge OR v_replay.revision<>_expected+1
              OR v_replay.granted<>(_operation='grant')
              THEN RAISE EXCEPTION 'sporting_consent_conflict' USING ERRCODE='23505'; END IF;
          ELSE
            IF _expected<>v_revision OR v_revision>=2147483646
              THEN RAISE EXCEPTION 'sporting_consent_conflict' USING ERRCODE='23505'; END IF;
            INSERT INTO club.academy_sporting_publication_consents
              (registration_id,guardian_identity_id,claim_challenge_id,revision,policy_version,granted,request_id)
              VALUES(v_registration,_identity,v_challenge,v_revision+1,1,_operation='grant',_request)
              RETURNING revision INTO v_revision;
          END IF;
        END IF;
        RETURN jsonb_build_object('status',CASE WHEN club.current_academy_sporting_consent(_player) IS NOT NULL
          THEN 'granted' ELSE 'not_granted' END,'revision',v_revision,'policy_version',1);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'sporting_consent_denied' USING ERRCODE='42501';
      END $consent$;
      REVOKE ALL ON FUNCTION club.academy_sporting_guardian_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid) FROM PUBLIC;

      -- Existing exact Academy player authority, with an explicit Super Admin
      -- decision tied to the current guardian grant. Staff cannot grant consent.
      CREATE FUNCTION club.admin_academy_sporting_publication(
        _digest text,_player text,_operation text,_expected integer,_consent_revision uuid,_request uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $review$
      DECLARE v_actor uuid;v_current uuid;
        v_latest club.academy_sporting_publication_reviews%ROWTYPE;
        v_replay club.academy_sporting_publication_reviews%ROWTYPE;
        v_revision integer;
      BEGIN
        IF _player IS NULL OR length(_player) NOT BETWEEN 1 AND 128 OR _operation IS NULL
          OR _operation NOT IN ('read','approve','withdraw')
          OR (_operation='read' AND (_expected IS NOT NULL OR _consent_revision IS NOT NULL OR _request IS NOT NULL))
          OR (_operation<>'read' AND (_expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483645
            OR _request IS NULL OR _request='00000000-0000-0000-0000-000000000000'))
          OR (_operation='approve' AND _consent_revision IS NULL)
          OR (_operation='withdraw' AND _consent_revision IS NOT NULL)
          THEN RAISE EXCEPTION 'sporting_publication_invalid' USING ERRCODE='22023'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('academy-sporting-publication:'||_player,0));
        SELECT actor_id INTO STRICT v_actor FROM club.authorize_academy_private_profile(_digest,_player,true);
        IF NOT EXISTS(SELECT 1 FROM identity.admin_accounts a WHERE a.id=v_actor AND a.role='super_admin' AND a.is_active)
          THEN RAISE EXCEPTION 'sporting_publication_denied' USING ERRCODE='42501'; END IF;
        v_current:=club.current_academy_sporting_consent(_player);
        SELECT r.* INTO v_latest FROM club.academy_sporting_publication_reviews r
          WHERE r.player_id=_player ORDER BY r.revision DESC LIMIT 1;
        v_revision:=coalesce(v_latest.revision,0);
        IF _operation<>'read' THEN
          SELECT r.* INTO v_replay FROM club.academy_sporting_publication_reviews r WHERE r.request_id=_request;
          IF FOUND THEN
            IF v_replay.player_id<>_player OR v_replay.approved_by<>v_actor OR v_replay.revision<>_expected+1
              OR v_replay.consent_request_id IS DISTINCT FROM _consent_revision
              THEN RAISE EXCEPTION 'sporting_publication_conflict' USING ERRCODE='23505'; END IF;
          ELSE
            IF _expected<>v_revision OR v_revision>=2147483646
              THEN RAISE EXCEPTION 'sporting_publication_conflict' USING ERRCODE='23505'; END IF;
            IF _operation='approve' AND (v_current IS NULL OR v_current IS DISTINCT FROM _consent_revision)
              THEN RAISE EXCEPTION 'sporting_publication_consent_required' USING ERRCODE='42501'; END IF;
            INSERT INTO club.academy_sporting_publication_reviews(player_id,revision,consent_request_id,approved_by,request_id)
              VALUES(_player,v_revision+1,_consent_revision,v_actor,_request) RETURNING * INTO v_latest;
            v_revision:=v_latest.revision;
            INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
              VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,'admin.academy.sporting_publication.'||_operation,
                'succeeded','lefteria_fc_academy','separate_guardian_publication_consent');
          END IF;
        END IF;
        RETURN jsonb_build_object('revision',v_revision,'consent_revision',v_current,
          'approved',v_current IS NOT NULL AND coalesce(v_latest.consent_request_id=v_current,false));
      END $review$;
      REVOKE ALL ON FUNCTION club.admin_academy_sporting_publication(text,text,text,integer,uuid,uuid) FROM PUBLIC;

      -- Only a current, already published Academy roster identity is eligible.
      -- Reuse the published snapshot readiness boundary and verified public
      -- group scope; do not make a new player public by approving statistics.
      CREATE FUNCTION club.academy_sporting_publication_allowed(_player text)
      RETURNS boolean LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $allowed$
        SELECT EXISTS(
          SELECT 1 FROM club.players p
          JOIN public_sections.current c ON c.id='current'
          JOIN public_sections.snapshots snap ON snap.version=c.snapshot_version
          JOIN public_sections.documents d ON d.snapshot_version=snap.version AND d.kind='player'
            AND d.organization_id=p.organization_id AND d.id=p.id AND d.data_json->>'team_type'='Academy'
          JOIN LATERAL (
            SELECT r.consent_request_id FROM club.academy_sporting_publication_reviews r
            WHERE r.player_id=p.id ORDER BY r.revision DESC LIMIT 1
          ) reviewed ON reviewed.consent_request_id=club.current_academy_sporting_consent(p.id)
          WHERE p.id=_player AND p.organization_id='lefteria_fc_academy'
            AND p.team_type='Academy' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
            AND EXISTS(SELECT 1 FROM public_content.import_state s WHERE s.id='initial' AND s.digest=snap.base_public_digest)
            AND snap.documents_count=(SELECT count(*) FROM public_sections.documents x WHERE x.snapshot_version=snap.version)
            AND EXISTS(
              SELECT 1 FROM club.academy_group_profiles profile
              JOIN club.academy_group_location_assignments a ON a.organization_id=profile.organization_id AND a.group_id=profile.group_id
              JOIN club.football_cities city ON city.id=a.city_id AND city.is_active
              JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=city.id AND l.is_active
              WHERE profile.organization_id=p.organization_id AND profile.is_public
                AND (p.primary_academy_group_id=profile.group_id OR EXISTS(
                  SELECT 1 FROM club.player_academy_groups m WHERE m.organization_id=p.organization_id
                    AND m.player_id=p.id AND m.academy_group_id=profile.group_id))
                AND jsonb_typeof(d.data_json->'academy_group_ids')='array'
                AND d.data_json->'academy_group_ids' ? profile.group_id))
      $allowed$;
      REVOKE ALL ON FUNCTION club.academy_sporting_publication_allowed(text) FROM PUBLIC;

      CREATE FUNCTION club.read_approved_academy_official_statistics(_player text,_season_id text)
      RETURNS jsonb LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $read$
        SELECT CASE WHEN club.academy_sporting_publication_allowed(_player)
          THEN club.academy_verified_official_statistics(_player,_season_id) END
      $read$;
      REVOKE ALL ON FUNCTION club.read_approved_academy_official_statistics(text,text) FROM PUBLIC;
      -- No application grants or public endpoint until release review.
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM club.academy_sporting_publication_consents)
          OR EXISTS(SELECT 1 FROM club.academy_sporting_publication_reviews)
          THEN RAISE EXCEPTION 'academy_sporting_publication_evidence_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION club.read_approved_academy_official_statistics(text,text);
      DROP FUNCTION club.academy_sporting_publication_allowed(text);
      DROP FUNCTION club.admin_academy_sporting_publication(text,text,text,integer,uuid,uuid);
      DROP FUNCTION club.academy_sporting_guardian_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid);
      DROP FUNCTION club.current_academy_sporting_consent(text);
      DROP TABLE club.academy_sporting_publication_reviews;
      DROP TABLE club.academy_sporting_publication_consents;
      """);
}
