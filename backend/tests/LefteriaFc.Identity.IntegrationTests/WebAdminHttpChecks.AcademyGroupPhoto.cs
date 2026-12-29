using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence.Migrations;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task AcademyGroupPhotoHttpAsync()
    {
        const string owner="lefteria_fc_academy";
        const string scope="?organization_id="+owner;
        const string root="/api/admin/football/academy-group-profiles/";
        var manager=await database.SeedAsync(role:"manager",organizations:["lefteria_fc",owner]);
        var outsider=await database.SeedAsync(role:"manager",organizations:[owner]);
        using var client=Client();using var other=Client();using var anonymous=Client();
        var login=await LoginAsync(client,manager);
        var otherLogin=await LoginAsync(other,outsider);
        var audience=await database.SeedAudienceAsync();
        var topology=await database.SeedAnnouncementTerritoriesAsync(audience,manager);
        var id=audience.Group2;
        var image=FixturePhoto(SKColors.Blue);var replacement=FixturePhoto(SKColors.Red);
        var key=Guid.NewGuid();
        async Task<HttpResponseMessage> Upload(string group,HttpClient http,string? cookie,byte[] bytes,Guid requestId)
        {
            using var form=new MultipartFormDataContent();
            form.Add(new StringContent("Συνθετική ομαδική φωτογραφία"),"alt");
            var file=new ByteArrayContent(bytes);
            file.Headers.ContentType=new MediaTypeHeaderValue("image/png");
            form.Add(file,"file","synthetic.png");
            using var request=Mutation(root+group+"/media"+scope,form);
            request.Headers.Add("Idempotency-Key",requestId.ToString("D"));
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            return await http.SendAsync(request);
        }
        async Task<JsonElement> Save(long revision,Guid? asset,string? variant,int status=200)
        {
            using var request=Mutation(root+id+"/photo"+scope,
                JsonContent.Create(new{expected_revision=revision,asset_id=asset,variant}));
            request.Method=HttpMethod.Put;request.Headers.Add("Cookie",login.Cookie);
            using var response=await client.SendAsync(request);
            return await ExpectJsonAsync(response,status);
        }
        async Task<byte[]> Read(string url,HttpClient http,string? cookie,int status)
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,url);
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            using var response=await http.SendAsync(request);
            Require((int)response.StatusCode==status,"Private Academy group photo delivery differs.");
            Require(response.Headers.CacheControl?.NoStore==true,"Private Academy group photo response was cacheable.");
            return status==200?await response.Content.ReadAsByteArrayAsync():[];
        }
        try
        {
            var recoveryAdmin=await database.SeedAsync(role:"super_admin",organizations:[owner]);
            using var recoveryClient=Client();
            await LoginAsync(recoveryClient,recoveryAdmin);
            var coaches=await database.SeedCoachesAsync(audience);
            try
            {
                await database.VerifyEmptyAcademyPhotoRecoveryAsync(
                    audience,manager,recoveryAdmin,topology,coaches);
            }
            finally { await database.CleanupCoachesAsync(coaches); }
            using(var rejected=await anonymous.GetAsync(root+id+"/photo"+scope))
                await ExpectStatusAsync(rejected,401);
            using(var denied=await GetAsync(client,root+audience.Group1+"/photo"+scope,login.Cookie))
                await ExpectStatusAsync(denied,403);
            using(var denied=await GetAsync(other,root+id+"/photo"+scope,otherLogin.Cookie))
                await ExpectStatusAsync(denied,403);
            using(var initial=await GetAsync(client,root+id+"/photo"+scope,login.Cookie))
            {
                var body=await ExpectJsonAsync(initial,200);
                Require(body.GetProperty("revision").GetInt64()==0&&
                    body.GetProperty("asset_id").ValueKind==JsonValueKind.Null,"Unexpected initial photo.");
            }
            using(var denied=await Upload(audience.Group1,client,login.Cookie,image,key))
                await ExpectStatusAsync(denied,403);
            using(var denied=await Upload(id,other,otherLogin.Cookie,image,key))
                await ExpectStatusAsync(denied,403);
            string url;Guid asset;string variant;
            using(var staged=await Upload(id,client,login.Cookie,image,key))
            {
                var body=await ExpectJsonAsync(staged,200);
                url=body.GetProperty("url").GetString()!;
                asset=body.GetProperty("asset_id").GetGuid();variant=body.GetProperty("variant").GetString()!;
                Require(url=="/api/media/"+asset.ToString("D")+"/"+variant,"Noncanonical photo preview.");
            }
            await database.VerifyRetainedAcademyPhotoAsync(new AcademyGroupPrivateMedia());
            using(var replay=await Upload(id,client,login.Cookie,image,key))
                Require((await ExpectJsonAsync(replay,200)).GetProperty("url").GetString()==url,"Upload retry changed asset.");
            var bytes=await Read(url,client,login.Cookie,200);
            Require(bytes.Length>0,"Private photo preview was empty.");
            await Read(url,anonymous,null,404);await Read(url,other,otherLogin.Cookie,404);
            var first=await Save(0,asset,variant);
            Require(first.GetProperty("revision").GetInt64()==1&&first.GetProperty("asset_id").GetGuid()==asset,"Photo selection differs.");
            await database.VerifyRetainedAcademyPhotoAsync(new AcademyGroupPrivateMedia());
            await Read(url,anonymous,null,404);
            Require((await Read(url,client,login.Cookie,200)).AsSpan().SequenceEqual(bytes),"Saved photo differs from staging.");
            string nextUrl;Guid nextAsset;string nextVariant;
            using(var staged=await Upload(id,client,login.Cookie,replacement,Guid.NewGuid()))
            {
                var body=await ExpectJsonAsync(staged,200);nextUrl=body.GetProperty("url").GetString()!;
                nextAsset=body.GetProperty("asset_id").GetGuid();nextVariant=body.GetProperty("variant").GetString()!;
            }
            await Save(0,nextAsset,nextVariant,409);
            await Read(url,client,login.Cookie,200);
            await Save(1,nextAsset,nextVariant);
            await Read(url,client,login.Cookie,404);
            await Read(nextUrl,anonymous,null,404);await Read(nextUrl,client,login.Cookie,200);
            await Save(2,null,null);
            await Read(nextUrl,client,login.Cookie,404);
            using(var removed=await GetAsync(client,root+id+"/photo"+scope,login.Cookie))
            {
                var body=await ExpectJsonAsync(removed,200);
                Require(body.GetProperty("revision").GetInt64()==3&&body.GetProperty("asset_id").ValueKind==JsonValueKind.Null,"Photo removal differs.");
            }
            using(var staged=await Upload(id,client,login.Cookie,image,Guid.NewGuid()))
            {
                var body=await ExpectJsonAsync(staged,200);
                var privateUrl=body.GetProperty("url").GetString()!;
                await Save(3,body.GetProperty("asset_id").GetGuid(),body.GetProperty("variant").GetString());
                await database.RevokeAnnouncementTerritoriesAsync(manager,topology);
                await Read(privateUrl,client,login.Cookie,404);
            }
            using(var denied=await GetAsync(client,root+id+"/photo"+scope,login.Cookie))
                await ExpectStatusAsync(denied,403);
            await Save(4,null,null,403);
        }
        finally
        {
            await database.CleanupAcademyGroupPhotoFixtureAsync(audience,manager);
            await database.CleanupAnnouncementTerritoriesAsync(manager,topology);
            await database.CleanupAudienceAsync(audience);
        }
    }
}
