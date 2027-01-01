using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Zev;

public sealed class ZevEngineeringBuildIntakeSettings
{
    public bool Enabled { get; }
    internal string ConnectionString { get; }="";
    public ZevEngineeringBuildIntakeSettings(IConfiguration config)
    {
        if(!string.Equals(config["Zev:Engineering:BuildIntakeEnabled"],"true",StringComparison.OrdinalIgnoreCase))return;
        try
        {
            var raw=config["Zev:Engineering:BuildIntakeConnection"];
            if(string.IsNullOrWhiteSpace(raw))throw new ArgumentException();
            var c=new NpgsqlConnectionStringBuilder(raw);
            if(string.IsNullOrWhiteSpace(c.Host)||string.IsNullOrWhiteSpace(c.Database)||
               string.IsNullOrWhiteSpace(c.Username)||string.IsNullOrWhiteSpace(c.Password)||
               c.Database is "postgres" or "template0" or "template1")throw new ArgumentException();
            c.Timeout=5;c.CommandTimeout=5;c.MaxPoolSize=2;c.IncludeErrorDetail=false;
            c.ApplicationName="lefteria-zev-build-verifier";ConnectionString=c.ConnectionString;Enabled=true;
        }
        catch(ArgumentException){throw new InvalidOperationException("ZEV build verifier requires a dedicated restricted database connection.");}
    }
}

/// <summary>Only this independently scoped worker verifies signed reports and
/// imports evidence. The runner's database identity cannot attest its own result.</summary>
public sealed class ZevEngineeringBuildIntakeWorker(ZevEngineeringBuildIntakeSettings settings,ZevEngineeringBuildVerifier verifier,
    ILogger<ZevEngineeringBuildIntakeWorker> logger):BackgroundService
{
    private static readonly JsonSerializerOptions Wire=new(){PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true};
    internal static readonly string WorkerProof=ZevResearchScheduleWorker.WorkerProof
        .Replace("zev.research_schedule_claim()","zev.build_verify_next()",StringComparison.Ordinal)
        .Replace("zev.research_schedule_finish(uuid,uuid,integer,jsonb)","zev.build_verify_finish(uuid,integer,text,text)",StringComparison.Ordinal)
        .Replace("has_function_privilege(current_user,'zev.build_verify_finish(uuid,integer,text,text)','EXECUTE')",
            "has_function_privilege(current_user,'zev.build_verify_finish(uuid,integer,text,text)','EXECUTE') AND has_function_privilege(current_user,'zev.followup_build_verify_next()','EXECUTE') AND has_function_privilege(current_user,'zev.followup_build_verify_finish(uuid,integer,text,text)','EXECUTE')",StringComparison.Ordinal)
        .Replace("'zev.build_verify_finish(uuid,integer,text,text)'::regprocedure)","'zev.build_verify_finish(uuid,integer,text,text)'::regprocedure,'zev.followup_build_verify_next()'::regprocedure,'zev.followup_build_verify_finish(uuid,integer,text,text)'::regprocedure)",StringComparison.Ordinal);
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if(!settings.Enabled||!verifier.Available)return;
        var warned=false;
        while(!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection=new NpgsqlConnection(settings.ConnectionString);
                await connection.OpenAsync(stoppingToken);
                await using(var proof=new NpgsqlCommand(WorkerProof,connection))
                    if(await proof.ExecuteScalarAsync(stoppingToken) is not true)throw new InvalidOperationException("Unrestricted verifier role.");
                await using var next=new NpgsqlCommand("SELECT zev.build_verify_next()::text",connection);
                var raw=await next.ExecuteScalarAsync(stoppingToken) as string;
                var followup=false;
                if(raw is null)
                {
                    await using var followupNext=new NpgsqlCommand("SELECT zev.followup_build_verify_next()::text",connection);
                    raw=await followupNext.ExecuteScalarAsync(stoppingToken) as string;
                    followup=true;
                }
                if(raw is not null)
                {
                    var r=JsonSerializer.Deserialize<ZevBuildReport>(raw,Wire);
                    if(r is null||!ZevEngineeringBuildDispatchPolicy.Valid(r))throw new InvalidOperationException("Invalid build report.");
                    var command=new ZevCycleBuildCommand(r.Payload,r.Signature);
                    var result=followup?verifier.VerifyFollowup(command):verifier.Verify(command);
                    var signer=result is not null&&result.Payload.CycleId==r.CycleId&&result.Payload.Revision==r.Revision&&
                        result.Payload.BundleSha256==r.BundleSha256?result.SignerSha256:null;
                    await using var finish=new NpgsqlCommand(followup?"SELECT zev.followup_build_verify_finish(@id,@revision,@report,@signer)":
                        "SELECT zev.build_verify_finish(@id,@revision,@report,@signer)",connection);
                    finish.Parameters.AddWithValue("id",r.CycleId);finish.Parameters.AddWithValue("revision",r.Revision);
                    finish.Parameters.AddWithValue("report",r.ReportSha256);finish.Parameters.AddWithValue("signer",NpgsqlDbType.Text,(object?)signer??DBNull.Value);
                    if(await finish.ExecuteScalarAsync(stoppingToken) is not bool)throw new InvalidOperationException("Invalid verifier acknowledgement.");
                }
                warned=false;
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception)
            {
                if(!warned)logger.LogWarning("ZEV build report verification could not complete.");
                warned=true;
            }
            try{await Task.Delay(TimeSpan.FromMinutes(1),stoppingToken);}
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
        }
    }
}
