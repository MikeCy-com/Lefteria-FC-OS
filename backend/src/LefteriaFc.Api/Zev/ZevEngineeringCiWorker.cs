using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using LefteriaFc.Application.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Zev;

public sealed class ZevEngineeringCiWorkerSettings
{
    public bool Enabled { get; }
    public bool FailureIntakeEnabled { get; }
    internal string ConnectionString { get; }="";
    internal string Token { get; }="";
    public ZevEngineeringCiWorkerSettings(IConfiguration config)
    {
        if(!string.Equals(config["Zev:Engineering:CiWorkerEnabled"],"true",StringComparison.OrdinalIgnoreCase))return;
        var token=config["Zev:Engineering:CiWorkerToken"];
        if(token is not {Length:>=30 and <=256}||!token.StartsWith("github_pat_",StringComparison.Ordinal)||
            !token.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_')||token==config["Zev:Engineering:Token"])
            throw new InvalidOperationException("ZEV CI worker requires a separate read-only GitHub credential.");
        try
        {
            var raw=config["Zev:Engineering:CiWorkerConnection"];
            if(string.IsNullOrWhiteSpace(raw))throw new ArgumentException();
            var connection=new NpgsqlConnectionStringBuilder(raw);
            if(string.IsNullOrWhiteSpace(connection.Host)||string.IsNullOrWhiteSpace(connection.Database)||
               string.IsNullOrWhiteSpace(connection.Username)||string.IsNullOrWhiteSpace(connection.Password)||
               connection.Database is "postgres" or "template0" or "template1")throw new ArgumentException();
            connection.Timeout=5;connection.CommandTimeout=5;connection.MaxPoolSize=2;connection.IncludeErrorDetail=false;
            connection.ApplicationName="lefteria-zev-engineering-ci";
            ConnectionString=connection.ConnectionString;
        }
        catch(ArgumentException){throw new InvalidOperationException("ZEV CI worker requires a dedicated restricted database connection.");}
        Token=token;Enabled=true;
        FailureIntakeEnabled=string.Equals(config["Zev:Engineering:CiFailureIntakeEnabled"],"true",StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Only fixed-origin read-only checks on an independently verified draft.
/// Does not decide branch protection, required checks, review or release.</summary>
public sealed class ZevEngineeringCiObserver(ZevEngineeringCiWorkerSettings settings,IHttpClientFactory clients)
{
    private const string Root="https://api.github.com/repos/"+ZevEngineeringPolicy.Repository;
    private static readonly JsonDocumentOptions Strict=new(){AllowDuplicateProperties=false,MaxDepth=40};
    private static string? Field(JsonElement p,string key)=>p.ValueKind==JsonValueKind.Object&&p.TryGetProperty(key,out var v)&&
        v.ValueKind==JsonValueKind.String?v.GetString():null;
    private static bool Int(JsonElement p,string key,out int n)
    {
        n=0;
        return p.ValueKind==JsonValueKind.Object&&p.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetInt32(out n);
    }
    private static bool Ref(JsonElement p,string name,string branch,string sha)=>
        p.TryGetProperty(name,out var r)&&r.ValueKind==JsonValueKind.Object&&Field(r,"ref")==branch&&Field(r,"sha")==sha&&
        r.TryGetProperty("repo",out var repo)&&string.Equals(Field(repo,"full_name"),ZevEngineeringPolicy.Repository,StringComparison.OrdinalIgnoreCase);
    private static bool SamePull(JsonElement p,ZevCiLease lease,bool draft)
    {
        if(!Int(p,"number",out var n)||n!=(draft?lease.DraftPullNumber:lease.SourcePullNumber)||
            Field(p,"state")!="open"||!p.TryGetProperty("merged",out var merged)||merged.ValueKind!=JsonValueKind.False)return false;
        if(draft)
            return p.TryGetProperty("draft",out var d)&&d.ValueKind==JsonValueKind.True&&
                Ref(p,"base",lease.BaseBranch,lease.SourceHeadSha)&&Ref(p,"head",lease.Branch,lease.DraftHeadSha);
        return Ref(p,"head",lease.BaseBranch,lease.SourceHeadSha)&&p.TryGetProperty("base",out var b)&&
            Field(b,"ref")=="main"&&b.TryGetProperty("repo",out var repo)&&
            string.Equals(Field(repo,"full_name"),ZevEngineeringPolicy.Repository,StringComparison.OrdinalIgnoreCase);
    }
    private static bool KnownPull(JsonElement p,int n)=>Int(p,"number",out var id)&&id==n;
    public async Task<ZevCiOutcome> ObserveAsync(ZevCiLease lease,CancellationToken ct)
    {
        if(!settings.Enabled||!ZevEngineeringCiPolicy.Valid(lease))return new("unconfirmed");
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(25));
            using var client=clients.CreateClient("zev-engineering-ci");
            var sourcePath="/pulls/"+lease.SourcePullNumber.ToString(CultureInfo.InvariantCulture);
            var draftPath="/pulls/"+lease.DraftPullNumber.ToString(CultureInfo.InvariantCulture);
            using var source=await ReadAsync(client,sourcePath,timeout.Token);
            using var draft=await ReadAsync(client,draftPath,timeout.Token);
            if(source is null||draft is null||!KnownPull(source.RootElement,lease.SourcePullNumber)||
               !KnownPull(draft.RootElement,lease.DraftPullNumber))return new("unconfirmed");
            if(!SamePull(source.RootElement,lease,false)||!SamePull(draft.RootElement,lease,true))return new("stale");
            using var page=await ReadAsync(client,"/commits/"+lease.DraftHeadSha+"/check-runs?filter=latest&per_page=100&page=1",timeout.Token);
            var result=page is null?null:ParseChecks(page.RootElement,lease.DraftHeadSha);
            if(result is null)return new("unconfirmed");
            ZevCurrentFailure? selectedPin=null;
            if(settings.FailureIntakeEnabled&&result.Failure is >0&&lease.RepairPath is not null&&page is not null)
            {
                // Optional evidence must not turn a verified count observation
                // into a failure simply because annotations are unavailable.
                foreach(var checkId in EligibleFailureChecks(page.RootElement,lease.DraftHeadSha))
                {
                    if(timeout.IsCancellationRequested)break;
                    try
                    {
                        using var annotationTimeout=CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                        annotationTimeout.CancelAfter(TimeSpan.FromSeconds(3));
                        var pin=await ZevEngineeringFailureEvidence.PinAsync(client,settings.Token,lease.DraftHeadSha,checkId,lease.DraftPullNumber,annotationTimeout.Token);
                        if(pin is null||!await ZevEngineeringFailureEvidence.IsCurrentAsync(client,settings.Token,pin,annotationTimeout.Token))continue;
                        using var annotations=await ReadAsync(client,"/check-runs/"+checkId+"/annotations?per_page=5&page=1",annotationTimeout.Token);
                        var target=annotations is null?null:ParseFailureTarget(annotations.RootElement,lease,checkId);
                        if(target is not null){result=result with{FailureTarget=target};selectedPin=pin;break;}
                    }
                    catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
                    catch(Exception){/* No raw provider text or inferred failure target. */}
                }
            }
            using var finalSource=await ReadAsync(client,sourcePath,timeout.Token);
            using var finalDraft=await ReadAsync(client,draftPath,timeout.Token);
            if(finalSource is null||finalDraft is null||!KnownPull(finalSource.RootElement,lease.SourcePullNumber)||
                !KnownPull(finalDraft.RootElement,lease.DraftPullNumber))return new("unconfirmed");
            if(selectedPin is not null&&!await ZevEngineeringFailureEvidence.IsCurrentAsync(client,settings.Token,selectedPin,timeout.Token))
                result=result with{FailureTarget=null};
            return SamePull(finalSource.RootElement,lease,false)&&SamePull(finalDraft.RootElement,lease,true)?result:new("stale");
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){return new("unconfirmed");}
    }
    public static IReadOnlyList<string> EligibleFailureChecks(JsonElement page,string sha)
    {
        if(ParseChecks(page,sha) is not {Failure:>0})return [];
        return page.GetProperty("check_runs").EnumerateArray()
            .Where(r=>Field(r,"status")=="completed"&&Field(r,"conclusion")=="failure"&&
                r.TryGetProperty("app",out var app)&&Field(app,"slug")=="github-actions")
            .Select(r=>r.GetProperty("id").GetInt64()).Order().Take(2)
            .Select(id=>id.ToString(CultureInfo.InvariantCulture)).ToArray();
    }
    public static ZevCiFailureTarget? ParseFailureTarget(JsonElement annotations,ZevCiLease lease,string checkId)
    {
        if(!ZevEngineeringCiPolicy.Valid(lease)||lease.RepairPath is not { } path||
            !ZevEngineeringPolicy.CheckId(checkId)||annotations.ValueKind!=JsonValueKind.Array||annotations.GetArrayLength()>5)return null;
        var targets=new List<ZevCiFailureTarget>();
        foreach(var a in annotations.EnumerateArray())
        {
            if(Field(a,"annotation_level")!="failure"||Field(a,"path")!=path||
                !Int(a,"start_line",out var from)||!Int(a,"end_line",out var to)||from<1||to<from||(long)to-from>=5)continue;
            foreach(var field in new[]{"title","message"})
            {
                var value=Field(a,field);
                if(value is null)continue;
                foreach(Match match in Regex.Matches(value[..Math.Min(value.Length,4096)],
                    @"(?<![A-Za-z0-9])(?:CS|TS)[0-9]{4,5}(?![A-Za-z0-9])",RegexOptions.CultureInvariant))
                {
                    var candidate=new ZevCiFailureTarget(checkId,path,from,to,match.Value);
                    if(ZevEngineeringCiFailurePolicy.Matches(candidate,lease))targets.Add(candidate);
                }
            }
        }
        // One deterministic, same-file, supported compiler failure per observation.
        // Raw annotation text is never returned, stored or sent to a model.
        return targets.OrderBy(x=>x.StartLine).ThenBy(x=>x.EndLine).ThenBy(x=>x.ErrorCode,StringComparer.Ordinal).FirstOrDefault();
    }
    public static ZevCiOutcome? ParseChecks(JsonElement page,string sha)
    {
        if(!ZevEngineeringPolicy.Sha(sha)||!Int(page,"total_count",out var total)||total is <0 or >100||
            !page.TryGetProperty("check_runs",out var rows)||rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength()!=total)return null;
        var seen=new HashSet<long>();int success=0,failure=0,pending=0,other=0;
        foreach(var row in rows.EnumerateArray())
        {
            if(row.ValueKind!=JsonValueKind.Object||Field(row,"head_sha")!=sha||!row.TryGetProperty("id",out var id)||
                id.ValueKind!=JsonValueKind.Number||!id.TryGetInt64(out var number)||number<=0||!seen.Add(number)||
                !row.TryGetProperty("conclusion",out var conclusion))return null;
            var status=Field(row,"status");
            if(status=="completed")
            {
                if(conclusion.ValueKind!=JsonValueKind.String)return null;
                switch(conclusion.GetString())
                {
                    case "success":success++;break;
                    case "failure":case "timed_out":case "action_required":case "startup_failure":failure++;break;
                    case "neutral":case "skipped":case "cancelled":case "stale":other++;break;
                    default:return null;
                }
            }
            else if(status is "queued" or "in_progress" or "waiting" or "pending" or "requested")
            {
                if(conclusion.ValueKind!=JsonValueKind.Null)return null;
                pending++;
            }
            else return null;
        }
        var result=new ZevCiOutcome("observed",total,success,failure,pending,other);
        return ZevEngineeringCiPolicy.Valid(result)?result:null;
    }
    private async Task<JsonDocument?> ReadAsync(HttpClient client,string path,CancellationToken ct)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,Root+path);
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",settings.Token);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.UserAgent.ParseAdd("Lefteria-ZEV-CI/1.0");
        request.Headers.Add("X-GitHub-Api-Version","2022-11-28");
        using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
        if(!response.IsSuccessStatusCode)return null;
        await response.Content.LoadIntoBufferAsync(2*1024*1024,ct);
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct),Strict);
    }
}

public sealed class ZevEngineeringCiWorker(ZevEngineeringCiWorkerSettings settings,ZevEngineeringCiObserver observer,
    ILogger<ZevEngineeringCiWorker> logger):BackgroundService
{
    private static readonly JsonSerializerOptions Wire=new(){PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true};
    // Share the existing strict database role proof, with this worker's exact two functions.
    internal static readonly string WorkerProof=ZevResearchScheduleWorker.WorkerProof
        .Replace("zev.research_schedule_claim()","zev.engineering_ci_claim()",StringComparison.Ordinal)
        .Replace("zev.research_schedule_finish(uuid,uuid,integer,jsonb)","zev.engineering_ci_finish_with_failure(uuid,uuid,text,integer,integer,integer,integer,integer,jsonb)",StringComparison.Ordinal);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if(!settings.Enabled)return;
        var warned=false;
        while(!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var job=await ClaimAsync(stoppingToken);
                if(job is not null)
                {
                    var outcome=await observer.ObserveAsync(job,stoppingToken);
                    await FinishAsync(job,outcome,stoppingToken);
                }
                warned=false;
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception)
            {
                if(!warned)logger.LogWarning("ZEV CI worker could not verify or complete its bounded observation.");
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
            if(await proof.ExecuteScalarAsync(ct) is not true)throw new InvalidOperationException("ZEV CI worker identity is not restricted.");
            return connection;
        }
        catch{await connection.DisposeAsync();throw;}
    }
    private async Task<ZevCiLease?> ClaimAsync(CancellationToken ct)
    {
        await using var connection=await OpenAsync(ct);
        await using var cmd=new NpgsqlCommand("SELECT zev.engineering_ci_claim()::text",connection);
        var raw=await cmd.ExecuteScalarAsync(ct) as string;
        if(raw is null)return null;
        var lease=JsonSerializer.Deserialize<ZevCiLease>(raw,Wire);
        return lease is not null&&ZevEngineeringCiPolicy.Valid(lease)?lease:throw new InvalidOperationException("Invalid CI observation lease.");
    }
    private async Task FinishAsync(ZevCiLease lease,ZevCiOutcome result,CancellationToken ct)
    {
        if(!ZevEngineeringCiPolicy.Valid(result)||(result.FailureTarget is not null&&!ZevEngineeringCiFailurePolicy.Matches(result.FailureTarget,lease)))
            throw new InvalidOperationException("Invalid CI observation.");
        await using var connection=await OpenAsync(ct);
        await using var cmd=new NpgsqlCommand("SELECT zev.engineering_ci_finish_with_failure(@id,@lease,@state,@total,@success,@failure,@pending,@other,@target)",connection);
        cmd.Parameters.AddWithValue("id",lease.Id);cmd.Parameters.AddWithValue("lease",lease.Lease);
        cmd.Parameters.AddWithValue("state",result.State);
        foreach(var (name,value) in new (string,int?)[]{("total",result.Total),("success",result.Success),("failure",result.Failure),("pending",result.Pending),("other",result.Other)})
            cmd.Parameters.AddWithValue(name,NpgsqlDbType.Integer,(object?)value??DBNull.Value);
        cmd.Parameters.AddWithValue("target",NpgsqlDbType.Jsonb,result.FailureTarget is null?(object)DBNull.Value:JsonSerializer.Serialize(result.FailureTarget,Wire));
        if(await cmd.ExecuteScalarAsync(ct) is not bool)throw new InvalidOperationException("Invalid CI observation acknowledgement.");
    }
}
