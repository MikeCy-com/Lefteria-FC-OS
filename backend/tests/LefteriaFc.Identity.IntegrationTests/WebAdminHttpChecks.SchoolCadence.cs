using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task SchoolCadenceBoundaryAsync()
    {
        const string path="/api/admin/hub/school-cadence";
        using var client=Client();
        using(var response=await client.GetAsync(path))await ExpectStatusAsync(response,401);
        var admin=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc_academy"]);
        var manager=await database.SeedAsync(role:"manager",organizations:["lefteria_fc_academy"]);
        var other=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc"]);
        var login=await LoginAsync(client,admin);
        var managerLogin=await LoginAsync(client,manager);
        var otherLogin=await LoginAsync(client,other);
        async Task<JsonElement> Read(string cookie,string target,int status,string? code=null)
        {
            using var response=await GetAsync(client,target,cookie);
            return await ExpectJsonAsync(response,status,code);
        }
        async Task Send(string cookie,object payload,int status,string code,bool foreignOrigin=false)
        {
            using var request=Mutation(path,JsonContent.Create(payload));
            request.Headers.Add("Cookie",cookie);
            if(foreignOrigin){request.Headers.Remove("Origin");request.Headers.Add("Origin","https://foreign-fixture.invalid");}
            using var response=await client.SendAsync(request);
            await ExpectJsonAsync(response,status,code);
        }
        var initial=await Read(login.Cookie,path,200);
        Require(initial.EnumerateObject().Count()==3&&initial.GetProperty("organization_id").GetString()=="lefteria_fc_academy"
            &&initial.GetProperty("can_edit").GetBoolean(),"Cadence must be the exact Academy projection.");
        var rules=initial.GetProperty("rules").EnumerateArray().ToArray();
        Require(rules.Select(r=>r.GetProperty("scope").GetString()).SequenceEqual(new[]{"all","U6","U8","U10","U12","U14","U16","U18"})
            &&rules.All(r=>r.EnumerateObject().Count()==5&&r.GetProperty("revision").GetInt32()==0
                &&r.GetProperty("next_days").GetInt32()==7),"Fresh cadence must preserve existing seven-day behavior.");
        var visible=await Read(managerLogin.Cookie,path,200);
        Require(!visible.GetProperty("can_edit").GetBoolean()&&visible.GetProperty("rules").EnumerateArray()
            .All(r=>r.GetProperty("reason").ValueKind==JsonValueKind.Null),"Territory managers must not gain global write authority.");
        await Read(otherLogin.Cookie,path,403,"training_school_cadence_denied");
        await Read(login.Cookie,path+"?organization_id=lefteria_fc",422,"training_school_cadence_invalid");
        var stale=new{scope="all",expected_revision=1,next_days=14,reason="Synthetic cadence decision",request_id=Guid.NewGuid(),confirmed=true};
        await Send(login.Cookie,stale,409,"training_school_cadence_conflict");
        await Send(managerLogin.Cookie,stale,403,"training_school_cadence_denied");
        await Send(otherLogin.Cookie,stale,403,"training_school_cadence_denied");
        await Send(login.Cookie,stale,403,"request_origin_denied",foreignOrigin:true);
        foreach(var days in new[]{6,29})
            await Send(login.Cookie,new{scope="U10",expected_revision=0,next_days=days,
                reason="Synthetic invalid cadence",request_id=Guid.NewGuid(),confirmed=true},422,"training_school_cadence_invalid");
        await Send(login.Cookie,new{scope="all",expected_revision=0,next_days=14,
            reason="Synthetic unconfirmed change",request_id=Guid.NewGuid(),confirmed=false},422,"training_school_cadence_invalid");
        using(var request=Mutation(path,new StringContent(
            "{\"scope\":\"all\",\"expected_revision\":0,\"next_days\":14,\"reason\":\"Synthetic duplicate fields\",\"request_id\":\"11111111-2222-4333-8444-555555555555\",\"confirmed\":true,\"confirmed\":true}",
            Encoding.UTF8,"application/json")))
        {
            request.Headers.Add("Cookie",login.Cookie);
            using var response=await client.SendAsync(request);
            await ExpectJsonAsync(response,422,"training_school_cadence_invalid");
        }
        Require(JsonElement.DeepEquals(initial,await Read(login.Cookie,path,200)),"Rejected requests changed cadence settings.");
        await database.RevokeOrganizationAsync(admin,"lefteria_fc_academy");
        await Read(login.Cookie,path,403,"training_school_cadence_denied");
    }
}
