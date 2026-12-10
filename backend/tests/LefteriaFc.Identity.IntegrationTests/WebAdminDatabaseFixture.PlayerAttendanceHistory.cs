using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    // Disposable fixture only. Never change an existing import or its source rows.
    public async Task<string?> SeedPlayerAttendanceHistoryReadinessAsync()
    {
        await using var con=await OwnerAsync();
        await using(var check=new NpgsqlCommand("SELECT is_complete FROM club.calendar_import_state WHERE id='initial'",con))
        {
            var existing=await check.ExecuteScalarAsync();
            if(existing is true)return null;
            if(existing is not null)throw new InvalidOperationException("Refusing to overwrite an existing calendar import.");
        }
        var digest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        await using var command=new NpgsqlCommand("""
            INSERT INTO club.calendar_import_state(id,digest,roster_digest,source_commit,environment,
              time_zone,is_complete,exported_at,applied_at,counts_json,manifest_bytes)
            SELECT 'initial',@digest,r.digest,repeat('b',40),'development',
              'Asia/Nicosia',true,clock_timestamp(),clock_timestamp(),'{"quarantined_rows":0}'::jsonb,decode('7b7d','hex')
            FROM club.roster_import_state r WHERE r.id='initial'
            """,con);
        command.Parameters.AddWithValue("digest",digest);
        if(await command.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Missing synthetic roster readiness.");
        return digest;
    }

    public async Task CleanupPlayerAttendanceHistoryReadinessAsync(string? digest)
    {
        if(digest is null)return;
        await using var con=await OwnerAsync();
        await using var command=new NpgsqlCommand("DELETE FROM club.calendar_import_state WHERE id='initial' AND digest=@digest",con);
        command.Parameters.AddWithValue("digest",digest);
        if(await command.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Synthetic attendance readiness cleanup failed.");
    }
}
