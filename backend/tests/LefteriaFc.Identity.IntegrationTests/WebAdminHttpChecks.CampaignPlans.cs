using System.Net.Http.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task CampaignPlansAsync()
    {
        const string academy="/api/admin/marketing/campaign-plans?organization_id=lefteria_fc_academy";
        const string fc="/api/admin/marketing/campaign-plans?organization_id=lefteria_fc";
        var marketing=await database.SeedAsync(role:"marketing",organizations:["lefteria_fc_academy"]);
        var editor=await database.SeedAsync(role:"editor",organizations:["lefteria_fc_academy"]);
        var coach=await database.SeedAsync(role:"coach",organizations:["lefteria_fc_academy"]);
        var fcAdmin=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc"]);
        using var client=Client();
        var login=await LoginAsync(client,marketing);
        using var editorClient=Client();
        var editorLogin=await LoginAsync(editorClient,editor);
        using var coachClient=Client();
        var coachLogin=await LoginAsync(coachClient,coach);
        using var fcClient=Client();
        var fcLogin=await LoginAsync(fcClient,fcAdmin);
        var id=Guid.NewGuid();
        object Payload(int revision=0,bool archived=false,string title="CI Campaign",string[]? channels=null)=>new
        {
            id,expected_revision=revision,title,objective="Test planning only",campaign_type="recruitment",
            start_date="2026-12-01",end_date="2026-12-31",budget_cents=12550,target_audience="Families",
            channels=channels??new[]{"website","social"},notes="Disposable fixture",archived
        };
        async Task<HttpResponseMessage> Save(HttpClient caller,string? cookie,string path,object body)
        {
            using var request=Mutation(path,JsonContent.Create(body));
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            return await caller.SendAsync(request);
        }
        using(var anonymous=Client())
        using(var denied=await anonymous.GetAsync(academy))
            await ExpectJsonAsync(denied,401,"not_authenticated");
        using(var denied=await GetAsync(coachClient,academy,coachLogin.Cookie))
            await ExpectJsonAsync(denied,403,"not_authorized");
        using(var denied=await GetAsync(fcClient,academy,fcLogin.Cookie))
            await ExpectJsonAsync(denied,403,"not_authorized");
        using(var denied=await Save(editorClient,editorLogin.Cookie,academy,Payload()))
            await ExpectJsonAsync(denied,403,"not_authorized");
        using(var invalid=await Save(client,login.Cookie,academy,Payload(channels:["website","website"])))
            await ExpectJsonAsync(invalid,422,"campaign_invalid");
        using(var created=await Save(client,login.Cookie,academy,Payload()))
        {
            var json=await ExpectJsonAsync(created,200);
            Require(json.GetProperty("id").GetGuid()==id&&json.GetProperty("revision").GetInt32()==1&&
                json.GetProperty("budget_cents").GetInt64()==12550&&json.GetProperty("organization_id").GetString()=="lefteria_fc_academy",
                "Campaign creation was not persisted.");
        }
        using(var visible=await GetAsync(editorClient,academy+"&limit=50",editorLogin.Cookie))
        {
            var json=await ExpectJsonAsync(visible,200);
            Require(json.GetProperty("items").EnumerateArray().Any(row=>row.GetProperty("id").GetGuid()==id),
                "Read-only editor could not read scoped plans.");
        }
        using(var hidden=await GetAsync(fcClient,fc,fcLogin.Cookie))
        {
            var json=await ExpectJsonAsync(hidden,200);
            Require(json.GetProperty("items").EnumerateArray().All(row=>row.GetProperty("id").GetGuid()!=id),
                "Campaign leaked across organizations.");
        }
        using(var denied=await Save(fcClient,fcLogin.Cookie,fc,Payload(1)))
            await ExpectJsonAsync(denied,409,"campaign_conflict");
        using(var updated=await Save(client,login.Cookie,academy,Payload(1,title:"CI Campaign revised")))
        {
            var json=await ExpectJsonAsync(updated,200);
            Require(json.GetProperty("revision").GetInt32()==2&&json.GetProperty("title").GetString()=="CI Campaign revised",
                "Campaign edit was not persisted.");
        }
        using(var stale=await Save(client,login.Cookie,academy,Payload(1)))
            await ExpectJsonAsync(stale,409,"campaign_conflict");
        using(var archived=await Save(client,login.Cookie,academy,Payload(2,archived:true,title:"CI Campaign revised")))
        {
            var json=await ExpectJsonAsync(archived,200);
            Require(json.GetProperty("revision").GetInt32()==3&&json.GetProperty("archived").GetBoolean(),
                "Campaign archive was not persisted.");
        }
    }
}
