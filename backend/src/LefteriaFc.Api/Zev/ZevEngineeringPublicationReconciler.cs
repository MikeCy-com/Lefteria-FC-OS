using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Zev;

public sealed class ZevEngineeringReconcileSettings
{
    public bool Enabled { get; }
    internal string ConnectionString { get; }="";
    internal string Token { get; }="";
    public ZevEngineeringReconcileSettings(IConfiguration config)
    {
        if(!string.Equals(config["Zev:Engineering:ReconcileEnabled"],"true",StringComparison.OrdinalIgnoreCase))return;
        var token=config["Zev:Engineering:ReconcileToken"];
        if(token is not {Length:>=30 and <=256}||!token.StartsWith("github_pat_",StringComparison.Ordinal)||
            !token.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_')||token==config["Zev:Engineering:Token"]||token==config["Zev:Engineering:CiWorkerToken"])
            throw new InvalidOperationException("ZEV publication reconciler requires a separate read-only GitHub credential.");
        try
        {
            var raw=config["Zev:Engineering:ReconcileConnection"];
            if(string.IsNullOrWhiteSpace(raw))throw new ArgumentException();
            var connection=new NpgsqlConnectionStringBuilder(raw);
            if(string.IsNullOrWhiteSpace(connection.Host)||string.IsNullOrWhiteSpace(connection.Database)||
               string.IsNullOrWhiteSpace(connection.Username)||string.IsNullOrWhiteSpace(connection.Password)||
               connection.Database is "postgres" or "template0" or "template1")throw new ArgumentException();
            connection.Timeout=5;connection.CommandTimeout=5;connection.MaxPoolSize=2;connection.IncludeErrorDetail=false;
            connection.ApplicationName="lefteria-zev-reconcile";
            ConnectionString=connection.ConnectionString;
        }
        catch(ArgumentException){throw new InvalidOperationException("ZEV publication reconciler requires a dedicated restricted database connection.");}
        Token=token;Enabled=true;
    }
}


/// <summary>Only read-only verification of the publisher's reported exact head.
/// This worker cannot approve or publish code, merge, or deploy.</summary>
public sealed class ZevEngineeringPublicationReconciler(ZevEngineeringReconcileSettings settings,ZevEngineeringBuildVerifier verifier,
    IHttpClientFactory clients,ILogger<ZevEngineeringPublicationReconciler> logger):BackgroundService
{
    private static readonly JsonSerializerOptions Wire=new(){PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true};
    internal static readonly string WorkerProof=ZevResearchScheduleWorker.WorkerProof
        .Replace("zev.research_schedule_claim()","zev.publication_reconcile_claim()",StringComparison.Ordinal)
        .Replace("zev.research_schedule_finish(uuid,uuid,integer,jsonb)","zev.publication_reconcile_finish(uuid,uuid,text,text,text)",StringComparison.Ordinal);
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if(!settings.Enabled||!verifier.Available)return;
        var warned=false;
        while(!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var job=await ClaimAsync(stoppingToken);
                if(job is not null)
                {
                    ZevVerifiedPublication? remote=null;
                    if(verifier.Trusts(job.Build.SignerSha256))
                    {
                        try
                        {
                            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                            timeout.CancelAfter(TimeSpan.FromSeconds(25));
                            using var client=clients.CreateClient("zev-engineering-reconcile");
                            remote=await ZevEngineeringProvider.VerifyPublicationCoreAsync(client,settings.Token,job.Target(),timeout.Token);
                        }
                        catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){throw;}
                        catch(Exception){/* Incomplete or invalid observations are never evidence. */}
                    }
                    await FinishAsync(job,ZevEngineeringPublicationReconciliationPolicy.Matches(job,remote)?remote:null,stoppingToken);
                }
                warned=false;
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception)
            {
                if(!warned)logger.LogWarning("ZEV independent publication reconciliation could not complete.");
                warned=true;
            }
            try{await Task.Delay(TimeSpan.FromMinutes(1),stoppingToken);}
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
        }
    }
    private async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        var connection=new NpgsqlConnection(settings.ConnectionString);
        try
        {
            await connection.OpenAsync(ct);
            await using var proof=new NpgsqlCommand(WorkerProof,connection);
            if(await proof.ExecuteScalarAsync(ct) is not true)throw new InvalidOperationException("Unrestricted reconciler role.");
            return connection;
        }
        catch{await connection.DisposeAsync();throw;}
    }
    private async Task<ZevPublicationReconcileLease?> ClaimAsync(CancellationToken ct)
    {
        await using var connection=await OpenAsync(ct);
        await using var cmd=new NpgsqlCommand("SELECT zev.publication_reconcile_claim()::text",connection);
        if(await cmd.ExecuteScalarAsync(ct) is not string raw)return null;
        var job=JsonSerializer.Deserialize<ZevPublicationReconcileLease>(raw,Wire);
        return job is not null&&ZevEngineeringPublicationReconciliationPolicy.Valid(job)?job:
            throw new InvalidOperationException("Invalid reconciliation lease.");
    }
    private async Task FinishAsync(ZevPublicationReconcileLease job,ZevVerifiedPublication? result,CancellationToken ct)
    {
        await using var connection=await OpenAsync(ct);
        await using var cmd=new NpgsqlCommand("SELECT zev.publication_reconcile_finish(@id,@lease,@head,@base,@branch)",connection);
        cmd.Parameters.AddWithValue("id",job.Id);cmd.Parameters.AddWithValue("lease",job.Lease);
        cmd.Parameters.AddWithValue("head",NpgsqlDbType.Text,(object?)result?.DraftHeadSha??DBNull.Value);
        cmd.Parameters.AddWithValue("base",NpgsqlDbType.Text,(object?)result?.BaseBranch??DBNull.Value);
        cmd.Parameters.AddWithValue("branch",NpgsqlDbType.Text,(object?)result?.Branch??DBNull.Value);
        if(await cmd.ExecuteScalarAsync(ct) is not bool)throw new InvalidOperationException("Invalid reconciliation acknowledgement.");
    }
}
