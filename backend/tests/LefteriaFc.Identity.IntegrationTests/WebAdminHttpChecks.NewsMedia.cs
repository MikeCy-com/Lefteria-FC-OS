using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task NewsDraftMediaHttpAsync()
    {
        const string org="lefteria_fc";
        const string scope="?organization_id="+org;
        const string root="/api/admin/website/news-drafts";
        const string alt="Συνθετική εικόνα άρθρου";
        var editor=await database.SeedAsync(role:"marketing",organizations:[org]);
        var foreign=await database.SeedAsync(role:"manager",organizations:["lefteria_fc_academy"]);
        using var client=Client();
        using var other=Client();
        var login=await LoginAsync(client,editor);
        var otherLogin=await LoginAsync(other,foreign);
        var image=FixturePhoto(SKColors.Blue);
        var requestKey=Guid.NewGuid();
        var drafts=new List<string>();
        object Article(string? url)=>new
        {
            title="Synthetic private news image",content="Private draft fixture",excerpt="",
            image_url=url,category="Νέα",audience="both",is_featured=false
        };
        async Task<JsonElement> Write(string path,HttpMethod method,object data,int expected=200)
        {
            using var request=Mutation(path,JsonContent.Create(data));
            request.Method=method;
            request.Headers.Add("Cookie",login.Cookie);
            using var response=await client.SendAsync(request);
            return await ExpectJsonAsync(response,expected);
        }
        async Task<string> Create()
        {
            var created=await Write(root+scope,HttpMethod.Post,new {article=Article(null)});
            var id=created.GetProperty("id").GetString()!;
            drafts.Add(id);
            Require(created.GetProperty("version").GetInt64()==1&&created.GetProperty("status").GetString()=="draft",
                "New news draft was not private version one.");
            return id;
        }
        async Task<HttpResponseMessage> Upload(string id,HttpClient target,string? cookie,bool trusted=true)
        {
            using var form=new MultipartFormDataContent();
            form.Add(new StringContent(alt,System.Text.Encoding.UTF8),"alt");
            var file=new ByteArrayContent(image);
            file.Headers.ContentType=new MediaTypeHeaderValue("image/png");
            form.Add(file,"file","synthetic.png");
            using var request=Mutation(root+"/"+id+"/media"+scope,form);
            request.Headers.Add("Idempotency-Key",requestKey.ToString("D"));
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            if(!trusted)request.Headers.Remove("Origin");
            return await target.SendAsync(request);
        }
        async Task Read(string url,HttpClient target,string? cookie,int expected)
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,url);
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            using var response=await target.SendAsync(request);
            Require((int)response.StatusCode==expected,"Private news image access differs.");
            Require(response.Headers.CacheControl?.NoStore==true,"Private news image was cacheable.");
            if(expected==200)
            {
                Require(response.Content.Headers.ContentType?.MediaType is "image/jpeg" or "image/png" or "image/webp",
                    "Private news preview was not a raster.");
                Require((await response.Content.ReadAsByteArrayAsync()).Length>0,"Private news preview was empty.");
            }
        }
        try
        {
            var first=await Create();
            var second=await Create();
            using(var rejected=await Upload(first,client,login.Cookie,trusted:false))
                await ExpectJsonAsync(rejected,403,"request_origin_denied");
            using(var rejected=await Upload(first,client,null))await ExpectStatusAsync(rejected,401);
            using(var rejected=await Upload(first,other,otherLogin.Cookie))
                Require((int)rejected.StatusCode is 401 or 403,"Foreign actor could upload news media.");
            using(var rejected=await Upload("draft_"+Guid.NewGuid().ToString("N"),client,login.Cookie))
                await ExpectJsonAsync(rejected,404,"news_draft_not_found");

            string url;
            using(var saved=await Upload(first,client,login.Cookie))
            {
                var body=await ExpectJsonAsync(saved,200);
                url=body.GetProperty("url").GetString()!;
                Require(url=="/api/media/"+body.GetProperty("asset_id").GetGuid().ToString("D")+"/original",
                    "News upload returned a noncanonical asset reference.");
                Require(body.GetProperty("width").GetInt32()==128&&body.GetProperty("height").GetInt32()==128,
                    "News image was unexpectedly upscaled.");
            }
            using(var replay=await Upload(first,client,login.Cookie))
                Require((await ExpectJsonAsync(replay,200)).GetProperty("url").GetString()==url,
                    "News image idempotent retry changed the asset.");
            await Read(url,client,login.Cookie,200);
            await Read(url,client,null,404);
            await Read(url,other,otherLogin.Cookie,404);

            var wrong=await Write(root+"/"+second+scope,HttpMethod.Put,new {expected_version=1,article=Article(url)},422);
            Require(wrong.GetProperty("code").GetString()=="news_draft_media_reference_invalid","Cross-draft reference was not rejected.");
            var revision=await Write(root+"/"+first+scope,HttpMethod.Put,new {expected_version=1,article=Article(url)});
            Require(revision.GetProperty("version").GetInt64()==2&&revision.GetProperty("status").GetString()=="draft",
                "News image save did not preserve private versioning.");
            using(var listed=await GetAsync(client,root+scope,login.Cookie))
            {
                var body=await ExpectJsonAsync(listed,200);
                var draft=body.GetProperty("drafts").EnumerateArray().Single(d=>d.GetProperty("id").GetString()==first);
                Require(draft.GetProperty("article").GetProperty("image_url").GetString()==url,
                    "Saved private news reference did not survive reload.");
            }
            await Read(url,client,null,404);
            await database.RevokeOrganizationAsync(editor,org);
            await Read(url,client,login.Cookie,404);
        }
        finally
        {
            foreach(var id in drafts)await database.DeleteNewsDraftMediaFixtureAsync(editor,id);
        }
    }
}
