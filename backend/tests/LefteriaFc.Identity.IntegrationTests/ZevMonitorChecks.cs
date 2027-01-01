using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevMonitorChecks
{
    internal static async Task RunAsync(FixtureConfiguration fixture)
    {
        FixtureConfiguration.ValidateConnection(fixture.AdminConnectionString,fixture.AdminUsername);
        await using var connection=new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var transaction=await connection.BeginTransactionAsync();
        async Task<object?> Run(string sql,Guid? request=null)
        {
            await using var command=new NpgsqlCommand(sql,connection,transaction);
            if(request.HasValue)command.Parameters.AddWithValue("request",request.Value);
            return await command.ExecuteScalarAsync();
        }
        try
        {
            Check.Equal("paused",(string?)await Run("SELECT zev.monitor_tick()"),"ZEV must start paused.");
            Check.True(await Run("SELECT count(*)=0 FROM zev.monitor_jobs") is true,"Paused worker created history.");
            var id=Guid.NewGuid();
            Check.Equal(id,(Guid)(await Run("SELECT zev.enqueue_monitor(@request)",id))!,"Manual job not queued.");
            Check.Equal(id,(Guid)(await Run("SELECT zev.enqueue_monitor(@request)",id))!,"Retry changed request.");
            Check.True(await Run("SELECT count(*)=1 FROM zev.monitor_jobs WHERE state='queued'") is true,"Duplicate request.");
            Check.Equal("paused",(string?)await Run("SELECT zev.monitor_tick()"),"Pause must stop queued jobs.");
            Check.Equal(1L,(long)(await Run("SELECT zev.configure_monitor(true,15,0)"))!,"Enable revision.");
            Check.Equal("completed",(string?)await Run("SELECT zev.monitor_tick()"),"Manual monitor did not complete.");
            Check.True(await Run("""
                SELECT state='completed' AND club_schema AND playerx_schema AND footvers_schema
                FROM zev.monitor_jobs WHERE id=@request
                """,id) is true,"Recorded schema observation must reflect installed baseline.");
            Check.Equal("completed",(string?)await Run("SELECT zev.monitor_tick()"),"Due schedule did not execute.");
            Check.Equal("idle",(string?)await Run("SELECT zev.monitor_tick()"),"A retry must not duplicate the due slot.");
            Check.True(await Run("SELECT count(*)=2 FROM zev.monitor_jobs WHERE state='completed'") is true,"Unexpected schedule count.");
            var cancel=Guid.NewGuid();
            await Run("SELECT zev.enqueue_monitor(@request)",cancel);
            Check.True(await Run("SELECT zev.cancel_monitor(@request)",cancel) is true,"Queued cancellation failed.");
            Check.True(await Run("SELECT zev.cancel_monitor(@request)",cancel) is false,"Cancellation must be idempotent.");
            Check.Equal("idle",(string?)await Run("SELECT zev.monitor_tick()"),"Cancelled work was executed.");
            var expired=Guid.NewGuid();
            await Run("SELECT zev.enqueue_monitor(@request)",expired);
            await Run("""
                WITH tick AS (SELECT clock_timestamp()-interval '25 hours' AS created)
                UPDATE zev.monitor_jobs SET requested_at=tick.created,expires_at=tick.created+interval '24 hours'
                  FROM tick WHERE id=@request
                """,expired);
            Check.Equal("expired",(string?)await Run("SELECT zev.monitor_tick()"),"Expired work must not execute.");
            Check.True(await Run("SELECT state='expired' AND club_schema IS NULL FROM zev.monitor_jobs WHERE id=@request",expired) is true,"Expired job acquired a result.");
            Check.Equal(2L,(long)(await Run("SELECT zev.configure_monitor(false,15,1)"))!,"Pause revision.");
            Check.Equal("paused",(string?)await Run("SELECT zev.monitor_tick()"),"Pause failed.");
            Check.True(await Run("SELECT count(*)=2 FROM zev.monitor_control_events") is true,"Control changes not audited.");
            await using(var denied=new NpgsqlCommand("""
                SELECT NOT has_schema_privilege(@role,'zev','USAGE') AND
                  NOT has_function_privilege(@role,'zev.monitor_tick()','EXECUTE') AND
                  NOT has_table_privilege(@role,'zev.monitor_jobs','SELECT')
                """,connection,transaction))
            {
                denied.Parameters.AddWithValue("role",fixture.AppUsername);
                Check.True(await denied.ExecuteScalarAsync() is true,"Ordinary application role gained ZEV access.");
            }
        }
        finally{await transaction.RollbackAsync();}
    }
}
