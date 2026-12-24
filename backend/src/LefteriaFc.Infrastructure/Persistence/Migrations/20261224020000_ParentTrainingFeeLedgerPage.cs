using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261224020000_ParentTrainingFeeLedgerPage")]
public sealed class ParentTrainingFeeLedgerPage : Migration
{
    // Owner-only foundation. No application role grant or legacy reader change.
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION finance.read_parent_training_fee_page(
        _identity uuid,_phone text,_role text,_expires timestamptz,
        _player text,_limit integer,_before_month date,_before_id uuid
      ) RETURNS jsonb
      LANGUAGE plpgsql STABLE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $ledger$
      DECLARE
        v_day date:=(statement_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        v_result jsonb;
        v_selected boolean;
        v_valid boolean;
      BEGIN
        IF _identity IS NULL OR _phone IS NULL OR _phone !~ '^[1-9][0-9]{7,14}$'
          OR _role IS DISTINCT FROM 'parent' OR _expires IS NULL OR _expires<=statement_timestamp()
          OR NOT EXISTS(SELECT 1 FROM identity.mobile_identities i
            WHERE i.id=_identity AND i.normalized_phone=_phone
              AND i.role='parent' AND i.is_active)
        THEN RAISE EXCEPTION 'parent_fee_access_denied' USING ERRCODE='42501'; END IF;
        IF _limit IS NULL OR _limit NOT BETWEEN 1 AND 100
          OR (_before_month IS NULL)<>(_before_id IS NULL)
          OR (_before_month IS NOT NULL AND
                (NOT isfinite(_before_month) OR EXTRACT(day FROM _before_month)<>1))
          OR (_player IS NOT NULL AND (length(_player) NOT BETWEEN 1 AND 128
                OR _player ~ '[[:cntrl:]]'))
        THEN RAISE EXCEPTION 'invalid_parent_fee_page' USING ERRCODE='22023'; END IF;

        -- The same statement snapshot supplies both the full selected summary
        -- and the bounded page. A later page reauthorizes; it is not a frozen
        -- transaction snapshot or a grant based on the cursor.
        WITH roster AS MATERIALIZED (
          SELECT DISTINCT p.id,p.name,p.organization_id
          FROM identity.current_phone_granted_children(_identity,_phone,_role,_expires) a
          JOIN club.players p ON p.id=a.player_id AND p.organization_id=a.organization_id
          WHERE p.organization_id='lefteria_fc_academy' AND p.team_type='Academy'
            AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
        ), eligible AS MATERIALIZED (
          SELECT f.id,f.player_id,p.name AS child_name,f.fee_month,
            f.invoice_due_date AS due_date,f.amount_cents,f.currency,f.status,
            coalesce(r.status,'not_created') AS payment_status,
            CASE
              WHEN f.currency<>'EUR' OR f.status NOT IN ('issued','paid','review_required')
                OR NOT isfinite(f.fee_month) OR NOT isfinite(f.invoice_due_date)
                OR f.amount_cents NOT BETWEEN 1 AND 100000000
                OR (f.payment_request_id IS NOT NULL AND
                  (r.id IS NULL OR r.status NOT IN
                    ('initiating','ready','awaiting_settlement','paid','failed','review_required')))
                THEN 'invalid'
              WHEN f.status='paid' THEN 'paid'
              WHEN f.status='review_required' OR r.status IN ('review_required','paid')
                OR cr.id IS NOT NULL
                OR (r.id IS NOT NULL AND
                  (r.organization_id IS DISTINCT FROM f.organization_id
                    OR r.amount_cents IS DISTINCT FROM f.amount_cents
                    OR r.currency IS DISTINCT FROM f.currency
                    OR r.purpose IS DISTINCT FROM ('Academy training '||to_char(f.fee_month,'YYYY-MM'))
                    OR r.payer_email IS DISTINCT FROM f.payer_email
                    OR r.payer_first_name IS DISTINCT FROM f.payer_first_name
                    OR r.payer_last_name IS DISTINCT FROM f.payer_last_name))
                THEN 'review'
              WHEN r.status IN ('initiating','awaiting_settlement') THEN 'pending'
              WHEN f.invoice_due_date<=v_day THEN 'due'
              ELSE 'upcoming'
            END AS bucket,
            CASE WHEN f.status='paid' THEN f.paid_at ELSE NULL END AS paid_at,
            CASE WHEN f.status='paid' AND f.paid_at IS NOT NULL THEN
              CASE WHEN cr.id IS NOT NULL AND f.payment_request_id IS NULL
                    AND cr.organization_id=f.organization_id AND cr.amount_cents=f.amount_cents
                    THEN 'cash'
                   WHEN cr.id IS NULL AND r.status='paid'
                    AND r.organization_id=f.organization_id AND r.amount_cents=f.amount_cents
                    AND r.currency=f.currency AND r.payer_email=f.payer_email
                    AND r.purpose=('Academy training '||to_char(f.fee_month,'YYYY-MM'))
                    AND r.payer_first_name=f.payer_first_name AND r.payer_last_name=f.payer_last_name
                    AND nullif(btrim(r.captured_transaction_id),'') IS NOT NULL
                    THEN 'card'
              END
            END AS payment_method
          FROM finance.training_fee_issues f
          JOIN roster p ON p.id=f.player_id AND p.organization_id=f.organization_id
          LEFT JOIN finance.payment_requests r ON r.id=f.payment_request_id
          LEFT JOIN finance.training_fee_cash_receipts cr ON cr.fee_issue_id=f.id
          WHERE f.payer_identity_id=_identity AND f.status<>'cancelled'
            AND (_player IS NULL OR f.player_id=_player)
        ), summary AS (
          SELECT count(*) AS fee_count,
            coalesce(sum(amount_cents) FILTER (WHERE bucket='due'),0)::bigint AS due_cents,
            coalesce(sum(amount_cents) FILTER (WHERE bucket='upcoming'),0)::bigint AS upcoming_cents,
            coalesce(sum(amount_cents) FILTER (WHERE bucket='pending'),0)::bigint AS pending_cents,
            coalesce(sum(amount_cents) FILTER (WHERE bucket='review'),0)::bigint AS review_cents,
            coalesce(sum(amount_cents) FILTER (WHERE bucket='paid'),0)::bigint AS paid_cents,
            coalesce(sum(amount_cents) FILTER (WHERE bucket IN ('due','upcoming','pending','review')),0)::bigint AS open_cents,
            NOT coalesce(bool_or(bucket='invalid'),false) AS valid
          FROM eligible
        ), window_rows AS MATERIALIZED (
          SELECT * FROM eligible
          WHERE _before_month IS NULL OR (fee_month,id)<(_before_month,_before_id)
          ORDER BY fee_month DESC,id DESC LIMIT (_limit+1)
        ), page_rows AS MATERIALIZED (
          SELECT * FROM window_rows ORDER BY fee_month DESC,id DESC LIMIT _limit
        ), more AS (
          SELECT count(*)>_limit AS has_more FROM window_rows
        )
        SELECT (_player IS NULL OR EXISTS(SELECT 1 FROM roster WHERE id=_player)),
          s.valid,
          jsonb_build_object(
            'as_of_date',v_day,
            'selected_player_id',_player,
            'children',coalesce((SELECT jsonb_agg(jsonb_build_object(
                'player_id',id,'child_name',name) ORDER BY id) FROM roster),'[]'::jsonb),
            'summary',to_jsonb(s)-'valid',
            'fees',coalesce((SELECT jsonb_agg(to_jsonb(p)
                ORDER BY p.fee_month DESC,p.id DESC) FROM page_rows p),'[]'::jsonb),
            'has_more',m.has_more,
            'next_cursor',CASE WHEN m.has_more THEN
              (SELECT jsonb_build_object('fee_month',fee_month,'id',id)
                FROM page_rows ORDER BY fee_month ASC,id ASC LIMIT 1)
              ELSE NULL END)
        INTO v_selected,v_valid,v_result
        FROM summary s CROSS JOIN more m;
        IF NOT v_selected THEN
          RAISE EXCEPTION 'parent_fee_access_denied' USING ERRCODE='42501'; END IF;
        IF NOT v_valid THEN
          RAISE EXCEPTION 'invalid_parent_fee_evidence' USING ERRCODE='22023'; END IF;
        RETURN v_result;
      END $ledger$;
      REVOKE ALL ON FUNCTION finance.read_parent_training_fee_page(
        uuid,text,text,timestamptz,text,integer,date,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION finance.read_parent_training_fee_page(
        uuid,text,text,timestamptz,text,integer,date,uuid);
      """);
}
