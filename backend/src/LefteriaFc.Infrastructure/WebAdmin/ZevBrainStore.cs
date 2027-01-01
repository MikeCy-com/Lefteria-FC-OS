using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.WebAdmin;

public static class ZevBrainStore
{
    private static readonly JsonSerializerOptions Wire=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true
    };

    public static Task<ZevBrainSnapshot> ReadAsync(WebAdminConnections db,string digest,string? scope,string? search,CancellationToken ct)=>
        ExecuteAsync<ZevBrainSnapshot>(db,digest,"SELECT zev.admin_read_brain(@digest,@scope,@search)::text",cmd=>{
            Text(cmd,"scope",scope);Text(cmd,"search",search);
        },ZevBrainPolicy.Valid,ct);

    public static Task<ZevKnowledge> PutAsync(WebAdminConnections db,string digest,ZevKnowledgeCommand input,CancellationToken ct)=>
        ExecuteAsync<ZevKnowledge>(db,digest,"SELECT zev.admin_put_brain_knowledge(@digest,@id,@expected,@scope,@kind,@title,@body,@source,@state,@expiry)::text",cmd=>{
            cmd.Parameters.AddWithValue("id",input.Id);cmd.Parameters.AddWithValue("expected",input.ExpectedRevision);
            Text(cmd,"scope",input.Scope);Text(cmd,"kind",input.Kind);Text(cmd,"title",input.Title);Text(cmd,"body",input.Body);
            Text(cmd,"source",input.SourceUrl);Text(cmd,"state",input.State);
            cmd.Parameters.AddWithValue("expiry",NpgsqlDbType.Date,(object?)input.ExpiresOn??DBNull.Value);
        },ZevBrainPolicy.Valid,ct);

    public static Task<ZevPlanIntake> CreateAsync(WebAdminConnections db,string digest,ZevPlanCommand input,string tier,CancellationToken ct)=>
        ExecuteAsync<ZevPlanIntake>(db,digest,"SELECT zev.admin_create_brain_plan(@digest,@id,@goal,@priority,@mode,@tier)::text",cmd=>{
            cmd.Parameters.AddWithValue("id",input.RequestId);Text(cmd,"goal",input.Goal);
            Text(cmd,"priority",input.Priority);Text(cmd,"mode",input.Mode);Text(cmd,"tier",tier);
        },r=>ZevBrainPolicy.Valid(r.Plan)&&(!r.Claimed||r.Plan.ModelState=="reserved")&&
            r.Plan.Id==input.RequestId&&r.Plan.Goal==input.Goal&&r.Plan.Priority==input.Priority&&r.Plan.RequestedMode==input.Mode,ct);

    public static Task<ZevPlanRecord> FinishAsync(WebAdminConnections db,string digest,Guid id,string? approach,CancellationToken ct)=>
        ExecuteAsync<ZevPlanRecord>(db,digest,"SELECT zev.admin_finish_brain_plan(@digest,@id,@approach)::text",cmd=>{
            cmd.Parameters.AddWithValue("id",id);Text(cmd,"approach",approach);
        },r=>r.Id==id&&ZevBrainPolicy.Valid(r)&&r.ModelState!="reserved",ct);

    private static void Text(NpgsqlCommand cmd,string name,string? value)=>
        cmd.Parameters.AddWithValue(name,NpgsqlDbType.Text,(object?)value??DBNull.Value);

    private static async Task<T> ExecuteAsync<T>(WebAdminConnections db,string digest,string sql,
        Action<NpgsqlCommand> bind,Func<T,bool> valid,CancellationToken ct) where T:class
    {
        try
        {
            await using var connection=await db.OpenAsync(ct);
            await using var command=new NpgsqlCommand(sql,connection);
            Text(command,"digest",digest);bind(command);
            var raw=await command.ExecuteScalarAsync(ct) as string;
            var result=raw is null?null:JsonSerializer.Deserialize<T>(raw,Wire);
            if(result is null||!valid(result))throw new InvalidOperationException();
            return result;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(WebAdminException){throw;}
        catch(PostgresException error) when(error.SqlState=="42501")
        {throw new WebAdminException(403,"zev_denied","ZEV access is required.");}
        catch(PostgresException error) when(error.SqlState is "22023" or "23514")
        {throw new WebAdminException(422,"zev_invalid","Check the ZEV brain request.");}
        catch(PostgresException error) when(error.SqlState is "40001" or "23505" or "55000")
        {throw new WebAdminException(409,"zev_conflict","Refresh ZEV brain status before continuing.");}
        catch(Exception)
        {throw new WebAdminException(503,"zev_unavailable","The ZEV brain store is unavailable.");}
    }
}
