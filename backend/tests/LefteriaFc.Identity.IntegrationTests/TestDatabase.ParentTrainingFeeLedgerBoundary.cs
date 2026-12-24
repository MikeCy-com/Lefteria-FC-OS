using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class TestDatabase
{
    public async Task AssertParentTrainingFeeLedgerBoundaryAsync()
    {
        const string migration="ParentTrainingFeeLedgerBoundary";
        const string wrapper="finance.mobile_parent_training_fee_page(uuid,text,text,timestamptz,text,integer,date,uuid)";
        const string underlying="finance.read_parent_training_fee_page(uuid,text,text,timestamptz,text,integer,date,uuid)";
        await using(var app=new NpgsqlConnection(fixture.AppConnectionString))
        {
            await app.OpenAsync();
            foreach(var sql in new[]{
                "SELECT enabled FROM finance.parent_training_fee_ledger_release",
                "UPDATE finance.parent_training_fee_ledger_release SET enabled=true",
                "SELECT finance.mobile_parent_training_fee_page(NULL,NULL,NULL,NULL,NULL,100,NULL,NULL)",
                "SELECT finance.read_parent_training_fee_page(NULL,NULL,NULL,NULL,NULL,100,NULL,NULL)"})
            {
                await using var command=new NpgsqlCommand(sql,app);
                try
                {
                    await command.ExecuteNonQueryAsync();
                    throw new InvalidOperationException("Restricted application role obtained the inert ledger boundary.");
                }
                catch(PostgresException e) when(e.SqlState=="42501") { }
            }
        }
        await using var db=CreateContext();
        await using var transaction=await db.Database.BeginTransactionAsync();
        async Task<string> Manifest()=>await db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_object(
              'gate',(SELECT jsonb_build_object('rls',relrowsecurity,'acl',coalesce(relacl::text,''))
                FROM pg_class WHERE oid='finance.parent_training_fee_ledger_release'::regclass),
              'definition',pg_get_functiondef({wrapper}::regprocedure),
              'acl',(SELECT coalesce(proacl::text,'') FROM pg_proc WHERE oid={wrapper}::regprocedure),
              'underlying',pg_get_functiondef({underlying}::regprocedure),
              'underlying_acl',(SELECT coalesce(proacl::text,'') FROM pg_proc WHERE oid={underlying}::regprocedure)
            )::text AS "Value"
            """).SingleAsync();
        async Task Closed()=>Check.True(await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT 1 FROM finance.parent_training_fee_ledger_release WHERE singleton AND NOT enabled)
              AND NOT EXISTS(SELECT 1 FROM pg_class c CROSS JOIN LATERAL
                aclexplode(coalesce(c.relacl,acldefault('r',c.relowner))) a
                WHERE c.oid='finance.parent_training_fee_ledger_release'::regclass AND a.grantee<>c.relowner)
              AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL
                aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
                WHERE p.oid IN ({wrapper}::regprocedure,{underlying}::regprocedure) AND a.grantee<>p.proowner)
              AND EXISTS(SELECT 1 FROM pg_proc p JOIN pg_proc u ON u.oid={underlying}::regprocedure
                WHERE p.oid={wrapper}::regprocedure AND p.prosecdef AND NOT u.prosecdef AND p.proowner=u.proowner)
              AS "Value"
            """).SingleAsync(),"Parent ledger boundary not owner-only, default closed and same-owner.");
        await Closed();
        var original=await Manifest();
        await db.Database.ExecuteSqlRawAsync("UPDATE finance.parent_training_fee_ledger_release SET enabled=true WHERE singleton");
        await transaction.CreateSavepointAsync("ledger_enabled_down");
        try
        {
            await ExecuteMigrationOperationsAsync(db,migration,true);
            throw new InvalidOperationException("Enabled ledger gate was downgraded.");
        }
        catch(PostgresException e) when(e.SqlState=="55000"&&e.MessageText=="parent_fee_page_disable_before_rollback") { }
        finally { await transaction.RollbackToSavepointAsync("ledger_enabled_down"); }
        await db.Database.ExecuteSqlRawAsync("UPDATE finance.parent_training_fee_ledger_release SET enabled=false WHERE singleton");
        await transaction.CreateSavepointAsync("ledger_closed_recovery");
        try
        {
            await ExecuteMigrationOperationsAsync(db,migration,true);
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT to_regclass('finance.parent_training_fee_ledger_release') IS NULL
                  AND to_regprocedure({wrapper}) IS NULL AND to_regprocedure({underlying}) IS NOT NULL AS "Value"
                """).SingleAsync(),"Ledger boundary Down removed original foundation or retained gate.");
            await ExecuteMigrationOperationsAsync(db,migration,false);
            await Closed();
            Check.Equal(original,await Manifest(),"Ledger boundary reapply changed source, gate or ACL.");
        }
        finally { await transaction.RollbackToSavepointAsync("ledger_closed_recovery"); }
        await Closed();
        Check.Equal(original,await Manifest(),"Ledger recovery failed to restore exact manifest.");
        await transaction.RollbackAsync();
    }
}
