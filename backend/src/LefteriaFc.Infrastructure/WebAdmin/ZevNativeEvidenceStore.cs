using Npgsql;

namespace LefteriaFc.Infrastructure.WebAdmin;

public static class ZevNativeEvidenceStore
{
    public static async Task<string?> ReadAsync(WebAdminConnections db,string digest,CancellationToken ct)
    {
        await using var connection=await db.OpenAsync(ct);
        await using var command=new NpgsqlCommand("SELECT zev.admin_read_native_evidence(@digest)::text",connection);
        command.Parameters.AddWithValue("digest",digest);
        return await command.ExecuteScalarAsync(ct) as string;
    }
}
