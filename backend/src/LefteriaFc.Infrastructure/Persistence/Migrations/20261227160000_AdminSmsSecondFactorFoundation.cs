using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Opt-in administrator SMS assurance, separate from mobile OTPs
/// and the imported legacy two-factor restriction. No automatic enrollment.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227160000_AdminSmsSecondFactorFoundation")]
public sealed class AdminSmsSecondFactorFoundation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE identity.admin_sms_enrollments (
          id uuid PRIMARY KEY,
          admin_account_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          phone text NOT NULL CHECK (phone ~ '^[+][1-9][0-9]{7,14}$'),
          approved_at timestamptz NOT NULL DEFAULT clock_timestamp(),
          revoked_at timestamptz CHECK (revoked_at IS NULL OR revoked_at>=approved_at),
          UNIQUE(admin_account_id,id)
        );
        CREATE UNIQUE INDEX admin_sms_active_account ON identity.admin_sms_enrollments(admin_account_id)
          WHERE revoked_at IS NULL;
        CREATE UNIQUE INDEX admin_sms_active_phone ON identity.admin_sms_enrollments(phone)
          WHERE revoked_at IS NULL;

        -- The absence of a preference row is explicitly OFF, for every role.
        -- Approval of a phone never enables the second factor by itself.
        -- Keep the preference when an enrollment is revoked: losing a phone
        -- must not silently restore password-only login.
        CREATE TABLE identity.admin_sms_preferences (
          admin_account_id uuid PRIMARY KEY REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          enrollment_id uuid NOT NULL,
          enabled_at timestamptz NOT NULL,
          FOREIGN KEY(admin_account_id,enrollment_id)
            REFERENCES identity.admin_sms_enrollments(admin_account_id,id) ON DELETE RESTRICT
        );

        CREATE TABLE identity.admin_sms_challenges (
          admin_account_id uuid PRIMARY KEY REFERENCES identity.admin_accounts(id) ON DELETE CASCADE,
          enrollment_id uuid NOT NULL,
          token_digest text NOT NULL UNIQUE CHECK (token_digest ~ '^[0-9a-f]{64}$'),
          code_digest text NOT NULL CHECK (code_digest ~ '^[0-9a-f]{64}$'),
          client_digest text NOT NULL CHECK (client_digest ~ '^[0-9a-f]{64}$'),
          password_snapshot text NOT NULL CHECK (password_snapshot ~ '^[0-9a-f]{64}$'),
          credential_digest text NOT NULL CHECK (credential_digest ~ '^[0-9a-f]{64}$'),
          role text NOT NULL CHECK (role IN ('super_admin','manager','accountant','coach','editor','marketing','cashier','matchday_editor')),
          purpose text NOT NULL CHECK (purpose IN ('login','enable','disable')),
          authorizing_session_id uuid REFERENCES identity.admin_sessions(id) ON DELETE CASCADE,
          CHECK ((purpose='login')=(authorizing_session_id IS NULL)),
          lifetime_days integer NOT NULL CHECK (lifetime_days IN (1,30,60,90)),
          created_at timestamptz NOT NULL,
          expires_at timestamptz NOT NULL CHECK (expires_at>created_at AND expires_at<=created_at+interval '5 minutes'),
          delivered_at timestamptz CHECK (delivered_at IS NULL OR delivered_at>=created_at AND delivered_at<expires_at),
          attempts integer NOT NULL DEFAULT 0 CHECK (attempts BETWEEN 0 AND 5),
          consumed_at timestamptz CHECK (consumed_at IS NULL OR delivered_at IS NOT NULL AND consumed_at>=delivered_at AND consumed_at<expires_at),
          FOREIGN KEY(admin_account_id,enrollment_id)
            REFERENCES identity.admin_sms_enrollments(admin_account_id,id) ON DELETE RESTRICT
        );

        CREATE TABLE identity.admin_sms_session_evidence (
          session_id uuid PRIMARY KEY REFERENCES identity.admin_sessions(id) ON DELETE CASCADE,
          enrollment_id uuid NOT NULL REFERENCES identity.admin_sms_enrollments(id) ON DELETE RESTRICT,
          role text NOT NULL CHECK (role IN ('super_admin','manager','accountant','coach','editor','marketing','cashier','matchday_editor')),
          verified_at timestamptz NOT NULL
        );
        CREATE INDEX admin_sms_evidence_enrollment ON identity.admin_sms_session_evidence(enrollment_id);

        REVOKE ALL ON identity.admin_sms_enrollments, identity.admin_sms_preferences,
          identity.admin_sms_challenges, identity.admin_sms_session_evidence FROM PUBLIC;

        CREATE FUNCTION identity.admin_sms_required(_admin uuid)
        RETURNS boolean LANGUAGE sql STABLE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $required$
          SELECT EXISTS (SELECT 1 FROM identity.admin_sms_preferences p WHERE p.admin_account_id=_admin);
        $required$;

        CREATE FUNCTION identity.admin_sms_session_allowed(_session uuid,_admin uuid)
        RETURNS boolean LANGUAGE sql STABLE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $allowed$
          SELECT NOT identity.admin_sms_required(_admin) OR EXISTS (
            SELECT 1 FROM identity.admin_sms_preferences p
            JOIN identity.admin_sms_enrollments e ON e.id=p.enrollment_id AND e.admin_account_id=p.admin_account_id
            JOIN identity.admin_sessions s ON s.id=_session AND s.admin_account_id=p.admin_account_id
            JOIN identity.admin_accounts a ON a.id=s.admin_account_id
            JOIN identity.admin_sms_session_evidence v ON v.session_id=s.id AND v.enrollment_id=e.id
            WHERE p.admin_account_id=_admin AND e.revoked_at IS NULL AND e.approved_at<=p.enabled_at
              AND v.verified_at>=p.enabled_at AND v.role=a.role AND v.verified_at=s.created_at
          );
        $allowed$;

        -- Defence in depth for the existing runtime's INSERT grant on
        -- admin_sessions. A password-only insert after opt-in cannot commit.
        -- The legitimate second-factor function inserts evidence atomically.
        CREATE FUNCTION identity.guard_admin_sms_session_insert()
        RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $guard$
        BEGIN
          PERFORM 1 FROM identity.admin_accounts a WHERE a.id=NEW.admin_account_id FOR SHARE;
          IF NOT identity.admin_sms_session_allowed(NEW.id,NEW.admin_account_id)
          THEN RAISE EXCEPTION 'admin_sms_session_proof_required' USING ERRCODE='42501'; END IF;
          RETURN NULL;
        END $guard$;
        CREATE CONSTRAINT TRIGGER admin_sms_session_proof_required
          AFTER INSERT ON identity.admin_sessions DEFERRABLE INITIALLY DEFERRED
          FOR EACH ROW EXECUTE FUNCTION identity.guard_admin_sms_session_insert();

        -- Phone changes require independent revocation + new approval. Revoking
        -- an approved destination invalidates its active sessions but does not
        -- turn off the account's requirement. Operators lock the account first.
        CREATE FUNCTION identity.guard_admin_sms_enrollment()
        RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $guard$
        BEGIN
          IF NEW.id IS DISTINCT FROM OLD.id OR NEW.admin_account_id IS DISTINCT FROM OLD.admin_account_id
            OR NEW.phone IS DISTINCT FROM OLD.phone OR NEW.approved_at IS DISTINCT FROM OLD.approved_at
            OR OLD.revoked_at IS NOT NULL AND NEW.revoked_at IS DISTINCT FROM OLD.revoked_at
          THEN RAISE EXCEPTION 'admin_sms_enrollment_immutable' USING ERRCODE='42501'; END IF;
          IF OLD.revoked_at IS NULL AND NEW.revoked_at IS NOT NULL THEN
            UPDATE identity.admin_sessions SET revoked_at=GREATEST(created_at,clock_timestamp())
              WHERE admin_account_id=OLD.admin_account_id AND revoked_at IS NULL
                AND identity.admin_sms_required(OLD.admin_account_id);
          END IF;
          RETURN NEW;
        END $guard$;
        CREATE TRIGGER admin_sms_enrollment_immutable BEFORE UPDATE ON identity.admin_sms_enrollments
          FOR EACH ROW EXECUTE FUNCTION identity.guard_admin_sms_enrollment();

        -- Return only booleans for the current authenticated staff account.
        -- No caller-provided account ID or raw phone in this projection.
        CREATE FUNCTION identity.read_admin_own_sms_setting(_session_digest text)
        RETURNS TABLE(enabled boolean,phone_approved boolean)
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $status$
          SELECT identity.admin_sms_required(a.id),EXISTS (
            SELECT 1 FROM identity.admin_sms_enrollments e WHERE e.admin_account_id=a.id
              AND e.revoked_at IS NULL AND e.approved_at<=statement_timestamp())
          FROM identity.admin_sessions s JOIN identity.admin_accounts a ON a.id=s.admin_account_id
          WHERE s.token_digest=_session_digest AND s.revoked_at IS NULL AND s.expires_at>statement_timestamp()
            AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
            AND identity.admin_sms_session_allowed(s.id,a.id);
        $status$;

        -- Called only after bcrypt verification. The setting change additionally
        -- requires the current session, not a username/account chosen by a client.
        -- Login challenges are permitted only for an already opted-in account.
        CREATE FUNCTION identity.issue_admin_sms_challenge(
          _admin uuid,_expected_hash text,_role text,_token text,_code text,
          _credential text,_client text,_days integer,_purpose text,_session_digest text
        ) RETURNS text LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $issue$
        DECLARE v_enrollment uuid; v_phone text; v_now timestamptz; v_session uuid; v_required boolean;
        BEGIN
          IF NOT COALESCE(_admin IS NOT NULL AND _expected_hash IS NOT NULL
            AND _role IN ('super_admin','manager','accountant','coach','editor','marketing','cashier','matchday_editor')
            AND _token ~ '^[0-9a-f]{64}$' AND _code ~ '^[0-9a-f]{64}$'
            AND _credential ~ '^[0-9a-f]{64}$' AND _client ~ '^[0-9a-f]{64}$'
            AND _days IN (1,30,60,90) AND _purpose IN ('login','enable','disable')
            AND ((_purpose='login' AND _session_digest IS NULL) OR
                 (_purpose IN ('enable','disable') AND _session_digest ~ '^[0-9a-f]{64}$')),false)
          THEN RETURN NULL; END IF;
          PERFORM 1 FROM identity.admin_accounts a WHERE a.id=_admin
            AND a.password_hash=_expected_hash AND a.role=_role AND a.is_active
            AND NOT a.invite_pending AND NOT a.otp2fa_enabled FOR SHARE;
          IF NOT FOUND THEN RETURN NULL; END IF;

          v_required:=identity.admin_sms_required(_admin);
          IF (_purpose='enable' AND v_required) OR (_purpose IN ('login','disable') AND NOT v_required)
          THEN RETURN NULL; END IF;
          SELECT e.id,e.phone INTO v_enrollment,v_phone
            FROM identity.admin_sms_enrollments e WHERE e.admin_account_id=_admin
              AND e.revoked_at IS NULL AND e.approved_at<=clock_timestamp()
              AND (_purpose='enable' OR EXISTS (
                SELECT 1 FROM identity.admin_sms_preferences p WHERE p.admin_account_id=_admin AND p.enrollment_id=e.id))
              FOR SHARE;
          IF NOT FOUND THEN RETURN NULL; END IF;
          IF _purpose<>'login' THEN
            SELECT s.id INTO v_session FROM identity.admin_sessions s WHERE s.admin_account_id=_admin
              AND s.token_digest=_session_digest AND s.credential_digest=_credential
              AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
              AND identity.admin_sms_session_allowed(s.id,_admin) FOR SHARE;
            IF NOT FOUND THEN RETURN NULL; END IF;
          END IF;
          v_now:=clock_timestamp();
          INSERT INTO identity.admin_sms_challenges AS c
            (admin_account_id,enrollment_id,token_digest,code_digest,client_digest,
             password_snapshot,credential_digest,role,purpose,authorizing_session_id,lifetime_days,created_at,expires_at)
          VALUES (_admin,v_enrollment,_token,_code,_client,
            encode(sha256(convert_to(_expected_hash,'UTF8')),'hex'),_credential,_role,_purpose,v_session,
            _days,v_now,v_now+interval '5 minutes')
          ON CONFLICT (admin_account_id) DO UPDATE SET
            enrollment_id=excluded.enrollment_id,token_digest=excluded.token_digest,
            code_digest=excluded.code_digest,client_digest=excluded.client_digest,
            password_snapshot=excluded.password_snapshot,credential_digest=excluded.credential_digest,
            role=excluded.role,purpose=excluded.purpose,authorizing_session_id=excluded.authorizing_session_id,
            lifetime_days=excluded.lifetime_days,created_at=excluded.created_at,
            expires_at=excluded.expires_at,delivered_at=NULL,attempts=0,consumed_at=NULL
          WHERE c.created_at<=v_now-interval '60 seconds';
          IF NOT FOUND THEN RETURN NULL; END IF;
          RETURN v_phone;
        END $issue$;

        CREATE FUNCTION identity.mark_admin_sms_delivered(_token text)
        RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $delivery$
        DECLARE v_now timestamptz;
        BEGIN
          PERFORM 1 FROM identity.admin_sms_challenges c WHERE c.token_digest=_token FOR UPDATE;
          IF NOT FOUND THEN RETURN false; END IF;
          v_now:=clock_timestamp();
          UPDATE identity.admin_sms_challenges c SET delivered_at=v_now
            WHERE c.token_digest=_token AND c.delivered_at IS NULL AND c.consumed_at IS NULL
              AND c.created_at<=v_now AND c.expires_at>v_now;
          RETURN FOUND;
        END $delivery$;

        -- Account first, then enrollment, authorizing session and challenge.
        -- Purpose and current session are bound independently of the OTP.
        -- Enable/disable revokes all prior sessions; login atomically creates
        -- a fresh session with evidence. No reusable intermediate proof.
        CREATE FUNCTION identity.complete_admin_sms_challenge(
          _token text,_code text,_client text,_purpose text,
          _session uuid,_session_token text,_authorizing_digest text
        ) RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $complete$
        DECLARE
          v_admin uuid; v_enrollment uuid; v_authorizing uuid;
          v_account identity.admin_accounts%ROWTYPE;
          v_challenge identity.admin_sms_challenges%ROWTYPE; v_now timestamptz;
          v_expected bytea; v_actual bytea; v_diff integer:=0; i integer;
          v_required boolean;
        BEGIN
          IF NOT COALESCE(_token ~ '^[0-9a-f]{64}$' AND _code ~ '^[0-9a-f]{64}$'
            AND _client ~ '^[0-9a-f]{64}$' AND (
              (_purpose='login' AND _session IS NOT NULL AND _session_token ~ '^[0-9a-f]{64}$'
                AND _session_token<>_token AND _authorizing_digest IS NULL) OR
              (_purpose IN ('enable','disable') AND _session IS NULL AND _session_token IS NULL
                AND _authorizing_digest ~ '^[0-9a-f]{64}$')),false)
          THEN RETURN false; END IF;
          SELECT c.admin_account_id INTO v_admin FROM identity.admin_sms_challenges c WHERE c.token_digest=_token;
          IF NOT FOUND THEN RETURN false; END IF;
          SELECT a.* INTO v_account FROM identity.admin_accounts a WHERE a.id=v_admin
            AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled
            AND a.password_hash IS NOT NULL FOR UPDATE;
          IF NOT FOUND THEN RETURN false; END IF;
          v_required:=identity.admin_sms_required(v_admin);
          IF (_purpose='enable' AND v_required) OR (_purpose IN ('login','disable') AND NOT v_required)
          THEN RETURN false; END IF;
          SELECT e.id INTO v_enrollment FROM identity.admin_sms_enrollments e
            WHERE e.admin_account_id=v_admin AND e.revoked_at IS NULL AND e.approved_at<=clock_timestamp()
              AND (_purpose='enable' OR EXISTS (
                SELECT 1 FROM identity.admin_sms_preferences p WHERE p.admin_account_id=v_admin AND p.enrollment_id=e.id))
            FOR SHARE;
          IF NOT FOUND THEN RETURN false; END IF;
          IF _purpose<>'login' THEN
            SELECT s.id INTO v_authorizing FROM identity.admin_sessions s WHERE s.admin_account_id=v_admin
              AND s.token_digest=_authorizing_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
              AND identity.admin_sms_session_allowed(s.id,v_admin) FOR UPDATE;
            IF NOT FOUND THEN RETURN false; END IF;
          END IF;
          SELECT c.* INTO v_challenge FROM identity.admin_sms_challenges c
            WHERE c.admin_account_id=v_admin AND c.token_digest=_token FOR UPDATE;
          IF NOT FOUND THEN RETURN false; END IF;
          v_now:=clock_timestamp();
          IF v_challenge.enrollment_id<>v_enrollment OR v_challenge.role<>v_account.role
            OR v_challenge.purpose<>_purpose OR v_challenge.authorizing_session_id IS DISTINCT FROM v_authorizing
            OR v_challenge.password_snapshot<>encode(sha256(convert_to(v_account.password_hash,'UTF8')),'hex')
            OR v_challenge.client_digest<>_client OR v_challenge.delivered_at IS NULL
            OR v_challenge.consumed_at IS NOT NULL OR v_challenge.attempts>=5
            OR v_now<v_challenge.created_at OR v_now>=v_challenge.expires_at THEN RETURN false; END IF;
          IF _purpose<>'login' AND NOT EXISTS (
            SELECT 1 FROM identity.admin_sessions s WHERE s.id=v_authorizing
              AND s.credential_digest=v_challenge.credential_digest AND s.expires_at>v_now)
          THEN RETURN false; END IF;

          UPDATE identity.admin_sms_challenges SET attempts=attempts+1 WHERE admin_account_id=v_admin;
          v_expected:=decode(v_challenge.code_digest,'hex');
          v_actual:=decode(_code,'hex');
          FOR i IN 0..31 LOOP
            v_diff:=v_diff | (get_byte(v_expected,i) # get_byte(v_actual,i));
          END LOOP;
          IF v_diff<>0 THEN RETURN false; END IF;

          UPDATE identity.admin_sms_challenges SET consumed_at=v_now WHERE admin_account_id=v_admin;
          IF _purpose='login' THEN
            INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
            VALUES (_session,_session_token,v_admin,v_challenge.credential_digest,v_now,
              v_now+make_interval(secs=>v_challenge.lifetime_days*86400));
            INSERT INTO identity.admin_sms_session_evidence(session_id,enrollment_id,role,verified_at)
            VALUES (_session,v_enrollment,v_account.role,v_now);
            INSERT INTO audit.security_events(id,occurred_at,actor_identity_id,device_session_id,action,outcome,actor_realm)
            VALUES (gen_random_uuid(),v_now,v_admin,_session,'admin.login','succeeded','admin');
          ELSE
            IF _purpose='enable' THEN
              INSERT INTO identity.admin_sms_preferences(admin_account_id,enrollment_id,enabled_at)
              VALUES (v_admin,v_enrollment,v_now);
            ELSE
              DELETE FROM identity.admin_sms_preferences WHERE admin_account_id=v_admin;
            END IF;
            UPDATE identity.admin_sessions SET revoked_at=GREATEST(created_at,v_now)
              WHERE admin_account_id=v_admin AND revoked_at IS NULL;
            INSERT INTO audit.security_events(id,occurred_at,actor_identity_id,device_session_id,action,outcome,actor_realm)
            VALUES (gen_random_uuid(),v_now,v_admin,v_authorizing,
              CASE WHEN _purpose='enable' THEN 'admin.sms.enable' ELSE 'admin.sms.disable' END,'succeeded','admin');
          END IF;
          RETURN true;
        END $complete$;

        REVOKE ALL ON FUNCTION identity.admin_sms_required(uuid),
          identity.admin_sms_session_allowed(uuid,uuid),identity.guard_admin_sms_session_insert(),
          identity.guard_admin_sms_enrollment(),identity.read_admin_own_sms_setting(text),
          identity.issue_admin_sms_challenge(uuid,text,text,text,text,text,text,integer,text,text),
          identity.mark_admin_sms_delivered(text),
          identity.complete_admin_sms_challenge(text,text,text,text,uuid,text,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- Wait for writers before the guard takes its READ COMMITTED snapshot.
        LOCK TABLE identity.admin_sms_enrollments IN ACCESS EXCLUSIVE MODE;
        LOCK TABLE identity.admin_sms_preferences IN ACCESS EXCLUSIVE MODE;
        LOCK TABLE identity.admin_sms_challenges IN ACCESS EXCLUSIVE MODE;
        LOCK TABLE identity.admin_sms_session_evidence IN ACCESS EXCLUSIVE MODE;
        DO $guard$ BEGIN
          IF EXISTS (SELECT 1 FROM identity.admin_sms_enrollments)
            OR EXISTS (SELECT 1 FROM identity.admin_sms_preferences)
            OR EXISTS (SELECT 1 FROM identity.admin_sms_challenges)
            OR EXISTS (SELECT 1 FROM identity.admin_sms_session_evidence)
          THEN RAISE EXCEPTION 'Preserve administrator SMS enrollments and authentication evidence; use forward recovery'; END IF;
        END $guard$;
        DROP TRIGGER admin_sms_session_proof_required ON identity.admin_sessions;
        DROP FUNCTION identity.guard_admin_sms_session_insert();
        DROP FUNCTION identity.complete_admin_sms_challenge(text,text,text,text,uuid,text,text);
        DROP FUNCTION identity.mark_admin_sms_delivered(text);
        DROP FUNCTION identity.issue_admin_sms_challenge(uuid,text,text,text,text,text,text,integer,text,text);
        DROP FUNCTION identity.read_admin_own_sms_setting(text);
        DROP TABLE identity.admin_sms_session_evidence;
        DROP TABLE identity.admin_sms_challenges;
        DROP TRIGGER admin_sms_enrollment_immutable ON identity.admin_sms_enrollments;
        DROP FUNCTION identity.guard_admin_sms_enrollment();
        DROP FUNCTION identity.admin_sms_session_allowed(uuid,uuid);
        DROP FUNCTION identity.admin_sms_required(uuid);
        DROP TABLE identity.admin_sms_preferences;
        DROP TABLE identity.admin_sms_enrollments;
        """);
}
