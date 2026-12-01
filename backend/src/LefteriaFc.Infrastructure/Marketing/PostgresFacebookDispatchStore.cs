using System.Text.Json;
using LefteriaFc.Application.Marketing;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.Marketing;

/// <summary>Private store for one configured organization and connection.
/// Not registered in the API or hosted runtime. No worker grant exists yet.
/// Each reservation is an autocommitted command, never an ambient transaction.</summary>
public sealed class PostgresFacebookDispatchStore(NpgsqlDataSource source,string organization,Guid connectionId)
    :IFacebookDispatchStore
{
    private async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        if(organization is not ("lefteria_fc" or "lefteria_fc_academy")||connectionId==Guid.Empty||
            System.Transactions.Transaction.Current is not null)
            throw new InvalidOperationException("Invalid private dispatch scope or ambient transaction.");
        var db=await source.OpenConnectionAsync(ct);
        try
        {
            await using var guard=new NpgsqlCommand("""
                SELECT NOT (r.rolinherit OR r.rolsuper OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls)
                  AND NOT EXISTS(SELECT 1 FROM pg_auth_members WHERE member=r.oid)
                  AND NOT EXISTS(SELECT 1 FROM pg_database WHERE datdba=r.oid)
                  AND NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspowner=r.oid)
                  AND has_function_privilege(current_user,'marketing.reserve_facebook_dispatch(text,uuid)','EXECUTE')
                  AND has_function_privilege(current_user,'marketing.complete_facebook_dispatch(text,uuid,uuid,uuid,text,text,text)','EXECUTE')
                  AND NOT has_table_privilege(current_user,'marketing.social_connections','SELECT,INSERT,UPDATE,DELETE')
                  AND NOT has_table_privilege(current_user,'marketing.facebook_dispatch_attempts','SELECT,INSERT,UPDATE,DELETE')
                  AND NOT has_table_privilege(current_user,'marketing.facebook_dispatch_entitlements','SELECT,INSERT,UPDATE,DELETE')
                  AND NOT has_table_privilege(current_user,'marketing.facebook_worker_scopes','SELECT,INSERT,UPDATE,DELETE')
                  AND NOT has_function_privilege(current_user,'marketing.require_facebook_worker_scope(text,uuid)','EXECUTE')
                FROM pg_roles r WHERE rolname=current_user
                """,db);
            if(await guard.ExecuteScalarAsync(ct) is not true)
                throw new InvalidOperationException("Dedicated private worker role required.");
            return db;
        }
        catch {await db.DisposeAsync();throw;}
    }

    public async Task<FacebookDispatchClaim?> TryClaimNextAsync(CancellationToken ct)
    {
        await using var db=await OpenAsync(ct);
        await using var cmd=new NpgsqlCommand("SELECT marketing.reserve_facebook_dispatch(@o,@c)::text",db);
        cmd.Parameters.AddWithValue("o",organization);cmd.Parameters.AddWithValue("c",connectionId);
        var value=await cmd.ExecuteScalarAsync(ct);
        if(value is null or DBNull)return null;
        using var doc=JsonDocument.Parse((string)value);
        var row=doc.RootElement;
        if(row.GetProperty("organization_id").GetString()!=organization)
            throw new InvalidOperationException("Private worker scope mismatch.");
        return new(row.GetProperty("job_id").GetGuid(),row.GetProperty("attempt_id").GetGuid(),organization,
            row.GetProperty("page_id").GetString()!,row.GetProperty("credential_envelope").GetString()!,
            row.GetProperty("caption").GetString()!,row.GetProperty("planned_at").GetDateTimeOffset());
    }

    public async Task<bool> CompleteAsync(Guid jobId,Guid attemptId,FacebookScheduleResult result,CancellationToken ct)
    {
        var state=result.State switch
        {
            SocialDeliveryState.Accepted=>"accepted",
            SocialDeliveryState.Rejected=>"rejected",
            SocialDeliveryState.OutcomeUnknown=>"unknown",
            _=>throw new ArgumentException("Invalid outcome.")
        };
        await using var db=await OpenAsync(ct);
        await using var cmd=new NpgsqlCommand("SELECT marketing.complete_facebook_dispatch(@o,@c,@j,@a,@s,@r,@reason)",db);
        cmd.Parameters.AddWithValue("o",organization);cmd.Parameters.AddWithValue("c",connectionId);
        cmd.Parameters.AddWithValue("j",jobId);cmd.Parameters.AddWithValue("a",attemptId);
        cmd.Parameters.AddWithValue("s",state);
        cmd.Parameters.Add(new NpgsqlParameter("r",NpgsqlDbType.Text){Value=(object?)result.ProviderPostId??DBNull.Value});
        cmd.Parameters.AddWithValue("reason",result.Reason);
        return await cmd.ExecuteScalarAsync(ct) is true;
    }
}
