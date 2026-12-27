using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Owner-only, audited approval and recovery of independently
/// verified staff phones. Never disables an enabled second factor.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227161000_AdminSmsEnrollmentOperator")]
public sealed class AdminSmsEnrollmentOperator : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE identity.admin_sms_operator_events (
          case_id uuid PRIMARY KEY,
          admin_account_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          action text NOT NULL CHECK (action IN ('approve','replace','revoke')),
          previous_enrollment_id uuid,
          next_enrollment_id uuid,
          enabled_before boolean NOT NULL,
          enabled_after boolean NOT NULL CHECK (enabled_after=enabled_before),
          phone_possession_confirmed boolean NOT NULL,
          database_operator name NOT NULL,
          occurred_at timestamptz NOT NULL,
          CHECK ((action='approve' AND previous_enrollment_id IS NULL AND next_enrollment_id IS NOT NULL AND NOT enabled_before)
              OR (action='replace' AND previous_enrollment_id IS NOT NULL AND next_enrollment_id IS NOT NULL
                  AND previous_enrollment_id<>next_enrollment_id)
              OR (action='revoke' AND previous_enrollment_id IS NOT NULL AND next_enrollment_id IS NULL)),
          CHECK (action='revoke' OR phone_possession_confirmed),
          FOREIGN KEY(admin_account_id,previous_enrollment_id)
            REFERENCES identity.admin_sms_enrollments(admin_account_id,id) ON DELETE RESTRICT,
          FOREIGN KEY(admin_account_id,next_enrollment_id)
            REFERENCES identity.admin_sms_enrollments(admin_account_id,id) ON DELETE RESTRICT
        );
        CREATE INDEX admin_sms_operator_events_account ON identity.admin_sms_operator_events(admin_account_id,occurred_at);
        -- Unique across both review types and across all staff accounts. A
        -- concurrent request cannot consume the same human review twice.
        CREATE TABLE identity.admin_sms_operator_reviews (
          review_id uuid PRIMARY KEY,
          case_id uuid NOT NULL REFERENCES identity.admin_sms_operator_events(case_id) ON DELETE RESTRICT,
          review_kind text NOT NULL CHECK (review_kind IN ('identity','independent')),
          UNIQUE(case_id,review_kind)
        );
        REVOKE ALL ON identity.admin_sms_operator_events,identity.admin_sms_operator_reviews FROM PUBLIC;

        -- SECURITY INVOKER intentionally. Only the directly connected owner
        -- of this migration table may run the operator procedure. Not a web
        -- administrator, runtime account, or SET ROLE impersonation path.
        CREATE FUNCTION identity.require_admin_sms_operator()
        RETURNS void LANGUAGE plpgsql STABLE SECURITY INVOKER
        SET search_path=pg_catalog,pg_temp AS $guard$
        BEGIN
          IF current_database() IN ('postgres','template0','template1')
            OR current_user<>session_user
            OR NOT EXISTS (
              SELECT 1 FROM pg_class c JOIN pg_roles r ON r.oid=c.relowner
              WHERE c.oid='identity.admin_sms_operator_events'::regclass
                AND r.rolname=current_user)
          THEN RAISE EXCEPTION 'admin_sms_operator_owner_required' USING ERRCODE='42501'; END IF;
        END $guard$;

        CREATE FUNCTION identity.operator_admin_sms_status(_admin uuid)
        RETURNS TABLE(account_id uuid,role text,eligible boolean,enabled boolean,
          latest_enrollment_id uuid,phone_approved boolean,legacy_two_factor boolean)
        LANGUAGE plpgsql STABLE SECURITY INVOKER
        SET search_path=pg_catalog,pg_temp AS $status$
        BEGIN
          PERFORM identity.require_admin_sms_operator();
          RETURN QUERY
          SELECT a.id,a.role::text,
            a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL,
            identity.admin_sms_required(a.id),e.id,
            COALESCE(e.revoked_at IS NULL AND e.approved_at<=clock_timestamp(),false),
            a.otp2fa_enabled
          FROM identity.admin_accounts a
          LEFT JOIN LATERAL (
            SELECT x.id,x.approved_at,x.revoked_at FROM identity.admin_sms_enrollments x
              WHERE x.admin_account_id=a.id ORDER BY x.approved_at DESC,x.id DESC LIMIT 1
          ) e ON true WHERE a.id=_admin;
        END $status$;

        -- Review identifiers are opaque references to independently verified
        -- human case records. The owner must validate those records first;
        -- this database function does not itself prove a person's identity.
        CREATE FUNCTION identity.operator_change_admin_sms_enrollment(
          _admin uuid,_expected_role text,_expected_enrollment uuid,_expected_enabled boolean,
          _action text,_phone text,_case uuid,_identity_review uuid,_independent_review uuid,
          _phone_possession_confirmed boolean
        ) RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY INVOKER
        SET search_path=pg_catalog,pg_temp AS $change$
        DECLARE
          v_account identity.admin_accounts%ROWTYPE;
          v_old identity.admin_sms_enrollments%ROWTYPE;
          v_pref identity.admin_sms_preferences%ROWTYPE;
          v_enabled boolean;v_now timestamptz;v_next uuid;
          v_zero constant uuid:='00000000-0000-0000-0000-000000000000';
        BEGIN
          PERFORM identity.require_admin_sms_operator();
          IF NOT COALESCE(_admin<>v_zero AND _expected_role IN
            ('super_admin','manager','accountant','coach','editor','marketing','cashier','matchday_editor')
            AND _expected_enabled IS NOT NULL AND _action IN ('approve','replace','revoke')
            AND _case<>v_zero AND _identity_review<>v_zero AND _independent_review<>v_zero
            AND _case<>_identity_review AND _case<>_independent_review
            AND _identity_review<>_independent_review
            AND ((_action='revoke' AND _phone IS NULL AND _phone_possession_confirmed=false)
              OR (_action IN ('approve','replace') AND _phone ~ '^[+][1-9][0-9]{7,14}$'
                  AND _phone_possession_confirmed=true)),false)
          THEN RAISE EXCEPTION 'admin_sms_operator_invalid' USING ERRCODE='22023'; END IF;

          -- Same account-first lock order as login/opt-in. Stale account
          -- state and stale phone approval must not authorize recovery.
          SELECT a.* INTO v_account FROM identity.admin_accounts a WHERE a.id=_admin FOR UPDATE;
          IF NOT FOUND OR v_account.role<>_expected_role
          THEN RAISE EXCEPTION 'admin_sms_operator_state_changed' USING ERRCODE='40001'; END IF;
          IF _action<>'revoke' AND (NOT v_account.is_active OR v_account.invite_pending
            OR v_account.otp2fa_enabled OR v_account.password_hash IS NULL)
          THEN RAISE EXCEPTION 'admin_sms_operator_account_ineligible' USING ERRCODE='42501'; END IF;

          SELECT e.* INTO v_old FROM identity.admin_sms_enrollments e WHERE e.admin_account_id=_admin
            ORDER BY e.approved_at DESC,e.id DESC LIMIT 1 FOR UPDATE;
          SELECT p.* INTO v_pref FROM identity.admin_sms_preferences p WHERE p.admin_account_id=_admin FOR UPDATE;
          v_enabled:=FOUND;
          IF v_old.id IS DISTINCT FROM _expected_enrollment OR v_enabled IS DISTINCT FROM _expected_enabled
            OR (v_enabled AND v_pref.enrollment_id IS DISTINCT FROM v_old.id)
            OR EXISTS (SELECT 1 FROM identity.admin_sms_enrollments e WHERE e.admin_account_id=_admin
                AND e.revoked_at IS NULL AND e.id IS DISTINCT FROM v_old.id)
          THEN RAISE EXCEPTION 'admin_sms_operator_state_changed' USING ERRCODE='40001'; END IF;
          IF (_action='approve' AND (v_old.id IS NOT NULL OR v_enabled))
            OR (_action IN ('replace','revoke') AND v_old.id IS NULL)
            OR (_action='revoke' AND v_old.revoked_at IS NOT NULL)
            OR (_action='replace' AND v_old.revoked_at IS NULL AND v_old.phone=_phone)
          THEN RAISE EXCEPTION 'admin_sms_operator_invalid_transition' USING ERRCODE='22023'; END IF;

          v_now:=clock_timestamp();
          IF v_old.id IS NOT NULL AND v_old.revoked_at IS NULL THEN
            UPDATE identity.admin_sms_enrollments SET revoked_at=v_now WHERE id=v_old.id;
          END IF;
          IF _action IN ('approve','replace') THEN
            v_next:=gen_random_uuid();
            INSERT INTO identity.admin_sms_enrollments(id,admin_account_id,phone,approved_at)
            VALUES(v_next,_admin,_phone,v_now);
            IF v_enabled THEN
              -- Recovery preserves ON. Old session proof cannot satisfy the
              -- new enrollment. No password-only or provider-failure bypass.
              UPDATE identity.admin_sms_preferences SET enrollment_id=v_next,enabled_at=v_now
                WHERE admin_account_id=_admin;
            END IF;
          END IF;
          DELETE FROM identity.admin_sms_challenges WHERE admin_account_id=_admin;
          IF _action<>'approve' THEN
            UPDATE identity.admin_sessions SET revoked_at=GREATEST(created_at,v_now)
              WHERE admin_account_id=_admin AND revoked_at IS NULL;
          END IF;
          INSERT INTO identity.admin_sms_operator_events(case_id,admin_account_id,action,
            previous_enrollment_id,next_enrollment_id,enabled_before,enabled_after,
            phone_possession_confirmed,database_operator,occurred_at)
          VALUES(_case,_admin,_action,v_old.id,v_next,v_enabled,v_enabled,
            _phone_possession_confirmed,current_user,v_now);
          INSERT INTO identity.admin_sms_operator_reviews(review_id,case_id,review_kind)
          SELECT r.review_id,_case,r.review_kind FROM (VALUES
            (_identity_review,'identity'),(_independent_review,'independent')) r(review_id,review_kind)
          ORDER BY r.review_id;
          RETURN _case;
        END $change$;

        REVOKE ALL ON FUNCTION identity.require_admin_sms_operator(),
          identity.operator_admin_sms_status(uuid),
          identity.operator_change_admin_sms_enrollment(uuid,text,uuid,boolean,text,text,uuid,uuid,uuid,boolean)
          FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- Wait for writers before the guard takes its READ COMMITTED snapshot.
        LOCK TABLE identity.admin_sms_operator_events IN ACCESS EXCLUSIVE MODE;
        LOCK TABLE identity.admin_sms_operator_reviews IN ACCESS EXCLUSIVE MODE;
        DO $guard$ BEGIN
          IF EXISTS (SELECT 1 FROM identity.admin_sms_operator_events)
            OR EXISTS (SELECT 1 FROM identity.admin_sms_operator_reviews)
          THEN RAISE EXCEPTION 'Preserve administrator SMS operator recovery evidence; use forward recovery'; END IF;
        END $guard$;
        DROP FUNCTION identity.operator_change_admin_sms_enrollment(uuid,text,uuid,boolean,text,text,uuid,uuid,uuid,boolean);
        DROP FUNCTION identity.operator_admin_sms_status(uuid);
        DROP FUNCTION identity.require_admin_sms_operator();
        DROP TABLE identity.admin_sms_operator_reviews;
        DROP TABLE identity.admin_sms_operator_events;
        """);
}
