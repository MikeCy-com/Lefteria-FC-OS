using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task PublishedNewsMediaHttpAsync()
    {
        const string org="lefteria_fc";
        const string scope="?organization_id="+org;
        const string root="/api/admin/website/news";
        const string articleId="news-shared";
        const string alt="Συνθετική εικόνα άρθρου";
        var editor=await database.SeedAsync(role:"marketing",organizations:[org]);
        var foreign=await database.SeedAsync(role:"manager",organizations:["lefteria_fc_academy"]);
        using var client=Client();
        using var other=Client();
        var login=await LoginAsync(client,editor);
        var otherLogin=await LoginAsync(other,foreign);
        var image=FixturePhoto(SKColors.Blue);
        var replacement=FixturePhoto(SKColors.Red);
        var requestKey=Guid.NewGuid();
        var fixture=await database.ImportNewsFixtureAsync();
        object Article(string? url)=>new
        {
            title="Synthetic published news image",content="Published article fixture",excerpt="",
            image_url=url,category="Νέα",audience="both",is_featured=false
        };
        async Task<JsonElement> Write(string id,long version,string? url,int expected=200)
        {
            using var request=Mutation(root+"/"+id+scope,JsonContent.Create(new {expected_version=version,article=Article(url)}));
            request.Method=HttpMethod.Put;
            request.Headers.Add("Cookie",login.Cookie);
            using var response=await client.SendAsync(request);
            return await ExpectJsonAsync(response,expected);
        }
        async Task<HttpResponseMessage> Upload(string id,HttpClient target,string? cookie,byte[] bytes,Guid key,bool trusted=true)
        {
            using var form=new MultipartFormDataContent();
            form.Add(new StringContent(alt,System.Text.Encoding.UTF8),"alt");
            var file=new ByteArrayContent(bytes);
            file.Headers.ContentType=new MediaTypeHeaderValue("image/png");
            form.Add(file,"file","synthetic.png");
            using var request=Mutation(root+"/"+id+"/media"+scope,form);
            request.Headers.Add("Idempotency-Key",key.ToString("D"));
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            if(!trusted)request.Headers.Remove("Origin");
            return await target.SendAsync(request);
        }
        async Task<byte[]> Read(string url,HttpClient target,string? cookie,int expected)
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,url);
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            using var response=await target.SendAsync(request);
            Require((int)response.StatusCode==expected,"Published news image access differs.");
            Require(response.Headers.CacheControl?.NoStore==true,"Published news image was cacheable.");
            if(expected!=200)return [];
            Require(response.Content.Headers.ContentType?.MediaType is "image/jpeg" or "image/png" or "image/webp",
                "Published news preview was not a raster.");
            return await response.Content.ReadAsByteArrayAsync();
        }
        async Task AssertFeed(string owner,string? url)
        {
            using var response=await client.GetAsync("/api/public/news?organization_id="+owner);
            var body=await ExpectJsonAsync(response,200);
            var item=body.GetProperty("items").EnumerateArray().Single(d=>d.GetProperty("id").GetString()==articleId);
            Require(item.GetProperty("image_url").GetString()==url,"Public feed image did not match exact saved owner.");
        }
        try
        {
            using(var rejected=await Upload(articleId,client,login.Cookie,image,requestKey,trusted:false))
                await ExpectJsonAsync(rejected,403,"request_origin_denied");
            using(var rejected=await Upload(articleId,client,null,image,requestKey))
                await ExpectStatusAsync(rejected,401);
            using(var rejected=await Upload(articleId,other,otherLogin.Cookie,image,requestKey))
                Require((int)rejected.StatusCode is 401 or 403,"Foreign actor could upload article media.");
            using(var rejected=await Upload("missing-"+Guid.NewGuid().ToString("N"),client,login.Cookie,image,requestKey))
                await ExpectJsonAsync(rejected,404,"news_article_not_found");
            string url;
            using(var saved=await Upload(articleId,client,login.Cookie,image,requestKey))
            {
                var body=await ExpectJsonAsync(saved,200);
                url=body.GetProperty("url").GetString()!;
                Require(url=="/api/media/"+body.GetProperty("asset_id").GetGuid().ToString("D")+"/original",
                    "Published article upload returned a noncanonical asset reference.");
                Require(body.GetProperty("width").GetInt32()==128&&body.GetProperty("height").GetInt32()==128,
                    "Published news image was unexpectedly upscaled.");
            }
            using(var replay=await Upload(articleId,client,login.Cookie,image,requestKey))
                Require((await ExpectJsonAsync(replay,200)).GetProperty("url").GetString()==url,
                    "Published news image replay changed the asset.");
            var privateBytes=await Read(url,client,login.Cookie,200);
            Require(privateBytes.Length>0,"Staged image was empty.");
            await Read(url,client,null,404);
            await Read(url,other,otherLogin.Cookie,404);
            await AssertFeed(org,null);
            var wrong=await Write("news-first-team",0,url,422);
            Require(wrong.GetProperty("code").GetString()=="news_article_media_reference_invalid","Cross-article reference was not rejected.");
            var published=await Write(articleId,0,url);
            Require(published.GetProperty("version").GetInt64()==1,"Published image save did not advance version.");
            Require((await Read(url,client,null,200)).AsSpan().SequenceEqual(privateBytes),"Public image differs from staged bytes.");
            await AssertFeed(org,url);
            await AssertFeed("lefteria_fc_academy",null);

            string nextUrl;
            using(var staged=await Upload(articleId,client,login.Cookie,replacement,Guid.NewGuid()))
            {
                var body=await ExpectJsonAsync(staged,200);
                nextUrl=body.GetProperty("url").GetString()!;
                Require(nextUrl!=url,"Replacement reused the old asset.");
            }
            await Read(nextUrl,client,null,404);
            await Read(url,client,null,200);
            await AssertFeed(org,url);
            var conflict=await Write(articleId,0,nextUrl,409);
            Require(conflict.GetProperty("code").GetString()=="news_version_conflict","Stale image edit did not conflict.");
            await Read(nextUrl,client,null,404);
            var updated=await Write(articleId,1,nextUrl);
            Require(updated.GetProperty("version").GetInt64()==2,"Replacement version differs.");
            await Read(url,client,null,404);
            await Read(nextUrl,client,null,200);
            await AssertFeed(org,nextUrl);
            var removed=await Write(articleId,2,null);
            Require(removed.GetProperty("version").GetInt64()==3,"Removal version differs.");
            await Read(nextUrl,client,null,404);
            await AssertFeed(org,null);
            await Read(nextUrl,client,login.Cookie,200);
            await database.RevokeOrganizationAsync(editor,org);
            await Read(nextUrl,client,login.Cookie,404);
        }
        finally
        {
            await database.DeletePublishedNewsMediaFixtureAsync(editor,articleId);
            await database.CleanupNewsFixtureAsync(fixture);
        }
    }
}
