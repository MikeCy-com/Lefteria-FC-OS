using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Recheck exact original sale territory for return review and pending refund requests.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261201143000_PosReturnSiteAuthorization")]
public sealed class PosReturnSiteAuthorization : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Shift recovery migrations accidentally omitted two existing audit actions.
      -- Restore the complete allowlist without weakening audit validation.
      -- Retain this compatibility repair on rollback: the previous functions
      -- also emit these actions and existing immutable audit rows must survive.
      ALTER TABLE pos_cashier.transaction_audit DROP CONSTRAINT transaction_audit_action_check;
      ALTER TABLE pos_cashier.transaction_audit ADD CONSTRAINT transaction_audit_action_check
        CHECK (action IN ('shift_open','shift_close','shift_recovery_close','shift_recovery_review',
          'sale_create','sale_void','cash_verify','card_capture_verify','sale_paid','receipt_issue',
          'return_request','return_approve','return_reject','refund_request','refund_verify'));

      -- Use original consumed reservations, not an arbitrary client location or
      -- a register that may have moved. Legacy sales without exact evidence
      -- require a separate historical reconciliation, not Manager access.
      CREATE FUNCTION pos_cashier.require_return_site_authority(
        _digest text,_owner text,_sale uuid,_actor uuid
      ) RETURNS void LANGUAGE plpgsql VOLATILE
      SET search_path=pg_catalog,pg_temp AS $return_site$
      DECLARE v_location text; v_locations bigint; v_lines bigint; v_expected bigint;
      BEGIN
        SELECT count(*),count(DISTINCT location_id),min(location_id)
          INTO v_lines,v_locations,v_location FROM pos_cashier.sale_reservations
          WHERE organization_id=_owner AND sale_id=_sale
            AND consumed_at IS NOT NULL AND released_at IS NULL;
        SELECT count(*) INTO v_expected FROM pos_cashier.sale_lines
          WHERE organization_id=_owner AND sale_id=_sale;
        IF v_expected=0 OR v_lines<>v_expected OR v_locations<>1 OR v_location IS NULL
          OR _actor IS NULL OR pos_cashier.authorize_site_finances(_digest,_owner,v_location) IS DISTINCT FROM _actor
        THEN RAISE EXCEPTION 'pos_return_site_access_denied' USING ERRCODE='42501'; END IF;
      END $return_site$;
      REVOKE ALL ON FUNCTION pos_cashier.require_return_site_authority(text,text,uuid,uuid) FROM PUBLIC;

      CREATE OR REPLACE FUNCTION pos_cashier.review_cashier_return(
        _digest text,_owner text,_return uuid,_request uuid,_approve boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $review$
      DECLARE v_actor uuid; v_role text; v_return pos_cashier.returns%ROWTYPE;
        v_action text;
      BEGIN
        IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
          OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
          OR _return IS NULL OR _request IS NULL OR _approve IS NULL
          OR _request='00000000-0000-0000-0000-000000000000'::uuid
        THEN RAISE EXCEPTION 'pos_return_review_invalid' USING ERRCODE='22023'; END IF;
        PERFORM identity.lock_admin_club_authority(_digest,_owner);
        SELECT a.id,a.role INTO v_actor,v_role
          FROM identity.admin_sessions s
          JOIN identity.admin_accounts a ON a.id=s.admin_account_id
          JOIN identity.admin_organization_grants g
            ON g.admin_account_id=a.id AND g.organization_id=_owner
          WHERE s.token_digest=_digest AND s.revoked_at IS NULL
            AND s.expires_at>clock_timestamp() AND a.is_active
            AND NOT a.invite_pending AND NOT a.otp2fa_enabled
            AND a.password_hash IS NOT NULL;
        IF NOT FOUND OR v_role NOT IN ('manager','super_admin') THEN
          RAISE EXCEPTION 'pos_return_review_denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO v_return FROM pos_cashier.returns
          WHERE organization_id=_owner AND id=_return FOR UPDATE;
        IF NOT FOUND OR v_return.created_by=v_actor THEN
          RAISE EXCEPTION 'pos_return_self_approval_denied' USING ERRCODE='42501';
        END IF;
        PERFORM pos_cashier.require_return_site_authority(_digest,_owner,v_return.sale_id,v_actor);
        IF v_return.status IN ('approved','rejected') THEN
          IF v_return.review_request_id IS DISTINCT FROM _request
             OR (v_return.status='approved') IS DISTINCT FROM _approve
             OR v_return.approved_by<>v_actor THEN
            RAISE EXCEPTION 'pos_return_review_replay_mismatch' USING ERRCODE='23505';
          END IF;
          RETURN jsonb_build_object('organization_id',_owner,
            'return_id',_return,'status',v_return.status,'replay',true);
        END IF;
        IF v_return.status<>'requested'
          OR NOT EXISTS(SELECT 1 FROM pos_cashier.return_lines
             WHERE organization_id=_owner AND return_id=_return) THEN
          RAISE EXCEPTION 'pos_return_not_reviewable' USING ERRCODE='42501';
        END IF;
        v_action:=CASE WHEN _approve THEN 'return_approve'
          ELSE 'return_reject' END;
        UPDATE pos_cashier.returns SET status=CASE WHEN _approve THEN 'approved'
          ELSE 'rejected' END,approved_by=v_actor,
          approved_at=clock_timestamp(),review_request_id=_request
          WHERE organization_id=_owner AND id=_return;
        INSERT INTO pos_cashier.transaction_audit(
          id,organization_id,actor_id,sale_id,action,request_id)
        VALUES(gen_random_uuid(),_owner,v_actor,v_return.sale_id,v_action,_request);
        RETURN jsonb_build_object('organization_id',_owner,
          'return_id',_return,'status',CASE WHEN _approve
          THEN 'approved' ELSE 'rejected' END,'replay',false);
      END $review$;

      CREATE OR REPLACE FUNCTION pos_cashier.request_approved_return_refund(
        _digest text,_owner text,_return uuid,_payment uuid,
        _request uuid,_amount bigint
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $refund$
      DECLARE
        v_actor uuid; v_role text; v_return pos_cashier.returns%ROWTYPE;
        v_payment pos_cashier.payment_events%ROWTYPE;
        v_existing pos_cashier.refund_events%ROWTYPE; v_new uuid;
      BEGIN
        IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
          OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
          OR _return IS NULL OR _payment IS NULL OR _request IS NULL
          OR _request='00000000-0000-0000-0000-000000000000'::uuid
          OR _amount IS NULL OR _amount NOT BETWEEN 1 AND 100000000
        THEN RAISE EXCEPTION 'pos_refund_request_invalid'
          USING ERRCODE='22023'; END IF;

        PERFORM identity.lock_admin_club_authority(_digest,_owner);
        SELECT a.id,a.role INTO v_actor,v_role
        FROM identity.admin_sessions s
        JOIN identity.admin_accounts a ON a.id=s.admin_account_id
        JOIN identity.admin_organization_grants g
          ON g.admin_account_id=a.id AND g.organization_id=_owner
        WHERE s.token_digest=_digest AND s.revoked_at IS NULL
          AND s.expires_at>clock_timestamp() AND a.is_active
          AND NOT a.invite_pending AND NOT a.otp2fa_enabled
          AND a.password_hash IS NOT NULL;
        IF NOT FOUND OR v_role NOT IN ('manager','super_admin') THEN
          RAISE EXCEPTION 'pos_refund_not_authorized' USING ERRCODE='42501'; END IF;

        SELECT * INTO v_return FROM pos_cashier.returns
          WHERE organization_id=_owner AND id=_return FOR UPDATE;
        IF NOT FOUND OR v_return.status<>'approved'
          OR v_return.approved_by IS NULL
          OR v_actor=v_return.created_by
          OR v_actor=v_return.approved_by THEN
          RAISE EXCEPTION 'pos_refund_separation_of_duties'
            USING ERRCODE='42501'; END IF;

        PERFORM pos_cashier.require_return_site_authority(_digest,_owner,v_return.sale_id,v_actor);
        SELECT * INTO v_existing FROM pos_cashier.refund_events
          WHERE organization_id=_owner AND request_id=_request FOR UPDATE;
        IF FOUND THEN
          IF v_existing.return_id<>_return
            OR v_existing.payment_event_id<>_payment
            OR v_existing.amount_cents<>_amount
            OR v_existing.recorded_by<>v_actor THEN
            RAISE EXCEPTION 'pos_refund_request_replay_mismatch'
              USING ERRCODE='23505';
          END IF;
          RETURN jsonb_build_object(
            'organization_id',_owner,'return_id',_return,
            'refund_id',v_existing.id,'status',v_existing.status,
            'amount_cents',v_existing.amount_cents,'replay',true);
        END IF;

        SELECT * INTO v_payment FROM pos_cashier.payment_events
          WHERE id=_payment AND organization_id=_owner
            AND sale_id=v_return.sale_id AND status='verified' FOR UPDATE;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'pos_refund_original_payment_unverified'
            USING ERRCODE='42501'; END IF;
        v_new:=gen_random_uuid();
        INSERT INTO pos_cashier.refund_events(
          id,organization_id,return_id,payment_event_id,
          refund_kind,amount_cents,status,recorded_by,request_id)
        VALUES(v_new,_owner,_return,_payment,v_payment.payment_kind,
          _amount,'pending',v_actor,_request);

        -- The existing pos_cashier.guard_refund_amount trigger validates both the
        -- original payment ceiling and the total value of returned units.
        INSERT INTO pos_cashier.transaction_audit(
          id,organization_id,actor_id,sale_id,action,request_id)
        VALUES(gen_random_uuid(),_owner,v_actor,
          v_return.sale_id,'refund_request',_request);
        RETURN jsonb_build_object(
          'organization_id',_owner,'return_id',_return,
          'refund_id',v_new,'status','pending',
          'amount_cents',_amount,'replay',false);
      END $refund$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE OR REPLACE FUNCTION pos_cashier.request_approved_return_refund(
        _digest text,_owner text,_return uuid,_payment uuid,
        _request uuid,_amount bigint
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $refund$
      DECLARE
        v_actor uuid; v_role text; v_return pos_cashier.returns%ROWTYPE;
        v_payment pos_cashier.payment_events%ROWTYPE;
        v_existing pos_cashier.refund_events%ROWTYPE; v_new uuid;
      BEGIN
        IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
          OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
          OR _return IS NULL OR _payment IS NULL OR _request IS NULL
          OR _request='00000000-0000-0000-0000-000000000000'::uuid
          OR _amount IS NULL OR _amount NOT BETWEEN 1 AND 100000000
        THEN RAISE EXCEPTION 'pos_refund_request_invalid'
          USING ERRCODE='22023'; END IF;

        PERFORM identity.lock_admin_club_authority(_digest,_owner);
        SELECT a.id,a.role INTO v_actor,v_role
        FROM identity.admin_sessions s
        JOIN identity.admin_accounts a ON a.id=s.admin_account_id
        JOIN identity.admin_organization_grants g
          ON g.admin_account_id=a.id AND g.organization_id=_owner
        WHERE s.token_digest=_digest AND s.revoked_at IS NULL
          AND s.expires_at>clock_timestamp() AND a.is_active
          AND NOT a.invite_pending AND NOT a.otp2fa_enabled
          AND a.password_hash IS NOT NULL;
        IF NOT FOUND OR v_role NOT IN ('manager','super_admin') THEN
          RAISE EXCEPTION 'pos_refund_not_authorized' USING ERRCODE='42501'; END IF;

        SELECT * INTO v_return FROM pos_cashier.returns
          WHERE organization_id=_owner AND id=_return FOR UPDATE;
        IF NOT FOUND OR v_return.status<>'approved'
          OR v_return.approved_by IS NULL
          OR v_actor=v_return.created_by
          OR v_actor=v_return.approved_by THEN
          RAISE EXCEPTION 'pos_refund_separation_of_duties'
            USING ERRCODE='42501'; END IF;

        SELECT * INTO v_existing FROM pos_cashier.refund_events
          WHERE organization_id=_owner AND request_id=_request FOR UPDATE;
        IF FOUND THEN
          IF v_existing.return_id<>_return
            OR v_existing.payment_event_id<>_payment
            OR v_existing.amount_cents<>_amount
            OR v_existing.recorded_by<>v_actor THEN
            RAISE EXCEPTION 'pos_refund_request_replay_mismatch'
              USING ERRCODE='23505';
          END IF;
          RETURN jsonb_build_object(
            'organization_id',_owner,'return_id',_return,
            'refund_id',v_existing.id,'status',v_existing.status,
            'amount_cents',v_existing.amount_cents,'replay',true);
        END IF;

        SELECT * INTO v_payment FROM pos_cashier.payment_events
          WHERE id=_payment AND organization_id=_owner
            AND sale_id=v_return.sale_id AND status='verified' FOR UPDATE;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'pos_refund_original_payment_unverified'
            USING ERRCODE='42501'; END IF;
        v_new:=gen_random_uuid();
        INSERT INTO pos_cashier.refund_events(
          id,organization_id,return_id,payment_event_id,
          refund_kind,amount_cents,status,recorded_by,request_id)
        VALUES(v_new,_owner,_return,_payment,v_payment.payment_kind,
          _amount,'pending',v_actor,_request);

        -- The existing pos_cashier.guard_refund_amount trigger validates both the
        -- original payment ceiling and the total value of returned units.
        INSERT INTO pos_cashier.transaction_audit(
          id,organization_id,actor_id,sale_id,action,request_id)
        VALUES(gen_random_uuid(),_owner,v_actor,
          v_return.sale_id,'refund_request',_request);
        RETURN jsonb_build_object(
          'organization_id',_owner,'return_id',_return,
          'refund_id',v_new,'status','pending',
          'amount_cents',_amount,'replay',false);
      END $refund$;

      CREATE OR REPLACE FUNCTION pos_cashier.review_cashier_return(
        _digest text,_owner text,_return uuid,_request uuid,_approve boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $review$
      DECLARE v_actor uuid; v_role text; v_return pos_cashier.returns%ROWTYPE;
        v_action text;
      BEGIN
        IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
          OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
          OR _return IS NULL OR _request IS NULL OR _approve IS NULL
          OR _request='00000000-0000-0000-0000-000000000000'::uuid
        THEN RAISE EXCEPTION 'pos_return_review_invalid' USING ERRCODE='22023'; END IF;
        PERFORM identity.lock_admin_club_authority(_digest,_owner);
        SELECT a.id,a.role INTO v_actor,v_role
          FROM identity.admin_sessions s
          JOIN identity.admin_accounts a ON a.id=s.admin_account_id
          JOIN identity.admin_organization_grants g
            ON g.admin_account_id=a.id AND g.organization_id=_owner
          WHERE s.token_digest=_digest AND s.revoked_at IS NULL
            AND s.expires_at>clock_timestamp() AND a.is_active
            AND NOT a.invite_pending AND NOT a.otp2fa_enabled
            AND a.password_hash IS NOT NULL;
        IF NOT FOUND OR v_role NOT IN ('manager','super_admin') THEN
          RAISE EXCEPTION 'pos_return_review_denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO v_return FROM pos_cashier.returns
          WHERE organization_id=_owner AND id=_return FOR UPDATE;
        IF NOT FOUND OR v_return.created_by=v_actor THEN
          RAISE EXCEPTION 'pos_return_self_approval_denied' USING ERRCODE='42501';
        END IF;
        IF v_return.status IN ('approved','rejected') THEN
          IF v_return.review_request_id IS DISTINCT FROM _request
             OR (v_return.status='approved') IS DISTINCT FROM _approve
             OR v_return.approved_by<>v_actor THEN
            RAISE EXCEPTION 'pos_return_review_replay_mismatch' USING ERRCODE='23505';
          END IF;
          RETURN jsonb_build_object('organization_id',_owner,
            'return_id',_return,'status',v_return.status,'replay',true);
        END IF;
        IF v_return.status<>'requested'
          OR NOT EXISTS(SELECT 1 FROM pos_cashier.return_lines
             WHERE organization_id=_owner AND return_id=_return) THEN
          RAISE EXCEPTION 'pos_return_not_reviewable' USING ERRCODE='42501';
        END IF;
        v_action:=CASE WHEN _approve THEN 'return_approve'
          ELSE 'return_reject' END;
        UPDATE pos_cashier.returns SET status=CASE WHEN _approve THEN 'approved'
          ELSE 'rejected' END,approved_by=v_actor,
          approved_at=clock_timestamp(),review_request_id=_request
          WHERE organization_id=_owner AND id=_return;
        INSERT INTO pos_cashier.transaction_audit(
          id,organization_id,actor_id,sale_id,action,request_id)
        VALUES(gen_random_uuid(),_owner,v_actor,v_return.sale_id,v_action,_request);
        RETURN jsonb_build_object('organization_id',_owner,
          'return_id',_return,'status',CASE WHEN _approve
          THEN 'approved' ELSE 'rejected' END,'replay',false);
      END $review$;

      DROP FUNCTION pos_cashier.require_return_site_authority(text,text,uuid,uuid);
      """);
}
