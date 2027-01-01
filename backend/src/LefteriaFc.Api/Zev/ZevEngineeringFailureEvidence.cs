using System.Globalization;
using System.Text.Json;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

// Process-local evidence, never a wire contract or a durable authorization.
internal sealed record ZevCurrentFailure(string HeadSha,string CheckId,int PullNumber,string RunId,string JobId,
    string WorkflowId,string Attempt,string RunNumber,string CreatedAt,string HeadBranch,string CheckSuiteId,string RepositoryId);

internal static class ZevEngineeringFailureEvidence
{
    private const string Root="https://api.github.com/repos/"+ZevEngineeringPolicy.Repository;
    private const long MaxId=9007199254740991;
    private static string? Field(JsonElement p,string key)=>p.ValueKind==JsonValueKind.Object&&p.TryGetProperty(key,out var v)&&
        v.ValueKind==JsonValueKind.String?v.GetString():null;
    private static string? Id(JsonElement p,string key)=>p.ValueKind==JsonValueKind.Object&&p.TryGetProperty(key,out var v)&&
        v.ValueKind==JsonValueKind.Number&&v.TryGetInt64(out var n)&&n is >0 and <=MaxId?n.ToString(CultureInfo.InvariantCulture):null;
    private static bool Repo(JsonElement p,string key,out string id)
    {
        id="";
        if(!p.TryGetProperty(key,out var r)||!string.Equals(Field(r,"full_name"),ZevEngineeringPolicy.Repository,StringComparison.OrdinalIgnoreCase)||
            Id(r,"id") is not { } found)return false;
        id=found;return true;
    }
    private static bool Time(string? value,out DateTimeOffset time)=>DateTimeOffset.TryParseExact(value,
        "yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out time);
    private static bool Number(string? value,out long number)=>long.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out number)&&
        number is >0 and <=MaxId;
    private static bool Association(JsonElement run,string head,string repositoryId,out int pullNumber)
    {
        pullNumber=0;
        if(!run.TryGetProperty("pull_requests",out var rows)||rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength()!=1)return false;
        var pull=rows[0];
        if(!int.TryParse(Id(pull,"number"),NumberStyles.None,CultureInfo.InvariantCulture,out pullNumber)||pullNumber<1||
            Field(pull,"url")!=Root+"/pulls/"+pullNumber.ToString(CultureInfo.InvariantCulture))return false;
        foreach(var side in new[]{"head","base"})
        {
            if(!pull.TryGetProperty(side,out var r)||Field(r,"ref") is not {Length:>0 and <=120}||
                Field(r,"sha") is not { } sha||!ZevEngineeringPolicy.Sha(sha)||
                !r.TryGetProperty("repo",out var repo)||Id(repo,"id")!=repositoryId||Field(repo,"url")!=Root)return false;
            if(side=="head"&&(sha!=head||Field(r,"ref")!=Field(run,"head_branch")))return false;
        }
        return true;
    }
    private static bool Metadata(JsonElement run,string head,out string repositoryId)
    {
        repositoryId="";
        return Field(run,"head_sha")==head&&Id(run,"id") is not null&&Id(run,"workflow_id") is not null&&
            Id(run,"run_attempt") is not null&&Id(run,"run_number") is not null&&Id(run,"check_suite_id") is not null&&
            Field(run,"head_branch") is {Length:>0 and <=120}&&Time(Field(run,"created_at"),out _)&&
            Repo(run,"repository",out repositoryId)&&Repo(run,"head_repository",out var headRepository)&&headRepository==repositoryId&&
            Field(run,"event") is {Length:>0 and <=80}&&
            run.TryGetProperty("conclusion",out var conclusion)&&
            (Field(run,"status")=="completed"?conclusion.ValueKind==JsonValueKind.String:
                Field(run,"status") is "queued" or "in_progress" or "waiting" or "pending" or "requested"&&conclusion.ValueKind==JsonValueKind.Null);
    }

    // Exactly three bounded fixed-origin reads. The attempt endpoint itself binds
    // the job set; GitHub does not promise a run_attempt field on every job row.
    internal static async Task<ZevCurrentFailure?> PinAsync(HttpClient client,string token,string head,string checkId,int pullNumber,CancellationToken ct)
    {
        if(!ZevEngineeringPolicy.Sha(head)||!ZevEngineeringPolicy.CheckId(checkId)||pullNumber<1)return null;
        using var check=await ZevEngineeringProvider.ReadAsync(client,token,"/check-runs/"+checkId,ct);
        if(check is null)return null;
        var c=check.RootElement;
        if(Id(c,"id")!=checkId||Field(c,"head_sha")!=head||Field(c,"status")!="completed"||Field(c,"conclusion")!="failure"||
            !c.TryGetProperty("app",out var app)||Field(app,"slug")!="github-actions"||
            !c.TryGetProperty("check_suite",out var suite)||Id(suite,"id") is not { } suiteId||
            !ZevEngineeringProvider.TryJobIdentity(Field(c,"details_url"),out var runId,out var jobId))return null;
        using var run=await ZevEngineeringProvider.ReadAsync(client,token,"/actions/runs/"+runId,ct);
        if(run is null)return null;
        var r=run.RootElement;
        if(!Metadata(r,head,out var repositoryId)||Id(r,"id")!=runId||Id(r,"check_suite_id")!=suiteId||
            Field(r,"event")!="pull_request"||Field(r,"status")!="completed"||Field(r,"conclusion")!="failure"||
            !Association(r,head,repositoryId,out var associatedPull)||associatedPull!=pullNumber)return null;
        var pin=new ZevCurrentFailure(head,checkId,pullNumber,runId,jobId,Id(r,"workflow_id")!,Id(r,"run_attempt")!,
            Id(r,"run_number")!,Field(r,"created_at")!,Field(r,"head_branch")!,suiteId,repositoryId);
        using var jobs=await ZevEngineeringProvider.ReadAsync(client,token,
            "/actions/runs/"+runId+"/attempts/"+pin.Attempt+"/jobs?per_page=100&page=1",ct);
        if(jobs is null||!CompletePage(jobs.RootElement,"jobs",out var rows))return null;
        var seen=new HashSet<string>(StringComparer.Ordinal);var matches=0;
        foreach(var j in rows.EnumerateArray())
        {
            if(Id(j,"id") is not { } id||!seen.Add(id)||Id(j,"run_id")!=runId||Field(j,"head_sha")!=head||
                (j.TryGetProperty("run_attempt",out _)&&Id(j,"run_attempt")!=pin.Attempt))return null;
            if(id==jobId)
            {
                if(Field(j,"check_run_url")!=Root+"/check-runs/"+checkId||Field(j,"status")!="completed"||Field(j,"conclusion")!="failure")return null;
                matches++;
            }
        }
        return matches==1?pin:null;
    }

    private static bool CompletePage(JsonElement page,string name,out JsonElement rows)
    {
        rows=default;
        return page.ValueKind==JsonValueKind.Object&&page.TryGetProperty("total_count",out var total)&&
            total.ValueKind==JsonValueKind.Number&&total.TryGetInt32(out var count)&&count is >=0 and <=100&&
            page.TryGetProperty(name,out rows)&&rows.ValueKind==JsonValueKind.Array&&rows.GetArrayLength()==count;
    }

    internal static async Task<bool> IsCurrentAsync(HttpClient client,string token,ZevCurrentFailure pin,CancellationToken ct)
    {
        using var page=await ZevEngineeringProvider.ReadAsync(client,token,"/actions/workflows/"+pin.WorkflowId+
            "/runs?head_sha="+pin.HeadSha+"&per_page=100&page=1",ct);
        if(page is null||!CompletePage(page.RootElement,"workflow_runs",out var rows)||rows.GetArrayLength()==0)return false;
        var ids=new HashSet<string>(StringComparer.Ordinal);var numbers=new HashSet<string>(StringComparer.Ordinal);
        var applicable=new List<(long Number,DateTimeOffset Created,long Id)>();var found=false;
        foreach(var r in rows.EnumerateArray())
        {
            if(!Metadata(r,pin.HeadSha,out var repositoryId)||repositoryId!=pin.RepositoryId||Id(r,"workflow_id")!=pin.WorkflowId||
                !ids.Add(Id(r,"id")!)||!numbers.Add(Id(r,"run_number")!))return false;
            // A distinct explicit event is not a PR rerun. Missing or ambiguous
            // association on a PR event cannot be treated as unrelated evidence.
            if(Field(r,"event")!="pull_request")continue;
            if(!Association(r,pin.HeadSha,repositoryId,out var pullNumber))return false;
            if(pullNumber!=pin.PullNumber)continue;
            if(!Number(Id(r,"run_number"),out var number)||!Number(Id(r,"id"),out var id)||!Time(Field(r,"created_at"),out var created))return false;
            applicable.Add((number,created,id));
            if(Id(r,"id")==pin.RunId)
            {
                if(found||Id(r,"run_attempt")!=pin.Attempt||Id(r,"run_number")!=pin.RunNumber||
                    Id(r,"check_suite_id")!=pin.CheckSuiteId||Field(r,"head_branch")!=pin.HeadBranch||Field(r,"created_at")!=pin.CreatedAt||
                    Field(r,"status")!="completed"||Field(r,"conclusion")!="failure")return false;
                found=true;
            }
        }
        if(!found||applicable.Count==0)return false;
        var ordered=applicable.OrderBy(r=>r.Number).ToArray();
        for(var i=1;i<ordered.Length;i++)
            if(ordered[i].Created<ordered[i-1].Created||ordered[i].Id<=ordered[i-1].Id)return false;
        return ordered[^1].Id.ToString(CultureInfo.InvariantCulture)==pin.RunId;
    }
}
