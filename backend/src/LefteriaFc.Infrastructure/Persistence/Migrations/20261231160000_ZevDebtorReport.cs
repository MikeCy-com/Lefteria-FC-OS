using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Live, bounded Academy fee review. Names are returned only to an
/// authorized administrator, never copied into ZEV knowledge or receipts.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261231160000_ZevDebtorReport")]
public sealed class ZevDebtorReport : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE FUNCTION zev.admin_read_debtors(_digest text,_month date,_offset integer) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $report$
        DECLARE result jsonb;
        BEGIN
          PERFORM zev.assert_monitor_admin(_digest);
          IF _month IS NULL OR _month NOT BETWEEN DATE '2020-01-01' AND DATE '2100-12-01'
            OR EXTRACT(day FROM _month)<>1 OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 100000
          THEN RAISE EXCEPTION 'zev_invalid_debtor_filter' USING ERRCODE='22023'; END IF;

          -- Use the same fee statuses and month as the canonical finance
          -- overview. Review-required is not a confirmed outstanding amount.
          -- A missing or mismatched player must never silently omit an invoice.
          IF EXISTS(SELECT 1 FROM finance.training_fee_issues f
            LEFT JOIN club.players p ON p.id=f.player_id AND p.organization_id=f.organization_id
              AND p.team_type='Academy'
            WHERE f.organization_id='lefteria_fc_academy' AND f.fee_month=_month
              AND f.status IN ('issued','review_required') AND p.id IS NULL)
          THEN RAISE EXCEPTION 'zev_debtor_scope_unverified'; END IF;

          WITH eligible AS MATERIALIZED (
            SELECT f.id AS fee_id,f.player_id,p.name AS player_name,f.invoice_due_date AS due_date,
              f.amount_cents,f.status
            FROM finance.training_fee_issues f
            JOIN club.players p ON p.id=f.player_id AND p.organization_id=f.organization_id AND p.team_type='Academy'
            WHERE f.organization_id='lefteria_fc_academy' AND f.fee_month=_month
              AND f.status IN ('issued','review_required')
          ), totals AS (
            SELECT count(*)::integer AS total,
              count(*) FILTER(WHERE status='issued')::integer AS open_count,
              count(*) FILTER(WHERE status='review_required')::integer AS review_count,
              coalesce(sum(amount_cents) FILTER(WHERE status='issued'),0)::bigint AS open_cents,
              coalesce(sum(amount_cents) FILTER(WHERE status='review_required'),0)::bigint AS review_cents
            FROM eligible
          ), page AS (
            SELECT * FROM eligible ORDER BY player_name COLLATE "C",player_id COLLATE "C",fee_id
            LIMIT 100 OFFSET _offset
          )
          SELECT jsonb_build_object('month',_month,'currency','EUR','offset',_offset,
            'observed_at',clock_timestamp(),'total',t.total,'open_count',t.open_count,'review_count',t.review_count,
            'open_cents',t.open_cents,'review_cents',t.review_cents,
            'next_offset',CASE WHEN _offset+100<t.total AND _offset+100<=100000 THEN _offset+100 ELSE NULL END,
            'rows',coalesce((SELECT jsonb_agg(to_jsonb(p) ORDER BY player_name COLLATE "C",player_id COLLATE "C",fee_id)
              FROM page p),'[]'::jsonb)) INTO result FROM totals t;
          RETURN result;
        END $report$;
        REVOKE ALL ON FUNCTION zev.admin_read_debtors(text,date,integer) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP FUNCTION zev.admin_read_debtors(text,date,integer);
        """);
}
