using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

public sealed class ZevEngineeringSettings
{
    internal string? Token { get; }
    public bool Enabled=>Token is not null;
    public bool SourceEnabled { get; }
    public ZevEngineeringSettings(IConfiguration configuration)
    {
        if(!string.Equals(configuration["Zev:Engineering:Enabled"],"true",StringComparison.OrdinalIgnoreCase))return;
        var token=configuration["Zev:Engineering:Token"];
        if(token is {Length:>=30 and <=256}&&token.StartsWith("github_pat_",StringComparison.Ordinal)&&
            token.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_'))Token=token;
        SourceEnabled=Enabled&&string.Equals(configuration["Zev:Engineering:SourceEnabled"],"true",StringComparison.OrdinalIgnoreCase);
    }
}

public interface IZevEngineeringProvider
{
    Task<ZevEngineeringResult?> InspectAsync(CancellationToken ct);
    Task<ZevEngineeringSourceExcerpt?> ReadSourceAsync(ZevEngineeringSourceTarget target,CancellationToken ct);
}

/// <summary>Fixed repository GETs only. Bounded check evidence and explicit source preview.
/// No messages, logs, arbitrary destinations or repository writes.</summary>
public sealed class ZevEngineeringProvider(ZevEngineeringSettings settings,IHttpClientFactory clients):IZevEngineeringProvider
{
    private const string Root="https://api.github.com/repos/"+ZevEngineeringPolicy.Repository;
    private static readonly JsonDocumentOptions StrictJson=new(){AllowDuplicateProperties=false,MaxDepth=40};
    private int inFlight;
    private readonly object sourceBudgetLock=new();
    private DateOnly sourceBudgetDay;
    private int sourceReads;
    private DateTimeOffset lastSourceRead;
    private bool ReserveSourceRead()
    {
        lock(sourceBudgetLock)
        {
            var now=DateTimeOffset.UtcNow;
            var day=DateOnly.FromDateTime(now.UtcDateTime);
            if(day!=sourceBudgetDay){sourceBudgetDay=day;sourceReads=0;}
            if(sourceReads>=24||now-lastSourceRead<TimeSpan.FromSeconds(3))return false;
            lastSourceRead=now;sourceReads++;
            return true;
        }
    }

    public async Task<ZevEngineeringSourceExcerpt?> ReadSourceAsync(ZevEngineeringSourceTarget target,CancellationToken ct)
    {
        if(!settings.SourceEnabled||settings.Token is not { } token||!ZevEngineeringPolicy.Sha(target.HeadSha)||
           !ZevEngineeringPolicy.Valid(target.Location)||!ZevEngineeringPolicy.SourceReadable(target.Location.Path))return null;
        if(Interlocked.Increment(ref inFlight)>1){Interlocked.Decrement(ref inFlight);return null;}
        try
        {
            if(!ReserveSourceRead())return null;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            using var client=clients.CreateClient("zev-engineering");
            var path=target.Location.Path;
            var parent=path[..path.LastIndexOf('/')];
            // Directory metadata must identify exactly one regular file. Do not follow
            // provider URLs or read a file whose listing advertises a different type.
            using var directory=await ReadAsync(client,token,"/contents/"+parent+"?ref="+target.HeadSha,timeout.Token);
            if(directory is null||directory.RootElement.ValueKind!=JsonValueKind.Array||directory.RootElement.GetArrayLength()>1000)return null;
            var entries=directory.RootElement.EnumerateArray().Where(e=>Field(e,"path")==path).ToArray();
            if(entries.Length!=1||Field(entries[0],"type")!="file"||Field(entries[0],"sha") is not { } blob||
               !ZevEngineeringPolicy.Sha(blob)||!Size(entries[0],out var expectedSize))return null;
            using var file=await ReadAsync(client,token,"/contents/"+path+"?ref="+target.HeadSha,timeout.Token);
            if(file is null)return null;
            var root=file.RootElement;
            if(Field(root,"path")!=path||Field(root,"type")!="file"||Field(root,"sha")!=blob||Field(root,"encoding")!="base64"||
               !Size(root,out var size)||size!=expectedSize||Field(root,"content") is not { } encoded||encoded.Length>180000)return null;
            var bytes=Convert.FromBase64String(encoded);
            if(bytes.Length!=size)return null;
            var code=new UTF8Encoding(false,true).GetString(bytes);
            if(code.StartsWith('\uFEFF'))code=code[1..];
            // Reject binary/control text and format controls, not silently rewrite code.
            if(code.Any(c=>char.IsControl(c)&&c is not ('\r' or '\n' or '\t')||
                char.GetUnicodeCategory(c)==UnicodeCategory.Format))return null;
            code=code.Replace("\r\n","\n").Replace('\r','\n');
            var lines=code.Split('\n');
            var count=lines.Length-(code.EndsWith('\n')?1:0);
            if(target.Location.StartLine>count||target.Location.EndLine>count)return null;
            var start=ZevEngineeringPolicy.SourceStart(target.Location.StartLine);
            var length=(int)Math.Min(Math.Min(31L,(long)target.Location.EndLine+10-start+1),count-start+1);
            var result=new ZevEngineeringSourceExcerpt(target.HeadSha,path,start,lines.Skip(start-1).Take(length).ToArray());
            return ZevEngineeringPolicy.Valid(result,target)?result:null;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){return null;} // No raw source, credentials or response body in logs.
        finally{Interlocked.Decrement(ref inFlight);}
    }

    private static bool Size(JsonElement row,out int size)
    {
        size=0;
        return row.ValueKind==JsonValueKind.Object&&row.TryGetProperty("size",out var value)&&value.ValueKind==JsonValueKind.Number&&
            value.TryGetInt32(out size)&&size is >0 and <=131072;
    }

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
            // Read all count observations before the optional diagnostic budget.
            var remainingAnnotations=2;
            foreach(var pair in checksBySha.ToArray())
            {
                if(remainingAnnotations==0||timeout.IsCancellationRequested)break;
                var checks=pair.Value;
                if(checks?.FailureDetails is not {Count:>0} details)continue;
                var enriched=details.ToArray();
                for(var i=0;i<enriched.Length&&remainingAnnotations>0&&!timeout.IsCancellationRequested;i++)
                {
                    remainingAnnotations--;
                    IReadOnlyList<ZevEngineeringLocation>? locations=null;
                    try
                    {
                        using var diagnosticTimeout=CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                        diagnosticTimeout.CancelAfter(TimeSpan.FromSeconds(2));
                        locations=await ReadAnnotationsAsync(client,token,enriched[i].CheckId,diagnosticTimeout.Token);
                    }
                    catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
                    catch(Exception){/* Optional evidence unavailable; counts remain authoritative. */}
                    enriched[i]=enriched[i] with{Locations=locations};
                }
                checksBySha[pair.Key]=checks with{FailureDetails=enriched};
            }
            for(var i=0;i<pulls.Count;i++)pulls[i]=pulls[i] with{Checks=checksBySha[pulls[i].HeadSha]};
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
        var failures=new List<ZevEngineeringFailure>();
        foreach(var row in rows.EnumerateArray())
        {
            if(row.ValueKind!=JsonValueKind.Object||Field(row,"head_sha")!=sha||
                !row.TryGetProperty("id",out var id)||!id.TryGetInt64(out var number)||number<=0||!ids.Add(number))return null;
            var status=Field(row,"status");
            var conclusion=Field(row,"conclusion");
            if(status=="completed")
            {
                if(conclusion=="success")success++;
                else if(ZevEngineeringPolicy.FailureConclusion(conclusion))
                {
                    failure++;
                    if(failures.Count<5)
                    {
                        var name=Clean(Field(row,"name"));
                        failures.Add(new ZevEngineeringFailure(number.ToString(CultureInfo.InvariantCulture),
                            name is {Length:<=120}?name:null,conclusion!,null));
                    }
                }
                else other++;
            }
            else if(status is "queued" or "in_progress" or "waiting" or "pending" or "requested")
            {
                if(conclusion is not null)return null;
                pending++;
            }
            else other++;
        }
        var result=new ZevEngineeringChecks(total,rows.GetArrayLength(),success,failure,pending,other,failures);
        return ZevEngineeringPolicy.Valid(result)?result:null;
    }

    private static async Task<IReadOnlyList<ZevEngineeringLocation>?> ReadAnnotationsAsync(HttpClient client,string token,string id,CancellationToken ct)
    {
        if(!ZevEngineeringPolicy.CheckId(id))return null;
        using var page=await ReadAsync(client,token,"/check-runs/"+id+"/annotations?per_page=5&page=1",ct);
        if(page is null||page.RootElement.ValueKind!=JsonValueKind.Array||page.RootElement.GetArrayLength()>5)return null;
        var locations=new List<ZevEngineeringLocation>();
        foreach(var row in page.RootElement.EnumerateArray())
        {
            // Keep only safe relative repository locations, never annotation messages.
            if(row.ValueKind!=JsonValueKind.Object||Field(row,"path") is not { } path||
                Field(row,"annotation_level") is not { } level||
                !row.TryGetProperty("start_line",out var first)||first.ValueKind!=JsonValueKind.Number||!first.TryGetInt32(out var start)||
                !row.TryGetProperty("end_line",out var last)||last.ValueKind!=JsonValueKind.Number||!last.TryGetInt32(out var end))continue;
            var location=new ZevEngineeringLocation(path,start,end,level);
            if(ZevEngineeringPolicy.Valid(location)&&!locations.Contains(location))locations.Add(location);
        }
        return locations;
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
