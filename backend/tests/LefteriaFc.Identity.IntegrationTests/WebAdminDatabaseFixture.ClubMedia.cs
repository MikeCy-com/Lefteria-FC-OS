using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task DeleteClubMediaFixtureAsync(Account account)
    {
        RequireOwned(account);
        await using var connection=await OwnerAsync();
        await using var transaction=await connection.BeginTransactionAsync();
        foreach(var sql in new[]
        {
            "SELECT stored_bytes FROM media.organization_usage WHERE organization_id='lefteria_fc' FOR UPDATE",
            "DELETE FROM public_content.edits WHERE kind='club' AND organization_id='lefteria_fc' AND id='club-profile'",
            """
            WITH removed AS (
              DELETE FROM media.asset_objects o USING media.assets a
              WHERE o.asset_id=a.id AND a.organization_id='lefteria_fc' AND a.owner_kind='club'
                AND a.owner_id IN (media.club_image_owner_key('club-profile','logo'),media.club_image_owner_key('club-profile','stadium'))
                AND a.created_by_admin_id=@actor
              RETURNING o.byte_count
            )
            UPDATE media.organization_usage SET stored_bytes=stored_bytes-
              (SELECT coalesce(sum(byte_count),0)::bigint FROM removed)
            WHERE organization_id='lefteria_fc'
            """,
            """
            DELETE FROM media.assets WHERE organization_id='lefteria_fc' AND owner_kind='club'
              AND owner_id IN (media.club_image_owner_key('club-profile','logo'),media.club_image_owner_key('club-profile','stadium'))
              AND created_by_admin_id=@actor
            """
        })
        {
            await using var command=new NpgsqlCommand(sql,connection,transaction);
            command.Parameters.AddWithValue("actor",account.Id);
            await command.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
    }
}
