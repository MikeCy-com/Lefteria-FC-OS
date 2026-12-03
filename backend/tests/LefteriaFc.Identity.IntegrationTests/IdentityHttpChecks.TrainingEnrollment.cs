using System.Net.Http.Headers;
using System.Text.Json;
using LefteriaFc.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task TrainingEnrollmentAcceptanceAsync()
    {
        using var tracked=factory.WithWebHostBuilder(builder=>
            builder.ConfigureAppConfiguration((_,configuration)=>configuration.AddInMemoryCollection(
                new Dictionary<string,string?>{
                    ["MobileAuth:TrainingSessionTrackingEnabled"]="true",
                    ["TrainingHub:EnrollmentEnabled"]="true",
                    ["TrainingHub:FanEnrollmentEnabled"]="true",
                    ["TrainingHub:DeliveryEnabled"]="true"
                })));
        using var client=tracked.CreateClient(new(){AllowAutoRedirect=false});
        var number=++clientSequence;
        database.TrackClient(number);
        client.DefaultRequestHeaders.Add("X-Identity-Test-Client",number.ToString());
        var phone=database.NewPhone();
        var playerIdentity=await database.SeedIdentityAsync(phone,MobileRole.Player);
        var fanIdentity=await database.SeedIdentityAsync(phone,MobileRole.Fan);
        var owner=Guid.NewGuid();
        var city=Guid.NewGuid();var site=Guid.NewGuid();var scope=Guid.NewGuid();
        var player="ci-training-player-"+Guid.NewGuid().ToString("N");
        var group="ci-training-group-"+Guid.NewGuid().ToString("N");
        var payment=Guid.NewGuid();var subscription=Guid.NewGuid();
        var digest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var adminDigest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var rosterDigest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var staffDigest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var accountDigest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var sourceCommit=new string('a',40);
        var order="LFC"+payment.ToString("N")[..27];
        var capture=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
        var reviewCase=Guid.NewGuid();
        const int version=987654321;
        const string endpoint="/api/mobile/hub/training-enrollment";
        await using var db=database.CreateContext();
        // The runner verified both connections against the exact localhost
        // disposable fixture. Never switch off a real club's policy.
        Check.True(!await db.Database.SqlQueryRaw<bool>("SELECT EXISTS(SELECT 1 FROM hub.training_age_policies WHERE enabled) AS \"Value\"").SingleAsync(),
            "Acceptance requires an empty active policy in the disposable fixture.");
        Check.True(!await db.Database.SqlQueryRaw<bool>("SELECT EXISTS(SELECT 1 FROM club.roster_import_state) OR EXISTS(SELECT 1 FROM migration.staff_relationship_import_state) OR EXISTS(SELECT 1 FROM migration.account_import_state) AS \"Value\"").SingleAsync(),
            "Acceptance requires an empty import state in the disposable fixture.");
        async Task Exec(FormattableString sql)=>await db.Database.ExecuteSqlInterpolatedAsync(sql);
        async Task<JsonElement> Start(int status)
        {
            using var response=await client.PostAsync(endpoint+"/start",null);
            Check.True(response.Headers.CacheControl?.NoStore==true,"Private enrollment response must not be cached.");
            return await ExpectAsync(response,status);
        }
        async Task<JsonElement> Read(int status)
        {
            using var response=await client.GetAsync(endpoint);
            Check.True(response.Headers.CacheControl?.NoStore==true,"Private enrollment response must not be cached.");
            return await ExpectAsync(response,status);
        }
        static void Status(JsonElement value,string expected)=>Check.Equal(expected,value.GetProperty("status").GetString(),"Enrollment status differs.");
        static void Stable(JsonElement original,JsonElement value)
        {
            Status(value,"enrolled");
            Check.True(!value.GetProperty("created").GetBoolean(),"Enrollment retry created a second record.");
            Check.Equal(original.GetProperty("learner_id").GetGuid(),value.GetProperty("learner_id").GetGuid(),"Learner changed.");
            Check.Equal(original.GetProperty("started_at").GetString(),value.GetProperty("started_at").GetString(),"Start clock changed.");
        }
        try
        {
            await using(var setup=await db.Database.BeginTransactionAsync())
            {
                await Exec($"INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled) VALUES({owner},{owner.ToString("N")},'Synthetic policy reviewer','super_admin',true,'fixture_only',false,false)");
                await Exec($"INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES({owner},'lefteria_fc_academy')");
                await Exec($"INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at) VALUES(gen_random_uuid(),{adminDigest},{owner},repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour')");
                await Exec($"INSERT INTO club.football_cities(id,name,slug) VALUES({city},'CI Training City',{city.ToString("N")})");
                await Exec($"INSERT INTO club.football_locations(id,city_id,name,slug) VALUES({site},{city},'CI Training Site',{site.ToString("N")})");
                await Exec($"INSERT INTO club.football_operational_scopes(id,organization_id,academy_city_id) VALUES({scope},'lefteria_fc_academy',{city})");
                await Exec($"INSERT INTO club.academy_groups(id,organization_id,name) VALUES({group},'lefteria_fc_academy','CI Training Group')");
                await Exec($"INSERT INTO club.academy_group_location_assignments(organization_id,group_id,city_id,location_id,scope_id) VALUES('lefteria_fc_academy',{group},{city},{site},{scope})");
                await Exec($"INSERT INTO club.players(id,organization_id,name,number,position,team_type,primary_academy_group_id,is_active,is_archived,is_transferred,has_explicit_picker_fields) VALUES({player},'lefteria_fc_academy','CI Training Player',10,'Forward','Academy',{group},true,false,false,true)");
                await Exec($"INSERT INTO club.roster_import_state(id,digest,source_repository,source_commit,environment,teams_count,academy_groups_count,players_count,memberships_count,applied_at) VALUES('initial',{rosterDigest},'MikeCy-com/Lefteria-FC',{sourceCommit},'development',0,1,1,0,clock_timestamp())");
                await Exec($"INSERT INTO migration.staff_relationship_import_state(id,digest,roster_digest,source_commit,environment,staff_count,team_assignments_count,group_assignments_count,group_coaches_count,contacts_count,applied_at) VALUES('initial',{staffDigest},{rosterDigest},{sourceCommit},'development',0,0,0,0,0,clock_timestamp())");
                await Exec($"INSERT INTO migration.account_import_state(id,digest,roster_digest,staff_digest,source_commit,environment,exported_at,applied_at,counts_json,manifest_bytes) VALUES('initial',{accountDigest},{rosterDigest},{staffDigest},{sourceCommit},'development',clock_timestamp(),clock_timestamp(),'{{}}'::jsonb,decode('00','hex'))");
                await Exec($"INSERT INTO identity.canonical_contact_bindings(collection,source_id,kind,normalized_phone,player_id,import_digest) VALUES('players',{player},'player_own',{phone.Digits},{player},{accountDigest})");
                await Exec($"INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary) VALUES({playerIdentity},{player},'player_own','player',{phone.Digits},'players',true)");
                await Exec($"INSERT INTO club.academy_player_private_profiles(player_id,organization_id,birth_date_override,updated_by) VALUES({player},'lefteria_fc_academy',((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '9 years')::date,{owner})");
                await Exec($"INSERT INTO hub.training_age_policies(version,season_start,season_end,age_reference_date,reviewed_by,enabled,fan_enrollment_enabled) VALUES({version},(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-30,(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date+100,(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date,{owner},true,true)");
                await Exec($"INSERT INTO hub.training_age_policy_bands(policy_version,age_years,age_band) SELECT {version},y,CASE WHEN y=6 THEN 'U6' WHEN y<=8 THEN 'U8' WHEN y<=10 THEN 'U10' WHEN y<=12 THEN 'U12' WHEN y<=14 THEN 'U14' WHEN y<=16 THEN 'U16' ELSE 'U18' END FROM generate_series(6,18) y");
                await Exec($"INSERT INTO finance.payment_requests(id,organization_id,actor_id,client_request_id,order_id,purpose,amount_cents,currency,payer_email,payer_first_name,payer_last_name,callback_digest,status) VALUES({payment},'lefteria_fc_academy',{fanIdentity},{payment},{order},'fan_hub_both',1800,'EUR','ci@example.invalid','CI','Fan',{digest},'ready')");
                await Exec($"INSERT INTO hub.fan_subscriptions(id,subscriber_identity_id,organization_id,status,audience_parent,audience_player,provider,consent_at) VALUES({subscription},{fanIdentity},'lefteria_fc_academy','pending',true,true,'payabl',clock_timestamp())");
                await Exec($"INSERT INTO hub.fan_checkout_links(subscription_id,payment_request_id,track) VALUES({subscription},{payment},'both')");
                await setup.CommitAsync();
            }
            var login=await LoginAsync(client,phone,"player");
            var playerToken=login.GetProperty("token").GetString()!;
            Status(await Read(200),"not_started");
            var academy=await Start(200);
            Status(academy,"enrolled");
            Check.True(academy.GetProperty("created").GetBoolean(),"Explicit Academy Start did not create an enrollment.");
            Check.Equal("U10",academy.GetProperty("age_band").GetString(),"Canonical Academy age differs.");
            Check.Equal(version,academy.GetProperty("policy_version").GetInt32(),"Policy version differs.");
            var academyWorkspace=await Read(200);
            Stable(academy,academyWorkspace);
            Check.Equal(0,academyWorkspace.GetProperty("classrooms").GetArrayLength(),
                "Unreviewed curriculum must not appear in Training Hub.");

            await PostAsync(client,"/api/mobile/hub/training-delivery",new{operation="read"},503);
            await Exec($"INSERT INTO hub.training_delivery_release(singleton,approved_by,enabled) VALUES(true,{owner},true)");
            Status(await PostAsync(client,"/api/mobile/hub/training-delivery",new{operation="read"},200),"not_released");
            Status(await PostAsync(client,"/api/mobile/hub/training-delivery",new{operation="release",locale="el"},200),"no_approved_unit");
            Stable(academy,await Start(200));
            await Exec($"UPDATE club.football_locations SET is_active=false WHERE id={site}");
            await Read(403);await Start(403);
            await Exec($"UPDATE club.football_locations SET is_active=true WHERE id={site}");
            Stable(academy,await Read(200));

            var fanToken=(await PostAsync(client,"/api/mobile/auth/switch-role",new{role="fan"},200)).GetProperty("token").GetString()!;
            client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",playerToken);
            await Read(403);await Start(403);
            client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",fanToken);
            await Read(403);await Start(403); // uncaptured payment
            await Exec($"SELECT finance.apply_payabl_notification({payment},{digest},{capture},'capture',0,{DateTimeOffset.UtcNow.ToUnixTimeSeconds()},{order},'',1800,'EUR')");
            await Read(403);await Start(403); // paid is not guardian verification
            await Exec($"SELECT hub.admin_training_fan_age_review({adminDigest},'verify',{fanIdentity},{version},'U12','reviewed_guardian','in_person_document',{reviewCase},true)");
            Status(await Read(200),"not_started");
            var fan=await Start(200);
            Status(fan,"enrolled");
            Check.True(fan.GetProperty("created").GetBoolean(),"Explicit Fan Start did not create an enrollment.");
            Check.Equal("U12",fan.GetProperty("age_band").GetString(),"Reviewed Fan band differs.");
            Check.Equal("all",fan.GetProperty("verified_position").GetString(),"Fan inherited a roster position.");
            Check.True(fan.GetProperty("learner_id").GetGuid()!=academy.GetProperty("learner_id").GetGuid(),"Same phone merged distinct subjects.");
            Stable(fan,await Read(200));Stable(fan,await Start(200));
            Status(await PostAsync(client,"/api/mobile/hub/training-delivery",new{operation="read"},200),"not_released");
            await Exec($"SELECT finance.apply_payabl_notification({payment},{digest},{capture},'refund',0,{DateTimeOffset.UtcNow.ToUnixTimeSeconds()},{order},'',1800,'EUR')");
            await Read(403);await Start(403);
            await PostAsync(client,"/api/mobile/hub/training-delivery",new{operation="read"},403);
            var returned=(await PostAsync(client,"/api/mobile/auth/switch-role",new{role="player"},200)).GetProperty("token").GetString()!;
            client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",returned);
            Stable(academy,await Read(200));
            await PostAsync(client,"/api/mobile/auth/training-session/logout",new{},200);
            await Read(403);await Start(403);
        }
        finally
        {
            // Exact-owned synthetic rows only. The immutable review ledger is
            // normally never deleted. This test-only owner transaction restores
            // its trigger before commit, and rolls everything back on failure.
            await using var cleanup=await db.Database.BeginTransactionAsync();
            await Exec($"DELETE FROM hub.training_enrollments e USING hub.training_learners l WHERE e.learner_id=l.id AND (l.academy_player_id={player} OR l.fan_identity_id={fanIdentity})");
            await Exec($"DELETE FROM hub.training_learners WHERE academy_player_id={player} OR fan_identity_id={fanIdentity}");
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE hub.training_fan_review_events DISABLE TRIGGER training_fan_review_event_immutable");
            await Exec($"DELETE FROM hub.training_fan_review_events WHERE fan_identity_id={fanIdentity} AND policy_version={version} AND evidence_reference={reviewCase}");
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE hub.training_fan_review_events ENABLE TRIGGER training_fan_review_event_immutable");
            await Exec($"DELETE FROM hub.training_fan_age_reviews WHERE fan_identity_id={fanIdentity} AND policy_version={version} AND evidence_reference={reviewCase}");
            await Exec($"DELETE FROM hub.training_age_policy_bands WHERE policy_version={version} AND EXISTS(SELECT 1 FROM hub.training_age_policies WHERE version={version} AND reviewed_by={owner})");
            await Exec($"DELETE FROM hub.training_age_policies WHERE version={version} AND reviewed_by={owner}");
            await Exec($"DELETE FROM hub.fan_checkout_links WHERE subscription_id={subscription} AND payment_request_id={payment}");
            await Exec($"DELETE FROM hub.fan_subscriptions WHERE id={subscription} AND subscriber_identity_id={fanIdentity}");
            await Exec($"DELETE FROM finance.payment_notifications WHERE request_id={payment}");
            await Exec($"DELETE FROM finance.payment_requests WHERE id={payment} AND actor_id={fanIdentity}");
            await Exec($"DELETE FROM club.academy_player_private_profiles WHERE player_id={player} AND organization_id='lefteria_fc_academy'");
            await Exec($"DELETE FROM identity.mobile_record_links WHERE identity_id={playerIdentity} AND record_id={player}");
            await Exec($"DELETE FROM identity.canonical_contact_bindings WHERE source_id={player} AND player_id={player}");
            await Exec($"DELETE FROM migration.account_import_state WHERE id='initial' AND digest={accountDigest}");
            await Exec($"DELETE FROM migration.staff_relationship_import_state WHERE id='initial' AND digest={staffDigest}");
            await Exec($"DELETE FROM club.roster_import_state WHERE id='initial' AND digest={rosterDigest}");
            await Exec($"DELETE FROM club.players WHERE id={player} AND organization_id='lefteria_fc_academy'");
            await Exec($"DELETE FROM club.academy_group_location_assignments WHERE group_id={group} AND location_id={site}");
            await Exec($"DELETE FROM club.academy_groups WHERE id={group} AND organization_id='lefteria_fc_academy'");
            await Exec($"DELETE FROM club.football_operational_scopes WHERE id={scope}");
            await Exec($"DELETE FROM club.football_locations WHERE id={site} AND city_id={city}");
            await Exec($"DELETE FROM club.football_cities WHERE id={city}");
            await Exec($"DELETE FROM hub.training_delivery_release WHERE approved_by={owner}");
            await Exec($"DELETE FROM identity.admin_sessions WHERE admin_account_id={owner} AND token_digest={adminDigest}");
            await Exec($"DELETE FROM identity.admin_organization_grants WHERE admin_account_id={owner}");
            await Exec($"DELETE FROM identity.admin_accounts WHERE id={owner}");
            await cleanup.CommitAsync();
        }
    }
}
