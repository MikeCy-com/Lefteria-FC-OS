using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

public sealed class ZevResearchSettings(IConfiguration configuration)
{
    public bool Enabled { get; }=string.Equals(configuration["Zev:Research:Enabled"],"true",StringComparison.OrdinalIgnoreCase);
    public bool Relay { get; }=string.Equals(configuration["Zev:Research:Relay"],"true",StringComparison.OrdinalIgnoreCase);
}

public interface IZevResearchProvider
{
    Task<ZevResearchResult?> SearchAsync(string topic,CancellationToken ct);
}

/// <summary>Europe PMC bibliographic metadata only. No full text retrieval,
/// arbitrary URL, tool use or interpretation of scientific findings.</summary>
public sealed class ZevResearchProvider(ZevResearchSettings settings,IHttpClientFactory clients):IZevResearchProvider
{
    private const string Endpoint="https://www.ebi.ac.uk/europepmc/webservices/rest/search";
    private static readonly JsonDocumentOptions StrictJson=new(){AllowDuplicateProperties=false,MaxDepth=20};
    private int inFlight;

    public async Task<ZevResearchResult?> SearchAsync(string topic,CancellationToken ct)
    {
        var query=ZevResearchPolicy.Query(topic);
        if(!settings.Enabled||query is null)return null;
        if(Interlocked.Increment(ref inFlight)>2){Interlocked.Decrement(ref inFlight);return null;}
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var client=clients.CreateClient("zev-research");
            using var request=new HttpRequestMessage(HttpMethod.Get,Endpoint+"?query="+Uri.EscapeDataString(query)+
                "&format=json&resultType=lite&pageSize=8");
            request.Headers.Accept.ParseAdd("application/json");
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            if(!response.IsSuccessStatusCode)return null;
            await response.Content.LoadIntoBufferAsync(128*1024,timeout.Token);
            return Parse(await response.Content.ReadAsByteArrayAsync(timeout.Token));
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){return null;} // No upstream content or private request details in diagnostics.
        finally{Interlocked.Decrement(ref inFlight);}
    }

    private static string? Field(JsonElement row,string key)=>row.TryGetProperty(key,out var value)&&value.ValueKind==JsonValueKind.String
        ?value.GetString():null;
    private static string? Clean(string? value,int max)
    {
        if(string.IsNullOrWhiteSpace(value))return null;
        var clean=Regex.Replace(value,@"\s+"," ").Trim();
        return clean.Length<=max&&!clean.Any(c=>char.IsControl(c)||char.IsSurrogate(c))?clean:null;
    }

    private static ZevResearchResult? Parse(byte[] body)
    {
        using var document=JsonDocument.Parse(body,StrictJson);
        var root=document.RootElement;
        if(!root.GetProperty("hitCount").TryGetInt32(out var hits)||hits<0)return null;
        var rows=root.GetProperty("resultList").GetProperty("result");
        if(rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength()>8||rows.GetArrayLength()>hits)return null;
        var articles=new List<ZevResearchArticle>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var row in rows.EnumerateArray())
        {
            if(row.ValueKind!=JsonValueKind.Object||Field(row,"source")!="MED"||Field(row,"id") is not { } pmid||
                !ZevResearchPolicy.Pmid(pmid)||!seen.Add(pmid)||Clean(Field(row,"title"),300) is not { } title)continue;
            var alternate=Field(row,"pmid");
            if(alternate is not null&&alternate!=pmid)continue;
            var journal=Clean(Field(row,"journalTitle"),150);
            var yearText=Field(row,"pubYear");
            int? year=int.TryParse(yearText,NumberStyles.None,CultureInfo.InvariantCulture,out var parsed)&&parsed is >=1900 and <=2100
                ?parsed:null;
            var item=new ZevResearchArticle(pmid,title,journal,year);
            if(ZevResearchPolicy.Valid(item))articles.Add(item);
            if(articles.Count==5)break;
        }
        var result=new ZevResearchResult(hits,articles);
        return ZevResearchPolicy.Valid(result)?result:null;
    }
}
