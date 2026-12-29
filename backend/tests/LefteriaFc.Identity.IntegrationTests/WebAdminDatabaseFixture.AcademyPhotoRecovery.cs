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

    public async Task VerifyEmptyAcademyPhotoRecoveryAsync(AudienceFixture audience,Account actor,
        Account recoveryAdmin,AnnouncementTerritoryFixture topology,CoachFixture coaches)
    {
        RequireOwned(actor);
        RequireOwned(recoveryAdmin);
        if(audience!=currentAudience)throw new InvalidOperationException("Refusing unrelated Academy photo fixture.");
        await using var connection=await OwnerAsync();
        await using var tx=await connection.BeginTransactionAsync();
        try
        {
            var territory=new AcademyCoachPortraitTerritory();
            var staff=new AdminAcademyStaffPrivatePortraits();
            var group=new AcademyGroupPrivateMedia();
            await RunPhotoMigrationAsync(connection,tx,territory,down:true);
            await using(var locked=new NpgsqlCommand("""
                SELECT EXISTS(SELECT 1 FROM pg_locks WHERE pid=pg_backend_pid()
                    AND relation='club.academy_staff_private_profiles'::regclass
                    AND mode='AccessExclusiveLock' AND granted)
                """,connection,tx))
            {
                if(await locked.ExecuteScalarAsync() is not true)
                    throw new InvalidOperationException("Portrait recovery did not retain the table lock.");
            }
            await VerifyPortraitScopeAsync(connection,tx,actor,recoveryAdmin,topology,coaches);
            Console.WriteLine("PASS empty territory downgrade keeps the locked, scoped portrait routines.");
            await RunPhotoMigrationAsync(connection,tx,staff,down:true);
            await RunPhotoMigrationAsync(connection,tx,group,down:true);
            await RunPhotoMigrationAsync(connection,tx,group,down:false);
            await RunPhotoMigrationAsync(connection,tx,staff,down:false);
            await VerifyPortraitScopeAsync(connection,tx,actor,recoveryAdmin,topology,coaches,fresh:true);
            Console.WriteLine("PASS fresh portrait migration enforces both membership sources before correction.");
            await RunPhotoMigrationAsync(connection,tx,territory,down:false);
            await VerifyPortraitScopeAsync(connection,tx,actor,recoveryAdmin,topology,coaches);
            Console.WriteLine("PASS reapplied portrait correction preserves actor scope and wrapper grants.");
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

    private async Task VerifyPortraitScopeAsync(NpgsqlConnection connection,NpgsqlTransaction tx,
        Account manager,Account recoveryAdmin,AnnouncementTerritoryFixture topology,CoachFixture coaches,
        bool fresh=false)
    {
        using var builder=new NpgsqlCommandBuilder();
        var auth=builder.QuoteIdentifier(factory.AdminAuthUsername);
        async Task<object?> Execute(string sql,params (string Name,object Value)[] args)
        {
            await using var command=new NpgsqlCommand(sql,connection,tx);
            foreach(var (name,value) in args)command.Parameters.AddWithValue(name,value);
            return await command.ExecuteScalarAsync();
        }

        // Recreated wrappers start closed. Replay only the two reviewed admin-auth
        // wrapper grants in this rollback-only fixture. The helper stays private.
        async Task CheckGrants(bool enabled)
        {
            if(await Execute("""
                SELECT NOT has_function_privilege(@auth,'club.authorize_admin_academy_staff_portrait(text,text,boolean)','EXECUTE')
                  AND has_function_privilege(@auth,'club.read_admin_academy_staff_portrait(text,text)','EXECUTE')=@enabled
                  AND has_function_privilege(@auth,'club.write_admin_academy_staff_portrait(text,text,integer,bytea)','EXECUTE')=@enabled
                  AND NOT has_function_privilege(@mobile,'club.authorize_admin_academy_staff_portrait(text,text,boolean)','EXECUTE')
                  AND NOT has_function_privilege(@mobile,'club.read_admin_academy_staff_portrait(text,text)','EXECUTE')
                  AND NOT has_function_privilege(@mobile,'club.write_admin_academy_staff_portrait(text,text,integer,bytea)','EXECUTE')
                  AND NOT has_any_column_privilege(@auth,'club.academy_staff_private_profiles','SELECT,INSERT,UPDATE')
                  AND NOT has_any_column_privilege(@mobile,'club.academy_staff_private_profiles','SELECT,INSERT,UPDATE')
                """,("auth",factory.AdminAuthUsername),("mobile",fixture.AppUsername),("enabled",enabled)) is not true)
                throw new InvalidOperationException("Unexpected coach portrait grants during recovery.");
        }
        if(fresh)
        {
            await CheckGrants(false);
            await Execute($"""
                GRANT EXECUTE ON FUNCTION club.read_admin_academy_staff_portrait(text,text),
                    club.write_admin_academy_staff_portrait(text,text,integer,bytea) TO {auth}
                """);
        }
        await CheckGrants(true);
        async Task Probe(Account actor,string? denial)
        {
            var digest=await Execute("""
                SELECT token_digest FROM identity.admin_sessions
                WHERE admin_account_id=@actor AND revoked_at IS NULL AND expires_at>clock_timestamp()
                """,("actor",actor.Id)) as string ?? throw new InvalidOperationException("Missing fixture session.");
            foreach(var write in new[]{false,true})
            {
                await tx.SaveAsync("portrait_call");
                try
                {
                    await Execute($"SET LOCAL ROLE {auth}");
                    var result=await Execute(write
                        ? "SELECT club.write_admin_academy_staff_portrait(@digest,@staff,0,decode('ffd8ffffd9','hex'))=1"
                        : "SELECT revision=0 AND portrait_jpeg IS NULL FROM club.read_admin_academy_staff_portrait(@digest,@staff)",
                        ("digest",digest),("staff",coaches.Coach1));
                    if(denial!=null || result is not true)
                        throw new InvalidOperationException("Unexpected coach portrait access during recovery.");
                }
                catch(PostgresException error) when(error.SqlState=="42501" && error.MessageText==denial) { }
                finally
                {
                    await tx.RollbackAsync("portrait_call");
                    await tx.ReleaseAsync("portrait_call");
                }
            }
        }

        // The coach has a staff assignment and a designated link on different sites.
        // Keep every trial local so the next migration sees genuinely empty storage.
        await tx.SaveAsync("portrait_scope");
        await Probe(manager,"academy_profile_location_denied");
        await Execute("""
            INSERT INTO club.football_city_admin_grants(admin_account_id,city_id,role)
            VALUES(@actor,@city,'city_manager')
            """,("actor",manager.Id),("city",topology.City));
        await Probe(manager,null);
        await Execute("UPDATE club.football_locations SET is_active=false WHERE id=@id",("id",topology.SecondLocation));
        await Probe(manager,"academy_profile_active_site_required");
        await Execute("UPDATE club.football_locations SET is_active=true WHERE id=@id",("id",topology.SecondLocation));
        await Execute("UPDATE club.football_cities SET is_active=false WHERE id=@id",("id",topology.City));
        await Probe(manager,"academy_profile_active_site_required");
        await Probe(recoveryAdmin,null);
        await Execute("DELETE FROM club.staff_academy_groups WHERE staff_id=@staff",("staff",coaches.Coach1));
        await Execute("DELETE FROM club.academy_group_coaches WHERE staff_id=@staff",("staff",coaches.Coach1));
        await Probe(manager,"academy_staff_portrait_owner_denied");
        await Probe(recoveryAdmin,null);
        await tx.RollbackAsync("portrait_scope");
        await tx.ReleaseAsync("portrait_scope");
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
