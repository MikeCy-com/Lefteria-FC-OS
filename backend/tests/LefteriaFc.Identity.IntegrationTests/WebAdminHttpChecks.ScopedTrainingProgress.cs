using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task ConfiguredScopedTrainingProgressAsync()
    {
        var reviewer = await database.SeedAsync(role:"super_admin", organizations:["lefteria_fc_academy"]);
        var location = await database.SeedAsync(role:"manager", organizations:["lefteria_fc","lefteria_fc_academy"]);
        var city = await database.SeedAsync(role:"manager", organizations:["lefteria_fc_academy"]);
        var foreignCity = await database.SeedAsync(role:"manager", organizations:["lefteria_fc_academy"]);
        var coach = await database.SeedAsync(role:"coach", organizations:["lefteria_fc_academy"]);
        var unassigned = await database.SeedAsync(role:"coach", organizations:["lefteria_fc_academy"]);
        var roster = await database.SeedAudienceAsync();
        var topology = await database.SeedAnnouncementTerritoriesAsync(roster,location);
        var fixture = new WebAdminDatabaseFixture.ScopedProgressFixture();
        var config = factory.Services.GetRequiredService<IConfiguration>();
        var flags = new[]{"TrainingHub:DelegatedProgressEnabled","TrainingHub:DeliveryEnabled","TrainingHub:EnrollmentEnabled","TrainingHub:StaffReleaseAdminEnabled"};
        var previous = flags.Select(key=>config[key]).ToArray();
        string group = roster.Group2, child = roster.Player(6), sibling = roster.Player(7);
        using var client = Client();

        async Task Read(string cookie, string targetGroup, string targetPlayer, int expected, string? scope = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,$"/api/admin/hub/groups/{targetGroup}/players/{targetPlayer}/training-progress");
            request.Headers.Add("Cookie",cookie);
            using var response = await client.SendAsync(request);
            Require(response.Headers.CacheControl is {Private:true,NoStore:true}
                && response.Headers.Pragma.Any(x=>x.Name=="no-cache"),"Scoped progress caching policy changed.");
            var body = await ExpectJsonAsync(response,expected,expected==403?"scoped_training_progress_denied":null);
            if(expected==200)
                Require(JsonElement.DeepEquals(body,JsonSerializer.SerializeToElement(new{
                    organization_id="lefteria_fc_academy",player_id=child,group_id=group,status="available",scope,
                    released_units=1,completed_lessons=1,assessed_units=1,practice_units=0
                })),"Scoped progress must expose exactly nine count-only fields.");
            else
                Require(body.EnumerateObject().Count()==2&&!body.TryGetProperty("player_id",out _),
                    "Denied scoped progress leaked a projection.");
        }

        try
        {
            await database.GrantAnnouncementCityAsync(city,topology);
            await database.PrepareScopedProgressAsync(fixture,reviewer,coach,foreignCity,group,child,roster.Group1,sibling);
            foreach(var key in flags)config[key]="true";
            var reviewerCookie = (await LoginAsync(client,reviewer)).Cookie;
            using(var enable=Mutation("/api/admin/hub/training-staff-release",JsonContent.Create(new{
                operation="update",expected_revision=0,enabled=true,approval_reference=fixture.Approval,attested=true
            })))
            {
                enable.Headers.Add("Cookie",reviewerCookie);
                using var result=await client.SendAsync(enable);
                Require((await ExpectJsonAsync(result,200)).GetProperty("enabled").GetBoolean(),
                    "Fixture reviewed staff release was not enabled.");
            }
            var siteCookie = (await LoginAsync(client,location)).Cookie;
            var cityCookie = (await LoginAsync(client,city)).Cookie;
            var coachCookie = (await LoginAsync(client,coach)).Cookie;
            await Read(siteCookie,group,child,200,"location");
            await Read(cityCookie,group,child,200,"location");
            await Read(coachCookie,group,child,200,"group");
            await Read(siteCookie,roster.Group1,sibling,403);
            await Read((await LoginAsync(client,foreignCity)).Cookie,group,child,403);
            await Read((await LoginAsync(client,unassigned)).Cookie,group,child,403);
            await Read(coachCookie,group,sibling,403);
            await database.RevokeAnnouncementTerritoriesAsync(location,topology);
            await Read(siteCookie,group,child,403);
            await database.RevokeScopedProgressCoachAsync(fixture,coach,group);
            await Read(coachCookie,group,child,403);
            await Read(cityCookie,group,child,200,"location");
        }
        finally
        {
            for(var i=0;i<flags.Length;i++)config[flags[i]]=previous[i];
            await database.CleanupScopedProgressAsync(fixture,reviewer,city,coach,foreignCity,topology.City,roster.Group1,sibling);
            await database.CleanupAnnouncementTerritoriesAsync(location,topology);
            await database.CleanupAudienceAsync(roster);
        }
    }
}
