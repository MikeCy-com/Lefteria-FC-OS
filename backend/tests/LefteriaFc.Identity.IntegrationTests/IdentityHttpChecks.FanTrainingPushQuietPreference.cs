using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LefteriaFc.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private const string FanTrainingPushQuietHours="/api/mobile/hub/football-iq/passing/material/fan-push-quiet-hours";
    private const string FanTrainingPushDevice="/api/mobile/hub/football-iq/passing/material/fan-push-device";

    private static string FanQuietHash(string endpoint)
        =>Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(endpoint)));

    private static async Task<JsonElement> FanQuietPreference(HttpClient client,object request,int status)
    {
        using var response=await client.PostAsJsonAsync(FanTrainingPushQuietHours,request);
        Check.True(response.Headers.CacheControl is {NoStore:true,Private:true},"Fan quiet-hours response must be private and non-cacheable.");
        return await ExpectAsync(response,status);
    }

    private static object FanQuietSet(string hash)=>new{hash,operation="set",timezone_name="Europe/London",
        quiet_start_minute=1320,quiet_end_minute=420};

    private async Task CheckFanTrainingPushQuietPreferenceAsync(HttpClient client,Guid fanIdentity,
        Guid fanSession,long fanGeneration,string endpoint,string foreignEndpoint)
    {
        await using var db=database.CreateContext();
        var hash=FanQuietHash(endpoint);var foreignHash=FanQuietHash(foreignEndpoint);
        var read=new{hash,operation="read"};
        var clear=new{hash,operation="clear"};
        var set=FanQuietSet(hash);
        var original=client.DefaultRequestHeaders.Authorization;

        // A genuine session of a different synthetic Fan owns the other row.
        // No paid subscription or provider call is needed to seed that row.
        try
        {
            var parentPhone=database.NewPhone();
            await database.SeedIdentityAsync(parentPhone,MobileRole.Parent);
            var parent=await LoginAsync(client,parentPhone,"parent");
            Check.Equal("parent",parent.GetProperty("role").GetString(),"Parent rejection fixture has the wrong role.");
            await FanQuietPreference(client,read,403);
            var foreignPhone=database.NewPhone();
            var foreignFan=await database.SeedIdentityAsync(foreignPhone,MobileRole.Fan);
            await LoginAsync(client,foreignPhone,"fan");
            var seeded=await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO hub.training_fan_material_push_devices
                  (identity_id,device_session_id,generation,endpoint_hash,endpoint)
                SELECT identity_id,device_session_id,generation,{foreignHash},{foreignEndpoint}
                FROM identity.training_mobile_sessions
                WHERE identity_id={foreignFan} AND revoked_at IS NULL
                """);
            Check.Equal(1,seeded,"Foreign Fan fixture must have one tracked device session.");
        }
        finally {client.DefaultRequestHeaders.Authorization=original;}

        await FanQuietPreference(client,read,403);
        async Task Register()
        {
            var device=await PostAsync(client,FanTrainingPushDevice,new{endpoint_hash=hash,enabled=true,endpoint},200);
            Check.True(device.GetProperty("enabled").GetBoolean(),"Synthetic Fan did not register a dedicated opted-in device.");
        }
        await Register();
        Check.True(await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT 1 FROM hub.training_fan_material_push_devices WHERE endpoint_hash={hash}
                AND identity_id={fanIdentity} AND device_session_id={fanSession} AND generation={fanGeneration})
              AND NOT EXISTS(SELECT 1 FROM club.mobile_push_subscriptions WHERE endpoint_hash={hash}) AS "Value"
            """).SingleAsync(),"Fan registration used the wrong session or the Academy announcement device store.");

        QuietProjection(await FanQuietPreference(client,read,200),false);
        await FanQuietPreference(client,new{hash=foreignHash,operation="read"},403);
        await FanQuietPreference(client,FanQuietSet(foreignHash),403);
        await FanQuietPreference(client,new{hash=foreignHash,operation="clear"},403);
        await FanQuietPreference(client,new{hash,operation="read",timezone_name=(string?)null},422);
        await FanQuietPreference(client,new{hash,operation="set",timezone_name="Europe/London",quiet_start_minute=420,quiet_end_minute=420},422);
        await FanQuietPreference(client,new{hash,operation="set",timezone_name="Not/A_Zone",quiet_start_minute=1320,quiet_end_minute=420},422);
        await FanQuietPreference(client,new{hash,operation="set",timezone_name="Europe/London",quiet_start_minute=1320},422);
        await FanQuietPreference(client,new{hash,operation="read",device_id=fanSession},422);
        // No Fan material or assignment exists at this point.
        var result=await FanQuietPreference(client,set,200);
        QuietProjection(result,true);
        Check.True(result.GetProperty("timezone_name").GetString()=="Europe/London"&&
            result.GetProperty("quiet_start_minute").GetInt32()==1320&&result.GetProperty("quiet_end_minute").GetInt32()==420,
            "Fan quiet hours did not echo the exact explicit overnight window.");
        Check.True(JsonElement.DeepEquals(result,await FanQuietPreference(client,read,200)),"Fan quiet-hours read did not return the saved policy.");

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE hub.training_fan_material_push_devices SET generation=generation+1 WHERE endpoint_hash={hash}
            """);
        await FanQuietPreference(client,read,403);
        await FanQuietPreference(client,clear,403);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE hub.training_fan_material_push_devices SET generation=generation-1 WHERE endpoint_hash={hash}
            """);
        Check.True(JsonElement.DeepEquals(result,await FanQuietPreference(client,read,200)),"Stale generation changed the current Fan policy.");

        var disabled=await PostAsync(client,FanTrainingPushDevice,new{endpoint_hash=hash,enabled=false,endpoint=(string?)null},200);
        Check.True(!disabled.GetProperty("enabled").GetBoolean(),"Synthetic Fan did not opt out.");
        await FanQuietPreference(client,read,403);
        await FanQuietPreference(client,set,403);
        QuietProjection(await FanQuietPreference(client,clear,200),false);
        await Register();
        QuietProjection(await FanQuietPreference(client,read,200),false);
        // Recreate the policy to verify authorized removal after the fixture's
        // real payment refund, before its tracked Fan session is rotated.
        QuietProjection(await FanQuietPreference(client,set,200),true);
    }

    private async Task CheckFanQuietAfterRefundAsync(HttpClient client,string hash)
    {
        await FanQuietPreference(client,new{hash,operation="read"},403);
        await FanQuietPreference(client,FanQuietSet(hash),403);
        QuietProjection(await FanQuietPreference(client,new{hash,operation="clear"},200),false);
        QuietProjection(await FanQuietPreference(client,new{hash,operation="clear"},200),false);
        await using var db=database.CreateContext();
        Check.True(await db.Database.SqlQuery<bool>($"""
            SELECT NOT EXISTS(SELECT 1 FROM hub.training_material_push_quiet_hours q
                JOIN hub.training_fan_material_push_devices d ON d.id=q.device_id AND q.device_kind='fan'
                WHERE d.endpoint_hash={hash}) AS "Value"
            """).SingleAsync(),"Fan clear after refund left the exact policy behind.");
    }
}
