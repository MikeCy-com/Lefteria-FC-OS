using System.Net.Http.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task WebsiteContactAsync()
    {
        const string club="lefteria_fc",academy="lefteria_fc_academy";
        const string intake="/api/public/contact";
        string Inbox(string owner)=>"/api/admin/website/contact-inbox?organization_id="+owner;
        var marker="Synthetic enquiry "+Guid.NewGuid().ToString("N");
        object Body(string owner,bool privacy=true)=>new{organization_id=owner,sender_name="Synthetic Visitor",
            sender_email="visitor@example.invalid",subject="general",message=marker,privacy_acknowledged=privacy};
        using var visitor=Client();
        async Task Submit(object body,int status,string code,string origin=WebAdminApplicationFactory.Origin)
        {
            using var request=new HttpRequestMessage(HttpMethod.Post,intake){Content=JsonContent.Create(body)};
            request.Headers.Add("Origin",origin);
            using var response=await visitor.SendAsync(request);
            await ExpectJsonAsync(response,status,code);
            Require(response.Headers.CacheControl?.NoStore==true,"Intake response cached.");
            Require(!(await response.Content.ReadAsStringAsync()).Contains(marker),"Intake echoed private content.");
        }
        await Submit(Body(club),403,"origin_denied","https://foreign.invalid");
        await Submit(Body(club,false),422,"invalid_contact");
        await Submit(Body("unknown"),422,"invalid_contact");
        for(var i=0;i<5;i++)await Submit(Body(academy),202,"received");
        await Submit(Body(club),429,"rate_limited");
        var both=await database.SeedAsync(role:"super_admin",organizations:[club,academy]);
        var firstOnly=await database.SeedAsync(role:"super_admin",organizations:[club]);
        var marketer=await database.SeedAsync(role:"marketing",organizations:[academy]);
        using var a=Client();using var b=Client();using var c=Client();
        var login=await LoginAsync(a,both);var foreign=await LoginAsync(b,firstOnly);var marketing=await LoginAsync(c,marketer);
        using(var response=await GetAsync(b,Inbox(academy),foreign.Cookie))await ExpectJsonAsync(response,403,"not_authorized");
        using(var response=await GetAsync(c,Inbox(academy),marketing.Cookie))await ExpectJsonAsync(response,403,"not_authorized");
        Guid id;
        using(var response=await GetAsync(a,Inbox(academy),login.Cookie))
        {
            var json=await ExpectJsonAsync(response,200);
            var rows=json.GetProperty("items").EnumerateArray().Where(x=>x.GetProperty("message").GetString()==marker).ToArray();
            Require(rows.Length==5&&rows.All(x=>x.GetProperty("organization_id").GetString()==academy),"Private contact receipt was not stored exactly.");
            id=rows[0].GetProperty("id").GetGuid();
        }
        using(var response=await GetAsync(a,Inbox(club),login.Cookie))
        {
            var json=await ExpectJsonAsync(response,200);
            Require(json.GetProperty("items").EnumerateArray().All(x=>x.GetProperty("message").GetString()!=marker),"Contact leaked across organizations.");
        }
        async Task Archive(string owner,int status,string? code=null)
        {
            using var request=Mutation(Inbox(owner),JsonContent.Create(new{id,expected_archived=false,archived=true}));
            request.Headers.Add("Cookie",login.Cookie);
            using var response=await a.SendAsync(request);
            await ExpectJsonAsync(response,status,code);
        }
        await Archive(club,409,"contact_conflict");
        await Archive(academy,200);
        await Archive(academy,409,"contact_conflict");
        await database.RevokeOrganizationAsync(both,academy);
        using(var response=await GetAsync(a,Inbox(academy),login.Cookie))await ExpectJsonAsync(response,403,"not_authorized");
    }
}
