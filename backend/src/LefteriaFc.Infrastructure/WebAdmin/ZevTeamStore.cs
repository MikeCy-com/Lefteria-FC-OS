using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.WebAdmin;

public static class ZevTeamStore
{
    private static readonly JsonSerializerOptions Wire=new(){PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,AllowDuplicateProperties=false,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,MaxDepth=12};
    public static Task<ZevTeamSnapshot> ReadAsync(WebAdminConnections db,string digest,CancellationToken ct)=>
        ExecuteAsync<ZevTeamSnapshot>(db,digest,"SELECT zev.admin_read_team(@digest)::text",null,ZevTeamPolicy.Valid,ct);
    public static Task<ZevTeamConfiguration> ConfigureAsync(WebAdminConnections db,string digest,ZevTeamCommand input,CancellationToken ct)=>
        ExecuteAsync<ZevTeamConfiguration>(db,digest,"SELECT zev.admin_configure_team(@digest,@revision,@departments,@members)::text",c=>{
            c.Parameters.AddWithValue("revision",input.ExpectedRevision);
            Json(c,"departments",input.Departments);Json(c,"members",input.Members);
        },ZevTeamPolicy.Valid,ct);
    public static Task<ZevMeetingIntake> ReserveAsync(WebAdminConnections db,string digest,ZevMeetingCommand input,CancellationToken ct)=>
        ExecuteAsync<ZevMeetingIntake>(db,digest,"SELECT zev.admin_reserve_meeting(@digest,@id,@revision,@department,@topic,@language)::text",c=>{
            c.Parameters.AddWithValue("id",input.RequestId);c.Parameters.AddWithValue("revision",input.ExpectedRevision);
            c.Parameters.AddWithValue("department",input.DepartmentId);c.Parameters.AddWithValue("topic",input.Topic);
            c.Parameters.AddWithValue("language",input.Language);
        },r=>ZevTeamPolicy.Valid(r.Meeting)&&r.Meeting.Id==input.RequestId&&r.Meeting.DepartmentId==input.DepartmentId&&
            r.Meeting.TeamRevision==input.ExpectedRevision&&r.Meeting.Topic==input.Topic&&r.Meeting.Language==input.Language&&
            (!r.Claimed||r.Meeting.Status=="reserved"),ct);
    public static Task<ZevMeeting> FinishAsync(WebAdminConnections db,string digest,Guid id,ZevMeetingResult? result,CancellationToken ct)=>
        ExecuteAsync<ZevMeeting>(db,digest,"SELECT zev.admin_finish_meeting(@digest,@id,@result)::text",c=>{
            c.Parameters.AddWithValue("id",id);Json(c,"result",result);
        },r=>r.Id==id&&r.Status!="reserved"&&ZevTeamPolicy.Valid(r),ct);
    private static void Json<T>(NpgsqlCommand c,string key,T? value)=>c.Parameters.AddWithValue(key,NpgsqlDbType.Jsonb,
        value is null?DBNull.Value:JsonSerializer.Serialize(value,Wire));
    private static async Task<T> ExecuteAsync<T>(WebAdminConnections db,string digest,string sql,Action<NpgsqlCommand>? bind,
        Func<T,bool> valid,CancellationToken ct) where T:class
    {
        try
        {
            await using var connection=await db.OpenAsync(ct);
            await using var transaction=await connection.BeginTransactionAsync(ct);
            await using var command=new NpgsqlCommand(sql,connection,transaction);
            command.Parameters.AddWithValue("digest",digest);bind?.Invoke(command);
            var raw=await command.ExecuteScalarAsync(ct) as string;
            var result=raw is null?null:JsonSerializer.Deserialize<T>(raw,Wire);
            if(result is null||!valid(result))throw new InvalidOperationException();
            await transaction.CommitAsync(ct);return result;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(WebAdminException){throw;}
        catch(PostgresException e) when(e.SqlState=="42501")
        {throw new WebAdminException(403,"zev_denied","ZEV access is required.");}
        catch(PostgresException e) when(e.SqlState is "22023" or "23514")
        {throw new WebAdminException(422,"zev_team_invalid","Check the team and its four distinct roles.");}
        catch(PostgresException e) when(e.SqlState is "40001" or "23505" or "55000")
        {throw new WebAdminException(409,"zev_team_conflict","Refresh the team. A meeting may be running, archived or over its usage limit.");}
        catch(Exception)
        {throw new WebAdminException(503,"zev_team_unavailable","The team store is unavailable.");}
    }
}
