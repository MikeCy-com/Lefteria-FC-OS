using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Freeze reviewed tax evidence at preparation and include it in new receipt payloads.
/// Integer-cent VAT calculation is private; only exempt checkout is currently supported.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261201141000_PosImmutableVatLineSnapshot")]
public sealed class PosImmutableVatLineSnapshot : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Historical lines remain explicitly unsnapshotted. Never fabricate tax evidence.
      ALTER TABLE pos_cashier.sale_lines
        ADD COLUMN vat_treatment_code varchar(32),
        ADD COLUMN vat_policy_revision integer,
        ADD COLUMN vat_net_cents bigint,
        ADD COLUMN vat_tax_cents bigint,
        ADD COLUMN vat_basis_points integer,
        ADD CONSTRAINT ck_pos_sale_line_vat_snapshot CHECK(
          (vat_treatment_code IS NULL AND vat_policy_revision IS NULL
            AND vat_net_cents IS NULL AND vat_tax_cents IS NULL AND vat_basis_points IS NULL)
          OR (vat_treatment_code IS NOT NULL AND vat_policy_revision IS NOT NULL
            AND vat_policy_revision BETWEEN 1 AND 1000000
            AND vat_net_cents IS NOT NULL AND vat_tax_cents IS NOT NULL
            AND vat_net_cents>=0 AND vat_tax_cents>=0
            AND vat_net_cents+vat_tax_cents=line_total_cents
            AND CASE vat_treatment_code
              WHEN 'exempt' THEN vat_basis_points IS NULL AND vat_tax_cents=0
              WHEN 'zero_0' THEN vat_basis_points IS NOT DISTINCT FROM 0 AND vat_tax_cents=0
              WHEN 'standard_19' THEN vat_basis_points IS NOT DISTINCT FROM 1900
              WHEN 'reduced_9' THEN vat_basis_points IS NOT DISTINCT FROM 900
              WHEN 'reduced_5' THEN vat_basis_points IS NOT DISTINCT FROM 500
              WHEN 'reduced_3' THEN vat_basis_points IS NOT DISTINCT FROM 300
              ELSE false END)),
        ADD CONSTRAINT fk_pos_sale_line_vat_snapshot
          FOREIGN KEY(organization_id,vat_treatment_code,vat_policy_revision)
          REFERENCES pos_cashier.vat_treatments(organization_id,code,policy_revision)
          ON DELETE RESTRICT;

      -- Pure integer-cent calculation; private, not a tax-policy approval.
      CREATE FUNCTION pos_cashier.vat_inclusive_tax_cents(_gross bigint,_code text,_rate integer)
      RETURNS bigint LANGUAGE plpgsql IMMUTABLE
      SET search_path=pg_catalog,pg_temp AS $vat_math$
      DECLARE v_expected integer;
      BEGIN
        IF _gross IS NULL OR _gross NOT BETWEEN 0 AND 100000000
          OR _code IS NULL OR _code NOT IN ('standard_19','reduced_9','reduced_5','reduced_3','zero_0','exempt')
        THEN RAISE EXCEPTION 'pos_vat_arithmetic_invalid' USING ERRCODE='22023'; END IF;
        v_expected:=CASE _code WHEN 'standard_19' THEN 1900 WHEN 'reduced_9' THEN 900
          WHEN 'reduced_5' THEN 500 WHEN 'reduced_3' THEN 300 WHEN 'zero_0' THEN 0 ELSE NULL END;
        IF _rate IS DISTINCT FROM v_expected
        THEN RAISE EXCEPTION 'pos_vat_rate_mismatch' USING ERRCODE='22023'; END IF;
        RETURN CASE WHEN v_expected IS NULL OR v_expected=0 THEN 0
          ELSE (_gross*v_expected+(10000::bigint+v_expected)/2)/(10000::bigint+v_expected) END;
      END $vat_math$;
      REVOKE ALL ON FUNCTION pos_cashier.vat_inclusive_tax_cents(bigint,text,integer) FROM PUBLIC;

      CREATE FUNCTION pos_cashier.require_exempt_snapshot_revision(_owner text,_product text,_variant text)
      RETURNS integer LANGUAGE plpgsql VOLATILE
      SET search_path=pg_catalog,pg_temp AS $vat_revision$
      DECLARE v_revision integer;
      BEGIN
        PERFORM pos_cashier.require_reviewed_exempt_variant(_owner,_product,_variant);
        SELECT treatment_revision INTO STRICT v_revision
          FROM pos_cashier.variant_vat_assignments
          WHERE organization_id=_owner AND product_id=_product AND variant_id=_variant;
        RETURN v_revision;
      END $vat_revision$;
      REVOKE ALL ON FUNCTION pos_cashier.require_exempt_snapshot_revision(text,text,text) FROM PUBLIC;

      CREATE FUNCTION pos_cashier.require_current_exempt_sale_snapshot(_owner text,_sale uuid)
      RETURNS void LANGUAGE plpgsql VOLATILE
      SET search_path=pg_catalog,pg_temp AS $vat_snapshot$
      DECLARE v_line record; v_count integer:=0;
      BEGIN
        FOR v_line IN
          SELECT product_id,variant_id,line_total_cents,vat_treatment_code,
            vat_policy_revision,vat_net_cents,vat_tax_cents,vat_basis_points
          FROM pos_cashier.sale_lines WHERE organization_id=_owner AND sale_id=_sale
          ORDER BY product_id,variant_id
        LOOP
          v_count:=v_count+1;
          IF v_line.vat_treatment_code IS DISTINCT FROM 'exempt'
            OR v_line.vat_net_cents IS DISTINCT FROM v_line.line_total_cents
            OR v_line.vat_tax_cents IS DISTINCT FROM 0::bigint
            OR v_line.vat_basis_points IS NOT NULL
            OR v_line.vat_policy_revision IS DISTINCT FROM
              pos_cashier.require_exempt_snapshot_revision(_owner,v_line.product_id,v_line.variant_id)
          THEN RAISE EXCEPTION 'cash_tender_tax_snapshot_invalid' USING ERRCODE='55000'; END IF;
        END LOOP;
        IF v_count=0 THEN RAISE EXCEPTION 'cash_tender_tax_snapshot_invalid' USING ERRCODE='55000'; END IF;
      END $vat_snapshot$;
      REVOKE ALL ON FUNCTION pos_cashier.require_current_exempt_sale_snapshot(text,uuid) FROM PUBLIC;

      CREATE OR REPLACE FUNCTION pos_cashier.prepare_cashier_checkout(
        _digest text,_owner text,_register text,_shift uuid,
        _request uuid,_items jsonb
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $checkout$
      DECLARE
        v_actor uuid; v_shift pos_cashier.shifts%ROWTYPE;
        v_location varchar(80); v_sale uuid; v_existing pos_cashier.sales%ROWTYPE;
        v_hash text; v_line record; v_stock pos_cashier.stock%ROWTYPE;
        v_price pos.product_variants%ROWTYPE; v_product pos.products%ROWTYPE;
        v_sum bigint:=0; v_lines int:=0;
        v_gross bigint; v_tax bigint; v_revision integer;
      BEGIN
        IF _shift IS NULL OR _request IS NULL
          OR _request='00000000-0000-0000-0000-000000000000'::uuid
          OR _items IS NULL OR jsonb_typeof(_items)<>'array'
          OR jsonb_array_length(_items) NOT BETWEEN 1 AND 30
        THEN RAISE EXCEPTION 'checkout_request_invalid' USING ERRCODE='22023';
        END IF;
        -- A fully verified tax policy is a mandatory release gate.
        -- Exempt-only is explicit: never silently invent VAT rates.
        IF NOT EXISTS(SELECT 1 FROM pos_cashier.checkout_policies
          WHERE organization_id=_owner AND enabled
            AND tax_treatment='verified_exempt' AND reviewed_at<=clock_timestamp() FOR SHARE)
        THEN RAISE EXCEPTION 'checkout_tax_policy_disabled' USING ERRCODE='55000';
        END IF;
        v_actor:=pos_cashier.current_cashier_authority(_digest,_owner,_register);
        SELECT * INTO v_shift FROM pos_cashier.shifts
          WHERE id=_shift AND organization_id=_owner
            AND register_id=_register AND cashier_id=v_actor FOR UPDATE;
        IF NOT FOUND OR v_shift.closed_at IS NOT NULL THEN
          RAISE EXCEPTION 'checkout_shift_closed_or_unassigned' USING ERRCODE='42501';
        END IF;
        SELECT r.location_id INTO v_location FROM pos_cashier.registers r
          WHERE r.organization_id=_owner AND r.id=_register AND r.is_active FOR SHARE;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'checkout_register_unavailable' USING ERRCODE='42501';
        END IF;

        -- Validate canonical, strictly bounded cart before any write.
        IF EXISTS (
          SELECT 1 FROM jsonb_array_elements(_items) e
          WHERE jsonb_typeof(e.value)<>'object'
            OR (SELECT count(*) FROM jsonb_object_keys(e.value))<>3
            OR NOT (e.value ?& ARRAY['product_id','variant_id','quantity'])
            OR jsonb_typeof(e.value->'product_id')<>'string'
            OR jsonb_typeof(e.value->'variant_id')<>'string'
            OR jsonb_typeof(e.value->'quantity')<>'number'
            OR e.value->>'product_id' !~ '^[A-Za-z0-9_-]{1,80}$'
            OR e.value->>'variant_id' !~ '^[A-Za-z0-9_-]{1,60}$'
            OR e.value->>'quantity' !~ '^[0-9]{1,2}$'
            OR (e.value->>'quantity')::integer NOT BETWEEN 1 AND 99
        ) OR (
          SELECT count(DISTINCT (e.value->>'product_id',e.value->>'variant_id'))
          FROM jsonb_array_elements(_items) e
        ) <> jsonb_array_length(_items)
        THEN RAISE EXCEPTION 'checkout_items_invalid_or_duplicate' USING ERRCODE='22023';
        END IF;

        v_hash:=encode(sha256(convert_to(_items::text,'UTF8')),'hex');
        SELECT * INTO v_existing FROM pos_cashier.sales
          WHERE organization_id=_owner AND request_id=_request FOR UPDATE;
        IF FOUND THEN
          IF v_existing.checkout_request_sha256 IS DISTINCT FROM v_hash
             OR v_existing.register_id<>_register
             OR v_existing.shift_id<>_shift
             OR v_existing.cashier_id<>v_actor
          THEN RAISE EXCEPTION 'checkout_replay_mismatch' USING ERRCODE='23505'; END IF;
          RETURN jsonb_build_object('organization_id',_owner,
            'sale_id',v_existing.id,'status',v_existing.status,
            'total_cents',v_existing.total_cents,'replay',true);
        END IF;

        -- Lock each stock row in deterministic key order, preventing the
        -- cashier from overselling an already reserved item.
        FOR v_line IN
          SELECT value->>'product_id' AS product_id,
            value->>'variant_id' AS variant_id,
            (value->>'quantity')::integer AS quantity
          FROM jsonb_array_elements(_items)
          ORDER BY product_id,variant_id
        LOOP
          SELECT * INTO v_stock FROM pos_cashier.stock
            WHERE organization_id=_owner AND location_id=v_location
              AND product_id=v_line.product_id AND variant_id=v_line.variant_id
            FOR UPDATE;
          IF NOT FOUND OR v_stock.on_hand-v_stock.reserved<v_line.quantity THEN
            RAISE EXCEPTION 'checkout_insufficient_available_stock'
              USING ERRCODE='23514';
          END IF;
          SELECT * INTO v_product FROM pos.products
            WHERE organization_id=_owner AND id=v_line.product_id AND active FOR SHARE;
          IF NOT FOUND OR NOT EXISTS(
            SELECT 1 FROM pos.categories WHERE organization_id=_owner
              AND id=v_product.category_id AND active
          ) THEN RAISE EXCEPTION 'checkout_product_not_sellable' USING ERRCODE='22023'; END IF;
          SELECT * INTO v_price FROM pos.product_variants
            WHERE organization_id=_owner AND product_id=v_line.product_id
              AND id=v_line.variant_id FOR SHARE;
          IF NOT FOUND OR v_price.price_cents<=0 THEN
            RAISE EXCEPTION 'checkout_variant_not_sellable' USING ERRCODE='22023';
          END IF;
          PERFORM pos_cashier.require_reviewed_exempt_variant(
            _owner,v_line.product_id,v_line.variant_id);
          v_sum:=v_sum+(v_line.quantity::bigint*v_price.price_cents);
          IF v_sum>100000000 THEN
            RAISE EXCEPTION 'checkout_total_out_of_range' USING ERRCODE='23514';
          END IF;
        END LOOP;

        v_sale:=gen_random_uuid();
        INSERT INTO pos_cashier.sales(
          id,organization_id,register_id,shift_id,cashier_id,
          request_id,checkout_request_sha256,subtotal_cents,total_cents)
        VALUES(v_sale,_owner,_register,_shift,v_actor,
          _request,v_hash,v_sum,v_sum);

        FOR v_line IN
          SELECT value->>'product_id' AS product_id,
            value->>'variant_id' AS variant_id,
            (value->>'quantity')::integer AS quantity
          FROM jsonb_array_elements(_items)
          ORDER BY product_id,variant_id
        LOOP
          v_lines:=v_lines+1;
          SELECT * INTO v_product FROM pos.products
            WHERE organization_id=_owner AND id=v_line.product_id AND active;
          SELECT * INTO v_price FROM pos.product_variants
            WHERE organization_id=_owner AND product_id=v_line.product_id
              AND id=v_line.variant_id;
          v_revision:=pos_cashier.require_exempt_snapshot_revision(_owner,v_line.product_id,v_line.variant_id);
          v_gross:=v_line.quantity::bigint*v_price.price_cents;
          v_tax:=pos_cashier.vat_inclusive_tax_cents(v_gross,'exempt',NULL);
          INSERT INTO pos_cashier.sale_lines(
            sale_id,organization_id,line_number,product_id,variant_id,
            product_name,variant_name,quantity,unit_price_cents,unit_cost_cents,
            vat_treatment_code,vat_policy_revision,vat_net_cents,vat_tax_cents,vat_basis_points)
          VALUES(v_sale,_owner,v_lines,v_line.product_id,v_line.variant_id,
            v_product.name,v_price.name,v_line.quantity,
            v_price.price_cents,v_price.cost_cents,'exempt',v_revision,v_gross-v_tax,v_tax,NULL);
          UPDATE pos_cashier.stock SET reserved=reserved+v_line.quantity,version=version+1
            WHERE organization_id=_owner AND location_id=v_location
              AND product_id=v_line.product_id AND variant_id=v_line.variant_id
              AND on_hand-reserved>=v_line.quantity;
          IF NOT FOUND THEN
            RAISE EXCEPTION 'checkout_stock_conflict' USING ERRCODE='40001';
          END IF;
          INSERT INTO pos_cashier.sale_reservations(
            organization_id,sale_id,line_number,location_id,
            product_id,variant_id,quantity)
          VALUES(_owner,v_sale,v_lines,v_location,
            v_line.product_id,v_line.variant_id,v_line.quantity);
        END LOOP;
        INSERT INTO pos_cashier.transaction_audit(id,organization_id,actor_id,sale_id,action,request_id)
        VALUES(gen_random_uuid(),_owner,v_actor,v_sale,'sale_create',_request);
        RETURN jsonb_build_object('organization_id',_owner,
          'sale_id',v_sale,'status','awaiting_payment',
          'total_cents',v_sum,'replay',false);
      END $checkout$;

      CREATE OR REPLACE FUNCTION pos_cashier.settle_exact_cash_sale(
        _digest text,_owner text,_sale uuid,_request uuid,_tendered bigint
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $cash$
      DECLARE
        v_actor uuid;
        v_sale pos_cashier.sales%ROWTYPE;
        v_shift pos_cashier.shifts%ROWTYPE;
        v_payment pos_cashier.payment_events%ROWTYPE;
        v_receipt jsonb;
        v_change bigint;
        v_reference text;
      BEGIN
        IF _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
          OR _sale IS NULL OR _request IS NULL
          OR _request='00000000-0000-0000-0000-000000000000'::uuid
          OR _tendered IS NULL OR _tendered NOT BETWEEN 1 AND 100000000
        THEN RAISE EXCEPTION 'cash_tender_input_invalid' USING ERRCODE='22023';
        END IF;

        -- Obtain exact owner/register without assuming the browser can pick
        -- an arbitrary cashier or shift. Authorization is freshly checked
        -- before any shift or sale row lock.
        SELECT * INTO v_sale FROM pos_cashier.sales
          WHERE organization_id=_owner AND id=_sale;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'cash_tender_sale_unavailable' USING ERRCODE='42501';
        END IF;
        v_actor:=pos_cashier.current_cashier_authority(
          _digest,_owner,v_sale.register_id);
        SELECT * INTO v_shift FROM pos_cashier.shifts
          WHERE id=v_sale.shift_id AND organization_id=_owner
            AND register_id=v_sale.register_id AND cashier_id=v_actor
          FOR UPDATE;
        IF NOT FOUND OR v_shift.closed_at IS NOT NULL THEN
          RAISE EXCEPTION 'cash_tender_shift_unavailable' USING ERRCODE='42501';
        END IF;
        SELECT * INTO v_sale FROM pos_cashier.sales
          WHERE organization_id=_owner AND id=_sale FOR UPDATE;
        IF NOT FOUND OR v_sale.cashier_id<>v_actor
          OR v_sale.shift_id<>v_shift.id
          OR v_sale.register_id<>v_shift.register_id THEN
          RAISE EXCEPTION 'cash_tender_scope_changed' USING ERRCODE='42501';
        END IF;

        v_reference:='pos_cash_'||_request::text;
        SELECT * INTO v_payment FROM pos_cashier.payment_events
          WHERE organization_id=_owner
            AND verification_reference=v_reference
            AND payment_kind='cash' FOR UPDATE;
        IF FOUND THEN
          IF v_payment.sale_id<>_sale
            OR v_payment.recorded_by<>v_actor
            OR v_payment.status<>'verified'
            OR v_payment.cash_tendered_cents<>_tendered
            OR v_payment.amount_cents<>v_sale.total_cents
          THEN RAISE EXCEPTION 'cash_tender_replay_mismatch' USING ERRCODE='23505';
          END IF;
          SELECT jsonb_build_object('receipt_id',r.id,
             'receipt_number',r.receipt_number)
            INTO v_receipt FROM pos_cashier.receipts r
            WHERE r.organization_id=_owner AND r.sale_id=_sale;
          IF v_receipt IS NULL THEN
            RAISE EXCEPTION 'cash_tender_receipt_missing' USING ERRCODE='23514';
          END IF;
          RETURN v_receipt||jsonb_build_object(
            'organization_id',_owner,'sale_id',_sale,'replay',true,
            'tendered_cents',v_payment.cash_tendered_cents,
            'change_cents',v_payment.cash_change_cents,
            'total_cents',v_sale.total_cents);
        END IF;

        -- Never accept money if the receipt cannot legally be issued.
        -- Both tables are empty and disabled by default.
        IF NOT EXISTS(SELECT 1 FROM pos_cashier.checkout_policies
          WHERE organization_id=_owner AND enabled
            AND tax_treatment='verified_exempt'
            AND reviewed_at<=clock_timestamp() FOR SHARE)
          OR NOT EXISTS(SELECT 1 FROM pos_cashier.receipt_policies
          WHERE organization_id=_owner AND enabled
            AND reviewed_at<=clock_timestamp() FOR SHARE)
        THEN RAISE EXCEPTION 'cash_tender_fiscal_policy_disabled'
          USING ERRCODE='55000'; END IF;

        IF v_sale.status<>'awaiting_payment'
          OR v_sale.total_cents NOT BETWEEN 1 AND 100000000
          OR _tendered<v_sale.total_cents
          OR EXISTS (SELECT 1 FROM pos_cashier.payment_events p
            WHERE p.organization_id=_owner AND p.sale_id=_sale)
          OR EXISTS (SELECT 1 FROM pos_cashier.receipts r
            WHERE r.organization_id=_owner AND r.sale_id=_sale)
        THEN RAISE EXCEPTION 'cash_tender_sale_not_payable'
          USING ERRCODE='42501'; END IF;
        IF NOT EXISTS (SELECT 1 FROM pos_cashier.sale_reservations
          WHERE organization_id=_owner AND sale_id=_sale
            AND released_at IS NULL AND consumed_at IS NULL)
        THEN RAISE EXCEPTION 'cash_tender_inventory_not_reserved'
          USING ERRCODE='23514'; END IF;
        -- Recheck the current assignment even if a cart was prepared earlier.
        -- The only supported settlement is still an explicitly exempt sale.
        IF v_sale.tax_cents<>0 OR NOT EXISTS(
          SELECT 1 FROM pos_cashier.sale_lines
          WHERE organization_id=_owner AND sale_id=_sale)
        THEN RAISE EXCEPTION 'cash_tender_tax_snapshot_invalid' USING ERRCODE='55000'; END IF;
        PERFORM pos_cashier.require_current_exempt_sale_snapshot(_owner,_sale);
        v_change:=_tendered-v_sale.total_cents;

        INSERT INTO pos_cashier.payment_events(
          id,organization_id,sale_id,payment_kind,status,amount_cents,
          verification_reference,recorded_by,verified_at,
          cash_tendered_cents,cash_change_cents)
        VALUES(
          gen_random_uuid(),_owner,_sale,'cash','verified',v_sale.total_cents,
          v_reference,v_actor,clock_timestamp(),_tendered,v_change);
        INSERT INTO pos_cashier.transaction_audit(
          id,organization_id,actor_id,sale_id,action,request_id)
        VALUES(gen_random_uuid(),_owner,v_actor,_sale,'cash_verify',_request);

        -- Same database transaction: paid sale, numbered immutable receipt
        -- and reservation consumption either all succeed or all roll back.
        v_receipt:=pos_cashier.issue_verified_internal_receipt(
          _digest,_owner,_sale,gen_random_uuid());
        RETURN jsonb_build_object(
          'organization_id',_owner,'sale_id',_sale,
          'receipt_id',v_receipt->'id',
          'receipt_number',v_receipt->'receipt_number',
          'replay',false,'total_cents',v_sale.total_cents,
          'tendered_cents',_tendered,'change_cents',v_change);
      END $cash$;

      CREATE OR REPLACE FUNCTION pos_cashier.issue_verified_internal_receipt(
              _digest text,_owner text,_sale uuid,_request uuid
            ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
            SET search_path=pg_catalog,pg_temp AS $pos_issue_receipt$
            DECLARE
              v_actor uuid; v_session uuid; v_role text;
              v_sale pos_cashier.sales%ROWTYPE;
              v_policy text;
              v_number bigint;
              v_receipt uuid;
              v_data jsonb;
              v_lines jsonb;
              v_verified bigint;
              v_line_sum bigint;
              v_exists pos_cashier.receipts%ROWTYPE;
            BEGIN
              IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
                OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
                OR _sale IS NULL OR _request IS NULL
              THEN RAISE EXCEPTION 'receipt_input_invalid' USING ERRCODE='22023';
              END IF;
              PERFORM identity.lock_admin_club_authority(_digest,_owner);
              SELECT a.id,s.id,a.role INTO v_actor,v_session,v_role
                FROM identity.admin_sessions s
                JOIN identity.admin_accounts a ON a.id=s.admin_account_id
                JOIN identity.admin_organization_grants g
                  ON g.admin_account_id=a.id AND g.organization_id=_owner
                WHERE s.token_digest=_digest AND s.revoked_at IS NULL
                  AND s.expires_at>clock_timestamp() AND a.is_active
                  AND NOT a.invite_pending AND NOT a.otp2fa_enabled
                  AND a.password_hash IS NOT NULL;
              IF NOT FOUND OR v_role NOT IN ('manager','super_admin','cashier') THEN
                RAISE EXCEPTION 'receipt_actor_not_authorized' USING ERRCODE='42501';
              END IF;
              -- Cashier access is narrowly confined to that cashier's own
              -- currently assigned register and OPEN exact shift. A global role or
              -- the mere ability to call the function can never issue a receipt for
              -- someone else's paid sale; original manager behavior is preserved.
              IF v_role='cashier' THEN
                SELECT * INTO v_sale FROM pos_cashier.sales
                  WHERE organization_id=_owner AND id=_sale;
                IF NOT FOUND OR v_sale.cashier_id<>v_actor OR
                   pos_cashier.current_cashier_authority(
                     _digest,_owner,v_sale.register_id)<>v_actor
                THEN RAISE EXCEPTION 'receipt_cashier_scope_denied'
                  USING ERRCODE='42501'; END IF;
                IF NOT EXISTS(
                  SELECT 1 FROM pos_cashier.shifts sh
                  WHERE sh.id=v_sale.shift_id AND sh.organization_id=_owner
                    AND sh.register_id=v_sale.register_id
                    AND sh.cashier_id=v_actor AND sh.closed_at IS NULL
                ) THEN RAISE EXCEPTION 'receipt_cashier_shift_closed'
                  USING ERRCODE='42501'; END IF;
              END IF;
              SELECT policy_version INTO v_policy FROM pos_cashier.receipt_policies
                WHERE organization_id=_owner AND enabled
                  AND reviewed_at<=clock_timestamp() FOR SHARE;
              IF NOT FOUND THEN
                RAISE EXCEPTION 'fiscal_receipt_policy_disabled' USING ERRCODE='55000';
              END IF;
              SELECT * INTO v_sale FROM pos_cashier.sales
                WHERE organization_id=_owner AND id=_sale FOR UPDATE;
              IF v_role='cashier' AND
                 (NOT FOUND OR v_sale.cashier_id<>v_actor OR
                   NOT EXISTS(
                     SELECT 1 FROM pos_cashier.shifts sh
                     WHERE sh.id=v_sale.shift_id AND sh.organization_id=_owner
                       AND sh.register_id=v_sale.register_id
                       AND sh.cashier_id=v_actor AND sh.closed_at IS NULL)
                  OR pos_cashier.current_cashier_authority(
                    _digest,_owner,v_sale.register_id)<>v_actor)
              THEN RAISE EXCEPTION 'receipt_cashier_scope_changed'
                USING ERRCODE='42501'; END IF;
              IF NOT FOUND OR v_sale.status='voided' THEN
                RAISE EXCEPTION 'sale_unavailable_for_receipt' USING ERRCODE='42501';
              END IF;
              SELECT * INTO v_exists FROM pos_cashier.receipts
                WHERE organization_id=_owner AND sale_id=_sale;
              IF FOUND THEN
                RETURN jsonb_build_object('id',v_exists.id,
                  'receipt_number',v_exists.receipt_number,
                  'sale_id',_sale,'replay',true);
              END IF;
              SELECT coalesce(sum(amount_cents),0) INTO v_verified
                FROM pos_cashier.payment_events
                WHERE organization_id=_owner AND sale_id=_sale AND status='verified';
              SELECT coalesce(sum(line_total_cents),0) INTO v_line_sum
                FROM pos_cashier.sale_lines WHERE organization_id=_owner AND sale_id=_sale;
              IF v_verified<>v_sale.total_cents OR v_line_sum<>v_sale.subtotal_cents
                OR v_sale.currency<>'EUR' OR v_sale.status NOT IN
                  ('awaiting_payment','partially_paid','paid') THEN
                RAISE EXCEPTION 'receipt_requires_exact_verified_payment'
                  USING ERRCODE='23514';
              END IF;
      
              -- A new receipt requires the same current classification as the cart.
              -- Historical receipts replay above without inventing evidence.
              IF v_sale.tax_cents<>0 OR v_sale.discount_cents<>0
              THEN RAISE EXCEPTION 'cash_tender_tax_snapshot_invalid' USING ERRCODE='55000'; END IF;
              PERFORM pos_cashier.require_current_exempt_sale_snapshot(_owner,_sale);
              IF v_sale.status<>'paid' THEN
                UPDATE pos_cashier.sales SET status='paid',paid_at=clock_timestamp()
                  WHERE organization_id=_owner AND id=_sale;
              END IF;
      
              -- Atomic register-level number assignment, serialized by the
              -- receipt_sequences row lock. Never allocate a number in the UI.
              INSERT INTO pos_cashier.receipt_sequences(organization_id,register_id,next_number)
              VALUES(_owner,v_sale.register_id,1)
              ON CONFLICT(organization_id,register_id) DO NOTHING;
              UPDATE pos_cashier.receipt_sequences SET next_number=next_number+1
                WHERE organization_id=_owner AND register_id=v_sale.register_id
                  AND next_number<999999999
                RETURNING next_number-1 INTO v_number;
              IF v_number IS NULL THEN
                RAISE EXCEPTION 'receipt_sequence_exhausted' USING ERRCODE='54000';
              END IF;
              SELECT coalesce(jsonb_agg(jsonb_build_object(
                'line_number',line_number,'product_id',product_id,
                'variant_id',variant_id,'product_name',product_name,
                'variant_name',variant_name,'quantity',quantity,
                'unit_price_cents',unit_price_cents,
                'line_total_cents',line_total_cents,
                'vat_treatment_code',vat_treatment_code,
                'vat_policy_revision',vat_policy_revision,
                'vat_basis_points',vat_basis_points,
                'vat_net_cents',vat_net_cents,'vat_tax_cents',vat_tax_cents)
                ORDER BY line_number),'[]'::jsonb) INTO v_lines
                FROM pos_cashier.sale_lines
                WHERE organization_id=_owner AND sale_id=_sale;
              v_data:=jsonb_build_object(
                'schema_version',2,'receipt_kind','pos_sale',
                'organization_id',_owner,'register_id',v_sale.register_id,
                'sale_id',_sale,'receipt_number',v_number,
                'currency','EUR','subtotal_cents',v_sale.subtotal_cents,
                'tax_cents',v_sale.tax_cents,'discount_cents',v_sale.discount_cents,
                'total_cents',v_sale.total_cents,'lines',v_lines,
                'fiscal_policy_version',v_policy
              );
              v_receipt:=gen_random_uuid();
              INSERT INTO pos_cashier.receipts(
                id,organization_id,sale_id,register_id,
                receipt_number,immutable_payload,payload_sha256
              ) VALUES(v_receipt,_owner,_sale,v_sale.register_id,v_number,
                v_data,encode(sha256(convert_to(v_data::text,'UTF8')),'hex'));
              INSERT INTO pos_cashier.transaction_audit(
                id,organization_id,actor_id,sale_id,action,request_id)
              VALUES(gen_random_uuid(),_owner,v_actor,_sale,'receipt_issue',_request);
              INSERT INTO audit.security_events(
                id,actor_realm,occurred_at,actor_identity_id,device_session_id,
                action,outcome,organization_id,reason_code
              ) VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,
                'admin.pos_cashier.receipt.issue','succeeded',_owner,'verified_capture');
              RETURN jsonb_build_object('id',v_receipt,'sale_id',_sale,
                'receipt_number',v_number,'replay',false);
            END $pos_issue_receipt$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM pos_cashier.sale_lines WHERE vat_policy_revision IS NOT NULL)
        THEN RAISE EXCEPTION 'pos_vat_snapshot_requires_forward_recovery'; END IF;
      END $guard$;

      CREATE OR REPLACE FUNCTION pos_cashier.issue_verified_internal_receipt(
              _digest text,_owner text,_sale uuid,_request uuid
            ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
            SET search_path=pg_catalog,pg_temp AS $pos_issue_receipt$
            DECLARE
              v_actor uuid; v_session uuid; v_role text;
              v_sale pos_cashier.sales%ROWTYPE;
              v_policy text;
              v_number bigint;
              v_receipt uuid;
              v_data jsonb;
              v_lines jsonb;
              v_verified bigint;
              v_line_sum bigint;
              v_exists pos_cashier.receipts%ROWTYPE;
            BEGIN
              IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
                OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
                OR _sale IS NULL OR _request IS NULL
              THEN RAISE EXCEPTION 'receipt_input_invalid' USING ERRCODE='22023';
              END IF;
              PERFORM identity.lock_admin_club_authority(_digest,_owner);
              SELECT a.id,s.id,a.role INTO v_actor,v_session,v_role
                FROM identity.admin_sessions s
                JOIN identity.admin_accounts a ON a.id=s.admin_account_id
                JOIN identity.admin_organization_grants g
                  ON g.admin_account_id=a.id AND g.organization_id=_owner
                WHERE s.token_digest=_digest AND s.revoked_at IS NULL
                  AND s.expires_at>clock_timestamp() AND a.is_active
                  AND NOT a.invite_pending AND NOT a.otp2fa_enabled
                  AND a.password_hash IS NOT NULL;
              IF NOT FOUND OR v_role NOT IN ('manager','super_admin','cashier') THEN
                RAISE EXCEPTION 'receipt_actor_not_authorized' USING ERRCODE='42501';
              END IF;
              -- Cashier access is narrowly confined to that cashier's own
              -- currently assigned register and OPEN exact shift. A global role or
              -- the mere ability to call the function can never issue a receipt for
              -- someone else's paid sale; original manager behavior is preserved.
              IF v_role='cashier' THEN
                SELECT * INTO v_sale FROM pos_cashier.sales
                  WHERE organization_id=_owner AND id=_sale;
                IF NOT FOUND OR v_sale.cashier_id<>v_actor OR
                   pos_cashier.current_cashier_authority(
                     _digest,_owner,v_sale.register_id)<>v_actor
                THEN RAISE EXCEPTION 'receipt_cashier_scope_denied'
                  USING ERRCODE='42501'; END IF;
                IF NOT EXISTS(
                  SELECT 1 FROM pos_cashier.shifts sh
                  WHERE sh.id=v_sale.shift_id AND sh.organization_id=_owner
                    AND sh.register_id=v_sale.register_id
                    AND sh.cashier_id=v_actor AND sh.closed_at IS NULL
                ) THEN RAISE EXCEPTION 'receipt_cashier_shift_closed'
                  USING ERRCODE='42501'; END IF;
              END IF;
              SELECT policy_version INTO v_policy FROM pos_cashier.receipt_policies
                WHERE organization_id=_owner AND enabled
                  AND reviewed_at<=clock_timestamp() FOR SHARE;
              IF NOT FOUND THEN
                RAISE EXCEPTION 'fiscal_receipt_policy_disabled' USING ERRCODE='55000';
              END IF;
              SELECT * INTO v_sale FROM pos_cashier.sales
                WHERE organization_id=_owner AND id=_sale FOR UPDATE;
              IF v_role='cashier' AND
                 (NOT FOUND OR v_sale.cashier_id<>v_actor OR
                   NOT EXISTS(
                     SELECT 1 FROM pos_cashier.shifts sh
                     WHERE sh.id=v_sale.shift_id AND sh.organization_id=_owner
                       AND sh.register_id=v_sale.register_id
                       AND sh.cashier_id=v_actor AND sh.closed_at IS NULL)
                  OR pos_cashier.current_cashier_authority(
                    _digest,_owner,v_sale.register_id)<>v_actor)
              THEN RAISE EXCEPTION 'receipt_cashier_scope_changed'
                USING ERRCODE='42501'; END IF;
              IF NOT FOUND OR v_sale.status='voided' THEN
                RAISE EXCEPTION 'sale_unavailable_for_receipt' USING ERRCODE='42501';
              END IF;
              SELECT * INTO v_exists FROM pos_cashier.receipts
                WHERE organization_id=_owner AND sale_id=_sale;
              IF FOUND THEN
                RETURN jsonb_build_object('id',v_exists.id,
                  'receipt_number',v_exists.receipt_number,
                  'sale_id',_sale,'replay',true);
              END IF;
              SELECT coalesce(sum(amount_cents),0) INTO v_verified
                FROM pos_cashier.payment_events
                WHERE organization_id=_owner AND sale_id=_sale AND status='verified';
              SELECT coalesce(sum(line_total_cents),0) INTO v_line_sum
                FROM pos_cashier.sale_lines WHERE organization_id=_owner AND sale_id=_sale;
              IF v_verified<>v_sale.total_cents OR v_line_sum<>v_sale.subtotal_cents
                OR v_sale.currency<>'EUR' OR v_sale.status NOT IN
                  ('awaiting_payment','partially_paid','paid') THEN
                RAISE EXCEPTION 'receipt_requires_exact_verified_payment'
                  USING ERRCODE='23514';
              END IF;
      
              IF v_sale.status<>'paid' THEN
                UPDATE pos_cashier.sales SET status='paid',paid_at=clock_timestamp()
                  WHERE organization_id=_owner AND id=_sale;
              END IF;
      
              -- Atomic register-level number assignment, serialized by the
              -- receipt_sequences row lock. Never allocate a number in the UI.
              INSERT INTO pos_cashier.receipt_sequences(organization_id,register_id,next_number)
              VALUES(_owner,v_sale.register_id,1)
              ON CONFLICT(organization_id,register_id) DO NOTHING;
              UPDATE pos_cashier.receipt_sequences SET next_number=next_number+1
                WHERE organization_id=_owner AND register_id=v_sale.register_id
                  AND next_number<999999999
                RETURNING next_number-1 INTO v_number;
              IF v_number IS NULL THEN
                RAISE EXCEPTION 'receipt_sequence_exhausted' USING ERRCODE='54000';
              END IF;
              SELECT coalesce(jsonb_agg(jsonb_build_object(
                'line_number',line_number,'product_id',product_id,
                'variant_id',variant_id,'product_name',product_name,
                'variant_name',variant_name,'quantity',quantity,
                'unit_price_cents',unit_price_cents,
                'line_total_cents',line_total_cents)
                ORDER BY line_number),'[]'::jsonb) INTO v_lines
                FROM pos_cashier.sale_lines
                WHERE organization_id=_owner AND sale_id=_sale;
              v_data:=jsonb_build_object(
                'schema_version',1,'receipt_kind','pos_sale',
                'organization_id',_owner,'register_id',v_sale.register_id,
                'sale_id',_sale,'receipt_number',v_number,
                'currency','EUR','subtotal_cents',v_sale.subtotal_cents,
                'tax_cents',v_sale.tax_cents,'discount_cents',v_sale.discount_cents,
                'total_cents',v_sale.total_cents,'lines',v_lines,
                'fiscal_policy_version',v_policy
              );
              v_receipt:=gen_random_uuid();
              INSERT INTO pos_cashier.receipts(
                id,organization_id,sale_id,register_id,
                receipt_number,immutable_payload,payload_sha256
              ) VALUES(v_receipt,_owner,_sale,v_sale.register_id,v_number,
                v_data,encode(sha256(convert_to(v_data::text,'UTF8')),'hex'));
              INSERT INTO pos_cashier.transaction_audit(
                id,organization_id,actor_id,sale_id,action,request_id)
              VALUES(gen_random_uuid(),_owner,v_actor,_sale,'receipt_issue',_request);
              INSERT INTO audit.security_events(
                id,actor_realm,occurred_at,actor_identity_id,device_session_id,
                action,outcome,organization_id,reason_code
              ) VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,
                'admin.pos_cashier.receipt.issue','succeeded',_owner,'verified_capture');
              RETURN jsonb_build_object('id',v_receipt,'sale_id',_sale,
                'receipt_number',v_number,'replay',false);
            END $pos_issue_receipt$;

      CREATE OR REPLACE FUNCTION pos_cashier.settle_exact_cash_sale(
        _digest text,_owner text,_sale uuid,_request uuid,_tendered bigint
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $cash$
      DECLARE
        v_actor uuid;
        v_sale pos_cashier.sales%ROWTYPE;
        v_shift pos_cashier.shifts%ROWTYPE;
        v_payment pos_cashier.payment_events%ROWTYPE;
        v_receipt jsonb;
        v_change bigint;
        v_reference text;
        v_line record;
      BEGIN
        IF _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
          OR _sale IS NULL OR _request IS NULL
          OR _request='00000000-0000-0000-0000-000000000000'::uuid
          OR _tendered IS NULL OR _tendered NOT BETWEEN 1 AND 100000000
        THEN RAISE EXCEPTION 'cash_tender_input_invalid' USING ERRCODE='22023';
        END IF;

        -- Obtain exact owner/register without assuming the browser can pick
        -- an arbitrary cashier or shift. Authorization is freshly checked
        -- before any shift or sale row lock.
        SELECT * INTO v_sale FROM pos_cashier.sales
          WHERE organization_id=_owner AND id=_sale;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'cash_tender_sale_unavailable' USING ERRCODE='42501';
        END IF;
        v_actor:=pos_cashier.current_cashier_authority(
          _digest,_owner,v_sale.register_id);
        SELECT * INTO v_shift FROM pos_cashier.shifts
          WHERE id=v_sale.shift_id AND organization_id=_owner
            AND register_id=v_sale.register_id AND cashier_id=v_actor
          FOR UPDATE;
        IF NOT FOUND OR v_shift.closed_at IS NOT NULL THEN
          RAISE EXCEPTION 'cash_tender_shift_unavailable' USING ERRCODE='42501';
        END IF;
        SELECT * INTO v_sale FROM pos_cashier.sales
          WHERE organization_id=_owner AND id=_sale FOR UPDATE;
        IF NOT FOUND OR v_sale.cashier_id<>v_actor
          OR v_sale.shift_id<>v_shift.id
          OR v_sale.register_id<>v_shift.register_id THEN
          RAISE EXCEPTION 'cash_tender_scope_changed' USING ERRCODE='42501';
        END IF;

        v_reference:='pos_cash_'||_request::text;
        SELECT * INTO v_payment FROM pos_cashier.payment_events
          WHERE organization_id=_owner
            AND verification_reference=v_reference
            AND payment_kind='cash' FOR UPDATE;
        IF FOUND THEN
          IF v_payment.sale_id<>_sale
            OR v_payment.recorded_by<>v_actor
            OR v_payment.status<>'verified'
            OR v_payment.cash_tendered_cents<>_tendered
            OR v_payment.amount_cents<>v_sale.total_cents
          THEN RAISE EXCEPTION 'cash_tender_replay_mismatch' USING ERRCODE='23505';
          END IF;
          SELECT jsonb_build_object('receipt_id',r.id,
             'receipt_number',r.receipt_number)
            INTO v_receipt FROM pos_cashier.receipts r
            WHERE r.organization_id=_owner AND r.sale_id=_sale;
          IF v_receipt IS NULL THEN
            RAISE EXCEPTION 'cash_tender_receipt_missing' USING ERRCODE='23514';
          END IF;
          RETURN v_receipt||jsonb_build_object(
            'organization_id',_owner,'sale_id',_sale,'replay',true,
            'tendered_cents',v_payment.cash_tendered_cents,
            'change_cents',v_payment.cash_change_cents,
            'total_cents',v_sale.total_cents);
        END IF;

        -- Never accept money if the receipt cannot legally be issued.
        -- Both tables are empty and disabled by default.
        IF NOT EXISTS(SELECT 1 FROM pos_cashier.checkout_policies
          WHERE organization_id=_owner AND enabled
            AND tax_treatment='verified_exempt'
            AND reviewed_at<=clock_timestamp() FOR SHARE)
          OR NOT EXISTS(SELECT 1 FROM pos_cashier.receipt_policies
          WHERE organization_id=_owner AND enabled
            AND reviewed_at<=clock_timestamp() FOR SHARE)
        THEN RAISE EXCEPTION 'cash_tender_fiscal_policy_disabled'
          USING ERRCODE='55000'; END IF;

        IF v_sale.status<>'awaiting_payment'
          OR v_sale.total_cents NOT BETWEEN 1 AND 100000000
          OR _tendered<v_sale.total_cents
          OR EXISTS (SELECT 1 FROM pos_cashier.payment_events p
            WHERE p.organization_id=_owner AND p.sale_id=_sale)
          OR EXISTS (SELECT 1 FROM pos_cashier.receipts r
            WHERE r.organization_id=_owner AND r.sale_id=_sale)
        THEN RAISE EXCEPTION 'cash_tender_sale_not_payable'
          USING ERRCODE='42501'; END IF;
        IF NOT EXISTS (SELECT 1 FROM pos_cashier.sale_reservations
          WHERE organization_id=_owner AND sale_id=_sale
            AND released_at IS NULL AND consumed_at IS NULL)
        THEN RAISE EXCEPTION 'cash_tender_inventory_not_reserved'
          USING ERRCODE='23514'; END IF;
        -- Recheck the current assignment even if a cart was prepared earlier.
        -- The only supported settlement is still an explicitly exempt sale.
        IF v_sale.tax_cents<>0 OR NOT EXISTS(
          SELECT 1 FROM pos_cashier.sale_lines
          WHERE organization_id=_owner AND sale_id=_sale)
        THEN RAISE EXCEPTION 'cash_tender_tax_snapshot_invalid' USING ERRCODE='55000'; END IF;
        FOR v_line IN
          SELECT product_id,variant_id FROM pos_cashier.sale_lines
          WHERE organization_id=_owner AND sale_id=_sale
          ORDER BY product_id,variant_id
        LOOP
          PERFORM pos_cashier.require_reviewed_exempt_variant(
            _owner,v_line.product_id,v_line.variant_id);
        END LOOP;
        v_change:=_tendered-v_sale.total_cents;

        INSERT INTO pos_cashier.payment_events(
          id,organization_id,sale_id,payment_kind,status,amount_cents,
          verification_reference,recorded_by,verified_at,
          cash_tendered_cents,cash_change_cents)
        VALUES(
          gen_random_uuid(),_owner,_sale,'cash','verified',v_sale.total_cents,
          v_reference,v_actor,clock_timestamp(),_tendered,v_change);
        INSERT INTO pos_cashier.transaction_audit(
          id,organization_id,actor_id,sale_id,action,request_id)
        VALUES(gen_random_uuid(),_owner,v_actor,_sale,'cash_verify',_request);

        -- Same database transaction: paid sale, numbered immutable receipt
        -- and reservation consumption either all succeed or all roll back.
        v_receipt:=pos_cashier.issue_verified_internal_receipt(
          _digest,_owner,_sale,gen_random_uuid());
        RETURN jsonb_build_object(
          'organization_id',_owner,'sale_id',_sale,
          'receipt_id',v_receipt->'id',
          'receipt_number',v_receipt->'receipt_number',
          'replay',false,'total_cents',v_sale.total_cents,
          'tendered_cents',_tendered,'change_cents',v_change);
      END $cash$;

      CREATE OR REPLACE FUNCTION pos_cashier.prepare_cashier_checkout(
        _digest text,_owner text,_register text,_shift uuid,
        _request uuid,_items jsonb
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $checkout$
      DECLARE
        v_actor uuid; v_shift pos_cashier.shifts%ROWTYPE;
        v_location varchar(80); v_sale uuid; v_existing pos_cashier.sales%ROWTYPE;
        v_hash text; v_line record; v_stock pos_cashier.stock%ROWTYPE;
        v_price pos.product_variants%ROWTYPE; v_product pos.products%ROWTYPE;
        v_sum bigint:=0; v_lines int:=0;
      BEGIN
        IF _shift IS NULL OR _request IS NULL
          OR _request='00000000-0000-0000-0000-000000000000'::uuid
          OR _items IS NULL OR jsonb_typeof(_items)<>'array'
          OR jsonb_array_length(_items) NOT BETWEEN 1 AND 30
        THEN RAISE EXCEPTION 'checkout_request_invalid' USING ERRCODE='22023';
        END IF;
        -- A fully verified tax policy is a mandatory release gate.
        -- Exempt-only is explicit: never silently invent VAT rates.
        IF NOT EXISTS(SELECT 1 FROM pos_cashier.checkout_policies
          WHERE organization_id=_owner AND enabled
            AND tax_treatment='verified_exempt' AND reviewed_at<=clock_timestamp() FOR SHARE)
        THEN RAISE EXCEPTION 'checkout_tax_policy_disabled' USING ERRCODE='55000';
        END IF;
        v_actor:=pos_cashier.current_cashier_authority(_digest,_owner,_register);
        SELECT * INTO v_shift FROM pos_cashier.shifts
          WHERE id=_shift AND organization_id=_owner
            AND register_id=_register AND cashier_id=v_actor FOR UPDATE;
        IF NOT FOUND OR v_shift.closed_at IS NOT NULL THEN
          RAISE EXCEPTION 'checkout_shift_closed_or_unassigned' USING ERRCODE='42501';
        END IF;
        SELECT r.location_id INTO v_location FROM pos_cashier.registers r
          WHERE r.organization_id=_owner AND r.id=_register AND r.is_active FOR SHARE;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'checkout_register_unavailable' USING ERRCODE='42501';
        END IF;

        -- Validate canonical, strictly bounded cart before any write.
        IF EXISTS (
          SELECT 1 FROM jsonb_array_elements(_items) e
          WHERE jsonb_typeof(e.value)<>'object'
            OR (SELECT count(*) FROM jsonb_object_keys(e.value))<>3
            OR NOT (e.value ?& ARRAY['product_id','variant_id','quantity'])
            OR jsonb_typeof(e.value->'product_id')<>'string'
            OR jsonb_typeof(e.value->'variant_id')<>'string'
            OR jsonb_typeof(e.value->'quantity')<>'number'
            OR e.value->>'product_id' !~ '^[A-Za-z0-9_-]{1,80}$'
            OR e.value->>'variant_id' !~ '^[A-Za-z0-9_-]{1,60}$'
            OR e.value->>'quantity' !~ '^[0-9]{1,2}$'
            OR (e.value->>'quantity')::integer NOT BETWEEN 1 AND 99
        ) OR (
          SELECT count(DISTINCT (e.value->>'product_id',e.value->>'variant_id'))
          FROM jsonb_array_elements(_items) e
        ) <> jsonb_array_length(_items)
        THEN RAISE EXCEPTION 'checkout_items_invalid_or_duplicate' USING ERRCODE='22023';
        END IF;

        v_hash:=encode(sha256(convert_to(_items::text,'UTF8')),'hex');
        SELECT * INTO v_existing FROM pos_cashier.sales
          WHERE organization_id=_owner AND request_id=_request FOR UPDATE;
        IF FOUND THEN
          IF v_existing.checkout_request_sha256 IS DISTINCT FROM v_hash
             OR v_existing.register_id<>_register
             OR v_existing.shift_id<>_shift
             OR v_existing.cashier_id<>v_actor
          THEN RAISE EXCEPTION 'checkout_replay_mismatch' USING ERRCODE='23505'; END IF;
          RETURN jsonb_build_object('organization_id',_owner,
            'sale_id',v_existing.id,'status',v_existing.status,
            'total_cents',v_existing.total_cents,'replay',true);
        END IF;

        -- Lock each stock row in deterministic key order, preventing the
        -- cashier from overselling an already reserved item.
        FOR v_line IN
          SELECT value->>'product_id' AS product_id,
            value->>'variant_id' AS variant_id,
            (value->>'quantity')::integer AS quantity
          FROM jsonb_array_elements(_items)
          ORDER BY product_id,variant_id
        LOOP
          SELECT * INTO v_stock FROM pos_cashier.stock
            WHERE organization_id=_owner AND location_id=v_location
              AND product_id=v_line.product_id AND variant_id=v_line.variant_id
            FOR UPDATE;
          IF NOT FOUND OR v_stock.on_hand-v_stock.reserved<v_line.quantity THEN
            RAISE EXCEPTION 'checkout_insufficient_available_stock'
              USING ERRCODE='23514';
          END IF;
          SELECT * INTO v_product FROM pos.products
            WHERE organization_id=_owner AND id=v_line.product_id AND active FOR SHARE;
          IF NOT FOUND OR NOT EXISTS(
            SELECT 1 FROM pos.categories WHERE organization_id=_owner
              AND id=v_product.category_id AND active
          ) THEN RAISE EXCEPTION 'checkout_product_not_sellable' USING ERRCODE='22023'; END IF;
          SELECT * INTO v_price FROM pos.product_variants
            WHERE organization_id=_owner AND product_id=v_line.product_id
              AND id=v_line.variant_id FOR SHARE;
          IF NOT FOUND OR v_price.price_cents<=0 THEN
            RAISE EXCEPTION 'checkout_variant_not_sellable' USING ERRCODE='22023';
          END IF;
          PERFORM pos_cashier.require_reviewed_exempt_variant(
            _owner,v_line.product_id,v_line.variant_id);
          v_sum:=v_sum+(v_line.quantity::bigint*v_price.price_cents);
          IF v_sum>100000000 THEN
            RAISE EXCEPTION 'checkout_total_out_of_range' USING ERRCODE='23514';
          END IF;
        END LOOP;

        v_sale:=gen_random_uuid();
        INSERT INTO pos_cashier.sales(
          id,organization_id,register_id,shift_id,cashier_id,
          request_id,checkout_request_sha256,subtotal_cents,total_cents)
        VALUES(v_sale,_owner,_register,_shift,v_actor,
          _request,v_hash,v_sum,v_sum);

        FOR v_line IN
          SELECT value->>'product_id' AS product_id,
            value->>'variant_id' AS variant_id,
            (value->>'quantity')::integer AS quantity
          FROM jsonb_array_elements(_items)
          ORDER BY product_id,variant_id
        LOOP
          v_lines:=v_lines+1;
          SELECT * INTO v_product FROM pos.products
            WHERE organization_id=_owner AND id=v_line.product_id AND active;
          SELECT * INTO v_price FROM pos.product_variants
            WHERE organization_id=_owner AND product_id=v_line.product_id
              AND id=v_line.variant_id;
          INSERT INTO pos_cashier.sale_lines(
            sale_id,organization_id,line_number,product_id,variant_id,
            product_name,variant_name,quantity,unit_price_cents,unit_cost_cents)
          VALUES(v_sale,_owner,v_lines,v_line.product_id,v_line.variant_id,
            v_product.name,v_price.name,v_line.quantity,
            v_price.price_cents,v_price.cost_cents);
          UPDATE pos_cashier.stock SET reserved=reserved+v_line.quantity,version=version+1
            WHERE organization_id=_owner AND location_id=v_location
              AND product_id=v_line.product_id AND variant_id=v_line.variant_id
              AND on_hand-reserved>=v_line.quantity;
          IF NOT FOUND THEN
            RAISE EXCEPTION 'checkout_stock_conflict' USING ERRCODE='40001';
          END IF;
          INSERT INTO pos_cashier.sale_reservations(
            organization_id,sale_id,line_number,location_id,
            product_id,variant_id,quantity)
          VALUES(_owner,v_sale,v_lines,v_location,
            v_line.product_id,v_line.variant_id,v_line.quantity);
        END LOOP;
        INSERT INTO pos_cashier.transaction_audit(id,organization_id,actor_id,sale_id,action,request_id)
        VALUES(gen_random_uuid(),_owner,v_actor,v_sale,'sale_create',_request);
        RETURN jsonb_build_object('organization_id',_owner,
          'sale_id',v_sale,'status','awaiting_payment',
          'total_cents',v_sum,'replay',false);
      END $checkout$;

      DROP FUNCTION pos_cashier.require_current_exempt_sale_snapshot(text,uuid);
      DROP FUNCTION pos_cashier.require_exempt_snapshot_revision(text,text,text);
      DROP FUNCTION pos_cashier.vat_inclusive_tax_cents(bigint,text,integer);
      ALTER TABLE pos_cashier.sale_lines
        DROP CONSTRAINT fk_pos_sale_line_vat_snapshot,
        DROP CONSTRAINT ck_pos_sale_line_vat_snapshot,
        DROP COLUMN vat_basis_points,
        DROP COLUMN vat_tax_cents,
        DROP COLUMN vat_net_cents,
        DROP COLUMN vat_policy_revision,
        DROP COLUMN vat_treatment_code;
      """);
}
