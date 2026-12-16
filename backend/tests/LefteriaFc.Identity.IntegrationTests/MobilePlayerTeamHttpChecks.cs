using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task PlayerTeamHttpChecksAsync(AccountImportFixture accounts, HttpClient parent,
        HttpClient legacyPlayer, HttpClient coach, HttpClient management, HttpClient fan)
    {
        const string path="/api/mobile/player/teams";
        using var anonymous=Client();
        await CalendarRequestAsync(anonymous,HttpMethod.Get,path,null,401);
        foreach(var client in new[]{parent,legacyPlayer,coach,management,fan})
            await CalendarRequestAsync(client,HttpMethod.Get,path,null,403);
        using var host=factory.WithWebHostBuilder(builder=>builder.ConfigureAppConfiguration((_,config)=>
            config.AddInMemoryCollection(new Dictionary<string,string?>{["MobileAuth:TrainingSessionTrackingEnabled"]="true"})));
        using var player=host.CreateClient(new(){AllowAutoRedirect=false});
        var sequence=++clientSequence;database.TrackClient(sequence);
        player.DefaultRequestHeaders.Add("X-Identity-Test-Client",sequence.ToString());
        Guid? sid=null;
        try
        {
            var login=await LoginAsync(player,accounts.PlayerPhone,"player");
            sid=Claims(login.GetProperty("token").GetString()!).GetProperty("sid").GetGuid();
            var identity=accounts.Plan.Mobiles.Single(row=>row.Role=="player").Id;
            var directory=await CalendarRequestAsync(player,HttpMethod.Get,path,null,200);
            Check.Equal(identity,directory.GetProperty("identity_id").GetGuid(),"Player team actor mismatch.");
            Check.Equal(accounts.PlayerId,directory.GetProperty("player_id").GetString(),"Player team self binding mismatch.");
            Check.Equal(1,directory.GetProperty("teams").GetArrayLength(),"First Team player received another team's directory.");
            var team=directory.GetProperty("teams")[0];
            Check.Equal(accounts.TeamId,team.GetProperty("id").GetString(),"Wrong own team.");
            Check.Equal("team",team.GetProperty("kind").GetString(),"First Team used an Academy scope.");
            var detailPath=path+"/team/"+Uri.EscapeDataString(accounts.TeamId);
            var detail=await CalendarRequestAsync(player,HttpMethod.Get,detailPath,null,200);
            Check.Equal(identity,detail.GetProperty("identity_id").GetGuid(),"Unbound team detail.");
            Check.Equal(9,detail.EnumerateObject().Count(),"Unexpected own-team detail fields.");
            Check.True(detail.GetProperty("roster").EnumerateArray().Any(row=>row.GetProperty("id").GetString()==accounts.PlayerId),"Own roster omitted player.");
            Check.True(!detail.TryGetProperty("today_rsvps",out _)&&!detail.GetRawText().Contains("phone",StringComparison.OrdinalIgnoreCase),"Own team exposed private contact/RSVP data.");
            var ignored=await CalendarRequestAsync(player,HttpMethod.Get,path+"?player_id="+Uri.EscapeDataString(accounts.ChildId),null,200);
            Check.Equal(accounts.PlayerId,ignored.GetProperty("player_id").GetString(),"Unsigned player selector changed self authority.");
            await CalendarRequestAsync(player,HttpMethod.Get,path+"/academy_group/"+Uri.EscapeDataString(accounts.GroupId),null,403);
            await CalendarRequestAsync(player,HttpMethod.Get,path+"/invalid/"+Uri.EscapeDataString(accounts.TeamId),null,400);
            await using var db=database.CreateContext();
            var ownLink=await db.MobileRecordLinks.AsNoTracking().SingleAsync(row=>row.IdentityId==identity&&row.RecordId==accounts.PlayerId);
            await db.MobileRecordLinks.Where(row=>row.IdentityId==identity&&row.RecordId==accounts.PlayerId).ExecuteDeleteAsync();
            try
            {
                await CalendarRequestAsync(player,HttpMethod.Get,path,null,403);
                await CalendarRequestAsync(player,HttpMethod.Get,detailPath,null,403);
            }
            finally { db.ChangeTracker.Clear();db.MobileRecordLinks.Add(ownLink);await db.SaveChangesAsync(); }
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.training_mobile_sessions SET revoked_at=clock_timestamp() WHERE device_session_id={sid}");
            await CalendarRequestAsync(player,HttpMethod.Get,path,null,401);
        }
        finally
        {
            if(sid.HasValue)
            {
                await using var db=database.CreateContext();
                await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM identity.training_mobile_sessions WHERE device_session_id={sid.Value}");
            }
        }
    }
}
