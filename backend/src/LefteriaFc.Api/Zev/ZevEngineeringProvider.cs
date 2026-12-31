using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

public sealed class ZevEngineeringSettings
{
    internal string? Token { get; }
    public bool Enabled=>Token is not null;
    public ZevEngineeringSettings(IConfiguration configuration)
    {
        if(!string.Equals(configuration["Zev:Engineering:Enabled"],"true",StringComparison.OrdinalIgnoreCase))return;
        var token=configuration["Zev:Engineering:Token"];
        if(token is {Length:>=30 and <=256}&&token.StartsWith("github_pat_",StringComparison.Ordinal)&&
            token.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_'))Token=token;
    }
}

public interface IZevEngineeringProvider
{
    Task<ZevEngineeringResult?> InspectAsync(CancellationToken ct);
}

/// <summary>Fixed repository GETs only. No raw file, log, issue body,
/// executable instruction, arbitrary destination or write-capable operation.</summary>
public sealed class ZevEngineeringProvider(ZevEngineeringSettings settings,IHttpClientFactory clients):IZevEngineeringProvider
{
    private const string Root="https://api.github.com/repos/"+ZevEngineeringPolicy.Repository;
    private static readonly JsonDocumentOptions StrictJson=new(){AllowDuplicateProperties=false,MaxDepth=40};
    private int inFlight;

    public async Task<ZevEngineeringResult?> InspectAsync(CancellationToken ct)
    {
        if(settings.Token is not { } token)return null;
        if(Interlocked.Increment(ref inFlight)>1){Interlocked.Decrement(ref inFlight);return null;}
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(18));
            using var client=clients.CreateClient("zev-engineering");
            using var reference=await ReadAsync(client,token,"/git/ref/heads/main",timeout.Token);
            if(reference is null)return null;
            var root=reference.RootElement;
            if(Field(root,"ref")!="refs/heads/main")return null;
            var target=root.GetProperty("object");
            var main=Field(target,"sha");
            if(Field(target,"type")!="commit"||main is null||!ZevEngineeringPolicy.Sha(main))return null;

            using var page=await ReadAsync(client,token,"/pulls?state=open&base=main&sort=created&direction=asc&per_page=5&page=1",timeout.Token);
            if(page is null||page.RootElement.ValueKind!=JsonValueKind.Array||page.RootElement.GetArrayLength()>5)return null;
            var pulls=new List<ZevEngineeringPull>();
            foreach(var item in page.RootElement.EnumerateArray())
            {
                if(item.ValueKind!=JsonValueKind.Object||Field(item,"state")!="open"||
                    !item.GetProperty("number").TryGetInt32(out var number)||number<=0||
                    Field(item.GetProperty("base"),"ref")!="main"||
                    !string.Equals(Field(item.GetProperty("base").GetProperty("repo"),"full_name"),
                        ZevEngineeringPolicy.Repository,StringComparison.OrdinalIgnoreCase)||
                    Field(item.GetProperty("head"),"sha") is not { } sha||!ZevEngineeringPolicy.Sha(sha)||
                    Clean(Field(item,"title")) is not { } title||
                    !Timestamp(Field(item,"created_at"),out var created)||!Timestamp(Field(item,"updated_at"),out var updated)||
                    item.GetProperty("draft").ValueKind is not (JsonValueKind.True or JsonValueKind.False))return null;
                pulls.Add(new ZevEngineeringPull(number,title,sha,item.GetProperty("draft").GetBoolean(),created,updated,null));
            }
            // Validate before deriving any further destination. No returned
            // URLs, fork repository names or branch names are ever followed.
            var result=new ZevEngineeringResult(main,pulls);
            if(!ZevEngineeringPolicy.Valid(result))return null;
            var checksBySha=new Dictionary<string,ZevEngineeringChecks?>(StringComparer.Ordinal);
            for(var i=0;i<pulls.Count;i++)
            {
                var sha=pulls[i].HeadSha;
                if(!checksBySha.TryGetValue(sha,out var checks))
                {
                    try{checks=await CheckAsync(client,token,sha,timeout.Token);}
                    catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
                    catch(Exception){checks=null;}
                    checksBySha.Add(sha,checks);
                }
                pulls[i]=pulls[i] with{Checks=checks};
            }
            return ZevEngineeringPolicy.Valid(result)?result:null;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){return null;} // Never log upstream bodies, tokens or private metadata.
        finally{Interlocked.Decrement(ref inFlight);}
    }

    private static async Task<JsonDocument?> ReadAsync(HttpClient client,string token,string path,CancellationToken ct)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,Root+path);
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.UserAgent.ParseAdd("Lefteria-ZEV/1.0");
        request.Headers.Add("X-GitHub-Api-Version","2022-11-28");
        using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
        if(!response.IsSuccessStatusCode)return null;
        await response.Content.LoadIntoBufferAsync(1024*1024,ct);
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct),StrictJson);
    }

    private static async Task<ZevEngineeringChecks?> CheckAsync(HttpClient client,string token,string sha,CancellationToken ct)
    {
        if(!ZevEngineeringPolicy.Sha(sha))return null;
        using var page=await ReadAsync(client,token,"/commits/"+sha+"/check-runs?filter=latest&per_page=20&page=1",ct);
        if(page is null)return null;
        var root=page.RootElement;
        if(!root.TryGetProperty("total_count",out var count)||!count.TryGetInt32(out var total)||total<0||
            !root.TryGetProperty("check_runs",out var rows)||rows.ValueKind!=JsonValueKind.Array||
            rows.GetArrayLength()!=Math.Min(total,20))return null;
        var ids=new HashSet<long>();int success=0,failure=0,pending=0,other=0;
        foreach(var row in rows.EnumerateArray())
        {
            if(row.ValueKind!=JsonValueKind.Object||Field(row,"head_sha")!=sha||
                !row.TryGetProperty("id",out var id)||!id.TryGetInt64(out var number)||number<=0||!ids.Add(number))return null;
            var status=Field(row,"status");
            var conclusion=Field(row,"conclusion");
            if(status=="completed")
            {
                if(conclusion=="success")success++;
                else if(conclusion is "failure" or "timed_out" or "action_required" or "startup_failure")failure++;
                else other++;
            }
            else if(status is "queued" or "in_progress" or "waiting" or "pending" or "requested")
            {
                if(conclusion is not null)return null;
                pending++;
            }
            else other++;
        }
        var result=new ZevEngineeringChecks(total,rows.GetArrayLength(),success,failure,pending,other);
        return ZevEngineeringPolicy.Valid(result)?result:null;
    }

    private static string? Field(JsonElement row,string key)=>row.ValueKind==JsonValueKind.Object&&
        row.TryGetProperty(key,out var value)&&value.ValueKind==JsonValueKind.String?value.GetString():null;
    private static string? Clean(string? value)
    {
        if(string.IsNullOrWhiteSpace(value))return null;
        var clean=Regex.Replace(value,@"\s+"," ").Trim();
        return clean.Length is >0 and <=256&&!clean.Any(c=>char.IsControl(c)||char.IsSurrogate(c))?clean:null;
    }
    private static bool Timestamp(string? value,out DateTimeOffset time)=>
        DateTimeOffset.TryParseExact(value,"yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out time);
}
