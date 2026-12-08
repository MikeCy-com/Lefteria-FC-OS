using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task TrainingAdultPublicationLifecycleAsync()
    {
        const string endpoint="/api/admin/hub/training-adult-publication";
        const string draftEndpoint="/api/admin/hub/training-adult-editorial";
        const string inspect="""{"operation":"inspect"}""";
        const string sample="Φανταστικό στιγμιότυπο ελέγχου.";
        using var enabledHost=factory.WithWebHostBuilder(builder=>
            builder.ConfigureAppConfiguration((_,config)=>config.AddInMemoryCollection(new Dictionary<string,string?>
            {
                ["TrainingHub:AcademyAdultEditorialAdminEnabled"]="true",
                ["TrainingHub:AcademyAdultEditorialPublishEnabled"]="true"
            })));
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
        var original=await database.SeedAsync("super_admin",organizations:["lefteria_fc_academy"]);
        var steward=await database.SeedAsync("super_admin",organizations:["lefteria_fc_academy"]);
        var manager=await database.SeedAsync("manager",organizations:["lefteria_fc_academy"]);
        var firstTeam=await database.SeedAsync("super_admin",organizations:["lefteria_fc"]);
        var originalLogin=await LoginAsync(enabled,original);
        var stewardLogin=await LoginAsync(enabled,steward);
        var stewardOff=await LoginAsync(off,steward);
        var managerLogin=await LoginAsync(enabled,manager);
        var clubLogin=await LoginAsync(enabled,firstTeam);
        var phase="initial";
        var safeFixture=false;

        async Task<(int Code,JsonElement Item)> Send(HttpClient client,string? cookie,string route,string body,
            int[] expected,bool wrongOrigin=false,bool omittedHeader=false,bool mobileBearer=false)
        {
            using var request=Mutation(route,new StringContent(body,Encoding.UTF8,"application/json"));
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
            if(!expected.Contains(code))
                Console.Error.WriteLine($"Adult publication fixture: {phase}; expected {string.Join("/",expected)}, got {code}.");
            Require(expected.Contains(code),"Unexpected private adult publication status.");
            Require(response.Headers.CacheControl is {NoStore:true} cache&&
                (wrongOrigin||omittedHeader||cache.Private),"Adult publication responses must be private/no-store.");
            var value=await ExpectJsonAsync(response,code);
            if(route.StartsWith(endpoint,StringComparison.Ordinal))
            {
                Require(!value.TryGetProperty("body",out _)&&!value.TryGetProperty("title",out _)
                    &&!value.TryGetProperty("accessible_text",out _)&&!value.GetRawText().Contains(sample,StringComparison.Ordinal),
                    "Publication metadata disclosed private lesson text.");
                if(code>=400)Require(!value.TryGetProperty("digest",out _)&&!value.TryGetProperty("revision",out _),
                    "A denied publication disclosed a pointer.");
            }
            return(code,value);
        }
        async Task<(int Code,JsonElement Item)> Publication(HttpClient client,string cookie,string request,params int[] expected)=>
            await Send(client,cookie,endpoint,request,expected);
        static string Change(string operation,int sequence,int revision,string digest)=>
            JsonSerializer.Serialize(new{operation,expected_sequence=sequence,revision,digest});
        static void Pointer(JsonElement value,string status,int sequence,int? revision=null,string? digest=null)
        {
            Require(value.EnumerateObject().Select(x=>x.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(new[]{"digest","revision","sequence","status"}),"Publication pointer field set differs.");
            var revisionElement=value.GetProperty("revision");
            Require(value.GetProperty("status").GetString()==status&&value.GetProperty("sequence").GetInt32()==sequence
                &&(revision.HasValue?revisionElement.GetInt32()==revision.Value:revisionElement.ValueKind==JsonValueKind.Null)
                &&value.GetProperty("digest").GetString()==digest,"Exact publication pointer did not match.");
        }
        async Task<string> Draft(string cookie,int expected,bool approved,string marker)
        {
            var response=await Send(enabled,cookie,draftEndpoint,JsonSerializer.Serialize(new
            {
                operation="save_draft",expected_revision=expected,expected_approved=approved,
                title="Συνθετικό ιδιωτικό κείμενο "+marker,body=sample+" "+marker,accessible_text="Ισότιμη γραπτή περιγραφή "+marker
            }),[200]);
            Require(response.Item.GetProperty("status").GetString()=="draft","A fresh draft inherited approval.");
            return response.Item.GetProperty("digest").GetString()!;
        }
        async Task Approve(string cookie,int revision,string digest)
        {
            var response=await Send(enabled,cookie,draftEndpoint,JsonSerializer.Serialize(new
            {
                operation="approve",expected_revision=revision,expected_digest=digest,
                approval_reference=Guid.NewGuid(),attested=true
            }),[200]);
            Require(response.Item.GetProperty("status").GetString()=="approved","The synthetic draft was not approved.");
        }
        try
        {
            await database.VerifyAdultEditorialEmptyAsync(original);
            await database.VerifyAdultPublicationEmptyAsync(steward);
            safeFixture=true;

            phase="dark defaults and exact administrator scope";
            await Send(enabled,null,endpoint,inspect,[401],mobileBearer:true);
            await Publication(enabled,managerLogin.Cookie,inspect,403);
            await Publication(enabled,clubLogin.Cookie,inspect,403);
            await Send(enabled,originalLogin.Cookie,endpoint,inspect,[403],wrongOrigin:true);
            await Send(enabled,originalLogin.Cookie,endpoint,inspect,[403],omittedHeader:true);
            await Send(enabled,originalLogin.Cookie,endpoint+ "?organization_id=lefteria_fc",inspect,[422]);
            await Publication(enabled,originalLogin.Cookie,"""{"operation":"inspect","operation":"inspect"}""",422);
            await Publication(enabled,originalLogin.Cookie,"""{"operation":"inspect","body":"synthetic"}""",422);
            Pointer((await Publication(off,stewardOff.Cookie,inspect,200)).Item,"unpublished",0);

            phase="first exact approval and one publish";
            var v1=await Draft(originalLogin.Cookie,0,false,"Α");
            await Publication(enabled,originalLogin.Cookie,Change("publish",0,1,v1),409);
            await Approve(originalLogin.Cookie,1,v1);
            await database.SetStateAsync(original,role:"super_admin",twoFactor:true);
            await Publication(enabled,stewardLogin.Cookie,Change("publish",0,1,v1),403);
            Pointer((await Publication(off,stewardOff.Cookie,inspect,200)).Item,"unpublished",0);
            await database.SetStateAsync(original,role:"super_admin");
            originalLogin=await LoginAsync(enabled,original);
            await Publication(off,stewardOff.Cookie,Change("publish",0,1,v1),503);
            await Publication(enabled,stewardLogin.Cookie,Change("publish",0,1,new string('0',64)),409);
            var first=await Task.WhenAll(Publication(enabled,stewardLogin.Cookie,Change("publish",0,1,v1),200,409),
                Publication(enabled,stewardLogin.Cookie,Change("publish",0,1,v1),200,409));
            Require(first.Select(x=>x.Code).Order().SequenceEqual(new[]{200,409}),"Only one exact concurrent publish may advance the pointer.");
            Pointer(first.Single(x=>x.Code==200).Item,"published",1,1,v1);

            phase="new draft and approval do not replace the pointer";
            var v2=await Draft(originalLogin.Cookie,1,true,"Β");
            Pointer((await Publication(enabled,originalLogin.Cookie,inspect,200)).Item,"published",1,1,v1);
            await Approve(originalLogin.Cookie,2,v2);
            Pointer((await Publication(off,stewardOff.Cookie,inspect,200)).Item,"published",1,1,v1);
            await Publication(enabled,stewardLogin.Cookie,Change("publish",1,2,v2),409);
            await Publication(enabled,stewardLogin.Cookie,Change("withdraw",1,2,v2),409);
            await Publication(enabled,managerLogin.Cookie,Change("withdraw",1,1,v1),403);

            phase="original reviewer loses scope; another admin withdraws on default-off host";
            await database.RevokeOrganizationAsync(original,"lefteria_fc_academy");
            await Publication(enabled,originalLogin.Cookie,Change("withdraw",1,1,v1),403);
            Pointer((await Publication(off,stewardOff.Cookie,Change("withdraw",1,1,v1),200)).Item,"withdrawn",2,1,v1);
            await Publication(off,stewardOff.Cookie,Change("withdraw",1,1,v1),409);
            Pointer((await Publication(off,stewardOff.Cookie,inspect,200)).Item,"withdrawn",2,1,v1);
            await Publication(enabled,stewardLogin.Cookie,Change("publish",2,2,v2),403);

            phase="fresh approved revision may publish and then cannot reopen";
            var v3=await Draft(stewardLogin.Cookie,2,true,"Γ");
            await Approve(stewardLogin.Cookie,3,v3);
            Pointer((await Publication(enabled,stewardLogin.Cookie,Change("publish",2,3,v3),200)).Item,"published",3,3,v3);
            Pointer((await Publication(off,stewardOff.Cookie,Change("withdraw",3,3,v3),200)).Item,"withdrawn",4,3,v3);
            await Publication(enabled,stewardLogin.Cookie,Change("publish",4,3,v3),409);
            await database.VerifyAdultPublicationRowsAsync(original,steward,v1,v3);
        }
        finally
        {
            if(safeFixture) await database.CleanupAdultPublicationAsync(original,steward);
        }
    }
}
