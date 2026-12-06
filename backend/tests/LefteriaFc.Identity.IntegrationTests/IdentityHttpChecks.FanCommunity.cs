using System.Net;
using System.Net.Http.Json;
using LefteriaFc.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task FanCommunityOwnersAsync()
    {
        const string path = "/api/mobile/fan-community/profile";
        using var owner = Client();
        using (var anonymous=await owner.GetAsync(path)) Check.Equal(HttpStatusCode.Unauthorized,anonymous.StatusCode,"Anonymous profile read succeeded.");
        var phone = database.NewPhone();
        var id = await database.SeedIdentityAsync(phone, MobileRole.Fan);
        var ownHandle = "supporter-" + id.ToString("N")[..12];
        await using (var db = database.CreateContext())
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.mobile_identities SET birthday=DATE '1984-05-12' WHERE id={id}");
        await LoginAsync(owner, phone, "fan");
        var initial = await ExpectAsync(await owner.GetAsync(path), 200);
        Check.Equal(0, initial.GetProperty("revision").GetInt32(), "Fresh profile has a revision.");
        Check.True(initial.GetProperty("can_use_cover").GetBoolean(), "Recorded adult fan cannot manage own cover.");
        var edit = new {expected_version=0,handle=ownHandle,display_name="Fan alias",bio="Club football",city="Limassol"};
        var saved = await ExpectAsync(await owner.PutAsJsonAsync(path,edit),200);
        Check.Equal(ownHandle,saved.GetProperty("handle").GetString(),"Handle did not persist.");
        await ExpectAsync(await owner.PutAsJsonAsync(path,edit),409);
        await ExpectAsync(await owner.PutAsJsonAsync(path,new {expected_version=1,handle="lefteria-fc",display_name="Official",bio="",city=""}),422);
        var png=AvatarImage(100,50,SKEncodedImageFormat.Png);
        using (var form=AvatarForm(png,"image/png"))
            await ExpectAsync(await owner.PostAsync(path+"/cover?version=1",form),200);
        using (var image=await owner.GetAsync(path+"/cover")) {
            Check.Equal(HttpStatusCode.OK,image.StatusCode,"Owner cannot read cover.");
            Check.True(image.Headers.CacheControl is {NoStore:true,Private:true},"Cover can be cached.");
            Check.Equal("image/jpeg",image.Content.Headers.ContentType?.MediaType,"Original cover format leaked.");
        }
        using var stranger=Client();
        var secondPhone=database.NewPhone();
        var secondId=await database.SeedIdentityAsync(secondPhone,MobileRole.Fan);
        await using(var db=database.CreateContext())
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.mobile_identities SET birthday=DATE '1980-03-16' WHERE id={secondId}");
        await LoginAsync(stranger,secondPhone,"fan");
        using (var absent=await stranger.GetAsync(path+"/cover")) Check.Equal(HttpStatusCode.NotFound,absent.StatusCode,"Another fan received a cover.");
        await ExpectAsync(await stranger.PutAsJsonAsync(path,edit),409);
        await database.SeedIdentityAsync(phone,MobileRole.Player);
        var restricted=await ExpectAsync(await owner.GetAsync(path),200);
        Check.True(!restricted.GetProperty("can_use_cover").GetBoolean(),"Fan role bypassed uncertain linked player age.");
        await ExpectAsync(await owner.GetAsync(path+"/cover"),403);
        using (var form=AvatarForm(png,"image/png"))
            await ExpectAsync(await owner.PostAsync(path+"/cover?version=2",form),403);
        var removed=await ExpectAsync(await owner.DeleteAsync(path+"/cover?version=2"),200);
        Check.True(!removed.GetProperty("has_cover").GetBoolean(),"Owner failed to remove a restricted cover.");
        using var parent=Client();
        var parentPhone=database.NewPhone();
        await database.SeedIdentityAsync(parentPhone,MobileRole.Parent);
        await LoginAsync(parent,parentPhone,"parent");
        await ExpectAsync(await parent.GetAsync(path),403);
    }
}
