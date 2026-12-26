using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Application.Media;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task WebsiteMediaLifecycleHttpAsync()
    {
        const string org="lefteria_fc";
        const string scope="?organization_id="+org;
        const string root="/api/admin/website/pages";
        const string alt="Συνθετική εικόνα δοκιμής";
        var slug="ci-cms-"+Guid.NewGuid().ToString("N");
        var manager=await database.SeedAsync(role:"manager",organizations:[org]);
        var foreign=await database.SeedAsync(role:"manager",organizations:["lefteria_fc_academy"]);
        using var client=Client();
        using var other=Client();
        var login=await LoginAsync(client,manager);
        var otherLogin=await LoginAsync(other,foreign);
        var image=FixturePhoto(SKColors.Blue);
        var uploadPath=root+"/"+slug+"/media"+scope;
        var requestKey=Guid.NewGuid();
        object Page(string? url)=>new
        {
            title="Synthetic website media fixture",summary="",seo_title="",seo_description="",
            menu_parent="hidden",menu_order=0,
            blocks=new[]{new {type=url is null?"paragraph":"image",text=alt,url}}
        };
        async Task<JsonElement> Write(string path,HttpMethod method,object data,int expected=200)
        {
            using var request=Mutation(path,JsonContent.Create(data));
            request.Method=method;
            request.Headers.Add("Cookie",login.Cookie);
            using var response=await client.SendAsync(request);
            return await ExpectJsonAsync(response,expected);
        }
        async Task<HttpResponseMessage> Upload(HttpClient target,string? cookie,byte[] bytes,
            string type="image/png",bool trusted=true)
        {
            using var form=new MultipartFormDataContent();
            form.Add(new StringContent(alt,System.Text.Encoding.UTF8),"alt");
            var file=new ByteArrayContent(bytes);
            file.Headers.ContentType=new MediaTypeHeaderValue(type);
            form.Add(file,"file","synthetic.png");
            using var request=Mutation(uploadPath,form);
            request.Headers.Add("Idempotency-Key",requestKey.ToString("D"));
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            if(!trusted)request.Headers.Remove("Origin");
            return await target.SendAsync(request);
        }
        async Task<byte[]> Read(string url,HttpClient target,string? cookie,int expected)
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,url);
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            using var response=await target.SendAsync(request);
            Require((int)response.StatusCode==expected,"Managed website image visibility differs.");
            Require(response.Headers.CacheControl?.NoStore==true,"Managed website image must never be cached.");
            if(expected!=200)return [];
            Require(response.Content.Headers.ContentType?.MediaType is "image/jpeg" or "image/png" or "image/webp",
                "Managed website image content type is not a sanitized raster.");
            Require(response.Headers.Contains("X-Content-Type-Options"),"Managed website image omitted nosniff.");
            return await response.Content.ReadAsByteArrayAsync();
        }
        try
        {
            var created=await Write(root+scope,HttpMethod.Post,new {slug,page=Page(null)});
            Require(created.GetProperty("version").GetInt64()==1,"Website draft version differs.");
            using(var rejected=await Upload(client,login.Cookie,image,trusted:false))
                await ExpectJsonAsync(rejected,403,"request_origin_denied");
            using(var rejected=await Upload(client,null,image))
                await ExpectStatusAsync(rejected,401);
            using(var rejected=await Upload(other,otherLogin.Cookie,image))
                Require((int)rejected.StatusCode is 401 or 403,"Foreign actor could upload.");
            using(var rejected=await Upload(client,login.Cookie,image,"image/jpeg"))
                await ExpectJsonAsync(rejected,422,"media_image_invalid");
            using(var rejected=await Upload(client,login.Cookie,new byte[MediaImageLimits.RequestBytes+1]))
                await ExpectJsonAsync(rejected,413,"request_too_large");

            string url;
            using(var saved=await Upload(client,login.Cookie,image))
            {
                var body=await ExpectJsonAsync(saved,200);
                var id=body.GetProperty("asset_id").GetGuid();
                url=body.GetProperty("url").GetString()!;
                Require(url=="/api/media/"+id.ToString("D")+"/original","Upload response is not a canonical reference.");
                Require(body.GetProperty("width").GetInt32()==128&&body.GetProperty("height").GetInt32()==128,
                    "Image was upscaled or its dimensions changed.");
            }
            using(var replay=await Upload(client,login.Cookie,image))
                Require((await ExpectJsonAsync(replay,200)).GetProperty("url").GetString()==url,
                    "Idempotent upload retry created a different image.");
            var privateBytes=await Read(url,client,login.Cookie,200);
            Require(privateBytes.Length>0,"Private image preview was empty.");
            await Read(url,client,null,404);
            await Read(url,other,otherLogin.Cookie,404);

            var draft=await Write(root+"/"+slug+scope,HttpMethod.Put,new {expected_version=1,page=Page(url)});
            Require(draft.GetProperty("version").GetInt64()==2,"Image reference did not save to draft.");
            await Read(url,client,null,404);
            var published=await Write(root+"/"+slug+"/publication"+scope,HttpMethod.Post,new {expected_version=2,publish=true});
            Require(published.GetProperty("version").GetInt64()==3,"Website publication version differs.");
            var publicBytes=await Read(url,client,null,200);
            Require(publicBytes.AsSpan().SequenceEqual(privateBytes),"Public bytes differed from the reviewed image.");
            using(var head=await client.SendAsync(new HttpRequestMessage(HttpMethod.Head,url)))
                Require((int)head.StatusCode==200&&head.Headers.CacheControl?.NoStore==true,
                    "Published image HEAD did not retain the same cache and visibility boundary.");

            var withdrawn=await Write(root+"/"+slug+"/publication"+scope,HttpMethod.Post,new {expected_version=3,publish=false});
            Require(withdrawn.GetProperty("version").GetInt64()==4,"Website withdrawal version differs.");
            await Read(url,client,null,404);
            await Read(url,client,login.Cookie,200);
            await database.RevokeOrganizationAsync(manager,org);
            await Read(url,client,login.Cookie,404);
        }
        finally
        {
            await database.DeleteWebsiteMediaFixtureAsync(manager,slug);
        }
    }
}
