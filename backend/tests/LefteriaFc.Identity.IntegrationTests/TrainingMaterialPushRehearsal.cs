using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class TrainingMaterialPushRehearsal
{
    private sealed record Lease(Guid QueueId,Guid Token);
    private enum FakeOutcome { Blocked,TransientFailure,Accepted }

    // No recipient, endpoint, payload, transport, configuration, or I/O.
    private sealed class MemoryWakeFake
    {
        public int Calls { get; private set; }
        public FakeOutcome Attempt()=>++Calls==1?FakeOutcome.TransientFailure:FakeOutcome.Accepted;
    }

    public static Task CheckAcademyAsync(LefteriaDbContext db,MobileSession actor,Guid assignment,Guid unit,Guid revision)
        =>CheckAsync(db,actor,assignment,unit,revision,null);

    public static Task CheckFanAsync(LefteriaDbContext db,MobileSession actor,Guid assignment,Guid unit,Guid revision,
        Func<Task> revokePaidEntitlement)
        =>CheckAsync(db,actor,assignment,unit,revision,revokePaidEntitlement
            ??throw new ArgumentNullException(nameof(revokePaidEntitlement)));

    private static async Task CheckAsync(LefteriaDbContext db,MobileSession actor,Guid assignment,Guid unit,Guid revision,
        Func<Task>? revokePaidEntitlement)
    {
        var fan=revokePaidEntitlement is not null;
        FixtureConfiguration.ValidateConnection(db.Database.GetConnectionString(),"lefteria_tests");
        Check.True(actor.Role==(fan?MobileRole.Fan:MobileRole.Player)&&actor.TrainingGeneration>0&&assignment!=Guid.Empty&&
            unit!=Guid.Empty&&revision!=Guid.Empty,"Rehearsal needs an exact tracked synthetic material target.");
        Task<T> Value<T>(FormattableString sql)=>db.Database.SqlQuery<T>(sql).SingleAsync();
        async Task<JsonElement> Json(FormattableString sql)
        {
            using var doc=JsonDocument.Parse(await Value<string>(sql));
            return doc.RootElement.Clone();
        }

        Check.True(await Value<bool>($"""
            SELECT (current_database()={FixtureConfiguration.ExpectedDatabase} AND host(inet_server_addr())='127.0.0.1'
                AND inet_server_port()={FixtureConfiguration.ExpectedPort} AND current_user='lefteria_tests') AS "Value"
            """),"Material push rehearsal refused a non-fixture server.");
        var fixtureTransaction=db.Database.CurrentTransaction;
        Check.True(fan==(fixtureTransaction is not null),
            "Fan rehearsal needs the existing rollback-only material fixture; Academy owns its disposable transaction.");
        await using var ownedTransaction=fan?null:await db.Database.BeginTransactionAsync();
        var tx=fixtureTransaction??ownedTransaction??throw new InvalidOperationException("Missing push rehearsal transaction.");
        const string fanSavepoint="fan_material_push_rehearsal";
        if(fan)await tx.CreateSavepointAsync(fanSavepoint);
        try
        {
            await db.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock(hashtextextended('training-material-push-scan',0))");
            Check.True(await Value<bool>($"""
                SELECT (NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE status='pending')
                  AND NOT EXISTS(SELECT 1 FROM hub.training_material_push_preferences WHERE enabled)
                  AND NOT EXISTS(SELECT 1 FROM hub.training_fan_material_push_devices WHERE endpoint IS NOT NULL)) AS "Value"
                """),"Rehearsal requires an isolated, empty candidate queue and device list.");
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE hub.training_material_push_scan_state SET player_after=NULL,fan_after=NULL,queue_after=NULL,claim_after=NULL WHERE singleton");

            var role=fan?"fan":"player";
            var actorId=actor.IdentityId;
            var sid=actor.DeviceSessionId;
            var generation=actor.TrainingGeneration;
            var phone=actor.NormalizedPhone;
            var expires=actor.ExpiresAt;
            // Fan authority requires its provider-shaped URL and matching hash
            // even in this fixture. Nothing opens it; the fake sees no URL.
            var fixtureAddress=(fan?"https://fcm.googleapis.com/fcm/send/ci-rehearsal-":"https://rehearsal.invalid/")+
                Guid.NewGuid().ToString("N");
            var hash=Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(fixtureAddress)));
            Guid device;
            Task<JsonElement> FanConsent(bool enabled)=>enabled
                ?Json($"""
                    SELECT hub.mobile_training_fan_material_push_registration({sid},{generation},{actorId},{phone},{role},
                        {expires},{hash},true,{fixtureAddress})::text AS "Value"
                    """)
                :Json($"""
                    SELECT hub.mobile_training_fan_material_push_registration({sid},{generation},{actorId},{phone},{role},
                        {expires},{hash},false,NULL::text)::text AS "Value"
                    """);
            if(fan)
            {
                Check.True((await FanConsent(true)).GetProperty("enabled").GetBoolean(),
                    "Synthetic reviewed paid Fan registration was refused.");
                device=await Value<Guid>($"""
                    SELECT id AS "Value" FROM hub.training_fan_material_push_devices
                    WHERE endpoint_hash={hash} AND identity_id={actorId} AND device_session_id={sid} AND generation={generation}
                    """);
                Check.True(!await Value<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM club.mobile_push_subscriptions WHERE endpoint_hash={hash}) AS "Value"
                    """),"Fan rehearsal used the club announcement subscription store.");
            }
            else
            {
                var registered=await Json($"""
                    SELECT club.save_mobile_push_subscription({actorId},{phone},{role},{expires},
                        {hash},{fixtureAddress},repeat('a',90),repeat('b',22))::text AS "Value"
                    """);
                Check.True(registered.GetProperty("subscribed").GetBoolean(),"Synthetic Academy registration was refused.");
                device=await Value<Guid>($"""
                    SELECT id AS "Value" FROM club.mobile_push_subscriptions WHERE endpoint_hash={hash} AND identity_id={actorId}
                    """);
                Check.True((await Consent(true)).GetProperty("enabled").GetBoolean(),"Synthetic educational opt-in was refused.");
            }
            Task<JsonElement> Consent(bool enabled)=>fan?FanConsent(enabled):Json($"""
                SELECT hub.mobile_training_material_push_preference({sid},{generation},{actorId},{phone},{role},
                    {expires},{hash},{enabled})::text AS "Value"
                """);
            Task<bool> Scan()=>Value<bool>($"""SELECT hub.scan_training_material_push(25) AS "Value" """);
            Check.True(await Scan(),"Synthetic scanner did not complete.");
            var queue=await Value<Guid>($"""
                SELECT id AS "Value" FROM hub.training_material_push_queue WHERE device_kind={role} AND device_id={device}
                  AND device_session_id={sid} AND generation={generation}
                  AND assignment_id={assignment} AND unit_version_id={unit} AND revision_id={revision} AND status='pending'
                """);
            async Task<Lease?> Claim()
            {
                var entries=await Json($"""
                    SELECT coalesce(jsonb_agg(to_jsonb(c)),'[]'::jsonb)::text AS "Value"
                    FROM hub.claim_training_material_push(25) c
                    """);
                if(entries.GetArrayLength()==0)return null;
                Check.Equal(1,entries.GetArrayLength(),"Rehearsal returned a foreign or duplicate lease.");
                var row=entries[0];
                Check.True(row.EnumerateObject().Select(p=>p.Name).ToHashSet().SetEquals(
                    new[]{"queue_id","lease_token","lease_until"}),"Lease projection included non-opaque fields.");
                var target=row.GetProperty("queue_id").GetGuid();
                var token=row.GetProperty("lease_token").GetGuid();
                Check.True(target==queue&&token!=Guid.Empty&&row.GetProperty("lease_until").GetDateTimeOffset()>DateTimeOffset.UtcNow,
                    "Lease did not match the live, exact synthetic target.");
                return new(target,token);
            }
            Task<int> Attempts()=>Value<int>($"""
                SELECT attempt_count AS "Value" FROM hub.training_material_push_queue WHERE id={queue}
                """);
            Task<string> Status()=>Value<string>($"""
                SELECT status AS "Value" FROM hub.training_material_push_queue WHERE id={queue}
                """);
            var minute=await Value<int>($"""
                SELECT (extract(hour FROM timezone('UTC',clock_timestamp()))::integer*60+
                    extract(minute FROM timezone('UTC',clock_timestamp()))::integer) AS "Value"
                """);
            async Task SetQuiet(int start,int end)
            {
                var window=fan?await Json($"""
                    SELECT hub.mobile_training_fan_material_push_quiet_preference({sid},{generation},{actorId},{phone},{role},
                      {expires},{hash},'set','UTC',{start},{end})::text AS "Value"
                    """):await Json($"""
                    SELECT hub.mobile_training_material_push_quiet_preference({sid},{generation},{actorId},{phone},{role},
                      {expires},{hash},'set','UTC',{start},{end})::text AS "Value"
                    """);
                Check.True(window.GetProperty("configured").GetBoolean(),"Synthetic quiet hours were not recorded.");
            }
            Check.True(await Claim() is null,"Missing quiet hours still issued a lease.");
            Check.Equal(0,await Attempts(),"Missing quiet hours consumed an attempt.");
            await SetQuiet((minute+1380)%1440,(minute+60)%1440);
            Check.True(await Claim() is null,"A quiet device still received a lease.");
            Check.Equal(0,await Attempts(),"Quiet hours consumed an attempt.");
            await SetQuiet((minute+60)%1440,(minute+120)%1440);
            var original=await Claim()??throw new InvalidOperationException("Eligible open target never received a lease.");

            var fake=new MemoryWakeFake();
            var finishes=0;
            async Task<FakeOutcome> Rehearse(Lease lease)
            {
                if(!await Value<bool>($"""
                    SELECT hub.may_dispatch_training_material_push({lease.QueueId},{lease.Token}) AS "Value"
                    """))return FakeOutcome.Blocked;
                var outcome=fake.Attempt();
                var receipt=outcome==FakeOutcome.Accepted?"complete":"retry";
                finishes++;
                Check.True(await Value<bool>($"""
                    SELECT hub.finish_training_material_push({lease.QueueId},{lease.Token},{receipt}) AS "Value"
                    """),"Synthetic fake outcome did not settle its exact lease.");
                return outcome;
            }
            async Task ProveBlocked(string checkpoint,Func<Task> invalidate,string expectedStatus)
            {
                await tx.CreateSavepointAsync(checkpoint);
                try
                {
                    await invalidate();
                    Check.Equal(FakeOutcome.Blocked,await Rehearse(original),"Invalidated lease reached the fake.");
                    Check.Equal(expectedStatus,await Status(),"Invalidated lease settlement status was incorrect.");
                    Check.Equal(0,fake.Calls,"A denied preflight invoked the fake.");
                    Check.Equal(0,finishes,"A denied preflight fabricated a finish.");
                }
                finally
                {
                    await tx.RollbackToSavepointAsync(checkpoint);
                    await tx.ReleaseSavepointAsync(checkpoint);
                }
            }
            await ProveBlocked("rehearsal_optout",async()=>
            {
                Check.True(!(await Consent(false)).GetProperty("enabled").GetBoolean(),"Synthetic opt-out was refused.");
            },"cancelled");
            await ProveBlocked("rehearsal_ack",async()=>
            {
                var ack=await Json($"""
                    SELECT hub.mobile_training_passing_material_acknowledgment({sid},{generation},{actorId},{phone},{role},
                        {expires},'acknowledge',{assignment},{unit},{revision})::text AS "Value"
                    """);
                Check.True(ack.GetProperty("acknowledged").GetBoolean(),"Synthetic pre-dispatch acknowledgment did not apply.");
            },"cancelled");
            await ProveBlocked("rehearsal_expiry",async()=>
            {
                Check.Equal(1,await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE hub.training_material_push_queue SET lease_until=clock_timestamp()-interval '1 second'
                    WHERE id={queue} AND lease_token={original.Token}
                    """),"Synthetic exact lease expiry fixture did not apply.");
            },"pending");
            await ProveBlocked("rehearsal_quiet",()=>SetQuiet((minute+1380)%1440,(minute+60)%1440),"pending");
            if(revokePaidEntitlement is not null)
                await ProveBlocked("rehearsal_fan_refund",revokePaidEntitlement,"cancelled");

            Check.Equal(FakeOutcome.TransientFailure,await Rehearse(original),"The first authorized fake attempt must be transient.");
            Check.True(await Value<bool>($"""
                SELECT EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE id={queue} AND status='pending'
                    AND attempt_count=1 AND lease_token IS NULL AND lease_until IS NULL
                    AND next_attempt_at>clock_timestamp()) AS "Value"
                """),"Transient fake failure did not preserve the pending item with backoff.");
            Check.True(await Claim() is null,"A retry attempted to claim before backoff elapsed.");
            Check.Equal(1,await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_material_push_queue SET next_attempt_at=clock_timestamp()-interval '1 second'
                WHERE id={queue} AND assignment_id={assignment} AND attempt_count=1 AND status='pending'
                """),"Fixture did not advance just the synthetic retry clock.");
            var retry=await Claim()??throw new InvalidOperationException("Synthetic retry was not leased after its backoff.");
            Check.True(retry.QueueId==original.QueueId&&retry.Token!=original.Token,"Retry did not get a fresh opaque token.");
            Check.Equal(FakeOutcome.Blocked,await Rehearse(original),"A stale original token reached the fake after retry.");
            Check.Equal(1,finishes,"Stale retry fabricated a finish.");
            Check.Equal(FakeOutcome.Accepted,await Rehearse(retry),"Authorized synthetic retry did not settle.");
            Check.Equal("completed",await Status(),"The accepted fake did not complete the exact row.");
            Check.Equal(2,await Attempts(),"The rehearsal consumed more than its two authorized attempts.");
            Check.Equal(FakeOutcome.Blocked,await Rehearse(retry),"Completed lease reached the fake twice.");
            Check.True(await Scan(),"Repeated synthetic scanner did not complete.");
            Check.Equal(1,await Value<int>($"""
                SELECT count(*)::integer AS "Value" FROM hub.training_material_push_queue
                WHERE device_kind={role} AND device_id={device} AND assignment_id={assignment} AND revision_id={revision}
                """),"Repeated scan duplicated an already completed material target.");
            Check.True(await Claim() is null,"Duplicate claim followed terminal completion.");
            Check.True(fake.Calls==2&&finishes==2,"The fake or finisher ran outside the two authorized attempts.");
        }
        finally
        {
            // Queue, cursor, fixture registration, preference, and all
            // temporary authority changes are rolled back, even on failure.
            if(fan)
            {
                await tx.RollbackToSavepointAsync(fanSavepoint);
                await tx.ReleaseSavepointAsync(fanSavepoint);
            }
            else await tx.RollbackAsync();
        }
    }
}
