using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task DeletePublishedNewsMediaFixtureAsync(Account account,string id)
    {
        RequireOwned(account);
        if(id!="news-shared")throw new InvalidOperationException("Refusing to delete an unrecognized article fixture.");
        const string org="lefteria_fc";
        await using var connection=await OwnerAsync();
        await using var transaction=await connection.BeginTransactionAsync();
        foreach(var sql in new[]
        {
            "SELECT stored_bytes FROM media.organization_usage WHERE organization_id=@org FOR UPDATE",
            "DELETE FROM public_content.edits WHERE kind='news' AND organization_id=@org AND id=@id",
            """
            WITH removed AS (
              DELETE FROM media.asset_objects o USING media.assets a
              WHERE o.asset_id=a.id AND a.organization_id=@org AND a.owner_kind='news'
                AND a.owner_id=media.news_article_owner_key(@id) AND a.created_by_admin_id=@actor
              RETURNING o.byte_count
            )
            UPDATE media.organization_usage SET stored_bytes=stored_bytes-
              (SELECT coalesce(sum(byte_count),0)::bigint FROM removed)
            WHERE organization_id=@org
            """,
            """
            DELETE FROM media.assets WHERE organization_id=@org AND owner_kind='news'
              AND owner_id=media.news_article_owner_key(@id) AND created_by_admin_id=@actor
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
