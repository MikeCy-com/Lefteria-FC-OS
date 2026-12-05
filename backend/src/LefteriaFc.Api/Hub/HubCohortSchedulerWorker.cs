using System.Text.Json;
using Npgsql;

namespace LefteriaFc.Api.Hub;

/// <summary>
/// Isolated preview-only cohort evaluator. It can queue a generic brief via
/// the approved database function and expire stale signals, but cannot read learners or generate/publish drafts.
/// </summary>
public sealed class HubCohortSchedulerSettings
{
    public bool Enabled { get; }
    public string WorkerConnection { get; }

    public HubCohortSchedulerSettings(IConfiguration configuration)
    {
        Enabled=configuration["TrainingHub:CohortSchedulerEnabled"]=="true";
        WorkerConnection="";
        if(!Enabled)return;
        try
        {
            var cs=new NpgsqlConnectionStringBuilder(configuration["LEFTERIA_COHORT_SCHEDULER_CONNECTION"]??"");
            if(cs.Database!="lefteria_os_preview"||cs.Username!="lefteria_os_preview_cohort_scheduler"||
               cs.Host!="postgres"||string.IsNullOrWhiteSpace(cs.Password))
                throw new InvalidOperationException();
            cs.Timeout=10;
            cs.CommandTimeout=45;
            cs.MaxPoolSize=1;
            cs.IncludeErrorDetail=false;
            cs.PersistSecurityInfo=false;
            WorkerConnection=cs.ConnectionString;
        }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or FormatException)
        {
            // Do not retain or log the original exception: it may contain a
            // malformed connection string with credentials.
            throw new InvalidOperationException("Dedicated isolated preview cohort scheduler credentials are required.");
        }
    }
}

public sealed class HubCohortSchedulerWorker(
    HubCohortSchedulerSettings settings,ILogger<HubCohortSchedulerWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if(!settings.Enabled)return;
        while(!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var db=new NpgsqlConnection(settings.WorkerConnection);
                await db.OpenAsync(stoppingToken);
                // Separate autocommit operation: expiry must survive a disabled
                // release, withdrawn scheduling approval or failed evaluation.
                await using(var expiry=new NpgsqlCommand("SELECT hub.expire_training_cohort_demand()",db){CommandTimeout=45})
                {
                    if(await expiry.ExecuteScalarAsync(stoppingToken) is not true)
                        throw new InvalidOperationException();
                }
                await using var command=new NpgsqlCommand(
                    "SELECT hub.run_training_cohort_schedule()::text",db){CommandTimeout=45};
                var raw=await command.ExecuteScalarAsync(stoppingToken) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>128)throw new InvalidOperationException();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=2});
                if(!ValidProjection(doc.RootElement))throw new InvalidOperationException();
                // No cohort identifiers, numbers or private evidence in logs.
            }
            catch(OperationCanceledException)when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception){logger.LogWarning("Private cohort scheduling cycle failed closed.");}
            // PostgreSQL uses Cyprus local time and allows at most one
            // successful evaluation per day. Polling retries transient failures.
            try{await Task.Delay(TimeSpan.FromMinutes(15),stoppingToken);}
            catch(OperationCanceledException)when(stoppingToken.IsCancellationRequested){break;}
        }
    }

    internal static bool ValidProjection(JsonElement e)
    {
        if(e.ValueKind!=JsonValueKind.Object||!e.TryGetProperty("status",out var status)||
            status.ValueKind!=JsonValueKind.String)return false;
        return status.GetString() switch
        {
            "disabled" or "busy" or "already_evaluated"=>e.EnumerateObject().Count()==1,
            "evaluated"=>e.EnumerateObject().Count()==2&&e.TryGetProperty("queued_briefs",out var count)&&
                count.ValueKind==JsonValueKind.Number&&count.TryGetInt32(out var n)&&n is >=0 and <=28,
            _=>false
        };
    }
}
