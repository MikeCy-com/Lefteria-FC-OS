using System.Net.Http.Headers;
using System.Text.Json;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task ClubMediaHttpAsync()
    {
        const string org="lefteria_fc";
        const string academy="lefteria_fc_academy";
        const string root="/api/admin/club/media/";
        const string alt="Συνθετική εικόνα συλλόγου";
        var manager=await database.SeedAsync(role:"manager",organizations:[org]);
        var editor=await database.SeedAsync(role:"marketing",organizations:[org]);
        var foreign=await database.SeedAsync(role:"manager",organizations:[academy]);
        using var client=Client();
        using var marketing=Client();
        using var other=Client();
        var login=await LoginAsync(client,manager);
        var editorLogin=await LoginAsync(marketing,editor);
        var otherLogin=await LoginAsync(other,foreign);
        var image=FixturePhoto(SKColors.Blue);
        var replacement=FixturePhoto(SKColors.Red);
        var requestKey=Guid.NewGuid();
        var plan=await database.ImportClubFixtureAsync();
        async Task<HttpResponseMessage> Upload(string slot,HttpClient target,string? cookie,byte[] bytes,Guid key,bool trusted=true)
        {
            using var form=new MultipartFormDataContent();
            form.Add(new StringContent(alt,System.Text.Encoding.UTF8),"alt");
            var file=new ByteArrayContent(bytes);
            file.Headers.ContentType=new MediaTypeHeaderValue("image/png");
            form.Add(file,"file","synthetic.png");
            using var request=Mutation(root+slot+"?organization_id="+org,form);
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
            Require((int)response.StatusCode==expected,"Club image access differs.");
            Require(response.Headers.CacheControl?.NoStore==true,"Club image was cacheable.");
            if(expected!=200)return [];
            Require(response.Content.Headers.ContentType?.MediaType is "image/jpeg" or "image/png" or "image/webp",
                "Club image was not a raster.");
            return await response.Content.ReadAsByteArrayAsync();
        }
        async Task AssertPublic(string owner,string? logo,string? stadium)
        {
            foreach(var surface in new[]{"site","sections"})
            {
                using var response=await client.GetAsync("/api/public/"+surface+"?organization_id="+owner);
                await ExpectStatusAsync(response,200);
                using var json=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
                var row=json.RootElement.GetProperty(surface=="site"?"club":"branding");
                Require(row.GetProperty("logo_url").GetString()==logo&&row.GetProperty("stadium_image_url").GetString()==stadium,
                    "Public club projection did not match exact saved slots.");
            }
        }
        try
        {
            await database.ImportClubSectionsFixtureAsync(plan);
            using(var rejected=await Upload("logo",client,login.Cookie,image,requestKey,trusted:false))
                await ExpectJsonAsync(rejected,403,"request_origin_denied");
            using(var rejected=await Upload("logo",client,null,image,requestKey))
                await ExpectStatusAsync(rejected,401);
            using(var rejected=await Upload("logo",marketing,editorLogin.Cookie,image,requestKey))
                await ExpectStatusAsync(rejected,403);
            using(var rejected=await Upload("logo",other,otherLogin.Cookie,image,requestKey))
                Require((int)rejected.StatusCode is 401 or 403,"Foreign actor could upload club images.");
            string logo;
            using(var saved=await Upload("logo",client,login.Cookie,image,requestKey))
            {
                var body=await ExpectJsonAsync(saved,200);
                logo=body.GetProperty("url").GetString()!;
                Require(logo=="/api/media/"+body.GetProperty("asset_id").GetGuid().ToString("D")+"/original",
                    "Club upload returned a noncanonical reference.");
                Require(body.GetProperty("width").GetInt32()==128&&body.GetProperty("height").GetInt32()==128,
                    "Club image was unexpectedly upscaled.");
            }
            using(var replay=await Upload("logo",client,login.Cookie,image,requestKey))
                Require((await ExpectJsonAsync(replay,200)).GetProperty("url").GetString()==logo,
                    "Club image retry changed the asset.");
            string stadium;
            using(var saved=await Upload("stadium",client,login.Cookie,replacement,Guid.NewGuid()))
                stadium=(await ExpectJsonAsync(saved,200)).GetProperty("url").GetString()!;
            var privateBytes=await Read(logo,client,login.Cookie,200);
            Require(privateBytes.Length>0,"Club image preview was empty.");
            await Read(logo,client,null,404);
            await Read(stadium,client,null,404);
            await Read(logo,marketing,editorLogin.Cookie,404);
            await Read(logo,other,otherLogin.Cookie,404);
            await AssertPublic(org,null,null);
            using(var wrong=await SaveClub(client,login.Cookie,0,ClubFields() with { StadiumImageUrl=logo }))
                await ExpectJsonAsync(wrong,422,"club_media_reference_invalid");
            using(var wrong=await SaveClub(other,otherLogin.Cookie,0,ClubFields() with { LogoUrl=logo },
                "/api/admin/club?organization_id="+academy))
                await ExpectJsonAsync(wrong,422,"club_media_reference_invalid");
            using(var saved=await SaveClub(client,login.Cookie,0,ClubFields() with { LogoUrl=logo,StadiumImageUrl=stadium }))
                Require((await ClubBody(saved)).Version==1,"Club image save did not increment profile version.");
            Require((await Read(logo,client,null,200)).AsSpan().SequenceEqual(privateBytes),"Published crest differed from preview bytes.");
            await Read(stadium,client,null,200);
            await AssertPublic(org,logo,stadium);
            await AssertPublic(academy,null,null);

            string nextLogo;
            using(var staged=await Upload("logo",client,login.Cookie,replacement,Guid.NewGuid()))
                nextLogo=(await ExpectJsonAsync(staged,200)).GetProperty("url").GetString()!;
            await Read(nextLogo,client,null,404);
            await AssertPublic(org,logo,stadium);
            using(var conflict=await SaveClub(client,login.Cookie,0,ClubFields() with { LogoUrl=nextLogo,StadiumImageUrl=stadium }))
                await ExpectJsonAsync(conflict,409,"club_version_conflict");
            await Read(nextLogo,client,null,404);
            using(var saved=await SaveClub(client,login.Cookie,1,ClubFields() with { LogoUrl=nextLogo,StadiumImageUrl=stadium }))
                Require((await ClubBody(saved)).Version==2,"Club image replacement version differs.");
            await Read(logo,client,null,404);
            await Read(nextLogo,client,null,200);
            await Read(stadium,client,null,200);
            await AssertPublic(org,nextLogo,stadium);
            using(var removed=await SaveClub(client,login.Cookie,2,ClubFields() with { LogoUrl=nextLogo }))
                Require((await ClubBody(removed)).Version==3,"Stadium removal version differs.");
            await Read(stadium,client,null,404);
            await Read(nextLogo,client,null,200);
            await AssertPublic(org,nextLogo,null);
            await Read(stadium,client,login.Cookie,200);
            await database.RevokeOrganizationAsync(manager,org);
            await Read(stadium,client,login.Cookie,404);
        }
        finally
        {
            await database.DeleteClubMediaFixtureAsync(manager);
            await database.CleanupClubFixtureAsync(plan);
        }
    }
}
