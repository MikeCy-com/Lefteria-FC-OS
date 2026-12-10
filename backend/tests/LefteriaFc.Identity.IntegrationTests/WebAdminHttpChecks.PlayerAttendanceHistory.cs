using System.Text.Json;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task PlayerAttendanceHistoryBoundaryAsync()
    {
        const string owner="lefteria_fc_academy";
        var fixture=await database.SeedAudienceAsync();
        string? readiness=null;
        try
        {
            readiness=await database.SeedPlayerAttendanceHistoryReadinessAsync();
            using var client=Client();
            var admin=await database.SeedAsync(role:"super_admin",organizations:[owner]);
            var manager=await database.SeedAsync(role:"manager",organizations:[owner]);
            var other=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc"]);
            var player=fixture.Player(7);
            string Path(string id,string org=owner)=>"/api/admin/academy/training/players/"+Uri.EscapeDataString(id)+
                "/history?organization_id="+org+"&start=2026-09-01&end=2026-11-30";
            var path=Path(player);
            using(var response=await client.GetAsync(path))await ExpectStatusAsync(response,401);
            var login=await LoginAsync(client,admin);
            var managerLogin=await LoginAsync(client,manager);
            var otherLogin=await LoginAsync(client,other);
            async Task<JsonElement> Read(string cookie,string target,int status)
            {
                using var response=await GetAsync(client,target,cookie);
                Require(response.Headers.CacheControl?.NoStore==true,"Private attendance must not be cached.");
                return await ExpectJsonAsync(response,status);
            }
            var empty=await Read(login.Cookie,path,200);
            Require(JsonElement.DeepEquals(empty,JsonSerializer.SerializeToElement(new{
                organization_id=owner,player_id=player,from="2026-09-01",to="2026-11-30",rows=Array.Empty<object>()
            })),"Unrecorded player must not receive invented attendance.");
            await Read(managerLogin.Cookie,path,403);
            await Read(otherLogin.Cookie,path,403);
            await Read(login.Cookie,Path(fixture.Player(1)),403);
            await Read(login.Cookie,Path(player,"lefteria_fc"),400);
            await Read(login.Cookie,path+"&organization_id="+owner,400);
            await Read(login.Cookie,path+"&extra=1",400);
            await Read(login.Cookie,path.Replace("2026-09-01","2024-01-01",StringComparison.Ordinal),400);
            await database.RevokeOrganizationAsync(admin,owner);
            await Read(login.Cookie,path,403);
        }
        finally
        {
            await database.CleanupPlayerAttendanceHistoryReadinessAsync(readiness);
            await database.CleanupAudienceAsync(fixture);
        }
    }
}
