using System.Security.Cryptography;
using System.Text;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task RotationAlertChecksAsync(LefteriaDbContext db,CalendarDatabaseFixture input,Guid sid)
    {
        var match=input.Id("rotation-one");
        var session=await db.Database.SqlQuery<RotationTestSession>($"""
            SELECT identity_id AS "Actor", generation AS "Generation", expires_at AS "Expires"
              FROM identity.training_mobile_sessions WHERE device_session_id={sid}
            """).SingleAsync();
        var phone=input.Accounts.StaffPhone.Digits;
        var endpoint="https://fcm.googleapis.com/fcm/send/rotation-test-"+Guid.NewGuid().ToString("N");
        var hash=Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(endpoint)));
        await using var tx=await db.Database.BeginTransactionAsync();
        // The dated synthetic fixture is a match today only inside this test.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE club.calendar_items SET staff_day=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date,status='scheduled',rotation_finished_at=NULL
              WHERE kind='match' AND id={match}
            """);
        Task<bool> Device(string op)=>db.Database.SqlQuery<bool>($"""
            SELECT club.mobile_rotation_alert({sid},{session.Generation},{session.Actor},{phone},{session.Expires},
                {match},{op},{hash},{(op=="enable"?endpoint:null)}::text) AS "Value"
            """).SingleAsync();
        Task<Guid?> Claim()=>db.Database.SqlQuery<Guid?>($"""
            SELECT token AS "Value" FROM club.claim_rotation_alerts(10) WHERE endpoint_hash={hash}
            """).SingleOrDefaultAsync();
        Task<string> Take(Guid token)=>db.Database.SqlQuery<string>($"""
            SELECT coalesce(club.take_rotation_alert({hash},{token}),'') AS "Value"
            """).SingleAsync();
        Check.True(!await Device("status")&&await Device("enable")&&await Device("status"),"Device consent was not scoped to this coach.");
        const string periods = """[{"start_seconds":0},{"start_seconds":60},{"start_seconds":120}]""";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO club.match_rotation_clocks(match_id,host_id,status,version,duration_seconds,running_since,periods)
              VALUES({match},{input.Accounts.GroupId},'running',10,2700,clock_timestamp(),{periods}::jsonb)
              ON CONFLICT(match_id) DO UPDATE SET status='running',duration_seconds=2700,confirmed_step=0,
                accumulated=interval '0',running_since=EXCLUDED.running_since,periods=EXCLUDED.periods
            """);
        Check.True(await Claim()==null,"An alert was due before its step.");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.match_rotation_clocks SET running_since=clock_timestamp()-interval '90 seconds' WHERE match_id={match}");
        var token=await Claim()??throw new Exception("Missing due step.");
        Check.True(await Claim()==null,"Another worker leased the same step.");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.match_rotation_clocks SET status='paused',running_since=NULL WHERE match_id={match}");
        Check.Equal("",await Take(token),"Paused match sent a stale alert.");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.match_rotation_alert_devices SET after_time=clock_timestamp()-interval '1 second' WHERE endpoint_hash={hash}");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.match_rotation_clocks SET status='running',running_since=clock_timestamp()-interval '90 seconds' WHERE match_id={match}");
        token=await Claim()??throw new Exception("Missing resumed step.");
        Check.Equal(endpoint,await Take(token),"Authorized device lost its due alert.");
        Check.Equal("",await Take(token),"One step was dispatched twice.");
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT club.finish_rotation_alert({hash},{token},'accepted')");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.match_rotation_alert_devices SET after_time=clock_timestamp()-interval '1 second' WHERE endpoint_hash={hash}");
        Check.True(await Claim()==null,"Accepted substitution repeated before acknowledgment.");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.match_rotation_clocks SET confirmed_step=1,running_since=clock_timestamp()-interval '150 seconds' WHERE match_id={match}");
        token=await Claim()??throw new Exception("Missing second step.");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.training_mobile_sessions SET revoked_at=clock_timestamp() WHERE device_session_id={sid}");
        Check.Equal("",await Take(token),"Revoked coach session received a wake.");
        Check.True(!await db.Database.SqlQuery<bool>($"SELECT EXISTS(SELECT 1 FROM club.match_rotation_alert_devices WHERE endpoint_hash={hash}) AS \"Value\"").SingleAsync(),"Revoked device retained its private endpoint.");
        await tx.RollbackAsync();
    }

    private sealed record RotationTestSession(Guid Actor,long Generation,DateTimeOffset Expires);
}
