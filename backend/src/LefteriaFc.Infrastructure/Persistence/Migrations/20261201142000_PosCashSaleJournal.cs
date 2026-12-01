using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Private, opt-in cash merchandise revenue journal. No runtime grant,
/// automatic consumer, historic backfill, fee allocation, or statutory GL claim.
/// Explicit reviewed account mappings are required per original POS location.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261201142000_PosCashSaleJournal")]
public sealed class PosCashSaleJournal : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE finance.pos_journal_accounts (
        organization_id varchar(32) NOT NULL REFERENCES club.organizations(id) ON DELETE RESTRICT,
        code varchar(40) NOT NULL CHECK(code ~ '^[A-Za-z0-9_-]{1,40}$'),
        name varchar(160) NOT NULL CHECK(length(btrim(name)) BETWEEN 1 AND 160),
        kind varchar(12) NOT NULL CHECK(kind IN ('asset','revenue')),
        active boolean NOT NULL DEFAULT false,
        PRIMARY KEY(organization_id,code)
      );
      CREATE TABLE finance.pos_cash_journal_mappings (
        organization_id varchar(32) NOT NULL,
        location_id varchar(80) NOT NULL,
        revision integer NOT NULL CHECK(revision BETWEEN 1 AND 1000000),
        cash_account varchar(40) NOT NULL,
        revenue_account varchar(40) NOT NULL,
        proposed_by uuid NOT NULL REFERENCES identity.admin_accounts(id),
        reviewed_by uuid NOT NULL REFERENCES identity.admin_accounts(id),
        reviewed_at timestamptz NOT NULL,
        review_reference varchar(160) NOT NULL CHECK(length(btrim(review_reference)) BETWEEN 10 AND 160),
        enabled boolean NOT NULL DEFAULT false,
        PRIMARY KEY(organization_id,location_id,revision),
        CHECK(proposed_by<>reviewed_by AND cash_account<>revenue_account),
        FOREIGN KEY(organization_id,location_id) REFERENCES pos.locations(organization_id,id) ON DELETE RESTRICT,
        FOREIGN KEY(organization_id,cash_account) REFERENCES finance.pos_journal_accounts(organization_id,code) ON DELETE RESTRICT,
        FOREIGN KEY(organization_id,revenue_account) REFERENCES finance.pos_journal_accounts(organization_id,code) ON DELETE RESTRICT
      );
      CREATE UNIQUE INDEX uq_pos_enabled_cash_journal_mapping
        ON finance.pos_cash_journal_mappings(organization_id,location_id) WHERE enabled;
      CREATE TABLE finance.pos_cash_sale_journals (
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
        organization_id varchar(32) NOT NULL REFERENCES club.organizations(id) ON DELETE RESTRICT,
        source_event_id uuid NOT NULL UNIQUE REFERENCES pos_cashier.finance_posting_outbox(id) ON DELETE RESTRICT,
        receipt_id uuid NOT NULL UNIQUE REFERENCES pos_cashier.receipts(id) ON DELETE RESTRICT,
        sale_id uuid NOT NULL,
        location_id varchar(80) NOT NULL,
        mapping_revision integer NOT NULL,
        debit_account varchar(40) NOT NULL,
        credit_account varchar(40) NOT NULL,
        debit_cents bigint NOT NULL CHECK(debit_cents BETWEEN 1 AND 100000000),
        credit_cents bigint NOT NULL CHECK(credit_cents BETWEEN 1 AND 100000000),
        currency char(3) NOT NULL DEFAULT 'EUR' CHECK(currency='EUR'),
        source_sha256 char(64) COLLATE "C" NOT NULL CHECK(source_sha256 ~ '^[a-f0-9]{64}$'),
        receipt_issued_at timestamptz NOT NULL,
        posted_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        CHECK(debit_account<>credit_account AND debit_cents=credit_cents),
        FOREIGN KEY(organization_id,sale_id) REFERENCES pos_cashier.sales(organization_id,id) ON DELETE RESTRICT,
        FOREIGN KEY(organization_id,location_id,mapping_revision)
          REFERENCES finance.pos_cash_journal_mappings(organization_id,location_id,revision) ON DELETE RESTRICT,
        FOREIGN KEY(organization_id,debit_account) REFERENCES finance.pos_journal_accounts(organization_id,code) ON DELETE RESTRICT,
        FOREIGN KEY(organization_id,credit_account) REFERENCES finance.pos_journal_accounts(organization_id,code) ON DELETE RESTRICT
      );
      ALTER TABLE finance.pos_journal_accounts ENABLE ROW LEVEL SECURITY;
      ALTER TABLE finance.pos_cash_journal_mappings ENABLE ROW LEVEL SECURITY;
      ALTER TABLE finance.pos_cash_sale_journals ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON finance.pos_journal_accounts,finance.pos_cash_journal_mappings,finance.pos_cash_sale_journals FROM PUBLIC;
      CREATE TRIGGER pos_cash_journal_immutable BEFORE UPDATE OR DELETE ON finance.pos_cash_sale_journals
        FOR EACH ROW EXECUTE FUNCTION pos_cashier.reject_finance_posting_mutation();

      CREATE FUNCTION finance.guard_pos_cash_journal_mapping()
      RETURNS trigger LANGUAGE plpgsql
      SET search_path=pg_catalog,pg_temp AS $mapping_guard$
      BEGIN
        IF TG_OP='DELETE' THEN
          RAISE EXCEPTION 'pos_journal_mapping_history_immutable' USING ERRCODE='42501';
        END IF;
        IF (to_jsonb(NEW)-'enabled') IS DISTINCT FROM (to_jsonb(OLD)-'enabled')
        THEN RAISE EXCEPTION 'pos_journal_mapping_history_immutable' USING ERRCODE='42501'; END IF;
        RETURN NEW;
      END $mapping_guard$;
      CREATE TRIGGER pos_cash_journal_mapping_immutable
        BEFORE UPDATE OR DELETE ON finance.pos_cash_journal_mappings
        FOR EACH ROW EXECUTE FUNCTION finance.guard_pos_cash_journal_mapping();
      REVOKE ALL ON FUNCTION finance.guard_pos_cash_journal_mapping() FROM PUBLIC;

      -- A restricted database-owner operation. No API, job, or runtime EXECUTE
      -- grant. Mappings are deliberately not provisioned by this migration.
      CREATE FUNCTION finance.post_verified_pos_cash_sale(_owner text,_event uuid)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE
      SET search_path=pg_catalog,pg_temp AS $cash_journal$
      DECLARE
        v_event pos_cashier.finance_posting_outbox%ROWTYPE;
        v_receipt pos_cashier.receipts%ROWTYPE;
        v_sale pos_cashier.sales%ROWTYPE;
        v_mapping finance.pos_cash_journal_mappings%ROWTYPE;
        v_journal finance.pos_cash_sale_journals%ROWTYPE;
        v_location text; v_locations bigint; v_lines bigint; v_reserved bigint;
        v_gross bigint; v_net bigint; v_tax bigint; v_payment_count bigint; v_cash bigint;
      BEGIN
        IF _owner IS NULL OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy') OR _event IS NULL
        THEN RAISE EXCEPTION 'pos_journal_input_invalid' USING ERRCODE='22023'; END IF;
        -- Serialize retries for precisely one immutable outbox event.
        SELECT * INTO v_event FROM pos_cashier.finance_posting_outbox
          WHERE organization_id=_owner AND id=_event AND event_kind='sale_receipted' FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'pos_journal_source_unavailable' USING ERRCODE='42501'; END IF;
        SELECT * INTO v_receipt FROM pos_cashier.receipts
          WHERE organization_id=_owner AND id=v_event.source_id AND sale_id=v_event.sale_id;
        SELECT * INTO v_sale FROM pos_cashier.sales
          WHERE organization_id=_owner AND id=v_event.sale_id;
        IF v_receipt.id IS NULL OR v_sale.id IS NULL OR v_sale.status<>'paid'
          OR v_sale.currency<>'EUR' OR v_event.currency<>'EUR'
          OR v_event.amount_cents<>v_sale.total_cents
          OR v_sale.tax_cents<>0 OR v_sale.discount_cents<>0
          OR v_receipt.payload_sha256 IS DISTINCT FROM v_event.source_sha256
          OR v_receipt.payload_sha256 IS DISTINCT FROM encode(sha256(convert_to(v_receipt.immutable_payload::text,'UTF8')),'hex')
          OR v_receipt.immutable_payload->>'schema_version' IS DISTINCT FROM '2'
          OR v_receipt.immutable_payload->>'organization_id' IS DISTINCT FROM _owner
          OR v_receipt.immutable_payload->>'sale_id' IS DISTINCT FROM v_sale.id::text
          OR v_receipt.immutable_payload->>'total_cents' IS DISTINCT FROM v_sale.total_cents::text
        THEN RAISE EXCEPTION 'pos_journal_receipt_not_reconciled' USING ERRCODE='23514'; END IF;

        SELECT * INTO v_journal FROM finance.pos_cash_sale_journals
          WHERE organization_id=_owner AND source_event_id=_event;
        IF FOUND THEN
          IF v_journal.sale_id<>v_sale.id OR v_journal.receipt_id<>v_receipt.id
            OR v_journal.source_sha256<>v_event.source_sha256
            OR v_journal.debit_cents<>v_event.amount_cents OR v_journal.credit_cents<>v_event.amount_cents
          THEN RAISE EXCEPTION 'pos_journal_replay_conflict' USING ERRCODE='23514'; END IF;
          RETURN jsonb_build_object('journal_id',v_journal.id,'source_event_id',_event,
            'replay',true,'amount_cents',v_journal.debit_cents);
        END IF;

        -- The source must have precisely one verified counted cash payment;
        -- card, refunds, discounts and historic unknown classifications stay in review.
        SELECT count(*),coalesce(sum(amount_cents) FILTER(
          WHERE status='verified' AND payment_kind='cash'
            AND cash_tendered_cents=amount_cents+cash_change_cents),0)
          INTO v_payment_count,v_cash FROM pos_cashier.payment_events
          WHERE organization_id=_owner AND sale_id=v_sale.id;
        IF v_payment_count<>1 OR v_cash<>v_sale.total_cents
        THEN RAISE EXCEPTION 'pos_journal_payment_not_supported' USING ERRCODE='23514'; END IF;

        SELECT count(*),coalesce(sum(line_total_cents),0),coalesce(sum(vat_net_cents),0),
          coalesce(sum(vat_tax_cents),0)
          INTO v_lines,v_gross,v_net,v_tax FROM pos_cashier.sale_lines
          WHERE organization_id=_owner AND sale_id=v_sale.id;
        IF v_lines NOT BETWEEN 1 AND 30 OR v_gross<>v_sale.total_cents
          OR v_net<>v_gross OR v_tax<>0 OR EXISTS(
            SELECT 1 FROM pos_cashier.sale_lines WHERE organization_id=_owner AND sale_id=v_sale.id
              AND (vat_treatment_code IS DISTINCT FROM 'exempt'
                OR vat_policy_revision IS NULL OR vat_net_cents IS DISTINCT FROM line_total_cents
                OR vat_tax_cents IS DISTINCT FROM 0::bigint OR vat_basis_points IS NOT NULL))
        THEN RAISE EXCEPTION 'pos_journal_tax_evidence_invalid' USING ERRCODE='23514'; END IF;
        -- Use consumed sale reservations, not today's register or player location.
        SELECT count(*),count(DISTINCT location_id),min(location_id)
          INTO v_reserved,v_locations,v_location FROM pos_cashier.sale_reservations
          WHERE organization_id=_owner AND sale_id=v_sale.id
            AND consumed_at IS NOT NULL AND released_at IS NULL;
        IF v_reserved<>v_lines OR v_locations<>1 OR v_location IS NULL
        THEN RAISE EXCEPTION 'pos_journal_location_evidence_invalid' USING ERRCODE='23514'; END IF;

        SELECT m.* INTO v_mapping FROM finance.pos_cash_journal_mappings m
          JOIN finance.pos_journal_accounts d ON d.organization_id=m.organization_id AND d.code=m.cash_account
          JOIN finance.pos_journal_accounts c ON c.organization_id=m.organization_id AND c.code=m.revenue_account
          WHERE m.organization_id=_owner AND m.location_id=v_location AND m.enabled
            AND m.reviewed_at<=clock_timestamp()
            AND d.active AND d.kind='asset' AND c.active AND c.kind='revenue'
          FOR SHARE OF m,d,c;
        IF NOT FOUND THEN RAISE EXCEPTION 'pos_journal_mapping_not_approved' USING ERRCODE='55000'; END IF;

        INSERT INTO finance.pos_cash_sale_journals(organization_id,source_event_id,receipt_id,sale_id,
          location_id,mapping_revision,debit_account,credit_account,debit_cents,credit_cents,
          source_sha256,receipt_issued_at)
        VALUES(_owner,_event,v_receipt.id,v_sale.id,v_location,v_mapping.revision,
          v_mapping.cash_account,v_mapping.revenue_account,v_event.amount_cents,v_event.amount_cents,
          v_event.source_sha256,v_receipt.issued_at) RETURNING * INTO v_journal;
        RETURN jsonb_build_object('journal_id',v_journal.id,'source_event_id',_event,
          'replay',false,'amount_cents',v_journal.debit_cents);
      END $cash_journal$;
      REVOKE ALL ON FUNCTION finance.post_verified_pos_cash_sale(text,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM finance.pos_cash_sale_journals)
          OR EXISTS(SELECT 1 FROM finance.pos_cash_journal_mappings)
          OR EXISTS(SELECT 1 FROM finance.pos_journal_accounts)
        THEN RAISE EXCEPTION 'pos_cash_journal_requires_forward_recovery'; END IF;
      END $guard$;
      DROP FUNCTION finance.post_verified_pos_cash_sale(text,uuid);
      DROP TABLE finance.pos_cash_sale_journals;
      DROP TABLE finance.pos_cash_journal_mappings;
      DROP FUNCTION finance.guard_pos_cash_journal_mapping();
      DROP TABLE finance.pos_journal_accounts;
      """);
}
