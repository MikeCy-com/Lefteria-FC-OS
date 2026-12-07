using System.Net;
using System.Net.Http.Json;
using LefteriaFc.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task FanCommunityPostsAsync()
    {
        const string root="/api/mobile/fan-community/posts";
        using var host=factory.WithWebHostBuilder(builder=>builder.ConfigureAppConfiguration((_,config)=>
            config.AddInMemoryCollection(new Dictionary<string,string?>{["MobileAuth:TrainingSessionTrackingEnabled"]="true"})));
        async Task<HttpClient> NewFan()
        {
            var client=host.CreateClient(new(){AllowAutoRedirect=false});
            var index=++clientSequence;
            database.TrackClient(index);
            client.DefaultRequestHeaders.Add("X-Identity-Test-Client",index.ToString());
            var phone=database.NewPhone();
            var fan=await database.SeedIdentityAsync(phone,MobileRole.Fan);
            await using(var db=database.CreateContext())
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.mobile_identities SET birthday=DATE '1984-05-12' WHERE id={fan}");
            await LoginAsync(client,phone,"fan");
            return client;
        }
        using var owner=await NewFan();
        using var other=await NewFan();
        var id=Guid.NewGuid();
        var path=root+"/"+id;
        var create=new {body="Λεμεσός #Matchday #matchday",expected_version=0};
        var own=await ExpectAsync(await owner.PutAsJsonAsync(path,create),200);
        Check.Equal("private",own.GetProperty("audience").GetString(),"Unexpected audience.");
        Check.Equal(1,own.GetProperty("tags").GetArrayLength(),"Tags were not deduplicated.");
        Check.Equal("matchday",own.GetProperty("tags")[0].GetString(),"Incorrect tag.");
        await ExpectAsync(await owner.PutAsJsonAsync(path,create),200);
        var page=await ExpectAsync(await owner.GetAsync(root+"?tag=MATCHDAY"),200);
        Check.Equal(id,page.GetProperty("items")[0].GetProperty("id").GetGuid(),"Hashtag view missed the owner's post.");
        var strangers=await ExpectAsync(await other.GetAsync(root+"?tag=matchday"),200);
        Check.Equal(0,strangers.GetProperty("items").GetArrayLength(),"A private post leaked through hashtag search.");
        await ExpectAsync(await other.GetAsync(path),404);
        await ExpectAsync(await other.PutAsJsonAsync(path,new{body="foreign edit",expected_version=1}),404);
        await ExpectAsync(await owner.PutAsJsonAsync(path,new{body="changed #Club",expected_version=1}),200);
        await ExpectAsync(await owner.PutAsJsonAsync(path,new{body="stale",expected_version=1}),409);
        var blank=await ExpectAsync(await owner.GetAsync(root+"?tag=matchday"),200);
        Check.Equal(0,blank.GetProperty("items").GetArrayLength(),"The old hashtag survived an edit.");
        var image=path+"/images/1";
        using(var form=AvatarForm(AvatarImage(160,80,SKEncodedImageFormat.Png),"image/png"))
            await ExpectAsync(await owner.PostAsync(image+"?version=2",form),200);
        using(var received=await owner.GetAsync(image))
        {
            Check.Equal(HttpStatusCode.OK,received.StatusCode,"Cannot read private post image.");
            Check.True(received.Headers.CacheControl is {NoStore:true,Private:true},"Private image can be cached.");
            Check.Equal("image/jpeg",received.Content.Headers.ContentType?.MediaType,"Unexpected image format.");
        }
        using(var denied=await other.GetAsync(image))
            Check.Equal(HttpStatusCode.NotFound,denied.StatusCode,"A different fan can read a private image.");
        await ExpectAsync(await owner.DeleteAsync(path+"?version=2"),409);
        await ExpectAsync(await owner.DeleteAsync(path+"?version=3"),200);
        await ExpectAsync(await owner.GetAsync(path),404);
        using(var deleted=await owner.GetAsync(image))
            Check.Equal(HttpStatusCode.NotFound,deleted.StatusCode,"A deleted post still serves its image.");
    }
}
