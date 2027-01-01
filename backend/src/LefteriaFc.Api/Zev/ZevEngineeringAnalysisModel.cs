using System.Net.Http.Headers;
using System.Text.Json;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

/// <summary>Optional economy-model prioritization of public diagnostic identifiers.
/// No source, raw messages, job names, paths, repository identifiers or execution tools.</summary>
public sealed class ZevEngineeringAnalysisModel(ZevBrainSettings brain,IConfiguration configuration,IHttpClientFactory clients)
{
    private static readonly Uri Responses=new("https://api.openai.com/v1/responses");
    private static readonly JsonDocumentOptions StrictJson=new(){AllowDuplicateProperties=false,MaxDepth=16};
    private readonly object gate=new();
    private DateOnly day;
    private readonly Dictionary<string,string?> results=new(StringComparer.Ordinal);
    private int inFlight;

    public bool Available=>brain.EconomyAvailable&&string.Equals(configuration["Zev:Engineering:AiReviewEnabled"],"true",StringComparison.OrdinalIgnoreCase);

    public async Task<string?> PrioritizeAsync(IReadOnlyList<string>? codes,string conclusion,int failedStepCount,CancellationToken ct)
    {
        var candidates=ZevEngineeringPolicy.AnalysisCandidates(codes);
        if(!Available||brain.ApiKey is not { } key||brain.EconomyModel is not { } model||
            candidates.Count<2||!ZevEngineeringPolicy.FailureConclusion(conclusion)||failedStepCount is <0 or >10)return null;
        var signature=string.Join(",",candidates)+"|"+conclusion+"|"+failedStepCount;
        lock(gate)
        {
            var today=DateOnly.FromDateTime(DateTime.UtcNow);
            if(today!=day){day=today;results.Clear();}
            // Reserve before dispatch, including failed attempts. Never repeat the
            // same bounded evidence within this process/day.
            if(results.TryGetValue(signature,out var existing))return existing;
            if(results.Count>=6||inFlight!=0)return null;
            results.Add(signature,null);
            inFlight=1;
        }
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(7));
            using var client=clients.CreateClient("zev-brain");
            using var request=new HttpRequestMessage(HttpMethod.Post,Responses);
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
            var choices=candidates.Append("none").ToArray();
            request.Content=JsonContent.Create(new{
                model,store=false,max_output_tokens=128,tools=Array.Empty<object>(),tool_choice="none",
                instructions="For a failed software CI job, choose one observed compiler/build diagnostic code to investigate first. Prefer a likely upstream build or dependency issue over a downstream symptom when supported. Codes alone cannot prove root cause. Choose none if evidence is insufficient, including when unrelated languages make prioritization uncertain. Return only an allowed code or none. Never execute, approve, or propose arbitrary actions.",
                input=JsonSerializer.Serialize(new{codes=candidates,conclusion,failed_step_count=failedStepCount}),
                text=new{format=new{type="json_schema",name="zev_diagnostic_priority",strict=true,schema=new{
                    type="object",properties=new{priority_code=new{type="string",@enum=choices}},
                    required=new[]{"priority_code"},additionalProperties=false}}}
            });
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            if(!response.IsSuccessStatusCode)return null;
            await response.Content.LoadIntoBufferAsync(32*1024,timeout.Token);
            var choice=Parse(await response.Content.ReadAsByteArrayAsync(timeout.Token),choices);
            lock(gate)
            {
                if(results.ContainsKey(signature))results[signature]=choice;
            }
            return choice;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){return null;} // No upstream output or credentials in logs.
        finally{lock(gate){inFlight=0;}}
    }

    private static string? Parse(byte[] body,IReadOnlyList<string> choices)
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
        if(value.EnumerateObject().Count()!=1||value.GetProperty("priority_code").GetString() is not { } choice||
            !choices.Contains(choice,StringComparer.Ordinal))return null;
        return choice;
    }
}
