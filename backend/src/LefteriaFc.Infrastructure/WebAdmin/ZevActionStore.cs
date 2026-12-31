using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.WebAdmin;

public static class ZevActionStore
{
    private static readonly JsonSerializerOptions Wire=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true
    };

    public static Task<ZevDebtorReport> ReadDebtorsAsync(WebAdminConnections db,string digest,DateOnly month,int offset,CancellationToken ct)=>
        ExecuteAsync<ZevDebtorReport>(db,digest,"SELECT zev.admin_read_debtors(@digest,@month,@offset)::text",cmd=>{
            cmd.Parameters.AddWithValue("month",NpgsqlDbType.Date,month);
            cmd.Parameters.AddWithValue("offset",offset);
        },r=>ZevDebtorPolicy.Valid(r,month,offset),ct);

    public static Task<ZevActionBoard> ReadAsync(WebAdminConnections db,string digest,CancellationToken ct)=>
        ExecuteAsync<ZevActionBoard>(db,digest,"SELECT zev.admin_read_actions(@digest)::text",null,ZevActionPolicy.Valid,ct);

    public static Task<ZevActionReceipt> RunAsync(WebAdminConnections db,string digest,ZevActionCommand input,CancellationToken ct)=>
        ExecuteAsync<ZevActionReceipt>(db,digest,"SELECT zev.admin_execute_action(@digest,@id,@plan,@action,@month,@agent,@expected,@confirmed)::text",cmd=>{
            cmd.Parameters.AddWithValue("id",input.RequestId);
            cmd.Parameters.AddWithValue("plan",NpgsqlDbType.Uuid,(object?)input.PlanId??DBNull.Value);
            cmd.Parameters.AddWithValue("action",input.Action);
            cmd.Parameters.AddWithValue("month",NpgsqlDbType.Date,(object?)input.Month??DBNull.Value);
            cmd.Parameters.AddWithValue("agent",NpgsqlDbType.Text,(object?)input.Agent??DBNull.Value);
            cmd.Parameters.AddWithValue("expected",NpgsqlDbType.Bigint,(object?)input.ExpectedRevision??DBNull.Value);
            cmd.Parameters.AddWithValue("confirmed",input.Confirmed);
        },r=>ZevActionPolicy.Matches(r,input),ct);

    private static async Task<T> ExecuteAsync<T>(WebAdminConnections db,string digest,string sql,
        Action<NpgsqlCommand>? bind,Func<T,bool> valid,CancellationToken ct) where T:class
    {
        try
        {
            await using var connection=await db.OpenAsync(ct);
            // Validate the authoritative result before committing an action.
            await using var tx=await connection.BeginTransactionAsync(ct);
            await using var command=new NpgsqlCommand(sql,connection,tx);
            command.Parameters.AddWithValue("digest",digest);bind?.Invoke(command);
            var raw=await command.ExecuteScalarAsync(ct) as string;
            var result=raw is null?null:JsonSerializer.Deserialize<T>(raw,Wire);
            if(result is null||!valid(result))throw new InvalidOperationException();
            await tx.CommitAsync(ct);
            return result;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(WebAdminException){throw;}
        catch(PostgresException error) when(error.SqlState=="42501")
        {throw new WebAdminException(403,"zev_denied","ZEV access is required.");}
        catch(PostgresException error) when(error.SqlState is "22023" or "23514")
        {throw new WebAdminException(422,"zev_invalid","Check the ZEV action.");}
        catch(PostgresException error) when(error.SqlState is "40001" or "23505" or "55000")
        {throw new WebAdminException(409,"zev_conflict","Refresh ZEV action status before continuing.");}
        catch(Exception)
        {throw new WebAdminException(503,"zev_unavailable","The ZEV action store is unavailable.");}
    }
}
