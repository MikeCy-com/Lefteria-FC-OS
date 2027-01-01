using Npgsql;

namespace LefteriaFc.Api.Zev;

/// <summary>Only the fixed database monitor action is available to this worker.
/// A separate identity and database pause are checked even if the host is enabled.
/// No AI provider, arbitrary code execution, or application mutation is available.</summary>
public sealed class ZevMonitorWorker(ZevMonitorSettings settings,ILogger<ZevMonitorWorker> logger)
    : BackgroundService
{
    // Prove the connected identity is not an existing API, admin or migration
    // role. No direct user table/column access, ownership or privileged routines.
    internal const string WorkerProof = """
        SELECT current_user=session_user AND current_database() NOT IN ('postgres','template0','template1')
          AND EXISTS(SELECT 1 FROM pg_roles r WHERE r.rolname=current_user AND r.rolcanlogin
            AND NOT(r.rolsuper OR r.rolinherit OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls)
            AND NOT EXISTS(SELECT 1 FROM pg_auth_members m WHERE m.member=r.oid)
            AND NOT EXISTS(SELECT 1 FROM pg_database d WHERE d.datdba=r.oid)
            AND NOT EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspowner=r.oid))
          AND NOT has_database_privilege(current_user,current_database(),'CREATE,TEMP')
          AND NOT EXISTS(SELECT 1 FROM pg_namespace n
            WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
              AND has_schema_privilege(current_user,n.oid,'CREATE'))
          AND NOT EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
            WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
              AND CASE WHEN c.relkind IN ('r','p','v','m','f') THEN
                has_table_privilege(current_user,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
                OR has_any_column_privilege(current_user,c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
              WHEN c.relkind='S' THEN has_sequence_privilege(current_user,c.oid,'USAGE,SELECT,UPDATE')
              ELSE false END)
          AND has_schema_privilege(current_user,'zev','USAGE')
          AND has_function_privilege(current_user,'zev.monitor_tick()','EXECUTE')
          AND NOT EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
            WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
              AND p.prosecdef AND p.oid<>'zev.monitor_tick()'::regprocedure
              AND has_schema_privilege(current_user,n.oid,'USAGE')
              AND has_function_privilege(current_user,p.oid,'EXECUTE'))
        """;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if(!settings.Enabled)return;
        string? previous=null;
        while(!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection=new NpgsqlConnection(settings.ConnectionString);
                await connection.OpenAsync(stoppingToken);
                await using var proof=new NpgsqlCommand(WorkerProof,connection);
                if(await proof.ExecuteScalarAsync(stoppingToken) is not true)
                    throw new InvalidOperationException("ZEV monitor identity is not restricted.");
                await using var command=new NpgsqlCommand("SELECT zev.monitor_tick()",connection);
                var state=await command.ExecuteScalarAsync(stoppingToken) as string;
                if(state is not ("paused" or "idle" or "completed" or "expired" or "capacity"))
                    throw new InvalidOperationException("Unknown ZEV monitor result.");
                if(state=="capacity"&&previous!="capacity")
                    logger.LogWarning("ZEV monitor history capacity reached; operator archival review required.");
                previous=state;
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception)
            {
                if(previous!="error")logger.LogWarning("ZEV monitor could not verify or complete its bounded task.");
                previous="error";
            }
            try{await Task.Delay(TimeSpan.FromMinutes(1),stoppingToken);}
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
        }
    }
}
