using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.WebAdmin;

public static class ZevResearchStore
{
    private static readonly JsonSerializerOptions Wire=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true
    };

    public static Task<ZevResearchSchedule> ReadScheduleAsync(WebAdminConnections db,string digest,CancellationToken ct)=>
        ExecuteAsync<ZevResearchSchedule>(db,digest,"SELECT zev.admin_read_research_schedule(@digest)::text",null,ZevResearchSchedulePolicy.Valid,ct);

    public static Task<ZevResearchSchedule> ConfigureScheduleAsync(WebAdminConnections db,string digest,ZevResearchScheduleCommand input,CancellationToken ct)=>
        ExecuteAsync<ZevResearchSchedule>(db,digest,"SELECT zev.admin_configure_research_schedule(@digest,@revision,@enabled,@topic,@hours)::text",cmd=>{
            cmd.Parameters.AddWithValue("revision",input.ExpectedRevision);cmd.Parameters.AddWithValue("enabled",input.Enabled);
            cmd.Parameters.AddWithValue("topic",input.Topic);cmd.Parameters.AddWithValue("hours",input.IntervalHours);
        },ZevResearchSchedulePolicy.Valid,ct);

    public static Task<ZevResearchHistory> ReadAsync(WebAdminConnections db,string digest,CancellationToken ct)=>
        ExecuteAsync<ZevResearchHistory>(db,digest,"SELECT zev.admin_read_research(@digest)::text",null,ZevResearchPolicy.Valid,ct);

    public static Task<ZevResearchIntake> ReserveAsync(WebAdminConnections db,string digest,ZevResearchCommand input,CancellationToken ct)=>
        ExecuteAsync<ZevResearchIntake>(db,digest,"SELECT zev.admin_reserve_research(@digest,@id,@topic)::text",cmd=>{
            cmd.Parameters.AddWithValue("id",input.RequestId);cmd.Parameters.AddWithValue("topic",input.Topic);
        },r=>ZevResearchPolicy.Valid(r.Search)&&r.Search.Id==input.RequestId&&r.Search.Topic==input.Topic&&
            (!r.Claimed||r.Search.State=="reserved"),ct);

    public static Task<ZevResearchSearch> FinishAsync(WebAdminConnections db,string digest,Guid id,ZevResearchResult? result,CancellationToken ct)=>
        ExecuteAsync<ZevResearchSearch>(db,digest,"SELECT zev.admin_finish_research(@digest,@id,@hits,@articles)::text",cmd=>{
            cmd.Parameters.AddWithValue("id",id);
            cmd.Parameters.AddWithValue("hits",NpgsqlDbType.Integer,(object?)result?.HitCount??DBNull.Value);
            cmd.Parameters.AddWithValue("articles",NpgsqlDbType.Jsonb,result is null?(object)DBNull.Value:JsonSerializer.Serialize(result.Articles,Wire));
        },r=>ZevResearchPolicy.Valid(r)&&r.Id==id&&r.State!="reserved",ct);

    public static Task<ZevResearchImport> ImportAsync(WebAdminConnections db,string digest,ZevResearchImportCommand input,CancellationToken ct)=>
        ExecuteAsync<ZevResearchImport>(db,digest,"SELECT zev.admin_import_research(@digest,@id,@pmid)::text",cmd=>{
            cmd.Parameters.AddWithValue("id",input.SearchId);cmd.Parameters.AddWithValue("pmid",input.Pmid);
        },r=>r.KnowledgeId!=Guid.Empty&&r.Pmid==input.Pmid,ct);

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
        catch(PostgresException error) when(error.SqlState is "22023" or "23514")
        {throw new WebAdminException(422,"zev_invalid","Check the ZEV research request.");}
        catch(PostgresException error) when(error.SqlState is "40001" or "23505" or "55000")
        {throw new WebAdminException(409,"zev_conflict","ZEV research request conflicts with its state or usage limit.");}
        catch(Exception)
        {throw new WebAdminException(503,"zev_unavailable","The ZEV research store is unavailable.");}
    }
}
