using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261224040000_ParentTrainingFeeLedgerBoundary")]
public sealed class ParentTrainingFeeLedgerBoundary : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE finance.parent_training_fee_ledger_release(
        singleton boolean PRIMARY KEY DEFAULT true CHECK(singleton),
        enabled boolean NOT NULL DEFAULT false
      );
      INSERT INTO finance.parent_training_fee_ledger_release(singleton) VALUES(true);
      ALTER TABLE finance.parent_training_fee_ledger_release ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON TABLE finance.parent_training_fee_ledger_release FROM PUBLIC;

      CREATE FUNCTION finance.mobile_parent_training_fee_page(
        _identity uuid,_phone text,_role text,_expires timestamptz,
        _player text,_limit integer,_before_month date,_before_id uuid
      ) RETURNS jsonb
      LANGUAGE plpgsql STABLE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $ledger$
      BEGIN
        IF NOT EXISTS(SELECT 1 FROM finance.parent_training_fee_ledger_release
                      WHERE singleton AND enabled)
        THEN RAISE EXCEPTION 'parent_fee_page_disabled' USING ERRCODE='55000'; END IF;
        RETURN finance.read_parent_training_fee_page(
          _identity,_phone,_role,_expires,_player,_limit,_before_month,_before_id);
      END $ledger$;
      REVOKE ALL ON FUNCTION finance.mobile_parent_training_fee_page(
        uuid,text,text,timestamptz,text,integer,date,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      LOCK TABLE finance.parent_training_fee_ledger_release IN ACCESS EXCLUSIVE MODE;
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM finance.parent_training_fee_ledger_release WHERE enabled)
        THEN RAISE EXCEPTION 'parent_fee_page_disable_before_rollback' USING ERRCODE='55000'; END IF;
      END $protect$;
      DROP FUNCTION finance.mobile_parent_training_fee_page(
        uuid,text,text,timestamptz,text,integer,date,uuid);
      DROP TABLE finance.parent_training_fee_ledger_release;
      """);
}
