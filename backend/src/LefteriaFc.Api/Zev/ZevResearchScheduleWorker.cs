using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Zev;

public sealed class ZevResearchWorkerSettings
{
    public bool Enabled { get; }
    internal string ConnectionString { get; }="";
    public ZevResearchWorkerSettings(IConfiguration configuration,ZevResearchSettings research)
    {
        Enabled=research.Enabled&&string.Equals(configuration["Zev:Research:WorkerEnabled"],"true",StringComparison.OrdinalIgnoreCase);
        if(!Enabled)return;
        try
        {
            var raw=configuration["Zev:Research:WorkerConnection"];
            if(string.IsNullOrWhiteSpace(raw))throw new ArgumentException();
            var connection=new NpgsqlConnectionStringBuilder(raw);
            if(string.IsNullOrWhiteSpace(connection.Host)||string.IsNullOrWhiteSpace(connection.Database)||
               string.IsNullOrWhiteSpace(connection.Username)||string.IsNullOrWhiteSpace(connection.Password)||
               connection.Database is "postgres" or "template0" or "template1")throw new ArgumentException();
            connection.Timeout=5;connection.CommandTimeout=5;connection.MaxPoolSize=2;connection.IncludeErrorDetail=false;
            connection.ApplicationName="lefteria-zev-research";
            ConnectionString=connection.ConnectionString;
        }
        catch(ArgumentException){throw new InvalidOperationException("ZEV research requires an explicit dedicated database connection.");}
    }
}

/// <summary>Only claim/finish of a public scheduled query is available.
/// No session cookies, knowledge writes or application mutations.</summary>
public sealed class ZevResearchScheduleWorker(ZevResearchWorkerSettings settings,IZevResearchProvider provider,
    ZevBackgroundAdmission admission,ILogger<ZevResearchScheduleWorker> logger):BackgroundService
{
    private static readonly JsonSerializerOptions Wire=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true
    };
    internal const string WorkerProof="""
        SELECT current_user=session_user AND current_database() NOT IN ('postgres','template0','template1')
          AND EXISTS(SELECT 1 FROM pg_roles r WHERE r.rolname=current_user AND r.rolcanlogin
            AND NOT(r.rolsuper OR r.rolinherit OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls)
            AND NOT EXISTS(SELECT 1 FROM pg_auth_members m WHERE m.member=r.oid)
            AND NOT EXISTS(SELECT 1 FROM pg_database d WHERE d.datdba=r.oid)
            AND NOT EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspowner=r.oid))
          AND NOT has_database_privilege(current_user,current_database(),'CREATE,TEMP')
          AND NOT EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
            AND has_schema_privilege(current_user,n.oid,'CREATE'))
          AND NOT EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
            WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
            AND CASE WHEN c.relkind IN ('r','p','v','m','f') THEN
              has_table_privilege(current_user,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
              OR has_any_column_privilege(current_user,c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
            WHEN c.relkind='S' THEN has_sequence_privilege(current_user,c.oid,'USAGE,SELECT,UPDATE') ELSE false END)
          AND has_schema_privilege(current_user,'zev','USAGE')
          AND has_function_privilege(current_user,'zev.research_schedule_claim()','EXECUTE')
          AND has_function_privilege(current_user,'zev.research_schedule_finish(uuid,uuid,integer,jsonb)','EXECUTE')
          AND NOT EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
            WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND p.prosecdef
            AND p.oid NOT IN ('zev.research_schedule_claim()'::regprocedure,
              'zev.research_schedule_finish(uuid,uuid,integer,jsonb)'::regprocedure)
            AND has_schema_privilege(current_user,n.oid,'USAGE') AND has_function_privilege(current_user,p.oid,'EXECUTE'))
        """;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if(!settings.Enabled)return;
        var warned=false;
        while(!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DispatchOnceAsync(ClaimAsync,FinishAsync,stoppingToken);
                warned=false;
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception)
            {
                if(!warned)logger.LogWarning("ZEV scheduled research could not verify or complete its bounded task.");
                warned=true;
            }
            try{await Task.Delay(TimeSpan.FromMinutes(1),stoppingToken);}
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
        }
    }

    // The production loop and disposable-provider checks use the same dispatch boundary.
    public async Task DispatchOnceAsync(Func<CancellationToken,Task<ZevResearchLease?>> claim,
        Func<ZevResearchLease,ZevResearchResult?,CancellationToken,Task> finish,CancellationToken stoppingToken)
    {
        if(!settings.Enabled||!await admission.CanRunAsync(stoppingToken))return;
        var job=await claim(stoppingToken);
        if(job is not null)await RunClaimedAsync(job,finish,stoppingToken);
    }

    private async Task RunClaimedAsync(ZevResearchLease job,
        Func<ZevResearchLease,ZevResearchResult?,CancellationToken,Task> finish,CancellationToken stoppingToken)
    {
        using var work=CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        using var monitor=CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var watcher=admission.WatchAsync(work,monitor.Token);
        try
        {
            if(!await admission.CanRunAsync(work.Token))return;
            var result=await provider.SearchAsync(job.Topic,work.Token);
            if(await admission.CanRunAsync(work.Token))
            {
                work.Token.ThrowIfCancellationRequested();
                await finish(job,result is not null&&ZevResearchPolicy.Valid(result)?result:null,work.Token);
            }
            // Preserve existing at-most-once dispatch semantics: an interrupted
            // lease expires as failed and the next configured occurrence remains
            // due at its original time. Do not claim successful pause/resume here.
        }
        catch(OperationCanceledException) when(!stoppingToken.IsCancellationRequested&&work.IsCancellationRequested) { }
        finally
        {
            await monitor.CancelAsync();
            try { await watcher; }
            catch(OperationCanceledException) when(monitor.IsCancellationRequested) { }
        }
    }

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        var connection=new NpgsqlConnection(settings.ConnectionString);
        try
        {
            await connection.OpenAsync(ct);
            await using var proof=new NpgsqlCommand(WorkerProof,connection);
            if(await proof.ExecuteScalarAsync(ct) is not true)
                throw new InvalidOperationException("ZEV research identity is not restricted.");
            return connection;
        }
        catch{await connection.DisposeAsync();throw;}
    }
    private async Task<ZevResearchLease?> ClaimAsync(CancellationToken ct)
    {
        await using var connection=await OpenAsync(ct);
        await using var cmd=new NpgsqlCommand("SELECT zev.research_schedule_claim()::text",connection);
        var raw=await cmd.ExecuteScalarAsync(ct) as string;
        if(raw is null)return null;
        var lease=JsonSerializer.Deserialize<ZevResearchLease>(raw,Wire);
        return lease is not null&&ZevResearchSchedulePolicy.Valid(lease)?lease:throw new InvalidOperationException("Invalid research lease.");
    }
    private async Task FinishAsync(ZevResearchLease lease,ZevResearchResult? result,CancellationToken ct)
    {
        await using var connection=await OpenAsync(ct);
        await using var cmd=new NpgsqlCommand("SELECT zev.research_schedule_finish(@id,@lease,@hits,@articles)",connection);
        cmd.Parameters.AddWithValue("id",lease.Id);cmd.Parameters.AddWithValue("lease",lease.Lease);
        cmd.Parameters.AddWithValue("hits",NpgsqlDbType.Integer,(object?)result?.HitCount??DBNull.Value);
        cmd.Parameters.AddWithValue("articles",NpgsqlDbType.Jsonb,result is null?(object)DBNull.Value:JsonSerializer.Serialize(result.Articles,Wire));
        if(await cmd.ExecuteScalarAsync(ct) is not bool)
            throw new InvalidOperationException("Unverified research finish.");
    }
}
