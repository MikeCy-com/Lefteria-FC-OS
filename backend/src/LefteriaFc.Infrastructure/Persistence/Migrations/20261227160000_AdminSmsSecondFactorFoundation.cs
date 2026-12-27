using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Separate administrator SMS assurance from mobile OTPs and the
/// imported legacy two-factor flag. No runtime privileges or login behavior
/// change until the independently reviewed integration and enrollment flow.</summary>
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
          revoked_at timestamptz CHECK (revoked_at IS NULL OR revoked_at>=approved_at)
        );
        -- An imported contact number alone is not enrollment. An independently
        -- verified staff phone must be approved; active destinations are unique.
        CREATE UNIQUE INDEX admin_sms_active_account ON identity.admin_sms_enrollments(admin_account_id)
          WHERE revoked_at IS NULL;
        CREATE UNIQUE INDEX admin_sms_active_phone ON identity.admin_sms_enrollments(phone)
          WHERE revoked_at IS NULL;

        -- Changing the destination requires revoking the old enrollment and
        -- approving a new ID. An outstanding code can never follow a phone edit.
        CREATE FUNCTION identity.guard_admin_sms_enrollment()
        RETURNS trigger LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $guard$
        BEGIN
          IF NEW.id IS DISTINCT FROM OLD.id OR NEW.admin_account_id IS DISTINCT FROM OLD.admin_account_id
            OR NEW.phone IS DISTINCT FROM OLD.phone OR NEW.approved_at IS DISTINCT FROM OLD.approved_at
            OR OLD.revoked_at IS NOT NULL AND NEW.revoked_at IS DISTINCT FROM OLD.revoked_at
          THEN RAISE EXCEPTION 'admin_sms_enrollment_immutable' USING ERRCODE='42501'; END IF;
          RETURN NEW;
        END $guard$;
        CREATE TRIGGER admin_sms_enrollment_immutable BEFORE UPDATE ON identity.admin_sms_enrollments
          FOR EACH ROW EXECUTE FUNCTION identity.guard_admin_sms_enrollment();
        REVOKE ALL ON FUNCTION identity.guard_admin_sms_enrollment() FROM PUBLIC;

        CREATE TABLE identity.admin_sms_challenges (
          admin_account_id uuid PRIMARY KEY REFERENCES identity.admin_accounts(id) ON DELETE CASCADE,
          enrollment_id uuid NOT NULL REFERENCES identity.admin_sms_enrollments(id) ON DELETE RESTRICT,
          token_digest text NOT NULL UNIQUE CHECK (token_digest ~ '^[0-9a-f]{64}$'),
          code_digest text NOT NULL CHECK (code_digest ~ '^[0-9a-f]{64}$'),
          client_digest text NOT NULL CHECK (client_digest ~ '^[0-9a-f]{64}$'),
          password_snapshot text NOT NULL CHECK (password_snapshot ~ '^[0-9a-f]{64}$'),
          credential_digest text NOT NULL CHECK (credential_digest ~ '^[0-9a-f]{64}$'),
          role text NOT NULL CHECK (role IN ('super_admin','manager','accountant')),
          lifetime_days integer NOT NULL CHECK (lifetime_days IN (1,30,60,90)),
          created_at timestamptz NOT NULL,
          expires_at timestamptz NOT NULL CHECK (expires_at>created_at AND expires_at<=created_at+interval '5 minutes'),
          delivered_at timestamptz CHECK (delivered_at IS NULL OR delivered_at>=created_at AND delivered_at<expires_at),
          attempts integer NOT NULL DEFAULT 0 CHECK (attempts BETWEEN 0 AND 5),
          consumed_at timestamptz CHECK (consumed_at IS NULL OR delivered_at IS NOT NULL AND consumed_at>=delivered_at AND consumed_at<expires_at)
        );

        CREATE TABLE identity.admin_sms_session_evidence (
          session_id uuid PRIMARY KEY REFERENCES identity.admin_sessions(id) ON DELETE CASCADE,
          enrollment_id uuid NOT NULL REFERENCES identity.admin_sms_enrollments(id) ON DELETE RESTRICT,
          role text NOT NULL CHECK (role IN ('super_admin','manager','accountant')),
          verified_at timestamptz NOT NULL
        );
        CREATE INDEX admin_sms_evidence_enrollment ON identity.admin_sms_session_evidence(enrollment_id);

        REVOKE ALL ON identity.admin_sms_enrollments, identity.admin_sms_challenges,
          identity.admin_sms_session_evidence FROM PUBLIC;

        -- The application calls this only after bcrypt verification. Lock the
        -- exact current credential, role and enrollment before issuing. An
        -- undelivered or failed challenge also consumes the one-minute cooldown.
        CREATE FUNCTION identity.issue_admin_sms_challenge(
          _admin uuid,_expected_hash text,_role text,_token text,_code text,
          _credential text,_client text,_days integer
        ) RETURNS text LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $issue$
        DECLARE v_enrollment uuid; v_phone text; v_now timestamptz;
        BEGIN
          IF NOT COALESCE(_admin IS NOT NULL AND _expected_hash IS NOT NULL
            AND _role IN ('super_admin','manager','accountant')
            AND _token ~ '^[0-9a-f]{64}$' AND _code ~ '^[0-9a-f]{64}$'
            AND _credential ~ '^[0-9a-f]{64}$' AND _client ~ '^[0-9a-f]{64}$'
            AND _days IN (1,30,60,90),false) THEN RETURN NULL; END IF;
          PERFORM 1 FROM identity.admin_accounts a WHERE a.id=_admin
            AND a.password_hash=_expected_hash AND a.role=_role AND a.is_active
            AND NOT a.invite_pending AND NOT a.otp2fa_enabled FOR SHARE;
          IF NOT FOUND THEN RETURN NULL; END IF;
          SELECT e.id,e.phone INTO v_enrollment,v_phone
            FROM identity.admin_sms_enrollments e WHERE e.admin_account_id=_admin
              AND e.revoked_at IS NULL AND e.approved_at<=clock_timestamp() FOR SHARE;
          IF NOT FOUND THEN RETURN NULL; END IF;
          v_now:=clock_timestamp();
          INSERT INTO identity.admin_sms_challenges AS c
            (admin_account_id,enrollment_id,token_digest,code_digest,client_digest,
             password_snapshot,credential_digest,role,lifetime_days,created_at,expires_at)
          VALUES (_admin,v_enrollment,_token,_code,_client,
            encode(sha256(convert_to(_expected_hash,'UTF8')),'hex'),_credential,_role,_days,v_now,v_now+interval '5 minutes')
          ON CONFLICT (admin_account_id) DO UPDATE SET
            enrollment_id=excluded.enrollment_id,token_digest=excluded.token_digest,
            code_digest=excluded.code_digest,client_digest=excluded.client_digest,
            password_snapshot=excluded.password_snapshot,credential_digest=excluded.credential_digest,
            role=excluded.role,lifetime_days=excluded.lifetime_days,created_at=excluded.created_at,
            expires_at=excluded.expires_at,delivered_at=NULL,attempts=0,consumed_at=NULL
          WHERE c.created_at<=v_now-interval '60 seconds';
          IF NOT FOUND THEN RETURN NULL; END IF;
          RETURN v_phone;
        END $issue$;

        -- Provider acceptance is not identity proof. Only this exact, current
        -- challenge becomes eligible for verification; stale responses cannot
        -- activate a replacement challenge.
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

        -- Account, enrollment, then challenge lock order. Wrong codes consume
        -- attempts, and a correct code creates exactly one session/evidence
        -- pair in the same transaction. No intermediate "verified" grant.
        CREATE FUNCTION identity.complete_admin_sms_challenge(
          _token text,_code text,_client text,_session uuid,_session_token text
        ) RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $complete$
        DECLARE
          v_admin uuid; v_enrollment uuid; v_account identity.admin_accounts%ROWTYPE;
          v_challenge identity.admin_sms_challenges%ROWTYPE; v_now timestamptz;
          v_expected bytea; v_actual bytea; v_diff integer:=0; i integer;
        BEGIN
          IF NOT COALESCE(_token ~ '^[0-9a-f]{64}$' AND _code ~ '^[0-9a-f]{64}$'
            AND _client ~ '^[0-9a-f]{64}$' AND _session IS NOT NULL
            AND _session_token ~ '^[0-9a-f]{64}$' AND _session_token<>_token,false)
          THEN RETURN false; END IF;
          SELECT c.admin_account_id INTO v_admin FROM identity.admin_sms_challenges c WHERE c.token_digest=_token;
          IF NOT FOUND THEN RETURN false; END IF;
          SELECT a.* INTO v_account FROM identity.admin_accounts a WHERE a.id=v_admin
            AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled
            AND a.password_hash IS NOT NULL FOR SHARE;
          IF NOT FOUND THEN RETURN false; END IF;
          SELECT e.id INTO v_enrollment FROM identity.admin_sms_enrollments e
            WHERE e.admin_account_id=v_admin AND e.revoked_at IS NULL
              AND e.approved_at<=clock_timestamp() FOR SHARE;
          IF NOT FOUND THEN RETURN false; END IF;
          SELECT c.* INTO v_challenge FROM identity.admin_sms_challenges c
            WHERE c.admin_account_id=v_admin AND c.token_digest=_token FOR UPDATE;
          IF NOT FOUND THEN RETURN false; END IF;
          v_now:=clock_timestamp();
          IF v_challenge.enrollment_id<>v_enrollment OR v_challenge.role<>v_account.role
            OR v_challenge.password_snapshot<>encode(sha256(convert_to(v_account.password_hash,'UTF8')),'hex')
            OR v_challenge.client_digest<>_client OR v_challenge.delivered_at IS NULL
            OR v_challenge.consumed_at IS NOT NULL OR v_challenge.attempts>=5
            OR v_now<v_challenge.created_at OR v_now>=v_challenge.expires_at THEN RETURN false; END IF;

          UPDATE identity.admin_sms_challenges SET attempts=attempts+1 WHERE admin_account_id=v_admin;
          v_expected:=decode(v_challenge.code_digest,'hex');
          v_actual:=decode(_code,'hex');
          FOR i IN 0..31 LOOP
            v_diff:=v_diff | (get_byte(v_expected,i) # get_byte(v_actual,i));
          END LOOP;
          IF v_diff<>0 THEN RETURN false; END IF;

          INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
          VALUES (_session,_session_token,v_admin,v_challenge.credential_digest,v_now,
            v_now+make_interval(days=>v_challenge.lifetime_days));
          INSERT INTO identity.admin_sms_session_evidence(session_id,enrollment_id,role,verified_at)
          VALUES (_session,v_enrollment,v_account.role,v_now);
          UPDATE identity.admin_sms_challenges SET consumed_at=v_now WHERE admin_account_id=v_admin;
          INSERT INTO audit.security_events(id,occurred_at,actor_identity_id,device_session_id,action,outcome,actor_realm)
          VALUES (gen_random_uuid(),v_now,v_admin,_session,'admin.login','succeeded','admin');
          RETURN true;
        END $complete$;

        REVOKE ALL ON FUNCTION identity.issue_admin_sms_challenge(uuid,text,text,text,text,text,text,integer),
          identity.mark_admin_sms_delivered(text),
          identity.complete_admin_sms_challenge(text,text,text,uuid,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $guard$ BEGIN
          IF EXISTS (SELECT 1 FROM identity.admin_sms_enrollments)
            OR EXISTS (SELECT 1 FROM identity.admin_sms_challenges)
            OR EXISTS (SELECT 1 FROM identity.admin_sms_session_evidence)
          THEN RAISE EXCEPTION 'Preserve administrator SMS enrollments and authentication evidence; use forward recovery'; END IF;
        END $guard$;
        DROP FUNCTION identity.complete_admin_sms_challenge(text,text,text,uuid,text);
        DROP FUNCTION identity.mark_admin_sms_delivered(text);
        DROP FUNCTION identity.issue_admin_sms_challenge(uuid,text,text,text,text,text,text,integer);
        DROP TABLE identity.admin_sms_session_evidence;
        DROP TABLE identity.admin_sms_challenges;
        DROP TABLE identity.admin_sms_enrollments;
        DROP FUNCTION identity.guard_admin_sms_enrollment();
        """);
}
