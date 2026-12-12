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
            var manager=await database.SeedAsync(role:"manager",organizations:[owner,"lefteria_fc"]);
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
            if(readiness is null)
                throw new InvalidOperationException("Populated attendance checks require an owned disposable calendar import.");
            var topology=await database.SeedAnnouncementTerritoriesAsync(fixture,manager);
            try
            {
                await database.SeedPlayerAttendanceHistoryEvidenceAsync(fixture,readiness);
                try
                {
                    async Task ExpectRecorded(bool includeFormerGroup)
                    {
                        var rows=new List<object>{new{
                            event_id=fixture.Prefix+"-attendance-new",day="2026-11-09",title="CI RSVP only",
                            attendance=(string?)null,attendance_source="not_recorded",rsvp="going"
                        }};
                        if(includeFormerGroup)rows.Add(new{
                            event_id=fixture.Prefix+"-attendance-old",day="2026-11-08",title="CI former group",
                            attendance="absent",attendance_source="legacy_import",rsvp="going"
                        });
                        var history=await Read(login.Cookie,path,200);
                        Require(JsonElement.DeepEquals(history,JsonSerializer.SerializeToElement(new{
                            organization_id=owner,player_id=player,from="2026-09-01",to="2026-11-30",rows
                        })),"Expected only exact authorized recorded attendance and separate RSVP evidence.");
                    }
                    await ExpectRecorded(true);
                    await database.MoveAttendanceHistoryPlayerAsync(fixture);
                    await ExpectRecorded(true);
                    // The former session belongs exclusively to Group1; the player now belongs to Group2.
                    // Loss of the former location must suppress that session, not the current group's RSVP.
                    await database.SetAnnouncementSiteActiveAsync(topology.FirstLocation,false);
                    await ExpectRecorded(false);
                    await database.SetAnnouncementSiteActiveAsync(topology.FirstLocation,true);
                    await ExpectRecorded(true);
                    await Read(managerLogin.Cookie,path,403);
                    await Read(otherLogin.Cookie,path,403);
                    await database.RevokeOrganizationAsync(admin,owner);
                    await Read(login.Cookie,path,403);
                }
                finally
                {
                    await database.CleanupPlayerAttendanceHistoryEvidenceAsync(fixture,readiness);
                }
            }
            finally
            {
                await database.CleanupAnnouncementTerritoriesAsync(manager,topology);
            }
        }
        finally
        {
            await database.CleanupPlayerAttendanceHistoryReadinessAsync(readiness);
            await database.CleanupAudienceAsync(fixture);
        }
    }
}
