using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228160000_PlayerXSignIn")]
public sealed class PlayerXSignIn : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- The handoff has no social profile dependency, no customer-provided redirect
      -- and no plaintext code, bearer, state, phone number or roster identifier.
      CREATE TABLE identity.playerx_handoffs (
        code_digest bytea PRIMARY KEY CHECK(octet_length(code_digest)=32),
        state_digest bytea NOT NULL CHECK(octet_length(state_digest)=32),
        challenge text COLLATE "C" NOT NULL CHECK(challenge ~ '^[A-Za-z0-9_-]{43}$'),
        audience text COLLATE "C" NOT NULL CHECK(length(audience) BETWEEN 24 AND 540),
        client_id text NOT NULL CHECK(client_id IN ('web','ios','android')),
        source_sid uuid NOT NULL REFERENCES identity.training_mobile_sessions(device_session_id),
        source_generation bigint NOT NULL CHECK(source_generation>0),
        actor uuid NOT NULL REFERENCES identity.mobile_identities(id),
        binding bytea NOT NULL CHECK(octet_length(binding)=32),
        issued_at timestamptz NOT NULL,
        expires_at timestamptz NOT NULL CHECK(expires_at>issued_at AND expires_at<=issued_at+interval '60 seconds')
      );
      CREATE INDEX playerx_handoff_expiry ON identity.playerx_handoffs(expires_at);
      CREATE TABLE identity.playerx_sessions (
        token_digest bytea PRIMARY KEY CHECK(octet_length(token_digest)=32),
        audience text COLLATE "C" NOT NULL CHECK(length(audience) BETWEEN 24 AND 540),
        session_id uuid NOT NULL UNIQUE REFERENCES identity.training_mobile_sessions(device_session_id),
        actor uuid NOT NULL REFERENCES identity.mobile_identities(id),
        binding bytea NOT NULL CHECK(octet_length(binding)=32),
        source_sid uuid REFERENCES identity.training_mobile_sessions(device_session_id),
        source_generation bigint,
        expires_at timestamptz NOT NULL,
        CHECK((source_sid IS NULL AND source_generation IS NULL)
          OR (source_sid IS NOT NULL AND source_sid<>session_id AND source_generation IS NOT NULL AND source_generation>0))
      );
      CREATE INDEX playerx_session_expiry ON identity.playerx_sessions(expires_at);
      ALTER TABLE identity.playerx_handoffs ENABLE ROW LEVEL SECURITY;
      ALTER TABLE identity.playerx_sessions ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON identity.playerx_handoffs,identity.playerx_sessions FROM PUBLIC;

      -- Called at approval, redemption and each authenticated request. A change
      -- of the linked player, phone or club must invalidate the old grant. Age,
      -- guardian consent and publication checks still belong to each lesson.
      CREATE FUNCTION identity.playerx_own_player(_actor uuid,_phone text)
      RETURNS bytea LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $own$
      DECLARE proof bytea;
      BEGIN
        IF EXISTS(SELECT 1 FROM identity.mobile_identities WHERE normalized_phone=_phone AND role NOT IN ('player','fan'))
          OR (SELECT count(*) FROM identity.canonical_contact_bindings WHERE normalized_phone=_phone)<>1
          OR identity.has_current_guardian_phone_grant(_phone) IS DISTINCT FROM false
        THEN RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501'; END IF;
        SELECT sha256(convert_to(jsonb_build_array(_actor,_phone,p.organization_id,p.id)::text,'UTF8'))
          INTO STRICT proof
          FROM identity.mobile_identities m
          JOIN identity.mobile_record_links l ON l.identity_id=m.id AND l.normalized_phone=m.normalized_phone
            AND l.role='player' AND l.collection='players' AND l.kind='player_own'
          JOIN identity.canonical_contact_bindings b ON b.source_id=l.record_id AND b.collection=l.collection
            AND b.kind=l.kind AND b.normalized_phone=m.normalized_phone
          JOIN club.players p ON p.id=b.source_id AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
            AND ((p.organization_id='lefteria_fc' AND p.team_type='First Team')
              OR (p.organization_id='lefteria_fc_academy' AND p.team_type='Academy'))
          WHERE m.id=_actor AND m.normalized_phone=_phone AND m.role='player' AND m.is_active
          FOR SHARE OF m,l,b,p;
        RETURN proof;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501';
      END $own$;

      CREATE FUNCTION identity.approve_playerx_handoff(_sid uuid,_generation bigint,_actor uuid,_phone text,
        _expires timestamptz,_audience text,_client text,_code bytea,_state bytea,_challenge text)
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $approve$
      DECLARE stamp timestamptz; proof bytea;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_actor,_phone,'player',_expires);
        IF NOT EXISTS(SELECT 1 FROM identity.training_mobile_sessions
          WHERE device_session_id=_sid AND otp_challenge_id IS NOT NULL)
        THEN RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501'; END IF;
        proof:=identity.playerx_own_player(_actor,_phone);
        stamp:=clock_timestamp();
        IF _expires<=stamp THEN RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501'; END IF;
        DELETE FROM identity.playerx_handoffs WHERE expires_at<=stamp;
        INSERT INTO identity.playerx_handoffs(code_digest,state_digest,challenge,audience,client_id,
          source_sid,source_generation,actor,binding,issued_at,expires_at)
          VALUES(_code,_state,_challenge,_audience,_client,_sid,_generation,_actor,proof,stamp,
            least(stamp+interval '60 seconds',_expires));
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
          VALUES(gen_random_uuid(),'mobile',stamp,_actor,_sid,'mobile.playerx.approve','succeeded',_client);
      END $approve$;

      CREATE FUNCTION identity.redeem_playerx_handoff(_audience text,_client text,_code bytea,_state bytea,
        _challenge text,_token bytea)
      RETURNS timestamptz LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $exchange$
      DECLARE h identity.playerx_handoffs%ROWTYPE; expiry timestamptz; phone text; child uuid:=gen_random_uuid();
      BEGIN
        -- A single DELETE consumes the exact challenge under row lock. Any
        -- failure rolls back both that deletion and child-session creation.
        DELETE FROM identity.playerx_handoffs x WHERE x.code_digest=_code AND x.state_digest=_state
          AND x.challenge=_challenge AND x.audience=_audience AND x.client_id=_client AND x.expires_at>clock_timestamp()
          RETURNING x.* INTO h;
        IF NOT FOUND THEN RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501'; END IF;
        SELECT m.normalized_phone,s.expires_at INTO phone,expiry
          FROM identity.training_mobile_sessions s JOIN identity.mobile_identities m ON m.id=s.identity_id
          WHERE s.device_session_id=h.source_sid AND s.identity_id=h.actor AND s.otp_challenge_id IS NOT NULL
          FOR SHARE OF m,s;
        IF NOT FOUND THEN RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(h.source_sid,h.source_generation,h.actor,phone,'player',expiry);
        IF identity.playerx_own_player(h.actor,phone) IS DISTINCT FROM h.binding OR h.expires_at<=clock_timestamp()
          THEN RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501'; END IF;
        expiry:=least(expiry,date_trunc('second',clock_timestamp()+interval '24 hours'));
        PERFORM identity.register_training_mobile_session(child,h.actor,phone,'player',expiry);
        DELETE FROM identity.playerx_sessions WHERE expires_at<=clock_timestamp();
        INSERT INTO identity.playerx_sessions(token_digest,audience,session_id,actor,binding,source_sid,source_generation,expires_at)
          VALUES(_token,_audience,child,h.actor,h.binding,h.source_sid,h.source_generation,expiry);
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
          VALUES(gen_random_uuid(),'mobile',clock_timestamp(),h.actor,child,'mobile.playerx.exchange','succeeded',_client);
        RETURN expiry;
      END $exchange$;

      -- The restricted external OTP verifier never emits a club JWT. This
      -- session conveys no learning entitlement until the paid track is checked.
      CREATE FUNCTION identity.register_playerx_fan(_sid uuid,_actor uuid,_phone text,_expires timestamptz,
        _audience text,_token bytea)
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $fan$
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,1,_actor,_phone,'fan',_expires);
        IF NOT EXISTS(SELECT 1 FROM identity.training_mobile_sessions WHERE device_session_id=_sid
          AND otp_challenge_id IS NOT NULL AND created_at>=clock_timestamp()-interval '60 seconds'
          AND expires_at<=clock_timestamp()+interval '24 hours 60 seconds')
          THEN RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501'; END IF;
        DELETE FROM identity.playerx_sessions WHERE expires_at<=clock_timestamp();
        INSERT INTO identity.playerx_sessions(token_digest,audience,session_id,actor,binding,expires_at)
          VALUES(_token,_audience,_sid,_actor,sha256(convert_to(jsonb_build_array(_actor,_phone)::text,'UTF8')),_expires);
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome)
          VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_actor,_sid,'mobile.playerx.login','succeeded');
      END $fan$;

      CREATE FUNCTION identity.resolve_playerx_session(_audience text,_token bytea)
      RETURNS TABLE(sid uuid,actor_id uuid,phone text,actor_role text,expiry timestamptz)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE ticket identity.playerx_sessions%ROWTYPE; source_expiry timestamptz; proof bytea;
      BEGIN
        SELECT t.* INTO ticket FROM identity.playerx_sessions t WHERE t.token_digest=_token
          AND t.audience=_audience AND t.expires_at>clock_timestamp() FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501'; END IF;
        sid:=ticket.session_id; actor_id:=ticket.actor; expiry:=ticket.expires_at;
        actor_role:=CASE WHEN ticket.source_sid IS NULL THEN 'fan' ELSE 'player' END;
        SELECT m.normalized_phone INTO phone FROM identity.mobile_identities m WHERE m.id=ticket.actor FOR SHARE;
        PERFORM identity.assert_training_mobile_session(sid,1,actor_id,phone,actor_role,expiry);
        IF actor_role='player' THEN
          SELECT s.expires_at INTO source_expiry FROM identity.training_mobile_sessions s
            WHERE s.device_session_id=ticket.source_sid AND s.otp_challenge_id IS NOT NULL;
          PERFORM identity.assert_training_mobile_session(ticket.source_sid,ticket.source_generation,
            actor_id,phone,'player',source_expiry);
          proof:=identity.playerx_own_player(actor_id,phone);
        ELSE
          proof:=sha256(convert_to(jsonb_build_array(actor_id,phone)::text,'UTF8'));
        END IF;
        IF proof IS DISTINCT FROM ticket.binding OR expiry<=clock_timestamp()
          THEN RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501'; END IF;
        RETURN NEXT;
      END $read$;

      CREATE FUNCTION identity.revoke_playerx_session(_audience text,_token bytea)
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $logout$
      DECLARE ticket identity.playerx_sessions%ROWTYPE;
      BEGIN
        DELETE FROM identity.playerx_sessions t WHERE t.token_digest=_token AND t.audience=_audience
          RETURNING t.* INTO ticket;
        IF NOT FOUND THEN RETURN; END IF;
        UPDATE identity.training_mobile_sessions SET revoked_at=coalesce(revoked_at,clock_timestamp())
          WHERE device_session_id=ticket.session_id AND identity_id=ticket.actor AND generation=1;
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome)
          VALUES(gen_random_uuid(),'mobile',clock_timestamp(),ticket.actor,ticket.session_id,'mobile.playerx.logout','succeeded');
      END $logout$;
      REVOKE ALL ON FUNCTION identity.playerx_own_player(uuid,text),
        identity.approve_playerx_handoff(uuid,bigint,uuid,text,timestamptz,text,text,bytea,bytea,text),
        identity.redeem_playerx_handoff(text,text,bytea,bytea,text,bytea),
        identity.register_playerx_fan(uuid,uuid,text,timestamptz,text,bytea),
        identity.resolve_playerx_session(text,bytea),identity.revoke_playerx_session(text,bytea) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM identity.playerx_handoffs) OR EXISTS(SELECT 1 FROM identity.playerx_sessions)
          OR EXISTS(SELECT 1 FROM audit.security_events WHERE action LIKE 'mobile.playerx.%')
          THEN RAISE EXCEPTION 'playerx_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION identity.revoke_playerx_session(text,bytea);
      DROP FUNCTION identity.resolve_playerx_session(text,bytea);
      DROP FUNCTION identity.register_playerx_fan(uuid,uuid,text,timestamptz,text,bytea);
      DROP FUNCTION identity.redeem_playerx_handoff(text,text,bytea,bytea,text,bytea);
      DROP FUNCTION identity.approve_playerx_handoff(uuid,bigint,uuid,text,timestamptz,text,text,bytea,bytea,text);
      DROP FUNCTION identity.playerx_own_player(uuid,text);
      DROP TABLE identity.playerx_sessions,identity.playerx_handoffs;
      """);
}
