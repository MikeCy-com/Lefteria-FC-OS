using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task TrainingAdultEditorialReviewAsync()
    {
        const string endpoint="/api/admin/hub/training-adult-editorial";
        const string title="Δοκιμή ιδιωτικού κειμένου";
        const string sample="Φανταστικό στιγμιότυπο για δοκιμή.";
        const string accessible="Γραπτή εκδοχή συνθετικού στιγμιότυπου.";
        const string inspect="""{"operation":"inspect"}""";
        using var enabledHost=factory.WithWebHostBuilder(builder=>
            builder.ConfigureAppConfiguration((_,config)=>config.AddInMemoryCollection(
                new Dictionary<string,string?>{["TrainingHub:AcademyAdultEditorialAdminEnabled"]="true"})));
        var number=++clientSequence;
        Require(number<=250,"The web-admin fixture client range is exhausted.");
        database.TrackClient(number);
        using var enabled=enabledHost.CreateClient(new()
        {
            BaseAddress=new Uri(WebAdminApplicationFactory.Origin),AllowAutoRedirect=false,HandleCookies=false
        });
        enabled.Timeout=TimeSpan.FromSeconds(20);
        enabled.DefaultRequestHeaders.Add("X-WebAdmin-Test-Client",number.ToString(System.Globalization.CultureInfo.InvariantCulture));

        using var off=Client();
        var super=await database.SeedAsync("super_admin",organizations:["lefteria_fc_academy"]);
        var manager=await database.SeedAsync("manager",organizations:["lefteria_fc_academy"]);
        var firstTeam=await database.SeedAsync("super_admin",organizations:["lefteria_fc"]);
        var superLogin=await LoginAsync(enabled,super);
        var offLogin=await LoginAsync(off,super);
        var managerLogin=await LoginAsync(enabled,manager);
        var clubLogin=await LoginAsync(enabled,firstTeam);
        var review1=Guid.NewGuid();
        var review2=Guid.NewGuid();
        var competingApproval=Guid.NewGuid();
        var phase="initial";
        var safeFixture=false;

        async Task<(int Code,JsonElement Body)> Send(HttpClient client,string? cookie,string raw,int[] statuses,
            bool wrongOrigin=false,bool omittedHeader=false,string suffix="",bool mobileBearer=false)
        {
            using var request=Mutation(endpoint+suffix,new StringContent(raw,Encoding.UTF8,"application/json"));
            if(cookie is not null) request.Headers.Add("Cookie",cookie);
            if(mobileBearer)request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer","synthetic-mobile-realm");
            if(wrongOrigin)
            {
                request.Headers.Remove("Origin");
                request.Headers.Add("Origin","https://foreign-fixture.invalid");
            }
            if(omittedHeader)request.Headers.Remove("X-Lefteria-Admin");
            using var response=await client.SendAsync(request);
            var code=(int)response.StatusCode;
            if(!statuses.Contains(code))
                Console.Error.WriteLine($"Adult editorial fixture: {phase}; expected {string.Join("/",statuses)}, got {code}.");
            Require(statuses.Contains(code),"Unexpected private adult editorial status.");
            Require(response.Headers.CacheControl is {NoStore:true} cache&&
                (wrongOrigin||omittedHeader||cache.Private),"Adult editorial responses must be private/no-store.");
            var value=await ExpectJsonAsync(response,code);
            if(code>=400)
                Require(!value.TryGetProperty("digest",out _)&&!value.TryGetProperty("body",out _)
                    &&!value.GetRawText().Contains(sample,StringComparison.Ordinal),"Rejected editorial request exposed revision data.");
            return(code,value);
        }

        static string Draft(int expected,bool approved,string title,string body,string accessible)=>
            JsonSerializer.Serialize(new{operation="save_draft",expected_revision=expected,expected_approved=approved,
                title,body,accessible_text=accessible});
        static string Approve(int revision,string digest,Guid reference,bool attested=true)=>
            JsonSerializer.Serialize(new{operation="approve",expected_revision=revision,expected_digest=digest,
                approval_reference=reference,attested});

        static string? Revision(JsonElement row,string status,int revision,string? title=null,string? body=null,string? accessible=null)
        {
            Require(row.EnumerateObject().Select(x=>x.Name).Order(StringComparer.Ordinal).SequenceEqual(
                new[]{"accessible_text","body","digest","revision","status","title"}),"Unexpected private editorial response shape.");
            Require(row.GetProperty("status").GetString()==status&&row.GetProperty("revision").GetInt32()==revision
                &&row.GetProperty("title").GetString()==title&&row.GetProperty("body").GetString()==body
                &&row.GetProperty("accessible_text").GetString()==accessible,"The exact private editorial revision did not match.");
            var digest=row.GetProperty("digest").GetString();
            Require(status=="empty"?digest is null:digest is {Length:64},"Wrong database revision digest.");
            return digest;
        }

        try
        {
            await database.VerifyAdultEditorialEmptyAsync(super);
            safeFixture=true;
            phase="dark defaults and exact admin authority";
            await Send(off,offLogin.Cookie,inspect,[503]);
            await Send(enabled,null,inspect,[401],mobileBearer:true);
            await Send(enabled,managerLogin.Cookie,inspect,[403]);
            await Send(enabled,clubLogin.Cookie,inspect,[403]);
            await Send(enabled,superLogin.Cookie,inspect,[403],wrongOrigin:true);
            await Send(enabled,superLogin.Cookie,inspect,[403],omittedHeader:true);
            await Send(enabled,superLogin.Cookie,inspect,[422],suffix:"?organization_id=lefteria_fc");
            await Send(enabled,superLogin.Cookie,"""{"operation":"inspect","operation":"inspect"}""",[422]);
            await Send(enabled,superLogin.Cookie,"""{"operation":"publish","revision":1}""",[422]);
            await Send(enabled,superLogin.Cookie,"""{"operation":"inspect","learner_id":false}""",[422]);
            await Send(enabled,superLogin.Cookie,new string(' ',66*1024)+inspect,[413]);
            Revision((await Send(enabled,superLogin.Cookie,inspect,[200])).Body,"empty",0);

            phase="fictional draft normalization and exact approval";
            await Send(enabled,superLogin.Cookie,Draft(0,false,title,"<b>Συνθετικό</b>",accessible),[422]);
            await Send(enabled,superLogin.Cookie,Draft(0,false,title,"Συνθετικό [σύνδεσμος](/draft)",accessible),[422]);
            await Send(enabled,superLogin.Cookie,Draft(0,false,title,"Συνθετικό javascript:literal",accessible),[422]);
            await Send(enabled,superLogin.Cookie,Draft(0,false," ",sample,accessible),[422]);
            await Send(enabled,superLogin.Cookie,Draft(0,false,title,"  ",accessible),[422]);
            await Send(enabled,superLogin.Cookie,Draft(0,false,title,sample,"　"),[422]);
            Revision((await Send(enabled,superLogin.Cookie,inspect,[200])).Body,"empty",0);
            var first=(await Send(enabled,superLogin.Cookie,Draft(0,false,title.Normalize(NormalizationForm.FormD),sample,accessible),[200])).Body;
            var digest1=Revision(first,"draft",1,title,sample,accessible)!;
            Revision((await Send(enabled,superLogin.Cookie,inspect,[200])).Body,"draft",1,title,sample,accessible);
            await Send(enabled,superLogin.Cookie,Approve(1,digest1,review1,false),[422]);
            await Send(enabled,superLogin.Cookie,Approve(1,new string('0',64),review1),[409]);
            Revision((await Send(enabled,superLogin.Cookie,Approve(1,digest1,review1),[200])).Body,"approved",1,title,sample,accessible);
            await Send(enabled,superLogin.Cookie,Approve(1,digest1,review1),[409]);
            await Send(enabled,superLogin.Cookie,Draft(1,false,title,sample,accessible),[409]);

            phase="competing edits and exact revision approval";
            // System.Text.Json escapes Greek: this valid bounded body exceeds
            // the normal 16 KiB middleware cap but not this exact route cap.
            var larger=sample+" "+new string('α',3000);
            var proposed=Draft(1,true,title,larger,accessible);
            var competing=Draft(1,true,title,larger+" β",accessible);
            var edit=await Task.WhenAll(Send(enabled,superLogin.Cookie,proposed,[200,409]),
                Send(enabled,superLogin.Cookie,competing,[200,409]));
            Require(edit.Select(x=>x.Code).Order().SequenceEqual(new[]{200,409}),"Only one exact concurrent edit should advance the slot.");
            var latest=edit.Single(x=>x.Code==200).Body;
            var latestBody=latest.GetProperty("body").GetString();
            Require(latestBody==larger||latestBody==larger+" β","Unexpected normalized draft body.");
            var digest2=Revision(latest,"draft",2,title,latestBody,accessible)!;
            Require(digest1!=digest2,"Editing a committed draft did not change its database digest.");
            await Send(enabled,superLogin.Cookie,Approve(2,digest1,review2),[409]);
            var approval=await Task.WhenAll(Send(enabled,superLogin.Cookie,Approve(2,digest2,review2),[200,409]),
                Send(enabled,superLogin.Cookie,Approve(2,digest2,competingApproval),[200,409]));
            Require(approval.Select(x=>x.Code).Order().SequenceEqual(new[]{200,409}),"Only the first exact approval can be recorded.");
            Revision(approval.Single(x=>x.Code==200).Body,"approved",2,title,latestBody,accessible);
            await database.VerifyAdultEditorialRowsAsync(super,digest1,digest2,review1,
                approval[0].Code==200?review2:competingApproval);

            phase="fresh organization revoke without changing the cookie";
            await database.RevokeOrganizationAsync(super,"lefteria_fc_academy");
            await Send(enabled,superLogin.Cookie,inspect,[403]);
        }
        finally
        {
            if(safeFixture) await database.CleanupAdultEditorialAsync(super);
        }
    }
}
