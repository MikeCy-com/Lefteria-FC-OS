using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task SchoolCalendarBoundaryAsync()
    {
        const string path="/api/admin/hub/school-calendar";
        using var client=Client();
        using(var response=await client.GetAsync(path))await ExpectStatusAsync(response,401);
        var admin=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc_academy"]);
        var manager=await database.SeedAsync(role:"manager",organizations:["lefteria_fc_academy"]);
        var other=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc"]);
        var editor=await database.SeedAsync(role:"editor",organizations:["lefteria_fc_academy"]);
        var login=await LoginAsync(client,admin);
        var managerLogin=await LoginAsync(client,manager);
        var otherLogin=await LoginAsync(client,other);
        var editorLogin=await LoginAsync(client,editor);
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
        var evaluatedAt=initial.GetProperty("evaluated_at").GetDateTimeOffset();
        Require(initial.EnumerateObject().Count()==4&&
            evaluatedAt<=DateTimeOffset.UtcNow.AddSeconds(5)&&evaluatedAt>=DateTimeOffset.UtcNow.AddMinutes(-1)&&initial.GetProperty("organization_id").GetString()=="lefteria_fc_academy"
            &&initial.GetProperty("can_edit").GetBoolean(),"School calendar must be the exact Academy projection.");
        var rules=initial.GetProperty("rules").EnumerateArray().ToArray();
        Require(rules.Select(r=>r.GetProperty("scope").GetString()).SequenceEqual(new[]{"all","U6","U8","U10","U12","U14","U16","U18"})
            &&rules.All(r=>r.EnumerateObject().Count()==7&&r.GetProperty("revision").GetInt32()==0
                &&r.GetProperty("mode").GetString()=="normal"),"Fresh school calendar must preserve existing delivery.");
        var visible=await Read(managerLogin.Cookie,path,200);
        Require(!visible.GetProperty("can_edit").GetBoolean()&&visible.GetProperty("rules").EnumerateArray()
            .All(r=>r.GetProperty("reason").ValueKind==JsonValueKind.Null),"Territory managers must not receive private reasons or global write authority.");
        await Read(otherLogin.Cookie,path,403,"training_school_calendar_denied");
        await Read(editorLogin.Cookie,path,403,"training_school_calendar_denied");
        await Read(login.Cookie,path+"?organization_id=lefteria_fc",422,"training_school_calendar_invalid");
        var stale=new{scope="all",expected_revision=1,mode="paused",not_before_local=(string?)null,
            reason="Synthetic pause decision",request_id=Guid.NewGuid(),confirmed=true};
        // This valid-but-stale request must reach the real database writer
        // without changing the persistent fixture calendar or its audit.
        await Send(login.Cookie,stale,409,"training_school_calendar_conflict");
        await Send(managerLogin.Cookie,stale,403,"training_school_calendar_denied");
        await Send(otherLogin.Cookie,stale,403,"training_school_calendar_denied");
        await Send(login.Cookie,stale,403,"request_origin_denied",foreignOrigin:true);
        await Send(login.Cookie,new{scope="all",expected_revision=0,mode="paused",not_before_local=(string?)null,
            reason="Synthetic unconfirmed pause",request_id=Guid.NewGuid(),confirmed=false},422,"training_school_calendar_invalid");
        // Cyprus spring DST gap and fall repeated hour must not be silently guessed.
        foreach(var invalid in new[]{"2027-03-28T03:30","2027-10-31T03:30","2027-02-30T12:00"})
            await Send(login.Cookie,new{scope="U10",expected_revision=0,mode="not_before",not_before_local=invalid,
                reason="Synthetic ambiguous release time",request_id=Guid.NewGuid(),confirmed=true},422,"training_school_calendar_invalid");
        using(var request=Mutation(path,new StringContent(
            "{\"scope\":\"all\",\"expected_revision\":0,\"mode\":\"paused\",\"not_before_local\":null,\"reason\":\"Synthetic duplicate fields\",\"request_id\":\"11111111-2222-4333-8444-555555555555\",\"confirmed\":true,\"confirmed\":true}",
            Encoding.UTF8,"application/json")))
        {
            request.Headers.Add("Cookie",login.Cookie);
            using var response=await client.SendAsync(request);
            await ExpectJsonAsync(response,422,"training_school_calendar_invalid");
        }
        var unchanged=await Read(login.Cookie,path,200);
        Require(JsonElement.DeepEquals(initial.GetProperty("rules"),unchanged.GetProperty("rules"))&&
            unchanged.GetProperty("can_edit").GetBoolean()&&unchanged.GetProperty("evaluated_at").GetDateTimeOffset()>=evaluatedAt,
            "Rejected calendar changes altered the stored settings.");
        await database.RevokeOrganizationAsync(admin,"lefteria_fc_academy");
        await Read(login.Cookie,path,403,"training_school_calendar_denied");
    }
}
