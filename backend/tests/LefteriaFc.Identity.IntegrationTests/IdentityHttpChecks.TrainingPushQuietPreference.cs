using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LefteriaFc.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private const string TrainingPushQuietHours="/api/mobile/hub/football-iq/passing/material/push-quiet-hours";
    private const string TrainingPushConsent="/api/mobile/hub/football-iq/passing/material/push-preference";

    private static async Task<JsonElement> QuietPreference(HttpClient client,object request,int status)
    {
        using var response=await client.PostAsJsonAsync(TrainingPushQuietHours,request);
        Check.True(response.Headers.CacheControl is {NoStore:true,Private:true},"Quiet-hours response must be private and non-cacheable.");
        return await ExpectAsync(response,status);
    }

    private static void QuietProjection(JsonElement response,bool configured)
    {
        string[] fields=configured?["configured","timezone_name","quiet_start_minute","quiet_end_minute"]:["configured"];
        Check.True(response.EnumerateObject().Select(x=>x.Name).Order().SequenceEqual(fields.Order())&&
            response.GetProperty("configured").GetBoolean()==configured,"Quiet-hours response leaked extra fields or reported wrong configuration.");
    }

    private async Task CheckTrainingPushQuietPreferenceAsync(HttpClient client,Guid academyIdentity,Guid otherIdentity)
    {
        await using var db=database.CreateContext();
        var ownDevice=Guid.NewGuid();var foreignDevice=Guid.NewGuid();
        static string Hash(string value)=>Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        var ownEndpoint="https://fcm.googleapis.com/fcm/send/ci-"+ownDevice.ToString("N");
        var foreignEndpoint="https://fcm.googleapis.com/fcm/send/ci-"+foreignDevice.ToString("N");
        var hash=Hash(ownEndpoint);var foreignHash=Hash(foreignEndpoint);
        var read=new{hash,operation="read"};
        var clear=new{hash,operation="clear"};
        var set=new{hash,operation="set",timezone_name="Asia/Nicosia",quiet_start_minute=1320,quiet_end_minute=420};
        var original=client.DefaultRequestHeaders.Authorization;
        try
        {
            // HTTP requests use separate runtime-role connections, so owner
            // fixture inserts must commit before requests can see them.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO club.mobile_push_subscriptions(id,identity_id,endpoint_hash,endpoint,p256dh,auth_secret)
                VALUES({ownDevice},{academyIdentity},{hash},{ownEndpoint},repeat('a',87),repeat('b',22)),
                      ({foreignDevice},{otherIdentity},{foreignHash},{foreignEndpoint},repeat('c',87),repeat('d',22))
                """);
            await QuietPreference(client,read,403);
            var consent=await PostAsync(client,TrainingPushConsent,new{endpoint_hash=hash,enabled=true},200);
            Check.True(consent.GetProperty("enabled").GetBoolean(),"Synthetic Academy device did not opt in.");
            QuietProjection(await QuietPreference(client,read,200),false);
            await QuietPreference(client,new{hash=foreignHash,operation="read"},403);
            await QuietPreference(client,new{hash=foreignHash,operation="clear"},403);
            await QuietPreference(client,new{hash,operation="read",timezone_name=(string?)null},422);
            await QuietPreference(client,new{hash,operation="set",timezone_name="Asia/Nicosia",quiet_start_minute=420,quiet_end_minute=420},422);
            await QuietPreference(client,new{hash,operation="set",timezone_name="Asia/Nicosia",quiet_start_minute=-1,quiet_end_minute=1440},422);
            await QuietPreference(client,new{hash,operation="set",timezone_name="Not/A_Zone",quiet_start_minute=1320,quiet_end_minute=420},422);
            await QuietPreference(client,new{hash,operation="set",timezone_name="Asia/Nicosia",quiet_start_minute=1320},422);
            await QuietPreference(client,new{hash,operation="read",device_id=ownDevice},422);
            await QuietPreference(client,new{hash,operation="enable"},422);
            // There is no material published or assignment issued at this point.
            var result=await QuietPreference(client,set,200);
            QuietProjection(result,true);
            Check.True(result.GetProperty("timezone_name").GetString()=="Asia/Nicosia"&&
                result.GetProperty("quiet_start_minute").GetInt32()==1320&&result.GetProperty("quiet_end_minute").GetInt32()==420,
                "Quiet-hours effect differed from the explicit overnight window.");
            Check.True(JsonElement.DeepEquals(result,await QuietPreference(client,read,200)),"Read did not return the saved overnight policy.");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_material_push_preferences SET generation=generation+1 WHERE subscription_id={ownDevice}
                """);
            await QuietPreference(client,read,403);
            await QuietPreference(client,clear,403);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_material_push_preferences SET generation=generation-1 WHERE subscription_id={ownDevice}
                """);
            Check.True(JsonElement.DeepEquals(result,await QuietPreference(client,read,200)),"Stale generation changed the current policy.");
            var parentPhone=database.NewPhone();
            await database.SeedIdentityAsync(parentPhone,MobileRole.Parent);
            var parent=await LoginAsync(client,parentPhone,"parent");
            Check.True(parent.GetProperty("role").GetString()=="parent","Parent denial fixture is not authenticated as Parent.");
            await QuietPreference(client,read,403);
            client.DefaultRequestHeaders.Authorization=original;
            var disabled=await PostAsync(client,TrainingPushConsent,new{endpoint_hash=hash,enabled=false},200);
            Check.True(!disabled.GetProperty("enabled").GetBoolean(),"Synthetic Academy device did not opt out.");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE club.mobile_push_subscriptions SET revoked_at=clock_timestamp() WHERE id={ownDevice}
                """);
            await QuietPreference(client,read,403);
            QuietProjection(await QuietPreference(client,clear,200),false);
            QuietProjection(await QuietPreference(client,clear,200),false);
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT NOT EXISTS(SELECT 1 FROM hub.training_material_push_quiet_hours
                    WHERE device_kind='player' AND device_id={ownDevice}) AS "Value"
                """).SingleAsync(),"Clear after opt-out and revocation left the policy behind.");
        }
        finally
        {
            client.DefaultRequestHeaders.Authorization=original;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM hub.training_material_push_quiet_hours WHERE device_kind='player' AND device_id={ownDevice};
                DELETE FROM hub.training_material_push_preferences WHERE subscription_id IN ({ownDevice},{foreignDevice});
                DELETE FROM club.mobile_push_subscriptions WHERE id IN ({ownDevice},{foreignDevice});
                """);
        }
    }
}
