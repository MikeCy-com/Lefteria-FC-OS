using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence.Migrations;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private static string AcademyCoachPhotoPath(string staffId)=>
        "/api/admin/football/coaches/"+Uri.EscapeDataString(staffId)+"/photo?organization_id=lefteria_fc_academy";

    private static async Task<HttpResponseMessage> UploadAcademyCoachPhotoAsync(
        HttpClient client,string cookie,string path,long revision,byte[] data)
    {
        using var form=new MultipartFormDataContent();
        using var image=new ByteArrayContent(data);
        image.Headers.ContentType=new MediaTypeHeaderValue("image/png");
        form.Add(image,"file","academy-coach.png");
        using var request=Mutation(path,form);
        request.Headers.Add("Cookie",cookie);
        request.Headers.Add("If-Match","\""+revision.ToString(System.Globalization.CultureInfo.InvariantCulture)+"\"");
        return await client.SendAsync(request);
    }

    private async Task AcademyCoachPrivatePhotoHttpAsync()
    {
        var admin=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc_academy"]);
        using var client=Client();
        var login=await LoginAsync(client,admin);
        var audience=await database.SeedAudienceAsync();
        WebAdminDatabaseFixture.CoachFixture? coaches=null;
        try
        {
            coaches=await database.SeedCoachesAsync(audience);
            var path=AcademyCoachPhotoPath(coaches.Coach1);
            using(var missing=await GetAsync(client,path,login.Cookie))
            {
                await ExpectStatusAsync(missing,404);
                Require(missing.Headers.TryGetValues("X-Photo-Revision",out var values)&&values.Single()=="0",
                    "An empty coach photo did not return revision zero.");
                Require(missing.Headers.CacheControl?.NoStore==true,
                    "An empty private coach photo response was cacheable.");
            }
            using(var unauth=await client.GetAsync(path))
                await ExpectJsonAsync(unauth,401,"not_authenticated");

            using(var uploaded=await UploadAcademyCoachPhotoAsync(
                client,login.Cookie,path,0,FixturePhoto(SKColors.Red)))
            {
                var body=await ExpectJsonAsync(uploaded,200);
                Require(body.GetProperty("organization_id").GetString()=="lefteria_fc_academy"&&
                    body.GetProperty("staff_id").GetString()==coaches.Coach1&&
                    body.GetProperty("revision").GetInt32()==1&&
                    body.GetProperty("has_photo").GetBoolean(),
                    "A coach portrait upload was not saved to the exact Academy staff identity.");
            }
            byte[] original;
            using(var photo=await GetAsync(client,path,login.Cookie))
            {
                await ExpectStatusAsync(photo,200);
                Require(photo.Content.Headers.ContentType?.MediaType=="image/jpeg"&&
                    photo.Headers.TryGetValues("X-Photo-Revision",out var values)&&values.Single()=="1"&&
                    photo.Headers.CacheControl?.NoStore==true&&
                    photo.Headers.TryGetValues("Content-Security-Policy",out var csp)&&csp.Single()=="sandbox",
                    "A coach portrait was not returned as a private revision-bound JPEG.");
                original=await photo.Content.ReadAsByteArrayAsync();
                Require(original.Length>8&&original[0]==255&&original[1]==216,
                    "A coach portrait was not sanitized to JPEG.");
            }
            await database.VerifyRetainedAcademyPhotoAsync(new AcademyCoachPortraitTerritory());
            await database.VerifyRetainedAcademyPhotoAsync(new AdminAcademyStaffPrivatePortraits());
            using(var stale=await UploadAcademyCoachPhotoAsync(
                client,login.Cookie,path,0,FixturePhoto(SKColors.Blue)))
                await ExpectJsonAsync(stale,409,"academy_coach_photo_revision_conflict");
            using(var scope=factory.Services.CreateScope())
            await using(var con=await scope.ServiceProvider
                .GetRequiredService<WebAdminConnections>().OpenAsync(CancellationToken.None))
            {
                var denied=false;
                try
                {
                    await using var command=new NpgsqlCommand(
                        "SELECT staff_id,portrait_jpeg FROM club.academy_staff_private_profiles",con);
                    await command.ExecuteScalarAsync();
                }
                catch(PostgresException error) when(error.SqlState=="42501"){denied=true;}
                Require(denied,"Admin-auth role unexpectedly read private coach portrait rows directly.");
            }
            using(var unchanged=await GetAsync(client,path,login.Cookie))
            {
                await ExpectStatusAsync(unchanged,200);
                Require(unchanged.Headers.TryGetValues("X-Photo-Revision",out var versions)&&versions.Single()=="1"&&
                    (await unchanged.Content.ReadAsByteArrayAsync()).AsSpan().SequenceEqual(original),
                    "A stale coach portrait upload replaced the current image.");
            }
            using(var invalidRequest=Mutation(path,new MultipartFormDataContent()))
            {
                invalidRequest.Headers.Add("Cookie",login.Cookie);
                using var missingVersion=await client.SendAsync(invalidRequest);
                await ExpectJsonAsync(missingVersion,428,"academy_coach_photo_revision_required");
            }

            using(var content=new StringContent("{}",Encoding.UTF8,"application/json"))
            using(var request=new HttpRequestMessage(HttpMethod.Delete,path){Content=content})
            {
                request.Headers.Add("Origin",WebAdminApplicationFactory.Origin);
                request.Headers.Add("X-Lefteria-Admin","1");
                request.Headers.Add("Cookie",login.Cookie);
                request.Headers.Add("If-Match","\"1\"");
                using var removed=await client.SendAsync(request);
                var body=await ExpectJsonAsync(removed,200);
                Require(body.GetProperty("revision").GetInt32()==2&&
                    !body.GetProperty("has_photo").GetBoolean(),
                    "Coach portrait removal did not advance its exact revision.");
            }
            await database.VerifyRetainedAcademyPhotoAsync(new AcademyCoachPortraitTerritory());
            await database.VerifyRetainedAcademyPhotoAsync(new AdminAcademyStaffPrivatePortraits());
            using(var gone=await GetAsync(client,path,login.Cookie))
            {
                await ExpectStatusAsync(gone,404);
                Require(gone.Headers.TryGetValues("X-Photo-Revision",out var values)&&values.Single()=="2",
                    "Coach portrait removal did not preserve the new revision.");
            }

            var manager=await database.SeedAsync(role:"manager",organizations:["lefteria_fc","lefteria_fc_academy"]);
            using var managerClient=Client();
            var managerLogin=await LoginAsync(managerClient,manager);
            using(var denied=await GetAsync(managerClient,path,managerLogin.Cookie))
                await ExpectJsonAsync(denied,403,"not_authorized");
            using(var wrongOwner=await GetAsync(managerClient,
                "/api/admin/football/coaches/"+Uri.EscapeDataString(coaches.Coach1)+"/photo?organization_id=lefteria_fc",
                managerLogin.Cookie))
                await ExpectJsonAsync(wrongOwner,400,"academy_coach_photo_invalid_scope");

            var topology=await database.SeedAnnouncementTerritoriesAsync(audience,manager);
            try
            {
                async Task Denied(long revision)
                {
                    using var read=await GetAsync(managerClient,path,managerLogin.Cookie);
                    await ExpectJsonAsync(read,403,"not_authorized");
                    using var write=await UploadAcademyCoachPhotoAsync(
                        managerClient,managerLogin.Cookie,path,revision,FixturePhoto(SKColors.Blue));
                    await ExpectJsonAsync(write,403,"not_authorized");
                    using var request=new HttpRequestMessage(HttpMethod.Delete,path)
                        {Content=new StringContent("{}",Encoding.UTF8,"application/json")};
                    request.Headers.Add("Origin",WebAdminApplicationFactory.Origin);
                    request.Headers.Add("X-Lefteria-Admin","1");
                    request.Headers.Add("Cookie",managerLogin.Cookie);
                    request.Headers.Add("If-Match",$"\"{revision}\"");
                    using var clear=await managerClient.SendAsync(request);
                    await ExpectJsonAsync(clear,403,"not_authorized");
                }

                // Group1 is a staff assignment. Group2 is a designated coach link.
                // The manager initially controls only Group2.
                await Denied(2);
                await database.GrantAnnouncementCityAsync(manager,topology);
                using var saved=await UploadAcademyCoachPhotoAsync(
                    managerClient,managerLogin.Cookie,path,2,FixturePhoto(SKColors.Green));
                await ExpectJsonAsync(saved,200);
                using var allowed=await GetAsync(managerClient,path,managerLogin.Cookie);
                await ExpectStatusAsync(allowed,200);
                var retained=await allowed.Content.ReadAsByteArrayAsync();
                Require(retained.Length>8,"Expected a saved coach photo.");
                await database.VerifyRetainedAcademyPhotoAsync(new AcademyCoachPortraitTerritory());
                foreach(var city in new[]{false,true})
                {
                    await database.SetCoachTerritoryActiveAsync(manager,topology,city,false);
                    try { await Denied(3); }
                    finally { await database.SetCoachTerritoryActiveAsync(manager,topology,city,true); }
                    using var intact=await GetAsync(managerClient,path,managerLogin.Cookie);
                    await ExpectStatusAsync(intact,200);
                    Require(intact.Headers.TryGetValues("X-Photo-Revision",out var versions)&&versions.Single()=="3"&&
                        (await intact.Content.ReadAsByteArrayAsync()).AsSpan().SequenceEqual(retained),
                        "A denied coach change altered the private portrait or revision.");
                }
            }
            finally { await database.CleanupAnnouncementTerritoriesAsync(manager,topology); }
        }
        finally
        {
            if(coaches is not null)await database.CleanupCoachesAsync(coaches);
            await database.CleanupAudienceAsync(audience);
        }
    }
}
