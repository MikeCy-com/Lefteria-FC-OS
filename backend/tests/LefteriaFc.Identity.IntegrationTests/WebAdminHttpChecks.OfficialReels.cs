using System.Net.Http.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task OfficialReelAdministrationHttpAsync()
    {
        const string list="/api/admin/fan-reels?organization_id=lefteria_fc";
        var id=Guid.NewGuid();
        var item=$"/api/admin/fan-reels/{id}";
        using var client=Client();
        using(var denied=await client.GetAsync(list))await ExpectJsonAsync(denied,401,"not_authenticated");
        var editor=await LoginAsync(client,await database.SeedAsync(role:"editor",organizations:["lefteria_fc"]));
        var manager=await LoginAsync(client,await database.SeedAsync(role:"manager",organizations:["lefteria_fc"]));

        async Task Change(HttpMethod method,string path,string cookie,object payload,int status,string? code=null){
            using var request=Mutation(path+"?organization_id=lefteria_fc",JsonContent.Create(payload));
            request.Method=method;request.Headers.Add("Cookie",cookie);
            using var result=await client.SendAsync(request);await ExpectJsonAsync(result,status,code);
        }
        var source=new{title="Youth match",caption="Official footage",media_url="https://youtu.be/abcdefghijk",expected_version=0};
        await Change(HttpMethod.Put,item,editor.Cookie,source,200);
        await Change(HttpMethod.Post,item+"/publication",editor.Cookie,new{publish=true,expected_version=1},403,"website_page_forbidden");
        await Change(HttpMethod.Put,item,manager.Cookie,new{source.title,source.caption,media_url="https://www.youtube.com.example.invalid/watch?v=abcdefghijk",expected_version=1},422,"reel_invalid");
        await Change(HttpMethod.Post,item+"/publication",manager.Cookie,new{publish=true,expected_version=1},200);
        using(var response=await GetAsync(client,list,manager.Cookie)){
            var page=await ExpectJsonAsync(response,200);
            var reel=page.GetProperty("items").EnumerateArray().Single(row=>row.GetProperty("id").GetGuid()==id);
            Require(response.Headers.CacheControl?.NoStore==true && reel.GetProperty("published_matches_draft").GetBoolean() &&
                reel.GetProperty("media_url").GetString()=="https://www.youtube.com/watch?v=abcdefghijk","Official Reel publication or media normalization failed.");
        }
        await Change(HttpMethod.Post,item+"/publication",manager.Cookie,new{publish=false,expected_version=1},409,"reel_conflict");
        await Change(HttpMethod.Post,item+"/publication",manager.Cookie,new{publish=false,expected_version=2},200);
    }
}
