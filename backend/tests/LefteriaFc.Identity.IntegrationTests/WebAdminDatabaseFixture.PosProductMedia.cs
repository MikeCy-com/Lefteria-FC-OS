using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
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
