using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class GuardianSportingConsentHttpChecks
{
    private const string Route="/api/mobile/family/sporting-publication/consent";
    private const string Flag="AcademySporting:GuardianConsentEnabled";

    public static async Task CheckAsync(HttpClient client,string parentBearer,string childId,string unrelatedChildId,
        string wrongRoleBearer,IConfiguration configuration,Func<bool,Task> setIntake)
    {
        Check.True(childId!=unrelatedChildId,"Sporting fixture must use distinct children.");
        var read=new{player_id=childId,operation="read"};
        object Decision(string operation,int revision)=>new{player_id=childId,operation,revision,policy_version=1,request_id=Guid.NewGuid()};
        Task<JsonElement> Send(object payload,int status=200,string? bearer=null)=>
            PostAsync(client,bearer??parentBearer,JsonContent.Create(payload),status);
        void Exact(JsonElement body,string status,int revision,bool canGrant)=>
            Check.True(JsonElement.DeepEquals(body,JsonSerializer.SerializeToElement(new
                {player_id=childId,status,revision,policy_version=1,can_grant=canGrant})),
                "Sporting consent must return only the exact current child decision.");
        var previous=configuration[Flag];
        var opened=false;
        try
        {
            configuration[Flag]="false";
            Exact(await Send(read),"not_granted",0,false);
            await Send(Decision("grant",0),503);
            configuration[Flag]="true";
            Exact(await Send(read),"not_granted",0,false);
            await Send(Decision("grant",0),503);
            await setIntake(true);opened=true;
            Exact(await Send(read),"not_granted",0,true);
            await Send(read,403,wrongRoleBearer);
            await Send(new{player_id=unrelatedChildId,operation="read"},403);
            await Send(new{player_id=unrelatedChildId,operation="grant",revision=0,policy_version=1,request_id=Guid.NewGuid()},403);
            await Send(new{player_id=childId,operation="grant",revision=0,policy_version=2,request_id=Guid.NewGuid()},422);
            await Send(new{player_id=childId,operation="read",guardian_id="untrusted"},422);
            await PostAsync(client,parentBearer,new StringContent(
                "{\"player_id\":"+JsonSerializer.Serialize(childId)+",\"operation\":\"read\",\"operation\":\"read\"}",
                Encoding.UTF8,"application/json"),422);

            var grant=Decision("grant",0);
            Exact(await Send(grant),"granted",1,true);
            Exact(await Send(grant),"granted",1,true);
            configuration[Flag]="false";
            Exact(await Send(read),"granted",1,false);
            await setIntake(false);opened=false;
            Exact(await Send(read),"granted",1,false);
            var withdraw=Decision("withdraw",1);
            Exact(await Send(withdraw),"not_granted",2,false);
            Exact(await Send(withdraw),"not_granted",2,false);
            await Send(grant,503);
            configuration[Flag]="true";
            await setIntake(true);opened=true;
            Exact(await Send(grant),"not_granted",2,true);
            await Send(Decision("grant",0),422);
            Exact(await Send(read),"not_granted",2,true);
        }
        finally
        {
            try { if(opened)await setIntake(false); }
            finally { configuration[Flag]=previous; }
        }
    }

    public static async Task AssertRevokedAsync(HttpClient client,string bearer,string child)=>
        _=await PostAsync(client,bearer,JsonContent.Create(new{player_id=child,operation="read"}),403);

    private static async Task<JsonElement> PostAsync(HttpClient client,string bearer,HttpContent content,int status)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,Route){Content=content};
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
        using var response=await client.SendAsync(request);
        Check.Equal(status,(int)response.StatusCode,"Sporting consent returned unexpected HTTP status.");
        Check.True(response.Headers.CacheControl is {NoStore:true,Private:true}
            &&response.Headers.Pragma.Any(v=>v.Name=="no-cache"),"Sporting consent response must never be cached.");
        using var doc=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
        var body=doc.RootElement;
        if(status!=200)
            Check.True(body.ValueKind==JsonValueKind.Object&&body.EnumerateObject().All(p=>p.Name is not
                ("player_id" or "guardian_id" or "revision" or "policy_version" or "can_grant" or "status")),
                "Sporting consent failure leaked private authority.");
        return body.Clone();
    }
}
