using System.Text.RegularExpressions;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task DeleteNewsDraftMediaFixtureAsync(Account account,string id)
    {
        RequireOwned(account);
        if(!Regex.IsMatch(id,@"\Adraft_[0-9a-f]{32}\z",RegexOptions.CultureInvariant))
            throw new InvalidOperationException("Refusing to delete an unrecognized news fixture draft.");
        const string org="lefteria_fc";
        await using var connection=await OwnerAsync();
        await using var transaction=await connection.BeginTransactionAsync();
        foreach(var sql in new[]
        {
            "SELECT stored_bytes FROM media.organization_usage WHERE organization_id=@org FOR UPDATE",
            "DELETE FROM public_content.news_drafts WHERE organization_id=@org AND id=@id",
            """
            WITH removed AS (
              DELETE FROM media.asset_objects o USING media.assets a
              WHERE o.asset_id=a.id AND a.organization_id=@org AND a.owner_kind='news'
                AND a.owner_id='draft:'||@id AND a.created_by_admin_id=@actor
              RETURNING o.byte_count
            )
            UPDATE media.organization_usage SET stored_bytes=stored_bytes-
              (SELECT coalesce(sum(byte_count),0)::bigint FROM removed)
            WHERE organization_id=@org
            """,
            """
            DELETE FROM media.assets WHERE organization_id=@org AND owner_kind='news'
              AND owner_id='draft:'||@id AND created_by_admin_id=@actor
            """
        })
        {
            await using var command=new NpgsqlCommand(sql,connection,transaction);
            command.Parameters.AddWithValue("org",org);
            command.Parameters.AddWithValue("id",id);
            command.Parameters.AddWithValue("actor",account.Id);
            await command.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
    }
}
