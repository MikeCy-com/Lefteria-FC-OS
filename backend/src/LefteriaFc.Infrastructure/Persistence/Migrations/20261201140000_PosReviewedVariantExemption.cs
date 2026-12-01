using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Require explicit effective per-variant exemption before reservation
/// and cash settlement. Does not enable taxable checkout or any fiscal policy.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261201140000_PosReviewedVariantExemption")]
public sealed class PosReviewedVariantExemption : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION pos_cashier.require_reviewed_exempt_variant(
        _owner text,_product text,_variant text
      ) RETURNS void LANGUAGE plpgsql VOLATILE
      SET search_path=pg_catalog,pg_temp AS $reviewed_exempt$
      DECLARE v_day date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
      BEGIN
        -- An organization policy alone cannot establish exemption for an item.
        -- Lock both assignment and treatment while reserving or collecting cash.
        PERFORM 1 FROM pos_cashier.variant_vat_assignments a
          JOIN pos_cashier.vat_treatments t
            ON t.organization_id=a.organization_id AND t.code=a.treatment_code
              AND t.policy_revision=a.treatment_revision
          WHERE a.organization_id=_owner AND a.product_id=_product
            AND a.variant_id=_variant AND a.treatment_code='exempt'
            AND t.basis_points IS NULL AND t.enabled
            AND a.approved_at<=clock_timestamp() AND t.reviewed_at<=clock_timestamp()
            AND t.effective_from<=v_day
            AND (t.effective_until IS NULL OR t.effective_until>=v_day)
          FOR SHARE OF a,t;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'checkout_variant_exemption_not_reviewed' USING ERRCODE='55000';
        END IF;
      END $reviewed_exempt$;
      REVOKE ALL ON FUNCTION pos_cashier.require_reviewed_exempt_variant(text,text,text) FROM PUBLIC;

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
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM pos_cashier.checkout_policies WHERE enabled)
        THEN RAISE EXCEPTION 'pos_variant_tax_boundary_requires_forward_recovery'; END IF;
      END $guard$;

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
            AND reviewed_at<=clock_timestamp())
          OR NOT EXISTS(SELECT 1 FROM pos_cashier.receipt_policies
          WHERE organization_id=_owner AND enabled
            AND reviewed_at<=clock_timestamp())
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
            AND tax_treatment='verified_exempt' AND reviewed_at<=clock_timestamp())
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

      DROP FUNCTION pos_cashier.require_reviewed_exempt_variant(text,text,text);
      """);
}
