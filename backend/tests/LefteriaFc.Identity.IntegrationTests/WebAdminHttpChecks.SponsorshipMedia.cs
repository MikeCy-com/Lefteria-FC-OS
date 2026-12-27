using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Application.PublicContent;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task SponsorshipMediaHttpAsync()
    {
        const string org="lefteria_fc";
        const string scope="?organization_id="+org;
        const string root="/api/admin/website/sponsorships";
        const string alt="Συνθετικό λογότυπο";
        var editor=await database.SeedAsync(role:"marketing",organizations:[org]);
        var manager=await database.SeedAsync(role:"manager",organizations:[org]);
        var foreign=await database.SeedAsync(role:"manager",organizations:["lefteria_fc_academy"]);
        using var client=Client();
        using var approver=Client();
        using var other=Client();
        var login=await LoginAsync(client,editor);
        var managerLogin=await LoginAsync(approver,manager);
        var otherLogin=await LoginAsync(other,foreign);
        var image=FixturePhoto(SKColors.Blue);
        var replacement=FixturePhoto(SKColors.Red);
        var requestKey=Guid.NewGuid();
        var basis=await database.ImportNewsFixtureAsync();
        ValidatedPublicSectionsImport? sections=null;
        var records=new List<(string Kind,string Id)>();
        object Copy(string? url)=>new
        {
            name="Synthetic sponsorship image",description=(string?)null,
            image_url=url,website_url=(string?)null,display_order=0
        };
        async Task<JsonElement> Write(HttpClient target,string cookie,string path,object body,int expected=200)
        {
            using var request=Mutation(root+path+scope,JsonContent.Create(body));
            request.Headers.Add("Cookie",cookie);
            using var response=await target.SendAsync(request);
            return await ExpectJsonAsync(response,expected);
        }
        async Task<string> Create(string kind)
        {
            var created=await Write(client,login.Cookie,"/native",new {kind,draft=Copy(null)});
            var id=created.GetProperty("item_id").GetString()!;
            records.Add((kind,id));
            Require(created.GetProperty("version").GetInt64()==1&&created.GetProperty("published").ValueKind==JsonValueKind.Null,
                "Sponsorship creation did not start as a private draft.");
            return id;
        }
        async Task<HttpResponseMessage> Upload(string kind,string id,HttpClient target,string? cookie,byte[] bytes,Guid key,bool trusted=true)
        {
            using var form=new MultipartFormDataContent();
            form.Add(new StringContent(alt,System.Text.Encoding.UTF8),"alt");
            var file=new ByteArrayContent(bytes);
            file.Headers.ContentType=new MediaTypeHeaderValue("image/png");
            form.Add(file,"file","synthetic.png");
            using var request=Mutation(root+"/"+kind+"/"+id+"/media"+scope,form);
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
            Require((int)response.StatusCode==expected,"Sponsorship image access differs.");
            Require(response.Headers.CacheControl?.NoStore==true,"Sponsorship image was cacheable.");
            if(expected!=200)return [];
            Require(response.Content.Headers.ContentType?.MediaType is "image/jpeg" or "image/png" or "image/webp",
                "Sponsorship preview was not a raster.");
            return await response.Content.ReadAsByteArrayAsync();
        }
        async Task AssertPublic(string kind,string id,string owner,string? url,bool exists)
        {
            using var response=await client.GetAsync("/api/public/sections?organization_id="+owner);
            await ExpectStatusAsync(response,200);
            using var json=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
            var rows=json.RootElement.GetProperty(kind=="sponsor"?"sponsors":"partners").EnumerateArray()
                .Where(row=>row.GetProperty("id").GetString()==id).ToArray();
            Require(rows.Length==(exists?1:0),"Public sponsorship identity did not match the approved owner.");
            if(exists)Require(rows[0].GetProperty(kind=="sponsor"?"logo_url":"hero_image_url").GetString()==url,
                "Public sponsorship image did not match the approved snapshot.");
        }
        try
        {
            sections=await database.ImportSponsorshipMediaSectionsAsync(basis);
            var sponsor=await Create("sponsor");
            var partner=await Create("partner");
            using(var rejected=await Upload("sponsor",sponsor,client,login.Cookie,image,requestKey,trusted:false))
                await ExpectJsonAsync(rejected,403,"request_origin_denied");
            using(var rejected=await Upload("sponsor",sponsor,client,null,image,requestKey))
                await ExpectStatusAsync(rejected,401);
            using(var rejected=await Upload("sponsor",sponsor,other,otherLogin.Cookie,image,requestKey))
                Require((int)rejected.StatusCode is 401 or 403,"Foreign actor could upload sponsorship media.");
            using(var rejected=await Upload("partner",sponsor,client,login.Cookie,image,requestKey))
                await ExpectJsonAsync(rejected,404,"sponsorship_not_found");

            string url;
            using(var saved=await Upload("sponsor",sponsor,client,login.Cookie,image,requestKey))
            {
                var body=await ExpectJsonAsync(saved,200);
                url=body.GetProperty("url").GetString()!;
                Require(url=="/api/media/"+body.GetProperty("asset_id").GetGuid().ToString("D")+"/original",
                    "Sponsorship upload returned a noncanonical asset reference.");
                Require(body.GetProperty("width").GetInt32()==128&&body.GetProperty("height").GetInt32()==128,
                    "Sponsorship image was unexpectedly upscaled.");
            }
            using(var replay=await Upload("sponsor",sponsor,client,login.Cookie,image,requestKey))
                Require((await ExpectJsonAsync(replay,200)).GetProperty("url").GetString()==url,
                    "Sponsorship idempotent retry changed the asset.");
            var privateBytes=await Read(url,client,login.Cookie,200);
            Require(privateBytes.Length>0,"Staged sponsorship image was empty.");
            await Read(url,client,null,404);
            await Read(url,other,otherLogin.Cookie,404);
            var wrong=await Write(client,login.Cookie,"/draft",new {kind="partner",item_id=partner,expected_version=1,draft=Copy(url)},422);
            Require(wrong.GetProperty("code").GetString()=="sponsorship_media_reference_invalid","Cross-kind reference was not rejected.");
            var draft=await Write(client,login.Cookie,"/draft",new {kind="sponsor",item_id=sponsor,expected_version=1,draft=Copy(url)});
            Require(draft.GetProperty("version").GetInt64()==2&&draft.GetProperty("published").ValueKind==JsonValueKind.Null,
                "Saving sponsorship draft made it public.");
            await AssertPublic("sponsor",sponsor,org,null,false);
            await Write(client,login.Cookie,"/publication",new {kind="sponsor",item_id=sponsor,expected_version=2,publish=true},403);
            var approved=await Write(approver,managerLogin.Cookie,"/publication",new {kind="sponsor",item_id=sponsor,expected_version=2,publish=true});
            Require(approved.GetProperty("version").GetInt64()==3,"Sponsorship approval version differs.");
            Require((await Read(url,client,null,200)).AsSpan().SequenceEqual(privateBytes),"Approved bytes differed from preview.");
            await AssertPublic("sponsor",sponsor,org,url,true);
            await AssertPublic("sponsor",sponsor,"lefteria_fc_academy",null,false);

            string nextUrl;
            using(var staged=await Upload("sponsor",sponsor,client,login.Cookie,replacement,Guid.NewGuid()))
                nextUrl=(await ExpectJsonAsync(staged,200)).GetProperty("url").GetString()!;
            Require(nextUrl!=url,"Replacement reused the old asset.");
            await Write(client,login.Cookie,"/draft",new {kind="sponsor",item_id=sponsor,expected_version=3,draft=Copy(nextUrl)});
            await Read(nextUrl,client,null,404);
            await Read(url,client,null,200);
            await AssertPublic("sponsor",sponsor,org,url,true);
            await Write(approver,managerLogin.Cookie,"/publication",new {kind="sponsor",item_id=sponsor,expected_version=4,publish=true});
            await Read(url,client,null,404);
            await Read(nextUrl,client,null,200);
            await AssertPublic("sponsor",sponsor,org,nextUrl,true);
            await Write(approver,managerLogin.Cookie,"/publication",new {kind="sponsor",item_id=sponsor,expected_version=5,publish=false});
            await Read(nextUrl,client,null,404);
            await AssertPublic("sponsor",sponsor,org,null,false);

            string partnerUrl;
            using(var staged=await Upload("partner",partner,client,login.Cookie,image,Guid.NewGuid()))
                partnerUrl=(await ExpectJsonAsync(staged,200)).GetProperty("url").GetString()!;
            await Write(client,login.Cookie,"/draft",new {kind="partner",item_id=partner,expected_version=1,draft=Copy(partnerUrl)});
            await Read(partnerUrl,client,null,404);
            await Write(approver,managerLogin.Cookie,"/publication",new {kind="partner",item_id=partner,expected_version=2,publish=true});
            await Read(partnerUrl,client,null,200);
            await AssertPublic("partner",partner,org,partnerUrl,true);
            await Write(approver,managerLogin.Cookie,"/publication",new {kind="partner",item_id=partner,expected_version=3,publish=false});
            await Read(partnerUrl,client,null,404);
            await Read(partnerUrl,client,login.Cookie,200);
            await database.RevokeOrganizationAsync(editor,org);
            await Read(partnerUrl,client,login.Cookie,404);
        }
        finally
        {
            foreach(var record in records)
                await database.DeleteSponsorshipMediaFixtureAsync(editor,record.Kind,record.Id);
            if(sections is not null)await database.CleanupSponsorshipMediaSectionsAsync(sections);
            await database.CleanupNewsFixtureAsync(basis);
        }
    }
}
