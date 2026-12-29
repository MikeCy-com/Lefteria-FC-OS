using System.Net.Http.Headers;
using System.Net.Http.Json;
using LefteriaFc.Application.MobileAuth;
using Npgsql;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task AcademyPlayerPrivatePhotoHttpAsync()
    {
        const string owner="lefteria_fc_academy";
        var admin=await database.SeedAsync(role:"super_admin",organizations:[owner]);
        var manager=await database.SeedAsync(role:"manager",organizations:["lefteria_fc",owner]);
        using var client=Client();using var limited=Client();
        var login=await LoginAsync(client,admin);
        var scoped=await LoginAsync(limited,manager);
        var audience=await database.SeedAudienceAsync();
        var topology=await database.SeedAnnouncementTerritoriesAsync(audience,manager);
        // Player 4 belongs to both locations. The manager controls only the second.
        var profile="/api/admin/football/players/"+audience.Player(4)+"/private-profile";
        var path=profile+"/photo?organization_id="+owner;
        var png=FixturePhoto(SKColors.Red);
        async Task<HttpResponseMessage> Upload(HttpClient http,string? cookie,string url,byte[] image)
        {
            using var form=new MultipartFormDataContent();
            var file=new ByteArrayContent(image);
            file.Headers.ContentType=new MediaTypeHeaderValue("image/png");
            form.Add(file,"file","synthetic.png");
            using var request=Mutation(url,form);
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            return await http.SendAsync(request);
        }
        async Task<HttpResponseMessage> Remove(HttpClient http,string cookie)
        {
            using var request=Mutation(path,JsonContent.Create(new{}));
            request.Method=HttpMethod.Delete;
            request.Headers.Add("Cookie",cookie);
            return await http.SendAsync(request);
        }
        try
        {
            using(var missing=await GetAsync(client,path,login.Cookie))
                await ExpectStatusAsync(missing,404);
            using(var anonymous=await Upload(client,null,path,png))
                await ExpectStatusAsync(anonymous,401);
            using(var unrelated=await Upload(client,login.Cookie,profile+"?organization_id="+owner,png))
                await ExpectJsonAsync(unrelated,415,"json_required");
            using(var wrongOwner=await Upload(client,login.Cookie,profile+"/photo?organization_id=lefteria_fc",png))
                await ExpectJsonAsync(wrongOwner,400,"player_profile_invalid_scope");
            using(var large=await Upload(client,login.Cookie,path,new byte[MobileAvatarLimits.RequestBytes+1]))
                await ExpectStatusAsync(large,413);
            using(var saved=await Upload(client,login.Cookie,path,png))
                await ExpectStatusAsync(saved,204);
            using(var denied=await GetAsync(limited,path,scoped.Cookie))
                await ExpectJsonAsync(denied,403,"player_profile_access_revoked");
            using(var denied=await Upload(limited,scoped.Cookie,path,png))
                await ExpectJsonAsync(denied,403,"player_profile_access_revoked");
            using(var denied=await Remove(limited,scoped.Cookie))
                await ExpectJsonAsync(denied,403,"player_profile_access_revoked");
            using(var photo=await GetAsync(client,path,login.Cookie))
            {
                await ExpectStatusAsync(photo,200);
                var bytes=await photo.Content.ReadAsByteArrayAsync();
                Require(photo.Content.Headers.ContentType?.MediaType=="image/jpeg"&&
                    bytes.Length>8&&bytes[0]==255&&bytes[1]==216&&
                    photo.Headers.CacheControl?.NoStore==true&&
                    photo.Headers.TryGetValues("Content-Security-Policy",out var csp)&&csp.Single()=="sandbox",
                    "The private player portrait was not returned as a protected, sanitized JPEG.");
            }
            using(var removed=await Remove(client,login.Cookie))
                await ExpectStatusAsync(removed,204);
            using(var missing=await GetAsync(client,path,login.Cookie))
                await ExpectStatusAsync(missing,404);
        }
        finally
        {
            await database.CleanupAcademyPlayerPhotoAsync(audience);
            await database.CleanupAnnouncementTerritoriesAsync(manager,topology);
            await database.CleanupAudienceAsync(audience);
        }
    }
}

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task CleanupAcademyPlayerPhotoAsync(AudienceFixture fixture)
    {
        if(fixture!=currentAudience)throw new InvalidOperationException("Refusing unrelated player profile cleanup.");
        // Removing the portrait preserves the profile and its FK to the fixture player.
        await using var con=await OwnerAsync();
        await using var command=new NpgsqlCommand(
            "DELETE FROM club.academy_player_private_profiles WHERE player_id=@player",con);
        command.Parameters.AddWithValue("player",fixture.Player(4));
        await command.ExecuteNonQueryAsync();
    }
}
