using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228001000_FootVersPlayerHandoff")]
public sealed class FootVersPlayerHandoff : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- No backfill and no new account/roster grants. Only digests are retained
      -- for a short live exchange. Durable audit records contain no codes.
      CREATE TABLE identity.footvers_handoffs (
        code_digest bytea PRIMARY KEY CHECK(octet_length(code_digest)=32),
        state_digest bytea NOT NULL CHECK(octet_length(state_digest)=32),
        challenge text COLLATE "C" NOT NULL CHECK(challenge ~ '^[A-Za-z0-9_-]{43}$'),
        client_id text NOT NULL CHECK(client_id IN ('web','ios','android')),
        club_id text NOT NULL REFERENCES club.organizations(id) CHECK(club_id='lefteria_fc'),
        issuer_origin text NOT NULL CHECK(length(issuer_origin) BETWEEN 9 AND 256),
        redirect_uri text NOT NULL CHECK(length(redirect_uri) BETWEEN 9 AND 320),
        source_sid uuid NOT NULL REFERENCES identity.training_mobile_sessions(device_session_id),
        source_generation bigint NOT NULL CHECK(source_generation>0),
        player_identity uuid NOT NULL REFERENCES identity.mobile_identities(id),
        fan_identity uuid NOT NULL REFERENCES identity.mobile_identities(id),
        issued_at timestamptz NOT NULL,
        expires_at timestamptz NOT NULL,
        CHECK(player_identity<>fan_identity),
        CHECK(expires_at>issued_at AND expires_at<=issued_at+interval '60 seconds')
      );
      CREATE INDEX footvers_handoff_expiry ON identity.footvers_handoffs(expires_at);
      ALTER TABLE identity.footvers_handoffs ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON identity.footvers_handoffs FROM PUBLIC;

      -- The phone alone is never evidence of a unique player. Require exactly one
      -- canonical own-player binding, active roster membership and verified age
      -- from the linked record. Do not publish, create or change a social link.
      CREATE FUNCTION identity.footvers_player_fan(_player uuid,_phone text,_club text)
      RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $resolve$
      DECLARE fan uuid;
      BEGIN
        IF _club IS DISTINCT FROM 'lefteria_fc' OR _phone IS NULL
          OR (SELECT count(*) FROM identity.mobile_identities WHERE normalized_phone=_phone)<>2
          OR (SELECT count(*) FROM identity.canonical_contact_bindings WHERE normalized_phone=_phone)<>1
          OR identity.has_current_guardian_phone_grant(_phone) IS DISTINCT FROM false
        THEN RAISE EXCEPTION 'footvers_denied' USING ERRCODE='42501'; END IF;

        SELECT f.id INTO STRICT fan
          FROM identity.mobile_identities m
          JOIN identity.mobile_identities f ON f.normalized_phone=m.normalized_phone AND f.role='fan' AND f.is_active
          JOIN identity.mobile_record_links l ON l.identity_id=m.id AND l.normalized_phone=m.normalized_phone
            AND l.role='player' AND l.collection='players' AND l.kind='player_own'
          JOIN identity.canonical_contact_bindings b ON b.source_id=l.record_id AND b.collection=l.collection
            AND b.kind=l.kind AND b.normalized_phone=m.normalized_phone
          JOIN club.players p ON p.id=b.source_id AND p.organization_id IN (_club,'lefteria_fc_academy')
            AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
          WHERE m.id=_player AND m.normalized_phone=_phone AND m.role='player' AND m.is_active
            AND (m.birthday IS NULL OR m.birthday<=((CURRENT_TIMESTAMP AT TIME ZONE 'Asia/Nicosia')::date-interval '18 years')::date)
          FOR SHARE OF m,f,l,b,p;
        IF club.fan_network_age(fan) IS DISTINCT FROM true OR EXISTS(
          SELECT 1 FROM club.fan_network_members n WHERE n.identity_id=fan AND n.state='suspended')
        THEN RAISE EXCEPTION 'footvers_denied' USING ERRCODE='42501'; END IF;
        RETURN fan;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'footvers_denied' USING ERRCODE='42501';
      END $resolve$;

      CREATE FUNCTION identity.approve_footvers_handoff(
        _sid uuid,_generation bigint,_player uuid,_phone text,_expires timestamptz,
        _client text,_club text,_issuer text,_redirect text,_code bytea,_state bytea,_challenge text)
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $approve$
      DECLARE fan uuid; stamp timestamptz;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_player,_phone,'player',_expires);
        fan:=identity.footvers_player_fan(_player,_phone,_club);
        stamp:=clock_timestamp();
        IF _expires<=stamp OR _client IS NULL OR _client NOT IN ('web','ios','android')
          OR _issuer IS NULL OR _issuer !~ '^https://[a-z0-9.-]+$'
          OR _redirect IS NULL OR _redirect !~ '^https://[a-z0-9.-]+/app/footvers/callback/(web|ios|android)$'
          OR split_part(_redirect,'/',7)<>_client OR split_part(_redirect,'/',3)=split_part(_issuer,'/',3)
        THEN RAISE EXCEPTION 'footvers_denied' USING ERRCODE='42501'; END IF;
        DELETE FROM identity.footvers_handoffs WHERE expires_at<=stamp;
        INSERT INTO identity.footvers_handoffs(code_digest,state_digest,challenge,client_id,club_id,issuer_origin,
          redirect_uri,source_sid,source_generation,player_identity,fan_identity,issued_at,expires_at)
          VALUES(_code,_state,_challenge,_client,_club,_issuer,_redirect,_sid,_generation,_player,fan,stamp,
            least(stamp+interval '60 seconds',_expires));
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
          VALUES(gen_random_uuid(),'mobile',stamp,_player,_sid,'mobile.footvers.approve','succeeded',_client);
      END $approve$;

      CREATE FUNCTION identity.redeem_footvers_handoff(
        _client text,_club text,_issuer text,_redirect text,_code bytea,_state bytea,_challenge text,_new_sid uuid)
      RETURNS TABLE(fan_id uuid,phone text,expiry timestamptz,generation bigint)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $redeem$
      DECLARE grant_row identity.footvers_handoffs%ROWTYPE; source_expiry timestamptz;
      BEGIN
        -- Only one transaction can delete the matching proof. The new session
        -- and its audit commit with that deletion, never with a role rotation.
        DELETE FROM identity.footvers_handoffs h
          WHERE h.code_digest=_code AND h.state_digest=_state AND h.challenge=_challenge
            AND h.client_id=_client AND h.club_id=_club AND h.issuer_origin=_issuer AND h.redirect_uri=_redirect
            AND h.expires_at>clock_timestamp()
          RETURNING h.* INTO grant_row;
        IF NOT FOUND THEN RAISE EXCEPTION 'footvers_denied' USING ERRCODE='42501'; END IF;
        SELECT f.normalized_phone,s.expires_at INTO phone,source_expiry
          FROM identity.training_mobile_sessions s
          JOIN identity.mobile_identities f ON f.id=grant_row.fan_identity AND f.role='fan' AND f.is_active
          WHERE s.device_session_id=grant_row.source_sid AND s.identity_id=grant_row.player_identity
            AND s.generation=grant_row.source_generation AND s.revoked_at IS NULL
          FOR SHARE OF f,s;
        IF NOT FOUND THEN RAISE EXCEPTION 'footvers_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(grant_row.source_sid,grant_row.source_generation,
          grant_row.player_identity,phone,'player',source_expiry);
        fan_id:=identity.footvers_player_fan(grant_row.player_identity,phone,_club);
        IF fan_id IS DISTINCT FROM grant_row.fan_identity OR grant_row.expires_at<=clock_timestamp()
          THEN RAISE EXCEPTION 'footvers_denied' USING ERRCODE='42501'; END IF;
        expiry:=least(source_expiry,date_trunc('second',clock_timestamp()+interval '24 hours'));
        generation:=identity.register_training_mobile_session(_new_sid,fan_id,phone,'fan',expiry);
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
          VALUES(gen_random_uuid(),'mobile',clock_timestamp(),fan_id,_new_sid,'mobile.footvers.exchange','succeeded',_client);
        RETURN NEXT;
      END $redeem$;
      REVOKE ALL ON FUNCTION identity.footvers_player_fan(uuid,text,text),
        identity.approve_footvers_handoff(uuid,bigint,uuid,text,timestamptz,text,text,text,text,bytea,bytea,text),
        identity.redeem_footvers_handoff(text,text,text,text,bytea,bytea,text,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM identity.footvers_handoffs) OR EXISTS(
          SELECT 1 FROM audit.security_events WHERE action IN ('mobile.footvers.exchange','mobile.footvers.login'))
        THEN RAISE EXCEPTION 'footvers_session_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION identity.redeem_footvers_handoff(text,text,text,text,bytea,bytea,text,uuid);
      DROP FUNCTION identity.approve_footvers_handoff(uuid,bigint,uuid,text,timestamptz,text,text,text,text,bytea,bytea,text);
      DROP FUNCTION identity.footvers_player_fan(uuid,text,text);
      DROP TABLE identity.footvers_handoffs;
      """);
}
