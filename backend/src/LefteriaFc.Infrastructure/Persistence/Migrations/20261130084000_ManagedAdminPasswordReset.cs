using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Reauthenticated, owner-bounded credential rotation for delegated
/// web administrators. Never activates accounts or changes roles or grants.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130084000_ManagedAdminPasswordReset")]
public sealed class ManagedAdminPasswordReset : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION identity.reset_managed_admin_password(
        _digest text,_actor_hash text,_subject uuid,_expected_role text,
        _expected_active boolean,_next_hash text)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $reset$
      DECLARE
        v_actor uuid;v_session uuid;v_actor_role text;v_subject_role text;
        v_subject_active boolean;v_invited boolean;v_otp boolean;
        v_current_hash text;v_owner text;v_owner_count integer:=0;
      BEGIN
        IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
          OR _actor_hash IS NULL OR _actor_hash !~ '^[$]2[aby][$][0-9]{2}[$][./A-Za-z0-9]{53}$'
          OR _subject IS NULL OR _expected_role IS NULL
          OR _expected_role NOT IN ('manager','editor','marketing','coach','matchday_editor','accountant','cashier')
          OR _expected_active IS NULL OR _next_hash IS NULL
          OR _next_hash !~ '^[$]2[aby][$]12[$][./A-Za-z0-9]{53}$'
        THEN RAISE EXCEPTION 'managed_reset_invalid' USING ERRCODE='22023'; END IF;
        SELECT s.admin_account_id INTO v_actor FROM identity.admin_sessions s WHERE s.token_digest=_digest;
        IF v_actor IS NULL OR v_actor=_subject THEN
          RAISE EXCEPTION 'managed_reset_denied' USING ERRCODE='42501'; END IF;
        -- Account first, then session, then target, same as status changes.
        SELECT a.role INTO v_actor_role FROM identity.admin_accounts a
          WHERE a.id=v_actor AND a.is_active AND NOT a.invite_pending
            AND NOT a.otp2fa_enabled AND a.password_hash=_actor_hash FOR UPDATE;
        IF v_actor_role IS DISTINCT FROM 'super_admin' THEN
          RAISE EXCEPTION 'managed_reset_denied' USING ERRCODE='42501'; END IF;
        SELECT s.id INTO v_session FROM identity.admin_sessions s
          WHERE s.token_digest=_digest AND s.admin_account_id=v_actor
            AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp() FOR UPDATE;
        IF v_session IS NULL THEN RAISE EXCEPTION 'managed_reset_denied' USING ERRCODE='42501'; END IF;
        SELECT a.role,a.is_active,a.invite_pending,a.otp2fa_enabled,a.password_hash
          INTO v_subject_role,v_subject_active,v_invited,v_otp,v_current_hash
          FROM identity.admin_accounts a WHERE a.id=_subject FOR UPDATE;
        IF v_subject_role IS NULL OR v_subject_role NOT IN ('manager','editor','marketing','coach','matchday_editor','accountant','cashier')
          OR v_invited OR v_otp OR v_current_hash IS NULL
        THEN RAISE EXCEPTION 'managed_reset_denied' USING ERRCODE='42501'; END IF;
        FOR v_owner IN SELECT g.organization_id FROM identity.admin_organization_grants g
          WHERE g.admin_account_id=_subject ORDER BY g.organization_id FOR SHARE
        LOOP
          v_owner_count:=v_owner_count+1;
          IF v_owner NOT IN ('lefteria_fc','lefteria_fc_academy') THEN
            RAISE EXCEPTION 'managed_reset_denied' USING ERRCODE='42501'; END IF;
          PERFORM 1 FROM identity.admin_organization_grants g WHERE g.admin_account_id=v_actor
            AND g.organization_id=v_owner FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'managed_reset_denied' USING ERRCODE='42501'; END IF;
        END LOOP;
        IF v_owner_count NOT BETWEEN 1 AND 2 THEN
          RAISE EXCEPTION 'managed_reset_denied' USING ERRCODE='42501'; END IF;
        IF v_subject_role<>_expected_role OR v_subject_active IS DISTINCT FROM _expected_active
          THEN RAISE EXCEPTION 'managed_reset_conflict' USING ERRCODE='40001'; END IF;
        UPDATE identity.admin_accounts SET password_hash=_next_hash WHERE id=_subject;
        UPDATE identity.admin_sessions SET revoked_at=GREATEST(created_at,statement_timestamp())
          WHERE admin_account_id=_subject AND revoked_at IS NULL;
        INSERT INTO audit.security_events(id,occurred_at,actor_identity_id,device_session_id,action,
          outcome,subject_digest,reason_code,actor_realm)
        VALUES(gen_random_uuid(),statement_timestamp(),v_actor,v_session,
          'admin.account.password_reset','succeeded',md5(_subject::text),'reauthenticated_owner','admin');
        RETURN true;
      END $reset$;
      REVOKE ALL ON FUNCTION identity.reset_managed_admin_password(text,text,uuid,text,boolean,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION identity.reset_managed_admin_password(text,text,uuid,text,boolean,text);
      """);
}
