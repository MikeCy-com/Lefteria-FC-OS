using System.Text.Json;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class FanMaterialAuthorityFixture
{
    private const string Definition = """
      {"rule_version":1,"width":2400,"height":1600,"tick_limit":40,"move_speed":50,
       "pressure_speed":10,"ball_speed":400,"contact_radius":40,"initial_carrier":1,
       "actors":[{"id":1,"attacker":true,"start":{"x":300,"y":800}},
                 {"id":2,"attacker":true,"start":{"x":1500,"y":800}},
                 {"id":3,"attacker":true,"start":{"x":300,"y":1400}},
                 {"id":4,"attacker":false,"start":{"x":900,"y":800}}]}
      """;

    public sealed record SeededMaterial(Guid ScenarioVersion,string Title,string Body);

    private static async Task VerifyFixtureAsync(LefteriaDbContext db)
    {
        Check.True(await db.Database.SqlQuery<bool>($"""
            SELECT (current_database()={FixtureConfiguration.ExpectedDatabase} AND host(inet_server_addr())='127.0.0.1'
                AND inet_server_port()={FixtureConfiguration.ExpectedPort} AND current_user='lefteria_tests') AS "Value"
            """).SingleAsync(),"Fan material proof refused a non-fixture server.");
    }

    public static async Task<SeededMaterial> SeedAsync(LefteriaDbContext db,MobileSession actor,Guid learner,Guid assignment,
        Guid unit,Guid owner,string adminDigest,int policy,Guid scenario,Guid article,Guid revision,Guid brief,
        string? academyPosition=null)
    {
        FixtureConfiguration.ValidateConnection(db.Database.GetConnectionString(),"lefteria_tests");
        var academy=academyPosition is not null;
        Check.True(actor.Role==(academy?MobileRole.Player:MobileRole.Fan)&&actor.TrainingGeneration>0&&learner!=Guid.Empty&&
            assignment!=Guid.Empty&&unit!=Guid.Empty&&owner!=Guid.Empty&&scenario!=Guid.Empty&&
            article!=Guid.Empty&&revision!=Guid.Empty&&brief!=Guid.Empty,
            "Fan material proof needs a tracked synthetic Fan and preallocated fixture IDs.");

        Task<T> Value<T>(FormattableString sql)=>db.Database.SqlQuery<T>(sql).SingleAsync();
        async Task<JsonElement> Query(FormattableString sql)
        {
            using var doc=JsonDocument.Parse(await Value<string>(sql));
            return doc.RootElement.Clone();
        }

        await using var tx=await db.Database.BeginTransactionAsync();
        await VerifyFixtureAsync(db);
        var role=academy?"player":"fan";
        var band=academy?"U18":"U12";
        var position=academyPosition??"all";
        var minimumAge=academy?17:11;
        var maximumAge=academy?18:12;
        var sid=actor.DeviceSessionId;
        var generation=actor.TrainingGeneration;
        var identity=actor.IdentityId;
        var phone=actor.NormalizedPhone;
        var expires=actor.ExpiresAt;
        var enrollment=await Query($"""
            SELECT hub.read_training_enrollment({sid},{generation},{identity},{phone},{role},{expires})::text AS "Value"
            """);
        Check.True(enrollment.GetProperty("status").GetString()=="enrolled"&&
            enrollment.GetProperty("learner_id").GetGuid()==learner&&
            enrollment.GetProperty("policy_version").GetInt32()==policy&&
            enrollment.GetProperty("age_band").GetString()==band&&
            enrollment.GetProperty("verified_position").GetString()==position&&
            !enrollment.GetProperty("classification_changed").GetBoolean(),
            "Positive rehearsal must use the current reviewed paid Fan, not another track or prepared scope.");

        var prepared=await Query($"""
            SELECT hub.admin_review_training_passing_scenario({adminDigest},'prepare',{scenario},0,{policy},
                {band},'el',{position},'Synthetic Fan passing space','Find the free player',{Definition}::jsonb,
                NULL,NULL,NULL,NULL,NULL)::text AS "Value"
            """);
        var scenarioVersion=prepared.GetProperty("version_id").GetGuid();
        var fingerprint=prepared.GetProperty("fingerprint").GetString()!;
        await Query($"""
            SELECT hub.admin_review_training_passing_scenario({adminDigest},'approve',{scenario},1,
                NULL,NULL,NULL,NULL,NULL,NULL,NULL,{fingerprint},{Guid.NewGuid()},{Guid.NewGuid()},
                'Synthetic Fan rehearsal review',true)::text AS "Value"
            """);
        await Query($"""
            SELECT hub.admin_map_training_passing_unit({adminDigest},{unit},{scenarioVersion},{Guid.NewGuid()},true)::text AS "Value"
            """);

        Task<JsonElement> Recommendation()=>Query($"""
            SELECT hub.read_training_passing_recommendation({sid},{generation},{identity},{phone},{role},{expires})::text AS "Value"
            """);
        Task<JsonElement> Material()=>Query($"""
            SELECT hub.read_training_passing_material({sid},{generation},{identity},{phone},{role},{expires})::text AS "Value"
            """);
        if(!academy)
        {
            // A paid, currently reviewed Fan must not see the Academy fence,
            // even when an enabled Academy review is itself unusable.
            Check.True(!await Value<bool>($"""
                SELECT academy_youth_cutoff_enabled AS "Value" FROM hub.training_delivery_release
                  WHERE singleton AND approved_by={owner}
                """),"Synthetic paid Fan fixture needs its original default-off Academy cutoff.");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
                  academy_youth_cutoff_approved_by={owner},academy_youth_cutoff_approved_at=clock_timestamp()+interval '1 hour'
                WHERE singleton AND approved_by={owner}
                """);
        }
        for(var i=0;i<2;i++)
        {
            await db.Database.ExecuteSqlRawAsync("SET LOCAL ROLE lefteria_identity_tests_app");
            var issued=await Query($"""
                SELECT hub.mobile_training_passing_game({sid},{generation},{identity},{phone},{role},{expires},'start',
                    {assignment},{unit},{Guid.NewGuid()},NULL)::text AS "Value"
                """);
            await db.Database.ExecuteSqlRawAsync("RESET ROLE");
            Check.True(issued.GetProperty("status").GetString()=="issued"&&
                issued.GetProperty("scenario_version_id").GetGuid()==scenarioVersion&&
                issued.GetProperty("fingerprint").GetString()==fingerprint,
                "Native practice must issue the exact reviewed Fan scenario before any synthetic aggregate.");
            var run=issued.GetProperty("run_id").GetGuid();

            // Trusted-owner test input only, bounded by the native
            // issuance and record authority. No arbitrary mobile score or
            // synthetic learner record: use this real, scoped test run.
            const int ticks=20;
            await db.Database.ExecuteSqlRawAsync("SELECT pg_sleep(2.05)");
            var digest=new string(i==0?'c':'d',64);
            var recorded=await Query($"""
                SELECT hub.record_training_passing_result({sid},{generation},{identity},{phone},{role},{expires},
                    {assignment},{unit},{run},{scenarioVersion},{fingerprint},{digest},1,{ticks},5,4,1,5,8)::text AS "Value"
                """);
            Check.True(recorded.GetProperty("status").GetString()=="completed"&&
                recorded.GetProperty("run_id").GetGuid()==run,"Native trusted record did not bind the synthetic aggregate.");
            var recommendation=await Recommendation();
            Check.Equal(i==0?"no_repeated_difficulty":"optional_practice",recommendation.GetProperty("status").GetString(),
                "The reviewed Fan material requires two comparable substantial samples.");
            if(i==1)
                Check.True(recommendation.GetProperty("assignment_id").GetGuid()==assignment&&
                    recommendation.GetProperty("unit_version_id").GetGuid()==unit&&
                    recommendation.GetProperty("scenario_version_id").GetGuid()==scenarioVersion&&
                    recommendation.GetProperty("focus").GetString()=="passing_decisions",
                    "Fan practice recommendations crossed the exact reviewed scope.");
        }
        if(!academy)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=false,
                  academy_youth_cutoff_approved_by=NULL,academy_youth_cutoff_approved_at=NULL
                WHERE singleton AND approved_by={owner}
                """);
        }
        Check.Equal("no_material",(await Material()).GetProperty("status").GetString(),
            "Difficulty evidence alone must not authorize supplemental material.");

        var title=academy?"Synthetic Academy passing guidance":"Synthetic Fan passing guidance";
        const string body="Look up and check the available passing lanes. Notice how the free player's movement opens a second option before you pass.";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO hub.content(id,organization_id,kind,status,title,audience_parent,audience_player,age_min,age_max,
                provenance,approved_by,approved_at,published_at)
            VALUES({article},'lefteria_fc_academy','article','published',{title},false,true,{minimumAge},{maximumAge},
                'ai',{owner},clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day')
            """);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
            VALUES({revision},{article},1,{body},'passed','passed')
            """);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO hub.ai_education_briefs(id,organization_id,requested_by,audience,age_min,age_max,topic,language,
                status,attempts,completed_at,content_id)
            VALUES({brief},'lefteria_fc_academy',{owner},'player',{minimumAge},{maximumAge},'passing_decisions','el','completed',1,clock_timestamp(),{article})
            """);
        Check.Equal("no_material",(await Material()).GetProperty("status").GetString(),
            "Unreviewed Fan lesson-band content must not enter the rehearsal.");
        await Query($"""
            SELECT hub.admin_manage_training_lesson_band({adminDigest},'approve',{article},{policy},{band},'el',
                {revision},1,0,'passing','Synthetic Fan rehearsal material review',true)::text AS "Value"
            """);
        var material=await Material();
        Check.True(material.GetProperty("status").GetString()=="optional_material"&&
            material.GetProperty("assignment_id").GetGuid()==assignment&&material.GetProperty("unit_version_id").GetGuid()==unit&&
            material.GetProperty("scenario_version_id").GetGuid()==scenarioVersion&&material.GetProperty("content_id").GetGuid()==article&&
            material.GetProperty("revision_id").GetGuid()==revision,"Approved Fan material was not the exact synthetic current target.");
        var unread=await Query($"""
            SELECT hub.mobile_training_passing_material_acknowledgment({sid},{generation},{identity},{phone},{role},
                {expires},'read',NULL,NULL,NULL)::text AS "Value"
            """);
        Check.True(unread.GetProperty("status").GetString()=="available"&&unread.EnumerateObject().Count()==5&&
            unread.GetProperty("assignment_id").GetGuid()==assignment&&unread.GetProperty("unit_version_id").GetGuid()==unit&&
            unread.GetProperty("revision_id").GetGuid()==revision&&!unread.GetProperty("acknowledged").GetBoolean(),
            "Fan rehearsal needs a real unread current reviewed target.");
        // The synthetic evidence and exact review are now visible to the
        // real app-role HTTP requests; outer fixture cleanup owns these IDs.
        await tx.CommitAsync();
        return new(scenarioVersion,title,body);
    }

    public static async Task RehearseAsync(LefteriaDbContext db,MobileSession actor,Guid assignment,Guid unit,Guid revision,
        string earlierOwnHash,string earlierForeignHash,Func<Task> revokePaidEntitlement)
    {
        FixtureConfiguration.ValidateConnection(db.Database.GetConnectionString(),"lefteria_tests");
        Check.True(actor.Role==MobileRole.Fan&&actor.TrainingGeneration>0&&assignment!=Guid.Empty&&
            unit!=Guid.Empty&&revision!=Guid.Empty&&earlierOwnHash!=earlierForeignHash,
            "Fan rehearsal needs exact synthetic Fan bindings and one current reviewed item.");

        await using var tx=await db.Database.BeginTransactionAsync();
        try
        {
            await VerifyFixtureAsync(db);
            var identity=actor.IdentityId;
            var sid=actor.DeviceSessionId;
            var generation=actor.TrainingGeneration;
            // This earlier HTTP quiet-hours fixture intentionally leaves two
            // synthetic registrations for its later post-refund checks.
            // Suspend only those exact rows during the rollback-only rehearsal.
            Check.Equal(2,await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_fan_material_push_devices d SET endpoint=NULL
                WHERE d.endpoint IS NOT NULL AND (
                    (d.endpoint_hash={earlierOwnHash} AND d.identity_id={identity}
                        AND d.device_session_id={sid} AND d.generation={generation})
                    OR (d.endpoint_hash={earlierForeignHash} AND d.identity_id<>{identity}
                        AND EXISTS(SELECT 1 FROM identity.training_mobile_sessions s
                            WHERE s.device_session_id=d.device_session_id AND s.generation=d.generation
                              AND s.identity_id=d.identity_id AND s.revoked_at IS NULL)))
                """),"Did not isolate the two earlier synthetic Fan registrations.");

            await TrainingMaterialPushRehearsal.CheckFanAsync(db,actor,assignment,unit,revision,revokePaidEntitlement);
        }
        finally
        {
            await tx.RollbackAsync();
        }
    }
}
