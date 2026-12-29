using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task CleanupAcademyGroupPhotoFixtureAsync(AudienceFixture audience,Account actor)
    {
        RequireOwned(actor);
        if(audience!=currentAudience)throw new InvalidOperationException("Refusing unrelated Academy photo cleanup.");
        await using var connection=await OwnerAsync();
        await using var tx=await connection.BeginTransactionAsync();
        foreach(var sql in new[]
        {
            "SELECT stored_bytes FROM media.organization_usage WHERE organization_id='lefteria_fc_academy' FOR UPDATE",
            """
            DELETE FROM media.academy_group_photos
              WHERE organization_id='lefteria_fc_academy' AND group_id=ANY(@groups) AND updated_by=@actor
            """,
            """
            WITH removed AS (
              DELETE FROM media.asset_objects o USING media.assets a
              WHERE o.asset_id=a.id AND a.organization_id='lefteria_fc_academy'
                AND a.owner_kind='academy_group' AND a.owner_id=ANY(@groups) AND a.created_by_admin_id=@actor
              RETURNING o.byte_count
            )
            UPDATE media.organization_usage SET stored_bytes=stored_bytes-
              (SELECT coalesce(sum(byte_count),0)::bigint FROM removed)
            WHERE organization_id='lefteria_fc_academy'
            """,
            """
            DELETE FROM media.assets WHERE organization_id='lefteria_fc_academy'
              AND owner_kind='academy_group' AND owner_id=ANY(@groups) AND created_by_admin_id=@actor
            """
        })
        {
            await using var cmd=new NpgsqlCommand(sql,connection,tx);
            cmd.Parameters.AddWithValue("actor",actor.Id);
            cmd.Parameters.AddWithValue("groups",new[]{audience.Group1,audience.Group2});
            await cmd.ExecuteNonQueryAsync();
        }
        await tx.CommitAsync();
    }
}
