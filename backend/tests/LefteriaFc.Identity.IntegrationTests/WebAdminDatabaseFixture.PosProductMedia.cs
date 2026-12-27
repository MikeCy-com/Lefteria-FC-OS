using LefteriaFc.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    internal enum PosImageRecoveryCase { Empty, Staged, Attached }

    public async Task VerifyPosImageRecoveryAsync(Account actor,PosImageRecoveryCase state)
    {
        RequireOwned(actor);
        var refusal=state switch
        {
            PosImageRecoveryCase.Empty => null,
            PosImageRecoveryCase.Staged => "Preserve private POS product images using audited forward recovery.",
            PosImageRecoveryCase.Attached => "Preserve managed POS product references using audited forward recovery.",
            _ => throw new ArgumentOutOfRangeException(nameof(state))
        };
        await using var connection=await OwnerAsync();
        await using var tx=await connection.BeginTransactionAsync();
        async Task Run(Migration migration,bool down)
        {
            foreach(var operation in down?migration.DownOperations:migration.UpOperations)
            {
                if(operation is not SqlOperation {SuppressTransaction:false} sql)
                    throw new InvalidOperationException("POS image recovery requires transactional migration SQL.");
                await using var command=new NpgsqlCommand(sql.Sql,connection,tx);
                await command.ExecuteNonQueryAsync();
            }
        }
        async Task CheckBindings(bool installed)
        {
            await using var command=new NpgsqlCommand("""
                SELECT (to_regprocedure('media.read_admin_pos_product_asset(text,uuid,text)') IS NOT NULL)=@installed
                  AND (to_regprocedure('media.stage_pos_product_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])') IS NOT NULL)=@installed
                  AND EXISTS(SELECT 1 FROM pg_trigger WHERE tgrelid='pos.products'::regclass
                    AND tgname='pos_product_media_validate')=@installed
                  AND (pg_get_functiondef('pos.write_admin_product(text,text,text,text,text,text,boolean,bigint,jsonb)'::regprocedure)
                    LIKE '%/api/media/%')=@installed
                """,connection,tx);
            command.Parameters.AddWithValue("installed",installed);
            if(await command.ExecuteScalarAsync() is not true)
                throw new InvalidOperationException("Unexpected POS image bindings after migration.");
        }
        try
        {
            var access=new PosProductMediaAccess();
            var writer=new PosProductManagedImageReferences();
            // Reverse dependency order. A draft permits reverting the writer only.
            try
            {
                await Run(writer,down:true);
                await Run(access,down:true);
            }
            catch(PostgresException error) when(error.SqlState=="P0001"&&error.MessageText==refusal) { return; }
            if(refusal is not null)throw new InvalidOperationException("Populated POS media downgrade succeeded.");
            await CheckBindings(false);
            await Run(access,down:false);
            await Run(writer,down:false);
            await CheckBindings(true);
        }
        finally { await tx.RollbackAsync(); }
    }

    public async Task DeletePosProductMediaFixtureAsync(Account account,string id)
    {
        RequireOwned(account);
        if(string.IsNullOrEmpty(id)||id.Length>80||
           !id.All(c=>c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-'))
            throw new InvalidOperationException("Refusing unrecognized POS product fixture ID.");
        await using var connection=await OwnerAsync();
        await using var transaction=await connection.BeginTransactionAsync();
        foreach(var sql in new[]
        {
            "SELECT stored_bytes FROM media.organization_usage WHERE organization_id='lefteria_fc' FOR UPDATE",
            """
            UPDATE pos.products p SET image_url=NULL
              WHERE p.organization_id='lefteria_fc' AND p.id=@id
                AND EXISTS(SELECT 1 FROM media.assets a WHERE a.organization_id=p.organization_id
                  AND a.owner_kind='pos_product' AND a.owner_id=p.id AND a.created_by_admin_id=@actor
                  AND p.image_url LIKE '/api/media/'||a.id::text||'/%')
            """,
            """
            WITH removed AS (
              DELETE FROM media.asset_objects o USING media.assets a
              WHERE o.asset_id=a.id AND a.organization_id='lefteria_fc' AND a.owner_kind='pos_product'
                AND a.owner_id=@id AND a.created_by_admin_id=@actor
              RETURNING o.byte_count
            )
            UPDATE media.organization_usage SET stored_bytes=stored_bytes-
              (SELECT coalesce(sum(byte_count),0)::bigint FROM removed)
            WHERE organization_id='lefteria_fc'
            """,
            """
            DELETE FROM media.assets WHERE organization_id='lefteria_fc' AND owner_kind='pos_product'
              AND owner_id=@id AND created_by_admin_id=@actor
            """
        })
        {
            await using var command=new NpgsqlCommand(sql,connection,transaction);
            command.Parameters.AddWithValue("id",id);
            command.Parameters.AddWithValue("actor",account.Id);
            await command.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
    }
}
