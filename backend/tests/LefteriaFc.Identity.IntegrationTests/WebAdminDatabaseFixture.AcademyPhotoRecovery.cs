using LefteriaFc.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    // Run the exact recorded SQL as the disposable owner. Always roll back,
    // including after an empty round trip, to preserve grants and EF history.
    private static async Task RunPhotoMigrationAsync(NpgsqlConnection connection,NpgsqlTransaction tx,
        Migration migration,bool down)
    {
        foreach(var operation in down?migration.DownOperations:migration.UpOperations)
        {
            if(operation is not SqlOperation {SuppressTransaction:false} sql)
                throw new InvalidOperationException("Academy photo recovery requires transactional SQL.");
            await using var command=new NpgsqlCommand(sql.Sql,connection,tx);
            await command.ExecuteNonQueryAsync();
        }
    }

    private static async Task RequirePhotoDowngradeRefusalAsync(NpgsqlConnection connection,NpgsqlTransaction tx,
        Migration migration,string refusal)
    {
        try { await RunPhotoMigrationAsync(connection,tx,migration,down:true); }
        catch(PostgresException error) when(error.SqlState=="P0001" && error.MessageText==refusal) { return; }
        throw new InvalidOperationException("Populated Academy photo downgrade unexpectedly succeeded.");
    }

    public async Task VerifyEmptyAcademyPhotoRecoveryAsync(AudienceFixture audience,Account actor)
    {
        RequireOwned(actor);
        if(audience!=currentAudience)throw new InvalidOperationException("Refusing unrelated Academy photo fixture.");
        await using var connection=await OwnerAsync();
        await using var tx=await connection.BeginTransactionAsync();
        try
        {
            var group=new AcademyGroupPrivateMedia();
            foreach(var migration in new Migration[]{new AdminAcademyStaffPrivatePortraits(),group})
            {
                await RunPhotoMigrationAsync(connection,tx,migration,down:true);
                await RunPhotoMigrationAsync(connection,tx,migration,down:false);
            }
            // Prove the group revision alone blocks rollback, before any asset exists.
            await using var row=new NpgsqlCommand("""
                INSERT INTO media.academy_group_photos(organization_id,group_id,revision,updated_by)
                VALUES('lefteria_fc_academy',@group,2,@actor)
                """,connection,tx);
            row.Parameters.AddWithValue("group",audience.Group2);
            row.Parameters.AddWithValue("actor",actor.Id);
            await row.ExecuteNonQueryAsync();
            await RequirePhotoDowngradeRefusalAsync(connection,tx,group,"academy_group_photo_downgrade_would_lose_data");
        }
        finally { await tx.RollbackAsync(); }
    }

    public async Task VerifyRetainedAcademyPhotoAsync(Migration migration)
    {
        var refusal=migration switch
        {
            AcademyGroupPrivateMedia => "academy_group_photo_downgrade_would_lose_data",
            AcademyCoachPortraitTerritory => "academy_staff_portrait_territory_requires_forward_recovery",
            AdminAcademyStaffPrivatePortraits => "academy_staff_portrait_downgrade_would_lose_data",
            _ => throw new InvalidOperationException("Unexpected Academy photo migration.")
        };
        await using var connection=await OwnerAsync();
        await using var tx=await connection.BeginTransactionAsync();
        try { await RequirePhotoDowngradeRefusalAsync(connection,tx,migration,refusal); }
        finally { await tx.RollbackAsync(); }
    }
}
