using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed class GuardianLearningSummaryHttpChecks(HttpClient client,string parentBearer,string childId,
    string unrelatedChildId,string wrongRoleBearer)
{
    private const string Route="/api/mobile/hub/training-guardian-learning/summary";

    public async Task ProjectionAsync(string status,int? unit=null,bool lesson=false,bool assessment=false)
    {
        var projected=await SendAsync(JsonContent.Create(new{player_id=childId}),200,parentBearer);
        object expected=unit is int n
            ?new{status,unit_number=n,lesson_completed=lesson,assessment_completed=assessment}
            :new{status};
        Check.True(JsonElement.DeepEquals(projected,JsonSerializer.SerializeToElement(expected)),
            "Guardian summary did not return the exact status-only or four-field progress projection.");
    }

    public async Task DeniedAsync(int status)
        =>_ = await SendAsync(JsonContent.Create(new{player_id=childId}),status,parentBearer);

    public async Task VerifyReadBoundaryAsync()
    {
        Check.True(childId!=unrelatedChildId,"Summary fixture requires a distinct unrelated child.");
        await SendAsync(JsonContent.Create(new{player_id=unrelatedChildId}),403,parentBearer);
        await SendAsync(JsonContent.Create(new{player_id=childId}),403,wrongRoleBearer);
        await SendAsync(JsonContent.Create(new{player_id=childId,operation="complete"}),422,parentBearer);
        await SendAsync(JsonContent.Create(new{player_id=childId}),422,parentBearer,"?include=grades");
        await SendAsync(JsonContent.Create(new{player_id=42}),422,parentBearer);
        await SendAsync(new StringContent("{\"player_id\":\"first\",\"player_id\":\"second\"}",Encoding.UTF8,"application/json"),422,parentBearer);
    }

    private async Task<JsonElement> SendAsync(HttpContent content,int status,string bearer,string query="")
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,Route+query){Content=content};
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
        using var response=await client.SendAsync(request);
        Check.Equal(status,(int)response.StatusCode,"Guardian learning summary returned an unexpected HTTP status.");
        Check.True(response.Headers.CacheControl is {NoStore:true,Private:true}&&response.Headers.Pragma.Any(v=>v.Name=="no-cache"),
            "Guardian learning summary must not be cached.");
        using var document=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
        var body=document.RootElement;
        if(status!=200)
            Check.True(body.ValueKind==JsonValueKind.Object&&body.EnumerateObject().Select(p=>p.Name).ToHashSet().SetEquals(new[]{"detail","code"}),
                "Failed Guardian learning summary must return only the standard error envelope.");
        return body.Clone();
    }
}
