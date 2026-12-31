using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;
using Npgsql;

namespace LefteriaFc.Infrastructure.WebAdmin;

public static class ZevMonitorStore
{
    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations=true,
        RespectRequiredConstructorParameters=true
    };

    public static Task<ZevMonitorSnapshot> ReadAsync(WebAdminConnections db,string digest,CancellationToken ct) =>
        ExecuteAsync(db,digest,"SELECT zev.admin_read_monitor(@digest)::text",null,ct);

    public static Task<ZevMonitorSnapshot> ConfigureAsync(WebAdminConnections db,string digest,
        ZevMonitorSettingsCommand input,CancellationToken ct) =>
        ExecuteAsync(db,digest,"SELECT zev.admin_configure_monitor(@digest,@enabled,@minutes,@expected)::text",
          command=>{
            command.Parameters.AddWithValue("enabled",input.Enabled);
            command.Parameters.AddWithValue("minutes",input.IntervalMinutes);
            command.Parameters.AddWithValue("expected",input.ExpectedRevision);
          },ct);

    public static Task<ZevMonitorSnapshot> EnqueueAsync(WebAdminConnections db,string digest,Guid request,CancellationToken ct) =>
        ExecuteAsync(db,digest,"SELECT zev.admin_enqueue_monitor(@digest,@request)::text",
            command=>command.Parameters.AddWithValue("request",request),ct);

    public static Task<ZevMonitorSnapshot> CancelAsync(WebAdminConnections db,string digest,Guid request,CancellationToken ct) =>
        ExecuteAsync(db,digest,"SELECT zev.admin_cancel_monitor(@digest,@request)::text",
            command=>command.Parameters.AddWithValue("request",request),ct);

    private static async Task<ZevMonitorSnapshot> ExecuteAsync(WebAdminConnections db,string digest,
        string sql,Action<NpgsqlCommand>? bind,CancellationToken ct)
    {
        try
        {
            await using var connection=await db.OpenAsync(ct);
            await using var command=new NpgsqlCommand(sql,connection);
            command.Parameters.AddWithValue("digest",digest);
            bind?.Invoke(command);
            var raw=await command.ExecuteScalarAsync(ct) as string;
            var result=raw is null?null:JsonSerializer.Deserialize<ZevMonitorSnapshot>(raw,Wire);
            if(result is null || !ZevMonitorPolicy.Valid(result))throw new InvalidOperationException();
            return result;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(WebAdminException){throw;}
        catch(PostgresException error) when(error.SqlState=="42501")
        {throw new WebAdminException(403,"zev_denied","ZEV access is required.");}
        catch(PostgresException error) when(error.SqlState=="22023")
        {throw new WebAdminException(422,"zev_invalid","Check the ZEV request.");}
        catch(PostgresException error) when(error.SqlState is "40001" or "23505" or "55000")
        {throw new WebAdminException(409,"zev_conflict","Refresh ZEV status before continuing.");}
        catch(Exception)
        {throw new WebAdminException(503,"zev_unavailable","The ZEV monitor is unavailable.");}
    }
}
