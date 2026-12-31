using System.Net.Http.Headers;
using System.Text.Json;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

public sealed class ZevBrainSettings
{
    internal string? ApiKey { get; }
    internal string? EconomyModel { get; }
    internal string? AdvancedModel { get; }
    public bool EconomyAvailable=>ApiKey is not null&&EconomyModel is not null;
    public bool AdvancedAvailable=>ApiKey is not null&&AdvancedModel is not null;

    public ZevBrainSettings(IConfiguration configuration)
    {
        if(!string.Equals(configuration["Zev:Brain:Enabled"],"true",StringComparison.OrdinalIgnoreCase))return;
        var key=configuration["Zev:Brain:ApiKey"];
        if(key is not {Length:>=20 and <=256}||key.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c is not ('-' or '_')))return;
        ApiKey=key;
        EconomyModel=Model(configuration["Zev:Brain:EconomyModel"]);
        AdvancedModel=Model(configuration["Zev:Brain:AdvancedModel"]);
    }

    private static string? Model(string? value)=>value is {Length:>=1 and <=80}&&
        value.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.')?value:null;
}

public interface IZevBrainModel
{
    Task<string?> SelectApproachAsync(string goal,string priority,string tier,CancellationToken ct);
}

/// <summary>Optional provider adapter, no tools, raw user input, private memory,
/// record IDs, cookies or production data. SQL reserves each request beforehand.</summary>
public sealed class ZevBrainModel(ZevBrainSettings settings,IHttpClientFactory clients):IZevBrainModel
{
    private static readonly Uri Responses=new("https://api.openai.com/v1/responses");
    private static readonly JsonDocumentOptions StrictJson=new(){AllowDuplicateProperties=false,MaxDepth=16};
    private int inFlight;

    public async Task<string?> SelectApproachAsync(string goal,string priority,string tier,CancellationToken ct)
    {
        var scope=ZevBrainPolicy.GoalScope(goal);
        if(scope is not ("playerx" or "footvers" or "engineering" or "football") ||
           priority is not ("fast" or "balanced" or "quality") ||
           (tier=="advanced"&&(priority!="quality"||scope is not ("engineering" or "football"))))return null;
        var model=tier=="economy"?settings.EconomyModel:tier=="advanced"?settings.AdvancedModel:null;
        if(settings.ApiKey is not { } key||model is null)return null;
        if(Interlocked.Increment(ref inFlight)>2){Interlocked.Decrement(ref inFlight);return null;}
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            using var client=clients.CreateClient("zev-brain");
            using var request=new HttpRequestMessage(HttpMethod.Post,Responses);
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
            request.Content=JsonContent.Create(new{
                model,store=false,max_output_tokens=128,tools=Array.Empty<object>(),tool_choice="none",
                instructions="Choose an approach for a football-platform work plan. Focused uses the required workflow; thorough adds source and context review. Prefer focused for fast and thorough for quality or uncertain engineering/research. Never execute, approve, or propose arbitrary actions. Return only the allowed approach.",
                input=goal+" "+priority,
                text=new{format=new{type="json_schema",name="zev_approach",strict=true,schema=new{
                    type="object",properties=new{approach=new{type="string",@enum=new[]{"focused","thorough"}}},
                    required=new[]{"approach"},additionalProperties=false}}}
            });
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            if(!response.IsSuccessStatusCode)return null;
            await response.Content.LoadIntoBufferAsync(32*1024,timeout.Token);
            return Parse(await response.Content.ReadAsByteArrayAsync(timeout.Token));
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){return null;} // No provider body or secret in diagnostic output.
        finally{Interlocked.Decrement(ref inFlight);}
    }

    private static string? Parse(byte[] body)
    {
        using var document=JsonDocument.Parse(body,StrictJson);
        var root=document.RootElement;
        if(root.GetProperty("status").GetString()!="completed")return null;
        string? text=null;
        foreach(var item in root.GetProperty("output").EnumerateArray())
        {
            if(item.GetProperty("type").GetString()=="reasoning")continue;
            if(item.GetProperty("type").GetString()!="message"||text!=null||item.GetProperty("role").GetString()!="assistant")return null;
            var content=item.GetProperty("content");
            if(content.GetArrayLength()!=1||content[0].GetProperty("type").GetString()!="output_text")return null;
            text=content[0].GetProperty("text").GetString();
        }
        if(text is not {Length:>0 and <=128})return null;
        using var result=JsonDocument.Parse(text,StrictJson);
        var value=result.RootElement;
        if(value.EnumerateObject().Count()!=1||value.GetProperty("approach").GetString() is not { } approach||
            !ZevBrainPolicy.Approach(approach))return null;
        return approach;
    }
}
