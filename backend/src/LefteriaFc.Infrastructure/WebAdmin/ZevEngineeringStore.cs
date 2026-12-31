using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.WebAdmin;

public static class ZevEngineeringStore
{
    private static readonly JsonSerializerOptions Wire=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true
    };

    public static Task<ZevEngineeringHistory> ReadAsync(WebAdminConnections db,string digest,CancellationToken ct)=>
        ExecuteAsync<ZevEngineeringHistory>(db,digest,"SELECT zev.admin_read_engineering(@digest)::text",null,ZevEngineeringPolicy.Valid,ct);

    public static Task<ZevEngineeringIntake> ReserveAsync(WebAdminConnections db,string digest,Guid id,CancellationToken ct)=>
        ExecuteAsync<ZevEngineeringIntake>(db,digest,"SELECT zev.admin_reserve_engineering(@digest,@id)::text",
            cmd=>cmd.Parameters.AddWithValue("id",id),r=>r.Inspection.Id==id&&ZevEngineeringPolicy.Valid(r.Inspection)&&
                (!r.Claimed||r.Inspection.State=="reserved"),ct);

    public static Task<ZevEngineeringInspection> FinishAsync(WebAdminConnections db,string digest,Guid id,ZevEngineeringResult? result,CancellationToken ct)=>
        ExecuteAsync<ZevEngineeringInspection>(db,digest,"SELECT zev.admin_finish_engineering(@digest,@id,@main,@pulls)::text",cmd=>{
            cmd.Parameters.AddWithValue("id",id);
            cmd.Parameters.AddWithValue("main",NpgsqlDbType.Text,(object?)result?.MainSha??DBNull.Value);
            cmd.Parameters.AddWithValue("pulls",NpgsqlDbType.Jsonb,result is null?(object)DBNull.Value:JsonSerializer.Serialize(result.Pulls,Wire));
        },r=>r.Id==id&&ZevEngineeringPolicy.Valid(r)&&r.State!="reserved",ct);

    private static async Task<T> ExecuteAsync<T>(WebAdminConnections db,string digest,string sql,
        Action<NpgsqlCommand>? bind,Func<T,bool> valid,CancellationToken ct) where T:class
    {
        try
        {
            await using var connection=await db.OpenAsync(ct);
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
        catch(PostgresException error) when(error.SqlState is "22023" or "23514" or "22007" or "22008")
        {throw new WebAdminException(422,"zev_invalid","Check the ZEV engineering request.");}
        catch(PostgresException error) when(error.SqlState is "40001" or "23505" or "55000")
        {throw new WebAdminException(409,"zev_conflict","ZEV engineering request conflicts with its state or usage limit.");}
        catch(Exception)
        {throw new WebAdminException(503,"zev_unavailable","The ZEV engineering store is unavailable.");}
    }
}
