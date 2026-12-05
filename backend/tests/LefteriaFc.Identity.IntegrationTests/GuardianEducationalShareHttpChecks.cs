using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class GuardianEducationalShareHttpChecks
{
    private const string Route="/api/mobile/hub/training-achievements/guardian/";

    public static async Task CheckAsync(HttpClient client,string parentBearer,string childId,string unrelatedChildId,
        string wrongRoleBearer,Func<Task> revokeProof)
    {
        Check.True(childId!=unrelatedChildId,"Guardian journey requires a distinct unrelated child.");
        var read=new{player_id=childId,operation="read"};
        var list=new{player_id=childId};
        object Export(string format,string code="first_lesson")=>new{player_id=childId,code,format};
        object Decision(string operation,int revision)=>new{player_id=childId,operation,revision,request_id=Guid.NewGuid()};
        Task<JsonElement> Send(string mode,object payload,int status=200,string? bearer=null)
            =>PostAsync(client,bearer??parentBearer,mode,payload,status);

        void Consent(JsonElement body,string status,int revision)
            =>Exact(body,new{status,policy_version=1,revision},"consent");
        async Task DeniedProjection()
        {
            await Send("earned",list,403);
            await Send("share",Export("story"),403);
            await Send("share",Export("square"),403);
        }
        async Task EarnedAndShare()
        {
            Exact(await Send("earned",list),new{status="available",catalog_version=1,earned=new[]{"first_lesson"}},"earned");
            foreach(var format in new[]{"story","square"})
                Exact(await Send("share",Export(format)),new{status="authorized",catalog_version=1,code="first_lesson",format},"export");
        }

        Consent(await Send("consent",read),"not_granted",0);
        await DeniedProjection();
        var grant=Decision("grant",0);
        Consent(await Send("consent",grant),"granted",1);
        Consent(await Send("consent",grant),"granted",1);
        Consent(await Send("consent",read),"granted",1);
        await EarnedAndShare();

        await Send("consent",new{player_id=unrelatedChildId,operation="read"},403);
        await Send("consent",new{player_id=unrelatedChildId,operation="grant",revision=0,request_id=Guid.NewGuid()},403);
        await Send("earned",new{player_id=unrelatedChildId},403);
        await Send("share",new{player_id=unrelatedChildId,code="first_lesson",format="story"},403);
        await Send("consent",read,403,wrongRoleBearer);
        await Send("earned",list,403,wrongRoleBearer);
        await Send("share",Export("story"),403,wrongRoleBearer);
        await Send("share",Export("story","first_assessment"),403);
        await Send("share",Export("portrait"),422);
        await Send("share",Export("story","not_in_catalog"),422);
        await Send("consent",new{player_id=childId,operation="read",guardian_id="untrusted"},422);
        await Send("earned",new{player_id=childId,include_locked=true},422);
        await Send("share",new{player_id=childId,code="first_lesson",format="story",display_name="must-not-echo"},422);
        await EarnedAndShare();

        var withdraw=Decision("withdraw",1);
        Consent(await Send("consent",withdraw),"not_granted",2);
        // Same old grant replay returns current withdrawal; a different request at the old revision is invalid.
        Consent(await Send("consent",grant),"not_granted",2);
        await Send("consent",Decision("grant",0),422);
        Consent(await Send("consent",withdraw),"not_granted",2);
        Consent(await Send("consent",read),"not_granted",2);
        await DeniedProjection();

        // Independent of the explicit withdrawal above, losing real guardian proof also denies existing consent.
        Consent(await Send("consent",Decision("grant",2)),"granted",3);
        await EarnedAndShare();
        await revokeProof();
        await Send("consent",read,403);
        await Send("consent",Decision("withdraw",3),403);
        await DeniedProjection();
    }

    private static async Task<JsonElement> PostAsync(HttpClient client,string bearer,string mode,object payload,int status)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,Route+mode){Content=JsonContent.Create(payload)};
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
        using var response=await client.SendAsync(request);
        Check.Equal(status,(int)response.StatusCode,$"Guardian {mode}: unexpected HTTP status.");
        Check.True(response.Headers.CacheControl is {NoStore:true,Private:true},"Guardian response must be private and non-cacheable.");
        Check.True(response.Headers.Pragma.Any(v=>v.Name=="no-cache"),"Guardian response must include Pragma: no-cache.");
        using var document=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
        var body=document.RootElement;
        if(status!=200)
        {
            // Verify error responses do not leak the consent, badge, or export projection.
            Check.True(body.ValueKind==JsonValueKind.Object&&
                body.EnumerateObject().All(p=>p.Name is not ("earned" or "catalog_version" or "policy_version" or "revision" or "format" or "player_id"))&&
                (!body.TryGetProperty("status",out var field)||field.ValueKind!=JsonValueKind.String),
                $"Guardian {mode}: private projection leaked on HTTP {status}.");
        }
        return body.Clone();
    }

    private static void Exact(JsonElement body,object expected,string operation)
        =>Check.True(JsonElement.DeepEquals(body,JsonSerializer.SerializeToElement(expected)),
            $"Guardian {operation}: expected only the exact allowed projection.");
}
