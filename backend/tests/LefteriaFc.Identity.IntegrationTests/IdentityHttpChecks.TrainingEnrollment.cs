using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private Task TrainingEnrollmentAcceptanceAsync()=>TrainingEnrollmentAcceptanceAsync(false);
    private Task TrainingLegacyFanAcceptanceAsync()=>TrainingEnrollmentAcceptanceAsync(true);

    private Task TrainingFirstUnitClassificationAcceptanceAsync()=>TrainingEnrollmentAcceptanceAsync(false,true);

    private Task FootballIqSafeSupportAcceptanceAsync()=>TrainingEnrollmentAcceptanceAsync(false,beforeFirst:true,safeSupportCalibration:true);

    private Task FootballIqAcademyAgeCutoffAcceptanceAsync()=>TrainingEnrollmentAcceptanceAsync(false,beforeFirst:true,footballIqAgeCutoff:true);

    private Task TrainingFanLearningRenewalAcceptanceAsync()=>TrainingEnrollmentAcceptanceAsync(false,renewFan:true);

    private Task TrainingGuardianEducationShareAcceptanceAsync()=>TrainingEnrollmentAcceptanceAsync(false,guardianShare:true);

    private Task TrainingGuardianLearningSummaryAcceptanceAsync()=>TrainingEnrollmentAcceptanceAsync(false,guardianSummary:true);

    private async Task TrainingAcademyFourWeekJourneyAcceptanceAsync()
    {
        await TrainingEnrollmentAcceptanceAsync(false,academyFourWeeks:true);
        await TrainingEnglishAcademyJourneyAcceptanceAsync();
    }

    private async Task TrainingAcademyLessonStartCheckpointAsync()
    {
        await TrainingEnrollmentAcceptanceAsync(false,academyLessonStart:true);
        await TrainingEnrollmentAcceptanceAsync(false,academyLessonStart:true,continuationLocale:"en");
    }

    private Task TrainingAcademyExactReminderAcceptanceAsync()=>TrainingEnrollmentAcceptanceAsync(false,academyExactReminders:true);

    private Task TrainingFanFourWeekJourneyAcceptanceAsync()=>TrainingEnrollmentAcceptanceAsync(false,paidFanFourWeeks:true);

    private async Task TrainingEnrollmentAcceptanceAsync(bool transferFan,bool beforeFirst=false,bool renewFan=false,
        bool guardianShare=false,bool guardianSummary=false,bool academyFourWeeks=false,bool paidFanFourWeeks=false,bool academyEnglish=false,
        bool safeSupportCalibration=false,bool academyLessonStart=false,bool academyLegacyQuizReconciliation=false,bool footballIqAgeCutoff=false,bool academyExactReminders=false,bool academyPassingSupplemental=false,string continuationLocale="el",bool playerX=false)
    {
        using var tracked=factory.WithWebHostBuilder(builder=>
            builder.ConfigureAppConfiguration((_,configuration)=>configuration.AddInMemoryCollection(
                new Dictionary<string,string?>{
                    ["MobileAuth:TrainingSessionTrackingEnabled"]="true",
                    ["PlayerX:Enabled"]=playerX?"true":"false",
                    ["TrainingHub:EnrollmentEnabled"]="true",
                    ["TrainingHub:FanEnrollmentEnabled"]="true",
                    ["TrainingHub:DeliveryEnabled"]="true",
                    ["TrainingHub:PassingGameEnabled"]="true",
                    ["TrainingHub:PassingRecommendationEnabled"]=beforeFirst?"false":"true",
                    ["TrainingHub:PassingMaterialEnabled"]=beforeFirst?"false":"true",
                    ["TrainingHub:MaterialPushPreferenceEnabled"]=beforeFirst?"false":"true",
                    ["TrainingHub:MaterialPushQuietHoursEnabled"]=beforeFirst?"false":"true",
                    ["TrainingHub:FanMaterialPushQuietHoursEnabled"]=beforeFirst?"false":"true",
                    ["TrainingHub:FanMaterialPushRegistrationEnabled"]=beforeFirst?"false":"true",
                    ["TrainingHub:EducationalAchievementsEnabled"]=beforeFirst?"false":"true",
                    ["TrainingHub:EducationalCelebrationsEnabled"]=beforeFirst?"false":"true",
                    ["TrainingHub:EducationalSharingEnabled"]=beforeFirst?"false":"true",
                    ["TrainingHub:GuardianEducationalSharingEnabled"]=guardianShare?"true":"false",
                    ["AcademySporting:GuardianConsentEnabled"]="false",
                    ["TrainingHub:GuardianLearningSummaryEnabled"]=guardianSummary?"true":"false"
                })));
        using var client=tracked.CreateClient(new(){AllowAutoRedirect=false});
        var number=++clientSequence;
        database.TrackClient(number);
        client.DefaultRequestHeaders.Add("X-Identity-Test-Client",number.ToString());
        await using var db=database.CreateContext();
        if(guardianShare||guardianSummary)await GuardianEducationAuthorityFixture.VerifyDatabaseAsync(db);
        if(academyFourWeeks||paidFanFourWeeks||academyEnglish||academyLessonStart||academyLegacyQuizReconciliation||footballIqAgeCutoff||academyExactReminders||academyPassingSupplemental)
        {
            FixtureConfiguration.ValidateConnection(db.Database.GetConnectionString(),"lefteria_tests");
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT (current_database()={FixtureConfiguration.ExpectedDatabase} AND host(inet_server_addr())='127.0.0.1'
                    AND inet_server_port()={FixtureConfiguration.ExpectedPort} AND current_user='lefteria_tests'
                    AND session_user='lefteria_tests') AS "Value"
                """).SingleAsync(),"Native training journey refused a non-fixture server.");
        }
        if(renewFan)
        {
            FixtureConfiguration.ValidateConnection(db.Database.GetConnectionString(),"lefteria_tests");
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT (current_database()={FixtureConfiguration.ExpectedDatabase} AND host(inet_server_addr())='127.0.0.1'
                    AND inet_server_port()={FixtureConfiguration.ExpectedPort} AND current_user='lefteria_tests') AS "Value"
                """).SingleAsync(),"Fan learning renewal refused a non-fixture server.");
        }
        var phone=database.NewPhone();
        var playerIdentity=await database.SeedIdentityAsync(phone,MobileRole.Player);
        var fanIdentity=await database.SeedIdentityAsync(phone,MobileRole.Fan);
        var owner=Guid.NewGuid();
        var passingScenario=Guid.NewGuid();
        var passingArticle=Guid.NewGuid();var passingArticleRevision=Guid.NewGuid();var passingArticleBrief=Guid.NewGuid();
        var city=Guid.NewGuid();var site=Guid.NewGuid();var scope=Guid.NewGuid();
        var player="ci-training-player-"+Guid.NewGuid().ToString("N");
        var group="ci-training-group-"+Guid.NewGuid().ToString("N");
        GuardianEducationAuthorityFixture? guardianFixture=null;
        var payment=Guid.NewGuid();var subscription=Guid.NewGuid();
        var digest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var adminDigest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var rosterDigest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var staffDigest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var accountDigest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var sourceCommit=new string('a',40);
        var order="LFC"+payment.ToString("N")[..27];
        var capture=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
        var parentRenewal=(Payment:Guid.NewGuid(),Subscription:Guid.NewGuid(),Digest:Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N"),Capture:capture+"1");
        var playerRenewal=(Payment:Guid.NewGuid(),Subscription:Guid.NewGuid(),Digest:Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N"),Capture:capture+"2");
        var mainPlayerCheckout=(Payment:payment,Subscription:subscription,Digest:digest,Capture:capture);
        var reviewCase=Guid.NewGuid();
        var legacyContent=Guid.NewGuid();var legacyRevision=Guid.NewGuid();
        var oldStarted=DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).AddDays(-10);
        var oldDue=oldStarted.AddDays(8);
        var revisedDue=oldDue.AddHours(1);
        const int version=987654321;
        const string endpoint="/api/mobile/hub/training-enrollment";
        var fanQuietEndpoint="https://fcm.googleapis.com/fcm/send/ci-"+Guid.NewGuid().ToString("N");
        var fanQuietForeignEndpoint="https://fcm.googleapis.com/fcm/send/ci-"+Guid.NewGuid().ToString("N");
        var fanQuietHash=FanQuietHash(fanQuietEndpoint);var fanQuietForeignHash=FanQuietHash(fanQuietForeignEndpoint);
        // The runner verified both connections against the exact localhost
        // disposable fixture. Never switch off a real club's policy.
        Check.True(!await db.Database.SqlQueryRaw<bool>("SELECT EXISTS(SELECT 1 FROM hub.training_age_policies WHERE enabled) AS \"Value\"").SingleAsync(),
            "Acceptance requires an empty active policy in the disposable fixture.");
        Check.True(!await db.Database.SqlQueryRaw<bool>("SELECT EXISTS(SELECT 1 FROM club.roster_import_state) OR EXISTS(SELECT 1 FROM migration.staff_relationship_import_state) OR EXISTS(SELECT 1 FROM migration.account_import_state) AS \"Value\"").SingleAsync(),
            "Acceptance requires an empty import state in the disposable fixture.");
        async Task Exec(FormattableString sql)=>await db.Database.ExecuteSqlInterpolatedAsync(sql);
        async Task SeedRenewal((Guid Payment,Guid Subscription,string Digest,string Capture) entry,string track)
        {
            Check.True((renewFan&&(track is "parent" or "player"))||(paidFanFourWeeks&&((track=="parent"&&entry==parentRenewal)||(track=="player"&&entry==mainPlayerCheckout))),
                "Synthetic single-track checkout must match its isolated Fan fixture.");
            var renewalOrder="LFC"+entry.Payment.ToString("N")[..27];
            var purpose="fan_hub_"+track;
            await using var pending=await db.Database.BeginTransactionAsync();
            await Exec($"INSERT INTO finance.payment_requests(id,organization_id,actor_id,client_request_id,order_id,purpose,amount_cents,currency,payer_email,payer_first_name,payer_last_name,callback_digest,status) VALUES({entry.Payment},'lefteria_fc_academy',{fanIdentity},{entry.Payment},{renewalOrder},{purpose},1800,'EUR','ci@example.invalid','CI','Fan',{entry.Digest},'ready')");
            await Exec($"INSERT INTO hub.fan_subscriptions(id,subscriber_identity_id,organization_id,status,audience_parent,audience_player,provider,consent_at) VALUES({entry.Subscription},{fanIdentity},'lefteria_fc_academy','pending',{track=="parent"},{track=="player"},'payabl',clock_timestamp())");
            await Exec($"INSERT INTO hub.fan_checkout_links(subscription_id,payment_request_id,track) VALUES({entry.Subscription},{entry.Payment},{track})");
            await pending.CommitAsync();
        }
        async Task VerifyRenewalPayment((Guid Payment,Guid Subscription,string Digest,string Capture) entry,string track,string kind)
        {
            var renewalOrder="LFC"+entry.Payment.ToString("N")[..27];
            await using var settlement=await db.Database.BeginTransactionAsync();
            await Exec($"SELECT finance.apply_payabl_notification({entry.Payment},{entry.Digest},{entry.Capture},{kind},0,{DateTimeOffset.UtcNow.ToUnixTimeSeconds()},{renewalOrder},'',1800,'EUR')");
            await Exec($"SELECT hub.sync_mobile_fan_payabl({fanIdentity},'lefteria_fc_academy')");
            // A signed Parent payment for this U12 Fan stays pending until refunded.
            var state=kind=="refund"?"cancelled":track=="parent"?"pending":"active";
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT 1 FROM hub.fan_subscriptions s JOIN hub.fan_checkout_links l ON l.subscription_id=s.id
                    JOIN finance.payment_requests p ON p.id=l.payment_request_id
                    JOIN finance.payment_notifications n ON n.request_id=p.id
                    WHERE s.id={entry.Subscription} AND s.subscriber_identity_id={fanIdentity}
                      AND s.organization_id='lefteria_fc_academy' AND p.organization_id=s.organization_id
                      AND p.actor_id={fanIdentity} AND p.id={entry.Payment} AND l.track={track}
                      AND s.audience_parent={track!="player"} AND s.audience_player={track!="parent"}
                      AND s.status={state} AND p.status='paid' AND p.captured_transaction_id={entry.Capture}
                      AND n.event_type={kind} AND n.error_code=0) AS "Value"
                """).SingleAsync(),"Native settlement failed to establish the exact synthetic payment state.");
            await settlement.CommitAsync();
        }
        Guid fanSession=Guid.Empty;long fanGeneration=0;DateTimeOffset fanExpires=default;
        var awardSessions=new Dictionary<Guid,(Guid Sid,long Generation,DateTimeOffset Expires)>();
        async Task<JsonElement?> EducationalAwards(Guid subject,string role,bool allowed)
        {
            // A role switch rotates the same database row to a different
            // identity. Preserve the previously observed exact credential
            // for denial tests, never infer a stale credential from a new row.
            if(allowed||!awardSessions.ContainsKey(subject))
            {
                using var session=JsonDocument.Parse(await db.Database.SqlQuery<string>($"""
                    SELECT jsonb_build_object('sid',device_session_id,'generation',generation,'expires',expires_at)::text AS "Value"
                    FROM identity.training_mobile_sessions WHERE identity_id={subject} AND revoked_at IS NULL
                    ORDER BY generation DESC LIMIT 1
                    """).SingleAsync());
                awardSessions[subject]=(session.RootElement.GetProperty("sid").GetGuid(),
                    session.RootElement.GetProperty("generation").GetInt64(),
                    session.RootElement.GetProperty("expires").GetDateTimeOffset().ToUniversalTime());
            }
            var (sid,generation,expires)=awardSessions[subject];
            try
            {
                var raw=await db.Database.SqlQuery<string>($"""
                    SELECT hub.read_training_educational_achievements({sid},{generation},{subject},
                      {phone.Digits},{role},{expires})::text AS "Value"
                    """).SingleAsync();
                Check.True(allowed,"Ineligible or revoked learner received educational awards.");
                using var result=JsonDocument.Parse(raw);
                var value=result.RootElement;
                Check.True(value.EnumerateObject().Select(x=>x.Name).ToHashSet().SetEquals(new[]{"status","catalog_version","items"})&&
                    value.GetProperty("status").GetString()=="available"&&value.GetProperty("catalog_version").GetInt32()==1&&
                    value.GetProperty("items").GetArrayLength()==7,"Invalid educational award projection.");
                foreach(var item in value.GetProperty("items").EnumerateArray())
                    Check.True(item.EnumerateObject().Select(x=>x.Name).ToHashSet().SetEquals(new[]{"code","target","progress","earned"})&&
                        item.GetProperty("progress").GetInt32()<=item.GetProperty("target").GetInt32()&&
                        item.GetProperty("earned").GetBoolean()==(item.GetProperty("progress").GetInt32()==item.GetProperty("target").GetInt32()),
                        "Educational award exposed unexpected fields or inconsistent progress.");
                // The caller's actual current authenticated session must
                // receive exactly the same minimal collection, never a target ID.
                using var response=await client.GetAsync("/api/mobile/hub/training-achievements");
                Check.True(response.Headers.CacheControl?.NoStore==true,"Educational badges must not be cached.");
                var http=await ExpectAsync(response,200);
                Check.True(JsonElement.DeepEquals(value,http),"HTTP award projection differs from database authority.");
                // Academy and guardian-reviewed Fan fixtures cannot self-share,
                // even when a verified educational badge has been earned.
                var earnedItem=value.GetProperty("items").EnumerateArray()
                    .FirstOrDefault(x=>x.GetProperty("earned").GetBoolean());
                if(earnedItem.ValueKind==JsonValueKind.Object)
                {
                    var earnedCode=earnedItem.GetProperty("code").GetString();
                    try
                    {
                        await db.Database.SqlQuery<string>($"""
                            SELECT hub.authorize_training_educational_share({sid},{generation},{subject},
                              {phone.Digits},{role},{expires},{earnedCode},'story')::text AS "Value"
                            """).SingleAsync();
                        throw new Exception("Underage or academy learner unexpectedly authorized to self-share.");
                    }
                    catch(PostgresException e) when(e.SqlState=="42501"){}
                }
                return value.Clone();
            }
            catch(PostgresException e) when(!allowed&&e.SqlState=="42501"){return null;}
        }
        async Task<JsonElement> Celebration(Guid subject,string role,string operation,string? code=null)
        {
            var (sid,generation,expires)=awardSessions[subject];
            var raw=await db.Database.SqlQuery<string>($"""
                SELECT hub.training_educational_celebrations({sid},{generation},{subject},
                  {phone.Digits},{role},{expires},{operation},{code})::text AS "Value"
                """).SingleAsync();
            using var doc=JsonDocument.Parse(raw);
            var result=doc.RootElement;
            Check.True(result.EnumerateObject().Select(x=>x.Name).ToHashSet().SetEquals(new[]{"status","catalog_version","pending"})&&
                result.GetProperty("status").GetString()=="available"&&result.GetProperty("catalog_version").GetInt32()==1,
                "Invalid celebration projection or private fields exposed.");
            return result.Clone();
        }
        static bool Pending(JsonElement result,string code)=>result.GetProperty("pending").EnumerateArray().Any(x=>x.GetString()==code);
        static void AwardProgress(JsonElement? collection,string code,int expected)
        {
            var item=collection!.Value.GetProperty("items").EnumerateArray().Single(x=>x.GetProperty("code").GetString()==code);
            Check.Equal(expected,item.GetProperty("progress").GetInt32(),"Wrong educational award progress: "+code);
        }
        // Owner-only read: exercise real SQL authority using the actual
        // authenticated Fan session. No new runtime privilege is granted.
        async Task FanRecommendation(string? expected)
        {
            Check.True(fanSession!=Guid.Empty&&fanGeneration>0,"Missing authenticated Fan session fixture.");
            using(var response=await client.GetAsync("/api/mobile/hub/football-iq/passing/recommendation"))
            {
                Check.True(response.Headers.CacheControl?.NoStore==true,"Private recommendation must not be cached.");
                var result=await ExpectAsync(response,expected is null?403:200);
                if(expected is not null)
                {
                    Check.Equal(expected,result.GetProperty("status").GetString(),"HTTP recommendation status differs.");
                    Check.Equal(2,result.EnumerateObject().Count(),"HTTP hold leaked private evidence.");
                }
            }
            try
            {
                var raw=await db.Database.SqlQuery<string>($"""
                    SELECT hub.read_training_passing_recommendation({fanSession},{fanGeneration},{fanIdentity},
                      {phone.Digits},'fan',{fanExpires})::text AS "Value"
                    """).SingleAsync();
                using var result=JsonDocument.Parse(raw);
                Check.True(expected is not null,"Ineligible Fan received recommendation access.");
                Check.Equal(expected,result.RootElement.GetProperty("status").GetString(),"Fan recommendation status differs.");
                Check.Equal(2,result.RootElement.EnumerateObject().Count(),"Hold response leaked recommendation evidence.");
                Check.Equal(1,result.RootElement.GetProperty("policy_version").GetInt32(),"Wrong recommendation policy.");
            }
            catch(PostgresException e) when(expected is null&&e.SqlState=="42501"){ }
            using(var response=await client.GetAsync("/api/mobile/hub/football-iq/passing/material"))
            {
                Check.True(response.Headers.CacheControl?.NoStore==true,"Private material must not be cached.");
                var result=await ExpectAsync(response,expected is null?403:200);
                if(expected is not null)
                {
                    Check.Equal("no_material",result.GetProperty("status").GetString(),"Unexpected Fan material.");
                    Check.Equal(2,result.EnumerateObject().Count(),"Material hold leaked evidence.");
                }
            }
            // The material authority must recheck the same real paid Fan
            // session, rather than trust a previously fetched recommendation.
            try
            {
                var raw=await db.Database.SqlQuery<string>($"""
                    SELECT hub.read_training_passing_material({fanSession},{fanGeneration},{fanIdentity},
                      {phone.Digits},'fan',{fanExpires})::text AS "Value"
                    """).SingleAsync();
                using var result=JsonDocument.Parse(raw);
                Check.True(expected is not null,"Ineligible Fan received material access.");
                Check.Equal("no_material",result.RootElement.GetProperty("status").GetString(),"Unexpected supplemental material.");
                Check.Equal(2,result.RootElement.EnumerateObject().Count(),"Material hold leaked private data.");
            }
            catch(PostgresException e) when(expected is null&&e.SqlState=="42501"){ }
        }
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
        const string deliveryEndpoint="/api/mobile/hub/training-delivery";
        const string reviewReason="Synthetic acceptance review";
        var curriculum=new List<(Guid Content,Guid Revision,Guid Quiz)>();
        var quizzes=new Dictionary<(int Week,string Position),Guid>();
        var deliveryJson=new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower};
        object? fanFeedbackReplay=null;
        Task<JsonElement> Deliver(object request,int expected=200,int noticeVersion=2)=>SendDelivery(request,expected,noticeVersion,null);
        Task<JsonElement> DeliverFeedback(object request,int expected=200)=>SendDelivery(request,expected,3,"1");
        async Task<JsonElement> SendDelivery(object request,int expected,int noticeVersion,string? feedback)
        {
            using var http=new HttpRequestMessage(HttpMethod.Post,deliveryEndpoint){Content=JsonContent.Create(request,options:deliveryJson)};
            if(noticeVersion>0)http.Headers.Add("X-Lefteria-Lesson-Notice",noticeVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if(feedback is not null)http.Headers.Add("X-Lefteria-Assessment-Feedback",feedback);
            using var response=await client.SendAsync(http);
            Check.True(response.Headers.CacheControl?.NoStore==true,"Private delivery must not be cached.");
            return await ExpectAsync(response,expected);
        }
        async Task<Guid> SeedUnit(string band,int ageMin,int ageMax,int week,string position,int previousVersion=0,string locale="el")
        {
            var key=(week,position);
            if(!quizzes.TryGetValue(key,out var quizId))
            {
                quizId=Guid.NewGuid();
                quizzes.Add(key,quizId);
                await Exec($"INSERT INTO hub.player_quizzes(id,organization_id,week_number,topic,position,title,status,reviewed_by,reviewed_at,published_at,created_by) VALUES({quizId},'lefteria_fc_academy',{week},'passing',{position},'Fixture assessment','published',{owner},clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day',{owner})");
                var questionPrompt=locale=="en"?EnglishQuizPrompt(week):week==1?"Fixture question ":$"Fixture week {week} question ";
                for(var sequence=1;sequence<=3;sequence++)
                    await Exec($"INSERT INTO hub.player_quiz_questions(id,quiz_id,sequence,prompt,choices,correct_index,explanation) VALUES(gen_random_uuid(),{quizId},{sequence},{questionPrompt+sequence},jsonb_build_array('One','Two','Three','Four'),0,{FeedbackFixture(locale,sequence)})");
            }
            var material=(Content:Guid.NewGuid(),Revision:Guid.NewGuid(),Quiz:quizId);
            curriculum.Add(material);
            await Exec($"INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,age_min,age_max,provenance,approved_by,approved_at,published_at) VALUES({material.Content},'lefteria_fc_academy','article','published','Fixture lesson',true,{ageMin},{ageMax},'human',{owner},clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day')");
            var lessonBody=locale=="en"?EnglishLessonBody(week):week==1?"Fixture lesson body":$"Fixture week {week} lesson body";
            await Exec($"INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review) VALUES({material.Revision},{material.Content},1,{lessonBody},'passed','passed')");
            await Exec($"SELECT hub.admin_manage_training_lesson_band({adminDigest},'approve',{material.Content},{version},{band},{locale},{material.Revision},1,0,'passing',{reviewReason},true)");
            await Exec($"SELECT hub.admin_review_training_unit({adminDigest},'approve',{version},{band},{locale},{position},{week},{previousVersion},{material.Content},1,{material.Quiz},hub.training_quiz_fingerprint({material.Quiz}),'Fixture passing objective',10,{reviewReason},true)");
            return material.Revision;
        }
        async Task AgeSyntheticAssignment(Guid assignment,Guid learner,int hours)
        {
            // The test runner only allows an exact disposable DB. Keep the
            // trigger protected outside this transaction and scope to one row.
            await using var shift=await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE hub.training_learner_units DISABLE TRIGGER training_learner_unit_immutable");
            var count=await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE hub.training_learner_units SET released_at=statement_timestamp()-{hours}*interval '1 hour' WHERE learner_id={learner} AND unit_number=1 AND (id={assignment} OR id=(SELECT replaces_assignment_id FROM hub.training_learner_units WHERE id={assignment}))");
            Check.True(count is 1 or 2,"Fixture must age only the synthetic original and any replacement.");
            await Exec($"UPDATE hub.training_quiz_notice_queue n SET next_check_at=greatest(a.released_at+interval '96 hours',c.completed_at) FROM hub.training_learner_units a JOIN hub.training_unit_lesson_completions c ON c.assignment_id=a.id WHERE n.assignment_id=a.id AND a.learner_id={learner} AND a.id={assignment} AND n.ready_at IS NULL");
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE hub.training_learner_units ENABLE TRIGGER training_learner_unit_immutable");
            await shift.CommitAsync();
        }
        Task<int> PrepareQuizNotices(bool forFan)=>db.Database.SqlQueryRaw<int>(forFan
            ? "SELECT hub.process_due_training_fan_quiz_notices(20) AS \"Value\""
            : "SELECT hub.process_due_training_academy_quiz_notices(20) AS \"Value\"").SingleAsync();
        const string AcademyAutoSql="SELECT hub.process_due_training_academy_auto_release(20) AS \"Value\"";
        const string FanAutoSql="SELECT hub.process_due_training_fan_auto_release(20) AS \"Value\"";
        async Task<int> AutoRelease(bool forFan)
        {
            await using var worker=database.CreateContext();
            return await worker.Database.SqlQueryRaw<int>(forFan?FanAutoSql:AcademyAutoSql).SingleAsync();
        }
        Task<int> AutoReleaseInFixtureTransaction(bool forFan)=>db.Database.SqlQueryRaw<int>(
            forFan?FanAutoSql:AcademyAutoSql).SingleAsync();
        async Task TriggerNextAutoCheck(Guid subject,bool forFan)
        {
            if(forFan)await Exec($"UPDATE hub.training_fan_auto_release SET next_check_at=clock_timestamp() WHERE learner_id={subject}");
            else await Exec($"UPDATE hub.training_academy_auto_release SET next_check_at=clock_timestamp() WHERE learner_id={subject}");
        }
        async Task<Guid> VerifyJourney(Guid learner, bool reclassify=false, string position="all",bool recoverWithdrawn=false,bool fanScope=false)
        {
            var first=await Deliver(new{operation="release",locale="el"});
            Status(first,"released");
            Check.Equal("Fixture lesson body",first.GetProperty("lesson").GetProperty("body").GetString(),"Wrong lesson body.");
            Check.True(first.GetProperty("lesson_ready_notice").GetBoolean(),"First release did not produce the private lesson-ready notice.");
            var originalAssignment=first.GetProperty("assignment_id").GetGuid();
            var assignmentId=originalAssignment;
            var originalVersion=first.GetProperty("unit_version_id").GetGuid();
            var unitVersionId=originalVersion;
            var replay=await Deliver(new{operation="release",locale="el"});
            Check.Equal(assignmentId,replay.GetProperty("assignment_id").GetGuid(),"Release retry changed assignment.");
            Check.Equal(first.GetProperty("released_at").GetString(),replay.GetProperty("released_at").GetString(),"Release retry changed clock.");
            Check.True(replay.GetProperty("lesson_ready_notice").GetBoolean(),"Release replay lost the pending notice.");
            var noticeCount=await db.Database.SqlQuery<int>($"""
                SELECT count(*)::integer AS "Value" FROM hub.training_lesson_ready_notices n
                  JOIN hub.training_learner_units a ON a.id=n.assignment_id AND a.unit_version_id=n.unit_version_id
                  WHERE a.learner_id={learner} AND a.unit_number=1
                """).SingleAsync();
            Check.Equal(1,noticeCount,"Release retry produced duplicate notices.");
            var opened=await Deliver(new{operation="read"});
            Status(opened,"released");
            Check.Equal(assignmentId,opened.GetProperty("assignment_id").GetGuid(),"Reading replaced the learner assignment.");
            var legacyProjection=await Deliver(new{operation="read"},noticeVersion:0);
            Check.True(!legacyProjection.TryGetProperty("lesson_ready_notice",out _),"Old clients unexpectedly received new fields.");
            var lessonOnly=await Deliver(new{operation="read"},noticeVersion:1);
            Check.True(lessonOnly.TryGetProperty("lesson_ready_notice",out _)&&!lessonOnly.TryGetProperty("quiz_ready_notice",out _),
                "Existing lesson-only clients received a different contract.");
            var current=await Deliver(new{operation="read"},noticeVersion:3);
            Check.True(!current.GetProperty("quiz_reminders_enabled").GetBoolean()&&
              !current.GetProperty("quiz_reminder").GetBoolean(),"Reminder preference did not default off.");
            Check.True(!opened.TryGetProperty("quiz_reminders_enabled",out _)&&!opened.TryGetProperty("quiz_reminder",out _),
              "A v2 client received new reminder fields.");
            await Deliver(new{operation="set_reminders",remindersEnabled=true},422,2);
            await Deliver(new{operation="set_reminders"},422,3);
            await Deliver(new{operation="set_reminders",remindersEnabled=true,assignmentId},422,3);
            await AgeSyntheticAssignment(assignmentId,learner,143);
            var earlyReminder=await Deliver(new{operation="set_reminders",remindersEnabled=true},noticeVersion:3);
            Check.True(earlyReminder.GetProperty("quiz_reminders_enabled").GetBoolean()&&
              !earlyReminder.GetProperty("quiz_reminder").GetBoolean(),"The reminder appeared before Day 6.");
            if(recoverWithdrawn)
            {
                await AgeSyntheticAssignment(assignmentId,learner,145);
                var reminder=await Deliver(new{operation="read"},noticeVersion:3);
                Check.True(reminder.GetProperty("quiz_reminder").GetBoolean()&&
                  reminder.GetProperty("lesson_completed_at").ValueKind==JsonValueKind.Null,
                  "Incomplete lesson incorrectly prevented a Day 6 reminder.");
            }
            // Continue the existing first-release and Day 4 verification from its original clock.
            await AgeSyntheticAssignment(assignmentId,learner,1);
            var completed=await Deliver(new{operation="complete",assignmentId,unitVersionId});
            Check.True(completed.GetProperty("lesson_completed_at").ValueKind==JsonValueKind.String,"Lesson completion was not recorded.");
            Check.True(!completed.GetProperty("lesson_ready_notice").GetBoolean(),"Completion did not suppress the notice.");
            Check.True(!(await Deliver(new{operation="read"})).GetProperty("lesson_ready_notice").GetBoolean(),"Notice reappeared after refresh.");
            Status(await Deliver(new{operation="assessment",assignmentId,unitVersionId}),"locked");
            Check.True(!completed.GetProperty("quiz_ready_notice").GetBoolean(),"The Day 4 notice bypassed the lesson clock.");
            Check.Equal(0,await PrepareQuizNotices(fanScope),"The worker prepared an early quiz notice.");
            var earlyFeedback=await DeliverFeedback(new{operation="submit",assignmentId,unitVersionId,
                answers=Enumerable.Range(1,3).Select(_=>new{questionId=Guid.NewGuid(),selectedIndex=0}).ToArray()});
            Status(earlyFeedback,"locked");
            Check.Equal(1,earlyFeedback.EnumerateObject().Count(),"Locked quiz included assessment feedback.");

            var lessonAwards=await EducationalAwards(fanScope?fanIdentity:playerIdentity,fanScope?"fan":"player",true);
            AwardProgress(lessonAwards,"first_lesson",1);
            AwardProgress(lessonAwards,"first_assessment",0);
            AwardProgress(lessonAwards,"learning_consistency",0);
            AwardProgress(lessonAwards,"first_football_iq",0);
            await AgeSyntheticAssignment(assignmentId,learner,97);
            if(fanScope)await FanRecommendation("no_approved_practice");
            if(fanScope&&!transferFan)
            {
                var actor=new MobileSession(fanSession,fanIdentity,phone.Digits,MobileRole.Fan,fanExpires)
                    {TrainingGeneration=fanGeneration};
                var material=await FanMaterialAuthorityFixture.SeedAsync(db,actor,learner,assignmentId,unitVersionId,
                    owner,adminDigest,version,passingScenario,passingArticle,passingArticleRevision,passingArticleBrief);
                await FanMaterialAuthorityFixture.RehearseAsync(db,actor,assignmentId,unitVersionId,passingArticleRevision,
                    fanQuietHash,fanQuietForeignHash,
                    ()=>Exec($"SELECT finance.apply_payabl_notification({payment},{digest},{capture},'refund',0,{DateTimeOffset.UtcNow.ToUnixTimeSeconds()},{order},'',1800,'EUR')"));
                // Paid Fan is a separate reviewed entitlement even when the Academy cutoff is active.
                await Exec($"UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,academy_youth_cutoff_approved_by={owner},academy_youth_cutoff_approved_at=clock_timestamp() WHERE singleton AND approved_by={owner}");
                try
                {
                    await FanMaterialHttpChecks.VerifyAsync(client,assignmentId,unitVersionId,passingArticle,passingArticleRevision,
                        material.ScenarioVersion,material.Title,material.Body,
                        ()=>Exec($"SELECT hub.admin_manage_training_lesson_band({adminDigest},'withdraw',{passingArticle},{version},'U12','el',{passingArticleRevision},1,1,'passing','Synthetic Fan material HTTP withdrawal',true)"));
                }
                finally
                {
                    await Exec($"UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=false,academy_youth_cutoff_approved_by=NULL,academy_youth_cutoff_approved_at=NULL WHERE singleton AND approved_by={owner}");
                }
                Check.Equal(1,await db.Database.SqlQuery<int>($"""
                    SELECT count(*)::integer AS "Value" FROM hub.training_material_acknowledgments
                    WHERE assignment_id={assignmentId} AND unit_version_id={unitVersionId}
                        AND revision_id={passingArticleRevision}
                    """).SingleAsync(),"Paid Fan HTTP acknowledgment did not persist exactly once through withdrawal.");
            }
            Check.Equal(0,await PrepareQuizNotices(!fanScope),"A worker processed another learner track.");
            Check.Equal(1,await PrepareQuizNotices(fanScope),"The eligible quiz did not produce one in-app notice.");
            Check.Equal(0,await PrepareQuizNotices(fanScope),"Repeated worker pass produced a duplicate.");
            if(!recoverWithdrawn)
            {
                var notice=await Deliver(new{operation="read"});
                Check.True(notice.GetProperty("quiz_ready_notice").GetBoolean(),"Authorized session could not see the ready notice.");
            }
            await Exec($"UPDATE hub.training_delivery_release SET quiz_notices_enabled=false WHERE approved_by={owner}");
            var pausedNotice=await Deliver(new{operation="read"});
            Check.True(pausedNotice.GetProperty("clock").GetProperty("quiz_ready").GetBoolean()&&
              !pausedNotice.GetProperty("quiz_ready_notice").GetBoolean(),"Turning off notices should not disable the quiz.");
            // Keep the original Fan Day 4 candidate unseen while independently
            // exercising the Day 6 card; the replacement test below owns Day 4.
            if(!recoverWithdrawn)
                await Exec($"UPDATE hub.training_delivery_release SET quiz_notices_enabled=true WHERE approved_by={owner}");
            await AgeSyntheticAssignment(assignmentId,learner,145);
            await Exec($"UPDATE hub.training_delivery_release SET quiz_reminders_enabled=false WHERE approved_by={owner}");
            var pausedReminders=await Deliver(new{operation="read"},noticeVersion:3);
            Check.True(!pausedReminders.TryGetProperty("quiz_reminder",out _)&&
                pausedReminders.GetProperty("clock").GetProperty("quiz_ready").GetBoolean(),
                "The reminder kill switch disabled quiz access or still exposed the notice.");
            await Exec($"UPDATE hub.training_delivery_release SET quiz_reminders_enabled=true WHERE approved_by={owner}");
            var dueReminder=await Deliver(new{operation="read"},noticeVersion:3);
            Check.True(dueReminder.GetProperty("quiz_reminder").GetBoolean(),"Day 6 reminder missing for an opted-in learner.");
            var disabledReminder=await Deliver(new{operation="set_reminders",remindersEnabled=false},noticeVersion:3);
            Check.True(!disabledReminder.GetProperty("quiz_reminders_enabled").GetBoolean()&&
                !disabledReminder.GetProperty("quiz_reminder").GetBoolean(),"Opt-out did not take effect immediately.");
            var resumedReminder=await Deliver(new{operation="set_reminders",remindersEnabled=true},noticeVersion:3);
            Check.True(resumedReminder.GetProperty("quiz_reminder").GetBoolean(),"Opt-in did not restore the current reminder card.");
            Check.Equal(1,await db.Database.SqlQuery<int>($"""
                SELECT count(*)::integer AS "Value" FROM hub.training_quiz_reminders WHERE learner_id={learner} AND unit_number=1
                """).SingleAsync(),"Repeated reads or toggles generated duplicate reminders.");
            var quiz=await Deliver(new{operation="assessment",assignmentId,unitVersionId});
            Status(quiz,"ready");
            if(recoverWithdrawn)
            {
                var oldPage=await Deliver(new{operation="read"},noticeVersion:1);
                var due=oldPage.GetProperty("clock").GetProperty("quiz_at").GetString();
                var nextDue=oldPage.GetProperty("clock").GetProperty("next_at").GetString();
                var submitted=quiz.GetProperty("questions").EnumerateArray().Select(question=>new
                {
                    questionId=question.GetProperty("id").GetGuid(),selectedIndex=0
                }).ToArray();
                await Exec($"SELECT hub.admin_review_training_unit({adminDigest},'withdraw',{version},'U12','el','all',1,1,NULL,NULL,NULL,NULL,NULL,NULL,{reviewReason},true)");
                Status(await Deliver(new{operation="submit",assignmentId,unitVersionId,answers=submitted}),"unit_review_required");
                var withdrawn=await DeliverFeedback(new{operation="submit",assignmentId,unitVersionId,answers=submitted});
                Status(withdrawn,"unit_review_required");
                Check.Equal(1,withdrawn.EnumerateObject().Count(),"A withdrawn review must not expose feedback.");
                Status(await Deliver(new{operation="release",locale="el"}),"unit_review_required");
                await SeedUnit("U12",11,12,1,"all",2);
                Status(await Deliver(new{operation="release",locale="en"}),"unit_review_required");
                var heldReminder=await Deliver(new{operation="read"},noticeVersion:3);
                Check.True(heldReminder.GetProperty("quiz_reminders_enabled").GetBoolean()&&
                    !heldReminder.TryGetProperty("quiz_reminder",out _),"Withdrawal left a reminder visible or removed the preference control.");
                Check.True(!(await Deliver(new{operation="set_reminders",remindersEnabled=false},noticeVersion:3))
                    .GetProperty("quiz_reminders_enabled").GetBoolean(),"Cannot turn reminders off during withdrawal.");
                await Deliver(new{operation="set_reminders",remindersEnabled=true},noticeVersion:3);
                var replacement=await Deliver(new{operation="release",locale="el"});
                Status(replacement,"released");
                Check.True(!replacement.GetProperty("lesson_ready_notice").GetBoolean(),"Same-week replacement produced another lesson notice.");
                assignmentId=replacement.GetProperty("assignment_id").GetGuid();
                unitVersionId=replacement.GetProperty("unit_version_id").GetGuid();
                Check.True(assignmentId!=originalAssignment&&unitVersionId!=originalVersion,"Replacement did not pin the new revision.");
                Check.Equal(1,replacement.GetProperty("unit_number").GetInt32(),"Withdrawal skipped a unit.");
                Check.Equal(due,replacement.GetProperty("clock").GetProperty("quiz_at").GetString(),"Replacement reset the existing D4 clock.");
                Check.Equal(nextDue,replacement.GetProperty("clock").GetProperty("next_at").GetString(),"Replacement reset the existing D7 clock.");
                Check.True(replacement.GetProperty("assessment").ValueKind==JsonValueKind.Null&&replacement.GetProperty("lesson_completed_at").ValueKind==JsonValueKind.Null,
                    "Replacement fabricated completion or assessment.");
                await Deliver(new{operation="submit",assignmentId=originalAssignment,unitVersionId=originalVersion,answers=submitted},422);
                Status(await Deliver(new{operation="assessment",assignmentId,unitVersionId}),"locked");
                var replacementReplay=await Deliver(new{operation="release",locale="el"});
                Check.Equal(assignmentId,replacementReplay.GetProperty("assignment_id").GetGuid(),"Retry created a duplicate replacement.");
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM hub.training_learner_units a
                      JOIN hub.training_learner_units b ON b.replaces_assignment_id=a.id AND b.released_at=a.released_at
                      JOIN hub.training_unit_lesson_completions c ON c.assignment_id=a.id AND c.unit_version_id=a.unit_version_id
                      WHERE a.id={originalAssignment} AND b.id={assignmentId} AND a.attempt=0 AND b.attempt=1
                        AND b.replacement_recorded_at>=b.released_at
                        AND c.completed_at={completed.GetProperty("lesson_completed_at").GetDateTimeOffset().ToUniversalTime()})
                    AND NOT EXISTS(SELECT 1 FROM hub.training_unit_assessments g WHERE g.assignment_id={originalAssignment}) AS "Value"
                    """).SingleAsync(),"Withdrawal erased prior evidence or counted as a failure.");
                await Exec($"UPDATE hub.training_delivery_release SET quiz_notices_enabled=true WHERE approved_by={owner}");
                completed=await Deliver(new{operation="complete",assignmentId,unitVersionId});
                var recoveredAwards=await EducationalAwards(fanIdentity,"fan",true);
                Check.True(lessonAwards!.Value.GetRawText()==recoveredAwards!.Value.GetRawText(),"Replacement lesson inflated or reset earned badges.");
                Check.True(!completed.GetProperty("quiz_ready_notice").GetBoolean(),"Replacement displayed the withdrawn notice before its own worker pass.");
                Check.Equal(1,await PrepareQuizNotices(true),"An unseen withdrawn notice wrongly blocked the replacement.");
                var replacementNotice=await Deliver(new{operation="read"});
                Check.True(replacementNotice.GetProperty("quiz_ready_notice").GetBoolean(),"The approved replacement lost its quiz-ready notice.");
                Check.Equal(0,await PrepareQuizNotices(true),"Replacement worker pass produced a duplicate.");
                Check.Equal(1,await db.Database.SqlQuery<int>($"""
                    SELECT count(*)::integer AS "Value" FROM hub.training_quiz_notice_queue
                    WHERE learner_id={learner} AND unit_number=1 AND surfaced_at IS NOT NULL
                    """).SingleAsync(),"A notice was surfaced twice in the replacement week.");
                await AgeSyntheticAssignment(assignmentId,learner,145);
                Check.True(!(await Deliver(new{operation="read"},noticeVersion:3)).GetProperty("quiz_reminder").GetBoolean(),
                    "A same-week replacement generated a second Day 6 reminder.");
                quiz=await Deliver(new{operation="assessment",assignmentId,unitVersionId});
                Status(quiz,"ready");
            }
            var questions=quiz.GetProperty("questions");
            Check.Equal(3,questions.GetArrayLength(),"Wrong assessment length.");
            foreach(var question in questions.EnumerateArray())
                Check.True(question.EnumerateObject().Select(property=>property.Name).ToHashSet().SetEquals(new[]{"id","sequence","prompt","choices"}),
                    "Pre-submit question exposed unexpected fields.");
            var answers=questions.EnumerateArray().Select((question,index)=>new{questionId=question.GetProperty("id").GetGuid(),selectedIndex=index==0?0:1}).ToArray();
            var submission=new{operation="submit",assignmentId,unitVersionId,answers};
            if(fanScope)fanFeedbackReplay=submission;
            AssertNoFeedback(await DeliverFeedback(new{operation="assessment",assignmentId,unitVersionId},422));
            AssertNoFeedback(await SendDelivery(submission,422,2,"1"));
            AssertNoFeedback(await SendDelivery(submission,422,3,"2"));
            AssertNoFeedback(await DeliverFeedback(new{operation="submit",assignmentId,unitVersionId=Guid.NewGuid(),answers},422));
            AssertNoFeedback(await DeliverFeedback(new{operation="submit",assignmentId,unitVersionId,answers=answers[..2]},422));
            var grade=await DeliverFeedback(submission);
            Status(grade,"assessed");
            Check.Equal(1,grade.GetProperty("score").GetInt32(),"Incorrect server-side grade.");
            Check.Equal(3,grade.GetProperty("total").GetInt32(),"Incorrect assessment total.");
            AssertReviewedFeedback(grade,questions,"el");
            var reversed=new{operation="submit",assignmentId,unitVersionId,answers=answers.Reverse().ToArray()};
            Check.True(JsonElement.DeepEquals(grade,await DeliverFeedback(reversed)),"Feedback retry changed immutable grade or reviewed explanations.");
            var gradeReplay=await Deliver(reversed);
            AssertNoFeedback(gradeReplay);
            Check.Equal(grade.GetProperty("submitted_at").GetString(),gradeReplay.GetProperty("submitted_at").GetString(),"Retry wrote a second grade.");
            AssertNoFeedback(await Deliver(new{operation="assessment",assignmentId,unitVersionId}));
            var changed=answers.Select((answer,index)=>new{answer.questionId,selectedIndex=index==0?1:0}).ToArray();
            AssertNoFeedback(await DeliverFeedback(new{operation="submit",assignmentId,unitVersionId,answers=changed},422));
            var assessedAwards=await EducationalAwards(fanScope?fanIdentity:playerIdentity,fanScope?"fan":"player",true);
            AwardProgress(assessedAwards,"first_assessment",1);
            AwardProgress(assessedAwards,"learning_consistency",1);
            AwardProgress(assessedAwards,"football_scholar",1);
            // Only the fresh paid Fan HTTP fixture records trusted practice.
            AwardProgress(assessedAwards,"first_football_iq",fanScope&&!transferFan?1:0);
            var gradedUnit=await Deliver(new{operation="read"},noticeVersion:3);
            Check.True(!gradedUnit.GetProperty("quiz_reminder").GetBoolean(),"A submitted quiz still showed a reminder.");
            Status(gradedUnit,"released");
            Check.True(!gradedUnit.GetProperty("quiz_ready_notice").GetBoolean(),"Completed assessment notice reappeared.");
            var savedGrade=gradedUnit.GetProperty("assessment");
            Check.Equal(1,savedGrade.GetProperty("score").GetInt32(),"Saved grade disappeared on resume.");
            AssertNoFeedback(gradedUnit);
            AssertNoFeedback(savedGrade);
            Status(await Deliver(new{operation="advance",assignmentId,unitVersionId}),"locked");
            if(fanScope&&renewFan)
            {
                async Task<string> Snapshot()=>await db.Database.SqlQuery<string>($"""
                    SELECT jsonb_build_object(
                        'learner',to_jsonb(l),'enrollment',to_jsonb(e),
                        'assignment',to_jsonb(u),'completion',to_jsonb(c),'assessment',to_jsonb(g),
                        'unit_count',(SELECT count(*) FROM hub.training_learner_units a WHERE a.learner_id=l.id),
                        'acknowledgments',(SELECT jsonb_agg(to_jsonb(k) ORDER BY k.revision_id)
                          FROM hub.training_material_acknowledgments k
                          WHERE k.assignment_id=u.id AND k.unit_version_id=u.unit_version_id
                            AND k.revision_id={passingArticleRevision}))::text AS "Value"
                    FROM hub.training_learners l JOIN hub.training_enrollments e ON e.learner_id=l.id
                    JOIN hub.training_learner_units u ON u.learner_id=l.id
                    JOIN hub.training_unit_lesson_completions c ON c.assignment_id=u.id AND c.unit_version_id=u.unit_version_id
                    JOIN hub.training_unit_assessments g ON g.assignment_id=u.id AND g.unit_version_id=u.unit_version_id
                    WHERE l.id={learner} AND l.fan_identity_id={fanIdentity}
                      AND u.id={assignmentId} AND u.unit_version_id={unitVersionId}
                    """).SingleAsync();
                var initial=await Snapshot();
                using(var evidence=JsonDocument.Parse(initial))
                    Check.True(evidence.RootElement.GetProperty("unit_count").GetInt32()==1&&
                        evidence.RootElement.GetProperty("acknowledgments").GetArrayLength()==1,
                        "Renewal fixture must have one assessed unit, one historical acknowledgment, and no successor.");
                await FanLearningRenewalHttpChecks.VerifyAsync(client,new{operation="submit",assignmentId,unitVersionId,answers},
                    ()=>VerifyRenewalPayment((payment,subscription,digest,capture),"both","refund"),
                    ()=>SeedRenewal(parentRenewal,"parent"),
                    ()=>VerifyRenewalPayment(parentRenewal,"parent","capture"),
                    async ()=>{
                        // The native one-current-subscription rule requires closing
                        // this exact Parent plan before preparing the Player plan.
                        await VerifyRenewalPayment(parentRenewal,"parent","refund");
                        await SeedRenewal(playerRenewal,"player");
                    },
                    ()=>VerifyRenewalPayment(playerRenewal,"player","capture"),
                    async ()=>Check.Equal(initial,await Snapshot(),"Fan renewal rewrote immutable learning evidence or created a successor."));
            }
            var exerciseAutoRelease=!reclassify&&!recoverWithdrawn&&!(fanScope&&renewFan);
            var autoVersion=fanScope?4:5;
            if(exerciseAutoRelease)
            {
                var off=await Deliver(new{operation="read_auto_release"},noticeVersion:autoVersion);
                Check.True(!off.GetProperty("available").GetBoolean()&&!off.GetProperty("enabled").GetBoolean(),
                    "Release consent is not closed by default.");
                await Deliver(new{operation="set_auto_release",autoReleaseEnabled=true},503,autoVersion);
                if(fanScope)await Exec($"UPDATE hub.training_delivery_release SET auto_fan_release_enabled=true WHERE approved_by={owner}");
                else await Exec($"UPDATE hub.training_delivery_release SET auto_academy_release_enabled=true WHERE approved_by={owner}");
                var available=await Deliver(new{operation="read_auto_release"},noticeVersion:autoVersion);
                Check.True(available.GetProperty("available").GetBoolean()&&!available.GetProperty("enabled").GetBoolean(),
                    "The worker must not be enabled without learner choice.");
                await Deliver(new{operation="set_auto_release"},422,autoVersion);
                await Deliver(new{operation="set_auto_release",autoReleaseEnabled=true,assignmentId},422,autoVersion);
                await Deliver(new{operation="set_auto_release",autoReleaseEnabled=true},422,3);
                await Deliver(new{operation="set_auto_release",autoReleaseEnabled=true},noticeVersion:autoVersion);
                Check.Equal(0,await AutoRelease(fanScope),"The worker released the following unit earlier than Day 7.");
            }

            if(reclassify)
            {
                await Exec($"UPDATE club.academy_player_private_profiles SET birth_date_override=((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '11 years')::date WHERE player_id={player}");
                Check.True((await Read(200)).GetProperty("classification_changed").GetBoolean(),"Canonical age correction did not hold old material.");
                Status(await Deliver(new{operation="read"}),"classification_review_required");
                Status(await Deliver(new{operation="assessment",assignmentId,unitVersionId}),"classification_review_required");
                Status(await Deliver(new{operation="release",locale="el"}),"locked");
                // Test-only clock shift for the Day 7 acceptance boundary.
                await AgeSyntheticAssignment(assignmentId,learner,169);
                var historicalRelease=await db.Database.SqlQuery<DateTimeOffset>($"SELECT released_at AS \"Value\" FROM hub.training_learner_units WHERE id={assignmentId}").SingleAsync();
                Status(await Deliver(new{operation="release",locale="el"}),"no_approved_next_unit");
                await SeedUnit("U12",11,12,2,position);
                Status(await Deliver(new{operation="release",locale="en"}),"classification_review_required");
                var transitioned=await Deliver(new{operation="release",locale="el"});
                Status(transitioned,"released");
                Check.Equal(2,transitioned.GetProperty("unit_number").GetInt32(),"Classification restarted or skipped the learner's sequence.");
                Check.True(transitioned.GetProperty("assessment").ValueKind==JsonValueKind.Null&&!transitioned.GetProperty("clock").GetProperty("quiz_ready").GetBoolean(),
                    "A prospective transition reused a score or inherited a previously unlocked quiz.");
                var retry=await Deliver(new{operation="release",locale="el"});
                Check.Equal(transitioned.GetProperty("assignment_id").GetGuid(),retry.GetProperty("assignment_id").GetGuid(),"Classification release retry created a second successor.");
                Check.Equal(transitioned.GetProperty("released_at").GetString(),retry.GetProperty("released_at").GetString(),"Retry restarted the new clock.");
                var snapshot=await Read(200);
                Check.True(!snapshot.GetProperty("classification_changed").GetBoolean(),"Effective classification did not follow the newly assigned revision.");
                Check.Equal("U12",snapshot.GetProperty("age_band").GetString(),"The new effective classification was not used.");
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM hub.training_learner_units u
                      JOIN hub.training_unit_assessments g ON g.assignment_id=u.id AND g.unit_version_id=u.unit_version_id
                      JOIN hub.training_unit_lesson_completions c ON c.assignment_id=u.id AND c.unit_version_id=u.unit_version_id
                      JOIN hub.training_enrollments e ON e.learner_id=u.learner_id
                      WHERE u.id={assignmentId} AND u.unit_version_id={unitVersionId} AND u.released_at={historicalRelease}
                        AND e.age_band='U10' AND g.score=1 AND g.total=3 AND g.submitted_at={grade.GetProperty("submitted_at").GetDateTimeOffset().ToUniversalTime()}
                        AND c.completed_at={completed.GetProperty("lesson_completed_at").GetDateTimeOffset().ToUniversalTime()}) AS "Value"
                    """).SingleAsync(),"Transition changed prior assessment, lesson completion, assignment clock, or enrollment.");
                return originalAssignment;
            }

            if(recoverWithdrawn)
            {
                await Exec($"SELECT hub.admin_review_training_unit({adminDigest},'withdraw',{version},'U12','el','all',1,3,NULL,NULL,NULL,NULL,NULL,NULL,{reviewReason},true)");
                Status(await Deliver(new{operation="read"}),"unit_review_required");
                Status(await Deliver(new{operation="release",locale="el"}),"locked");
                Status(await Deliver(new{operation="release",locale="en"}),"unit_review_required");
            }
            await AgeSyntheticAssignment(assignmentId,learner,169);
            if(exerciseAutoRelease&&fanScope)
            {
                FixtureConfiguration.ValidateConnection(db.Database.GetConnectionString(),"lefteria_tests");
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT (current_database()={FixtureConfiguration.ExpectedDatabase}
                      AND host(inet_server_addr())='127.0.0.1' AND inet_server_port()={FixtureConfiguration.ExpectedPort}
                      AND current_user='lefteria_tests' AND session_user='lefteria_tests') AS "Value"
                    """).SingleAsync(),"Mixed Fan worker refused non-fixture server.");
                await using var packHold=await db.Database.BeginTransactionAsync();
                async Task<JsonElement> PackJson(FormattableString sql)
                {
                    using var doc=JsonDocument.Parse(await db.Database.SqlQuery<string>(sql).SingleAsync());
                    return doc.RootElement.Clone();
                }
                async Task<int> PackCount(Guid subject)=>await db.Database.SqlQuery<int>($"""
                    SELECT count(*)::integer AS "Value" FROM hub.training_learner_units WHERE learner_id={subject}
                    """).SingleAsync();
                async Task<string> PriorEvidence(Guid id)=>await db.Database.SqlQuery<string>($"""
                    SELECT jsonb_build_array(to_jsonb(a),to_jsonb(c),to_jsonb(g))::text AS "Value"
                    FROM hub.training_learner_units a
                    JOIN hub.training_unit_lesson_completions c ON c.assignment_id=a.id AND c.unit_version_id=a.unit_version_id
                    JOIN hub.training_unit_assessments g ON g.assignment_id=a.id AND g.unit_version_id=a.unit_version_id
                    WHERE a.id={id}
                    """).SingleAsync();
                var heldPrior=await PriorEvidence(assignmentId);
                var otherIdentity=Guid.NewGuid();var otherPhone=database.NewPhone();
                var otherPayment=Guid.NewGuid();var otherSubscription=Guid.NewGuid();
                var otherDigest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
                var otherOrder="LFC"+otherPayment.ToString("N")[..27];
                var otherCapture=capture+"9";
                var otherReview=Guid.NewGuid();var otherLearner=Guid.NewGuid();
                await Exec($"""
                    INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at,last_login,birthday)
                      VALUES({otherIdentity},{otherPhone.Digits},'fan','Synthetic mixed pack Fan',true,'Web/PWA',
                        clock_timestamp()-interval '1 day',clock_timestamp()-interval '1 hour',((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '13 years')::date);
                    SELECT hub.admin_training_fan_age_review({adminDigest},'verify',{otherIdentity},{version},'U14','reviewed_guardian',
                      'in_person_document',{otherReview},true);
                    """);
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT hub.fan_subscription_age_eligible({otherIdentity},'lefteria_fc_academy','player') AS "Value"
                    """).SingleAsync(),"Synthetic comparison Fan failed exact age eligibility before payment.");
                await Exec($"""
                    INSERT INTO finance.payment_requests(id,organization_id,actor_id,client_request_id,order_id,purpose,amount_cents,
                      currency,payer_email,payer_first_name,payer_last_name,callback_digest,status)
                      VALUES({otherPayment},'lefteria_fc_academy',{otherIdentity},{otherPayment},{otherOrder},
                      'fan_hub_player',1800,'EUR','ci@example.invalid','CI','Fan',{otherDigest},'ready');
                    INSERT INTO hub.fan_subscriptions(id,subscriber_identity_id,organization_id,status,audience_parent,audience_player,provider,consent_at)
                      VALUES({otherSubscription},{otherIdentity},'lefteria_fc_academy','pending',false,true,'payabl',clock_timestamp());
                    INSERT INTO hub.fan_checkout_links(subscription_id,payment_request_id,track)
                      VALUES({otherSubscription},{otherPayment},'player');
                    SELECT finance.apply_payabl_notification({otherPayment},{otherDigest},{otherCapture},'capture',0,
                      {DateTimeOffset.UtcNow.ToUnixTimeSeconds()},{otherOrder},'',1800,'EUR');
                    SELECT hub.sync_mobile_fan_payabl({otherIdentity},'lefteria_fc_academy');
                    INSERT INTO hub.training_learners(id,organization_id,kind,fan_identity_id)
                      VALUES({otherLearner},'lefteria_fc_academy','fan_player',{otherIdentity});
                    INSERT INTO hub.training_enrollments(learner_id,policy_version,age_band,position)
                      VALUES({otherLearner},{version},'U14','all');
                    """);
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT (hub.training_auto_fan_authority({fanIdentity},{version},'U12')
                      AND hub.training_auto_fan_authority({otherIdentity},{version},'U14')
                      AND EXISTS(SELECT 1 FROM hub.fan_subscriptions s JOIN hub.fan_checkout_links l ON l.subscription_id=s.id
                        JOIN finance.payment_requests p ON p.id=l.payment_request_id
                        JOIN finance.payment_notifications n ON n.request_id=p.id
                        WHERE s.id={otherSubscription} AND s.subscriber_identity_id={otherIdentity}
                          AND p.id={otherPayment} AND p.actor_id={otherIdentity}
                          AND s.organization_id='lefteria_fc_academy' AND p.organization_id=s.organization_id
                          AND l.track='player' AND s.audience_player AND NOT s.audience_parent
                          AND s.status='active' AND p.status='paid' AND p.captured_transaction_id={otherCapture}
                          AND n.event_type='capture' AND n.error_code=0)) AS "Value"
                    """).SingleAsync(),"Mixed worker requires independently verified captured Player checkout authority.");
                var otherUnits=new Guid[2];
                for(var week=1;week<=2;week++)
                {
                    var content=Guid.NewGuid();var revision=Guid.NewGuid();var comparisonQuiz=quizzes[(week,"all")];
                    await Exec($"""
                        INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,age_min,age_max,provenance,approved_by,approved_at,published_at)
                          VALUES({content},'lefteria_fc_academy','article','published','Synthetic U14 comparison lesson',true,13,14,'human',
                            {owner},clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
                        INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
                          VALUES({revision},{content},1,'Synthetic U14 comparison body '||{week}::text,'passed','passed');
                        SELECT hub.admin_manage_training_lesson_band({adminDigest},'approve',{content},{version},'U14','el',
                          {revision},1,0,'passing',{reviewReason},true);
                        """);
                    var review=await PackJson($"""
                        SELECT hub.admin_review_training_unit({adminDigest},'approve',{version},'U14','el','all',{week},0,{content},1,
                          {comparisonQuiz},hub.training_quiz_fingerprint({comparisonQuiz}),'Synthetic U14 comparison objective',10,{reviewReason},true)::text AS "Value"
                        """);
                    otherUnits[week-1]=review.GetProperty("unit_version_id").GetGuid();
                }
                var otherAssignment=Guid.NewGuid();var otherReleased=DateTimeOffset.UtcNow.AddHours(-170);
                await Exec($"""
                    INSERT INTO hub.training_learner_units(id,learner_id,unit_version_id,unit_number,released_at)
                      VALUES({otherAssignment},{otherLearner},{otherUnits[0]},1,{otherReleased});
                    INSERT INTO hub.training_unit_lesson_completions(assignment_id,unit_version_id,completed_at)
                      VALUES({otherAssignment},{otherUnits[0]},{otherReleased.AddHours(1)});
                    INSERT INTO hub.training_unit_assessments(assignment_id,unit_version_id,score,total,submitted_at,answer_digest)
                      VALUES({otherAssignment},{otherUnits[0]},3,3,{otherReleased.AddHours(97)},repeat('a',64));
                    """);
                var otherPrior=await PriorEvidence(otherAssignment);
                var source=await PackJson($"""
                    SELECT jsonb_build_object('content',n.lesson_content_id,'decision',n.lesson_decision_version,'quiz',n.quiz_id,
                      'version',n.version,'previous_content',p.lesson_content_id,'previous_decision',p.lesson_decision_version)::text AS "Value"
                    FROM hub.training_unit_versions n CROSS JOIN hub.training_unit_versions p
                    WHERE n.id=hub.current_training_unit_version({version},'U12','el','all',2) AND p.id={unitVersionId}
                    """);
                var anchor=source.GetProperty("content").GetGuid();var decision=source.GetProperty("decision").GetInt32();
                var quizId=source.GetProperty("quiz").GetGuid();var previousContent=source.GetProperty("previous_content").GetGuid();
                var previousDecision=source.GetProperty("previous_decision").GetInt32();var priorVersion=source.GetProperty("version").GetInt32();
                Check.True(anchor!=previousContent,"Pack requires distinct approved lessons.");
                var versionReview=await PackJson($"""
                    SELECT hub.admin_review_training_unit({adminDigest},'approve',{version},'U12','el','all',2,{priorVersion},{anchor},{decision},
                      {quizId},hub.training_quiz_fingerprint({quizId}),'Synthetic Fan pack successor objective',10,{reviewReason},true)::text AS "Value"
                    """);
                var preparedUnit=versionReview.GetProperty("unit_version_id").GetGuid();
                var prepared=await PackJson($"""
                    SELECT hub.admin_prepare_training_unit_pack({adminDigest},{preparedUnit},jsonb_build_array(
                       jsonb_build_object('lesson_content_id',{anchor},'lesson_decision_version',{decision},'discipline','technical'),
                       jsonb_build_object('lesson_content_id',{previousContent},'lesson_decision_version',{previousDecision},'discipline','tactical')),
                       'Synthetic weekly pack holds Fan scalar delivery',true)::text AS "Value"
                    """);
                Check.Equal("prepared",prepared.GetProperty("status").GetString(),"No prepared Fan pack.");
                Check.True(!prepared.GetProperty("delivery_enabled").GetBoolean(),"Preparation activated Fan pack.");
                await Exec($"""
                    UPDATE hub.training_fan_auto_release SET next_check_at=clock_timestamp()-interval '2 minutes'
                      WHERE learner_id={learner} AND enabled;
                    INSERT INTO hub.training_fan_auto_release(learner_id,enabled,changed_at,next_check_at)
                      VALUES({otherLearner},true,clock_timestamp(),clock_timestamp()-interval '1 minute');
                    """);
                Check.Equal(1,await AutoReleaseInFixtureTransaction(true),"Prepared pack blocked unrelated paid Fan legacy learner.");
                Check.Equal(1,await PackCount(learner),"Pack was issued.");Check.Equal(2,await PackCount(otherLearner),"Legacy Fan did not advance.");
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM hub.training_fan_auto_release WHERE learner_id={learner} AND enabled
                      AND next_check_at>clock_timestamp() AND next_check_at<=clock_timestamp()+interval '15 minutes')
                      AND NOT EXISTS(SELECT 1 FROM hub.training_learner_units WHERE unit_version_id={preparedUnit})
                      AND NOT EXISTS(SELECT 1 FROM hub.training_lesson_ready_notices WHERE unit_version_id={preparedUnit})
                      AND NOT EXISTS(SELECT 1 FROM hub.training_quiz_notice_queue WHERE unit_version_id={preparedUnit})
                      AND NOT EXISTS(SELECT 1 FROM hub.training_unit_lesson_completions WHERE unit_version_id={preparedUnit})
                      AND NOT EXISTS(SELECT 1 FROM hub.training_unit_assessments WHERE unit_version_id={preparedUnit})
                      AND (SELECT count(*) FROM hub.training_learner_units a JOIN hub.training_lesson_ready_notices n
                        ON n.assignment_id=a.id AND n.unit_version_id=a.unit_version_id WHERE a.learner_id={otherLearner}
                          AND a.unit_number=2 AND a.unit_version_id={otherUnits[1]}
                          AND a.released_at>clock_timestamp()-interval '1 minute')=1 AS "Value"
                    """).SingleAsync(),"Held pack wrote evidence or legacy learner missed exact successor/notice.");
                await TriggerNextAutoCheck(learner,true);await TriggerNextAutoCheck(otherLearner,true);
                Check.Equal(0,await AutoReleaseInFixtureTransaction(true),"Retry produced premature or repeated legacy assignment.");
                var successor=await PackJson($"""
                    SELECT hub.admin_review_training_unit({adminDigest},'approve',{version},'U12','el','all',2,{priorVersion+1},{anchor},{decision},
                      {quizId},hub.training_quiz_fingerprint({quizId}),'Synthetic replacement objective',10,{reviewReason},true)::text AS "Value"
                    """);
                var replacement=successor.GetProperty("unit_version_id").GetGuid();
                Check.True(replacement!=preparedUnit,"Reviewed replacement reused prepared pack.");
                await TriggerNextAutoCheck(learner,true);
                Check.Equal(1,await AutoReleaseInFixtureTransaction(true),"Reviewed unsealed replacement did not recover held Fan.");
                Check.Equal(2,await PackCount(learner),"Held Fan did not advance.");Check.Equal(2,await PackCount(otherLearner),"Legacy Fan advanced twice.");
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT (SELECT count(*) FROM hub.training_learner_units a JOIN hub.training_lesson_ready_notices n
                        ON n.assignment_id=a.id AND n.unit_version_id=a.unit_version_id WHERE a.learner_id={learner}
                          AND a.unit_number=2 AND a.unit_version_id={replacement})=1
                      AND NOT EXISTS(SELECT 1 FROM hub.training_learner_units WHERE unit_version_id={preparedUnit})
                      AND EXISTS(SELECT 1 FROM hub.training_unit_delivery_shapes WHERE unit_version_id={preparedUnit}
                        AND delivery_mode='pack_prepared' AND item_count=2) AS "Value"
                    """).SingleAsync(),"Replacement retry altered pack evidence or missed exact notice.");
                Check.Equal(heldPrior,await PriorEvidence(assignmentId),"Held Fan prior evidence changed.");
                Check.Equal(otherPrior,await PriorEvidence(otherAssignment),"Legacy Fan prior evidence changed.");
                await packHold.RollbackAsync();
            }
            if(exerciseAutoRelease)
            {
                // Both negative cases use the disposable owner transaction;
                // neither changes the paid learner or successor after rollback.
                // A school calendar pause applies to automatic issuance too;
                // preserve the existing due queue retry and issued assignment.
                // This entire settings decision is rolled back with its audit.
                if(!fanScope)
                {
                    await using var schoolPause=await db.Database.BeginTransactionAsync();
                    await Exec($"SELECT hub.admin_training_school_calendar({adminDigest},'save','all',0,'paused',NULL,'Synthetic school break',{Guid.NewGuid()})");
                    await TriggerNextAutoCheck(learner,false);
                    Check.Equal(0,await AutoReleaseInFixtureTransaction(false),"The automatic worker ignored the school pause.");
                    Check.Equal(0,await db.Database.SqlQuery<int>($"""
                        SELECT count(*)::integer AS "Value" FROM hub.training_learner_units
                        WHERE learner_id={learner} AND unit_number=2
                        """).SingleAsync(),"A paused school received a new assignment.");
                    Check.True(await db.Database.SqlQuery<bool>($"""
                        SELECT EXISTS(SELECT 1 FROM hub.training_academy_auto_release
                          WHERE learner_id={learner} AND next_check_at>clock_timestamp()) AS "Value"
                        """).SingleAsync(),"Paused automatic delivery did not retain the bounded retry.");
                    await schoolPause.RollbackAsync();
                }
                await using(var noAuthority=await db.Database.BeginTransactionAsync())
                {
                    await TriggerNextAutoCheck(learner,fanScope);
                    if(fanScope)
                        await Exec($"SELECT finance.apply_payabl_notification({payment},{digest},{capture},'refund',0,{DateTimeOffset.UtcNow.ToUnixTimeSeconds()},{order},'',1800,'EUR')");
                    else
                        await Exec($"UPDATE club.football_locations SET is_active=false WHERE id={site}");
                    Check.Equal(0,await AutoReleaseInFixtureTransaction(fanScope),"A learner with revoked authorization received a successor.");
                    await noAuthority.RollbackAsync();
                }
                await using(var noSuccessor=await db.Database.BeginTransactionAsync())
                {
                    await TriggerNextAutoCheck(learner,fanScope);
                    var band=fanScope?"U12":"U10";
                    await Exec($"SELECT hub.admin_review_training_unit({adminDigest},'withdraw',{version},{band},'el',{position},2,1,NULL,NULL,NULL,NULL,NULL,NULL,{reviewReason},true)");
                    Check.Equal(0,await AutoReleaseInFixtureTransaction(fanScope),"The worker used a withdrawn or mismatched successor.");
                    await noSuccessor.RollbackAsync();
                }
                await Deliver(new{operation="set_auto_release",autoReleaseEnabled=false},noticeVersion:autoVersion);
                await TriggerNextAutoCheck(learner,fanScope);
                Check.Equal(0,await AutoRelease(fanScope),"The worker ignored the learner opting out.");
                await Deliver(new{operation="set_auto_release",autoReleaseEnabled=true},noticeVersion:autoVersion);
                if(!fanScope&&!beforeFirst)
                    await VerifyAcademyDay7YouthCutoffAsync(db,player,owner,playerIdentity,learner,assignmentId);
                var actualRelease=DateTimeOffset.UtcNow;
                int[] runs;
                if(fanScope)
                {
                    // The separately paid and verified Fan worker does not
                    // read even an explicitly bad Academy-only review.
                    await Exec($"""
                        UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
                          academy_youth_cutoff_approved_by={owner},
                          academy_youth_cutoff_approved_at=clock_timestamp()+interval '1 hour'
                        WHERE singleton AND approved_by={owner}
                        """);
                    try { runs=await Task.WhenAll(AutoRelease(true),AutoRelease(true)); }
                    finally
                    {
                        await Exec($"""
                            UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=false,
                              academy_youth_cutoff_approved_by=NULL,academy_youth_cutoff_approved_at=NULL
                            WHERE singleton AND approved_by={owner}
                            """);
                    }
                }
                else runs=await Task.WhenAll(AutoRelease(false),AutoRelease(false));
                Check.Equal(1,runs.Sum(),"Concurrent worker retries did not issue exactly one successor.");
                var automatic=await Deliver(new{operation="read"});
                Status(automatic,"released");
                Check.Equal(2,automatic.GetProperty("unit_number").GetInt32(),"Wrong automatically released week.");
                Check.True((automatic.GetProperty("released_at").GetDateTimeOffset()-actualRelease).Duration()<TimeSpan.FromSeconds(15),
                    "The new week was backdated instead of using the actual release clock.");
                Check.Equal(1,await db.Database.SqlQuery<int>($"""
                    SELECT count(*)::integer AS "Value" FROM hub.training_lesson_ready_notices n
                      JOIN hub.training_learner_units a ON a.id=n.assignment_id AND a.unit_version_id=n.unit_version_id
                      WHERE a.learner_id={learner} AND a.unit_number=2
                    """).SingleAsync(),"Concurrent issuance did not generate precisely one lesson-ready notice.");
                // The normal advance below is now a retry of the worker's result.
            }
            var next=recoverWithdrawn?await Deliver(new{operation="release",locale="el"}):
                await Deliver(new{operation="advance",assignmentId,unitVersionId});
            if(recoverWithdrawn)
            {
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM hub.training_unit_assessments g
                      WHERE g.assignment_id={assignmentId} AND g.unit_version_id={unitVersionId} AND g.score=1
                        AND g.total=3 AND g.submitted_at={grade.GetProperty("submitted_at").GetDateTimeOffset().ToUniversalTime()})
                    AND (SELECT count(*) FROM hub.training_learner_units WHERE learner_id={learner} AND unit_number=1)=2 AS "Value"
                    """).SingleAsync(),"Withdrawing assessed material changed the earned grade or created another attempt.");
                var retry=await Deliver(new{operation="release",locale="el"});
                Check.Equal(next.GetProperty("assignment_id").GetGuid(),retry.GetProperty("assignment_id").GetGuid(),"Graded withdrawal released an extra week.");
            }
            Status(next,"released");
            Check.True(next.GetProperty("lesson_ready_notice").GetBoolean(),"Successor did not receive a new notice.");
            Check.Equal(2,next.GetProperty("unit_number").GetInt32(),"Day 7 did not advance a learner with a low assessment score.");
            Check.True(next.GetProperty("assignment_id").GetGuid()!=assignmentId &&
                next.GetProperty("assessment").ValueKind==JsonValueKind.Null &&
                !next.GetProperty("clock").GetProperty("quiz_ready").GetBoolean(),"New unit reused prior evidence or clock.");
            var repeatedAdvance=await Deliver(new{operation="advance",assignmentId,unitVersionId});
            Status(repeatedAdvance,"released");
            Check.Equal(next.GetProperty("assignment_id").GetGuid(),repeatedAdvance.GetProperty("assignment_id").GetGuid(),
                "Repeating advancement should never create another successor.");
            Check.Equal(next.GetProperty("released_at").GetString(),repeatedAdvance.GetProperty("released_at").GetString(),
                "Repeating advancement should never restart the next week's clock.");
            var resumed=await Deliver(new{operation="read"});
            Status(resumed,"released");
            Check.Equal(next.GetProperty("assignment_id").GetGuid(),resumed.GetProperty("assignment_id").GetGuid(),
                "Resuming after advancement should open the same successor.");
            return originalAssignment;
        }
        Check.True(!await db.Database.SqlQueryRaw<bool>("SELECT EXISTS(SELECT 1 FROM hub.training_review_release) OR EXISTS(SELECT 1 FROM hub.training_delivery_release) AS \"Value\"").SingleAsync(),
            "Acceptance requires empty review and delivery gates in the disposable fixture.");
        async Task ApproveLegacyFan()
        {
            var fingerprint=await db.Database.SqlQuery<string>($"""
                SELECT hub.training_legacy_snapshot({fanIdentity},'fan')->>'fingerprint' AS "Value"
                """).SingleAsync();
            await Exec($"SELECT hub.admin_review_training_legacy({adminDigest},{fanIdentity},'fan',NULL,{fingerprint},{Guid.NewGuid()},true)");
        }
        async Task<DateTimeOffset> LegacyDue(string audience)=>await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT next_due_at AS "Value" FROM hub.fan_lesson_schedules
            WHERE identity_id={fanIdentity} AND organization_id='lefteria_fc_academy' AND audience={audience}
            """).SingleAsync();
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
                await Exec($"UPDATE identity.mobile_identities SET birthday=((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '11 years')::date WHERE id={fanIdentity}");
                await Exec($"INSERT INTO hub.training_age_policies(version,season_start,season_end,age_reference_date,reviewed_by,enabled,fan_enrollment_enabled) VALUES({version},(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-30,(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date+100,(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date,{owner},true,true)");
                await Exec($"INSERT INTO hub.training_age_policy_bands(policy_version,age_years,age_band) SELECT {version},y,CASE WHEN y=6 THEN 'U6' WHEN y<=8 THEN 'U8' WHEN y<=10 THEN 'U10' WHEN y<=12 THEN 'U12' WHEN y<=14 THEN 'U14' WHEN y<=16 THEN 'U16' ELSE 'U18' END FROM generate_series(6,18) y");
                if(!paidFanFourWeeks)
                {
                    await Exec($"INSERT INTO finance.payment_requests(id,organization_id,actor_id,client_request_id,order_id,purpose,amount_cents,currency,payer_email,payer_first_name,payer_last_name,callback_digest,status) VALUES({payment},'lefteria_fc_academy',{fanIdentity},{payment},{order},'fan_hub_both',1800,'EUR','ci@example.invalid','CI','Fan',{digest},'ready')");
                    await Exec($"INSERT INTO hub.fan_subscriptions(id,subscriber_identity_id,organization_id,status,audience_parent,audience_player,provider,consent_at) VALUES({subscription},{fanIdentity},'lefteria_fc_academy','pending',true,true,'payabl',clock_timestamp())");
                    await Exec($"INSERT INTO hub.fan_checkout_links(subscription_id,payment_request_id,track) VALUES({subscription},{payment},'both')");
                }
                await setup.CommitAsync();
            }
            var login=await LoginAsync(client,phone,"player");
            var playerToken=login.GetProperty("token").GetString()!;
            if(playerX)
            {
                await Exec($"INSERT INTO hub.training_delivery_release(singleton,approved_by,enabled) VALUES(true,{owner},true)");
                await CheckPlayerXAsync(client,db,phone,playerIdentity,fanIdentity,player,playerToken,
                    async () =>
                    {
                        await Exec($"SELECT hub.admin_training_fan_age_review({adminDigest},'verify',{fanIdentity},{version},'U12','reviewed_guardian','in_person_document',{reviewCase},true)");
                        await SeedRenewal(parentRenewal,"parent");
                        await VerifyRenewalPayment(parentRenewal,"parent","capture");
                    },
                    async () =>
                    {
                        await VerifyRenewalPayment(parentRenewal,"parent","refund");
                        await SeedRenewal(mainPlayerCheckout,"player");
                    },
                    kind=>VerifyRenewalPayment(mainPlayerCheckout,"player",kind));
                return;
            }
            if(academyLegacyQuizReconciliation)
            {
                await VerifyAcademyLegacyQuizReconciliationAsync(db,client,player,owner,playerIdentity,adminDigest);
                return;
            }
            Status(await Read(200),"not_started");
            if(academyLessonStart||academyExactReminders||academyPassingSupplemental)
            {
                // Both the pre- and post-birthday birthdays must map to U18
                // for this probe; do not make a season-band move the reason it denies.
                await Exec($"UPDATE hub.training_age_policies SET age_reference_date=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-7 WHERE version={version} AND reviewed_by={owner}");
                await Exec($"UPDATE club.academy_player_private_profiles SET birth_date_override=((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '18 years'+interval '1 day')::date WHERE player_id={player} AND updated_by={owner}");
                if(academyLessonStart)
                    await VerifyAcademyYouthEnrollmentCutoffAsync(db,client,player,owner,playerIdentity,phone.Digits,adminDigest);
            }
            var academy=await Start(200);
            Status(academy,"enrolled");
            Check.True(academy.GetProperty("created").GetBoolean(),"Explicit Academy Start did not create an enrollment.");
            Check.Equal(academyLessonStart||academyExactReminders||academyPassingSupplemental?"U18":"U10",academy.GetProperty("age_band").GetString(),"Canonical Academy age differs.");
            Check.Equal(version,academy.GetProperty("policy_version").GetInt32(),"Policy version differs.");
            var academyWorkspace=await Read(200);
            Stable(academy,academyWorkspace);
            Check.Equal(0,academyWorkspace.GetProperty("classrooms").GetArrayLength(),
                "Unreviewed curriculum must not appear in Training Hub.");

            await PostAsync(client,"/api/mobile/hub/training-delivery",new{operation="read"},503);
            await Exec($"INSERT INTO hub.training_delivery_release(singleton,approved_by,enabled) VALUES(true,{owner},true)");
            await Deliver(new{operation="set_reminders",remindersEnabled=true},503,3);
            await Exec($"UPDATE hub.training_delivery_release SET quiz_reminders_enabled=true WHERE approved_by={owner}");
            Check.Equal(0,await PrepareQuizNotices(false),"Default-off notice worker unexpectedly processed work.");
            await Exec($"UPDATE hub.training_delivery_release SET quiz_notices_enabled=true WHERE approved_by={owner}");
            Status(await PostAsync(client,"/api/mobile/hub/training-delivery",new{operation="read"},200),"not_released");
            Status(await PostAsync(client,"/api/mobile/hub/training-delivery",new{operation="release",locale="el"},200),"no_approved_unit");
            Stable(academy,await Start(200));
            await Exec($"INSERT INTO hub.training_review_release(singleton,approved_by,enabled) VALUES(true,{owner},true)");
            if(academyPassingSupplemental)
            {
                var position=academy.GetProperty("verified_position").GetString()!;
                await SeedUnit("U18",17,18,1,position);
                var released=await Deliver(new{operation="release",locale="el"});
                Status(released,"released");
                var assignment=released.GetProperty("assignment_id").GetGuid();
                var revision=released.GetProperty("unit_version_id").GetGuid();
                var learner=academy.GetProperty("learner_id").GetGuid();
                await AgeSyntheticAssignment(assignment,learner,49);
                var completed=await Deliver(new{operation="complete",assignmentId=assignment,unitVersionId=revision});
                Check.True(completed.GetProperty("lesson_completed_at").ValueKind==JsonValueKind.String,
                    "Supplemental fixture needs genuine lesson completion.");
                await Exec($"UPDATE hub.training_delivery_release SET passing_game_enabled=true WHERE approved_by={owner}");
                await VerifyAcademyPassingSupplementalAsync(db,client,player,owner,adminDigest,version,position,
                    playerIdentity,phone.Digits,learner,assignment,revision,passingScenario,passingArticle,
                    passingArticleRevision,passingArticleBrief);
                return;
            }
            if(academyLessonStart||academyExactReminders)
            {
                var stateConfiguration=tracked.Services.GetRequiredService<IConfiguration>();
                var oldStateFlag=stateConfiguration[AcademyLessonStateFlag];
                try
                {
                    stateConfiguration[AcademyLessonStateFlag]="true";
                    await Exec($"UPDATE hub.training_delivery_release SET academy_lesson_start_enabled=true WHERE approved_by={owner}");
                    await ProbeAcademyLessonStateAsync(client,200);
                    using var fanClient=tracked.CreateClient(new(){AllowAutoRedirect=false});
                    var fanClientNumber=++clientSequence;
                    database.TrackClient(fanClientNumber);
                    fanClient.DefaultRequestHeaders.Add("X-Identity-Test-Client",fanClientNumber.ToString());
                    await LoginAsync(fanClient,phone,"fan");
                    await ProbeAcademyLessonStateAsync(fanClient,403);
                    await ProbeAcademyAdultPathwayAsync(fanClient,403);
                    await ProbeAcademyContinuationAsync(fanClient,403,Guid.NewGuid(),Guid.NewGuid());
                    await ProbeAcademyContinuationStateAsync(fanClient,403);
                    await ProbeAcademyFinishBindingAsync(fanClient,403,Guid.NewGuid(),Guid.NewGuid());
                    await ProbeAcademyAgePathwayAsync(fanClient,403);
                    if(academyExactReminders)
                        await ProbeAcademyExactReminderAsync(fanClient,HttpMethod.Get,"reminder-preference",403);
                }
                finally
                {
                    await Exec($"UPDATE hub.training_delivery_release SET academy_lesson_start_enabled=false WHERE approved_by={owner}");
                    stateConfiguration[AcademyLessonStateFlag]=oldStateFlag;
                }
                await SeedUnit("U18",17,18,1,academy.GetProperty("verified_position").GetString()!,locale:continuationLocale);
                var released=await Deliver(new{operation="release",locale=continuationLocale});
                Status(released,"released");
                var assignment=released.GetProperty("assignment_id").GetGuid();
                var revision=released.GetProperty("unit_version_id").GetGuid();
                var exactAcademyLearner=academy.GetProperty("learner_id").GetGuid();
                await AgeSyntheticAssignment(assignment,exactAcademyLearner,academyExactReminders?145:48);
                if(academyExactReminders)
                {
                    var position=academy.GetProperty("verified_position").GetString()!;
                    await VerifyAcademyExactRemindersAsync(db,client,stateConfiguration,player,owner,site,
                        assignment,revision,exactAcademyLearner,
                        async ()=>{await SeedUnit("U18",17,18,1,position,1);},
                        ()=>Deliver(new{operation="release",locale="el"},noticeVersion:0),
                        ()=>Deliver(new{operation="complete",assignmentId=assignment,unitVersionId=revision},noticeVersion:0),
                        ()=>PrepareQuizNotices(false));
                    return;
                }
                await VerifyAcademyQuizNoticeYouthCutoffAsync(db,player,owner,assignment,revision,
                    ()=>Deliver(new{operation="complete",assignmentId=assignment,unitVersionId=revision}),
                    ()=>Deliver(new{operation="read"}),hours=>AgeSyntheticAssignment(assignment,exactAcademyLearner,hours));
                Status(await Deliver(new{operation="read"}),"released");
                Status(await Deliver(new{operation="read"}),"released");
                await VerifyAcademyYouthDeliveryCutoffAsync(db,client,player,owner,playerIdentity,
                    academy.GetProperty("learner_id").GetGuid(),assignment,revision);
                await VerifyAcademyLegacyEducationCutoffAsync(db,client,player,owner,playerIdentity,phone.Digits);
                await VerifyAcademyLegacyScheduleWorkerAsync(db,player,owner,playerIdentity,site,accountDigest);
                await VerifyAcademyDobCorrectionGateAsync(db,player,owner,playerIdentity,phone.Digits,
                    city,site,scope,group,adminDigest,assignment,revision);
                await VerifyAcademyAgePathwayAsync(db,client,tracked.Services.GetRequiredService<IConfiguration>(),
                    player,owner,site,assignment);
                await VerifyAcademyLessonStartCheckpointAsync(db,player,owner,playerIdentity,phone.Digits,
                    assignment,revision,client,tracked.Services.GetRequiredService<IConfiguration>(),continuationLocale,
                    async ()=>{await PostAsync(client,"/api/mobile/auth/training-session/logout",new{},200);});
                return;
            }
            if(academyEnglish)
            {
                var learner=academy.GetProperty("learner_id").GetGuid();
                var position=academy.GetProperty("verified_position").GetString()!;
                Task<Guid> Approve(int week,string locale)=>SeedUnit("U10",9,10,week,position,locale:locale);
                Task<string> SnapshotWeekOne()=>db.Database.SqlQuery<string>($"""
                    SELECT jsonb_build_array(to_jsonb(a),to_jsonb(c),to_jsonb(g))::text AS "Value"
                    FROM hub.training_learner_units a
                    JOIN hub.training_unit_lesson_completions c ON c.assignment_id=a.id AND c.unit_version_id=a.unit_version_id
                    JOIN hub.training_unit_assessments g ON g.assignment_id=a.id AND g.unit_version_id=a.unit_version_id
                    JOIN hub.training_learners l ON l.id=a.learner_id
                    WHERE a.learner_id={learner} AND a.unit_number=1 AND l.organization_id='lefteria_fc_academy'
                      AND l.kind='academy_player' AND l.academy_player_id={player} AND l.fan_identity_id IS NULL
                    """).SingleAsync();
                await VerifyEnglishAcademyJourneyAsync(learner,Deliver,DeliverFeedback,Approve,AgeSyntheticAssignment,SnapshotWeekOne,
                    async ()=>{await PostAsync(client,"/api/mobile/auth/training-session/logout",new{},200);});
                return;
            }
            if(academyFourWeeks||paidFanFourWeeks)
            {
                var subjectEnrollment=academy;
                var band=paidFanFourWeeks?"U12":"U10";
                if(paidFanFourWeeks)
                {
                    var fanTokenResult=await PostAsync(client,"/api/mobile/auth/switch-role",new{role="fan"},200);
                    client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",fanTokenResult.GetProperty("token").GetString()!);
                    using(var session=JsonDocument.Parse(await db.Database.SqlQuery<string>($"""
                        SELECT jsonb_build_object('sid',device_session_id,'generation',generation)::text AS "Value"
                        FROM identity.training_mobile_sessions WHERE identity_id={fanIdentity} AND revoked_at IS NULL
                        """).SingleAsync()))
                    {
                        fanSession=session.RootElement.GetProperty("sid").GetGuid();
                        fanGeneration=session.RootElement.GetProperty("generation").GetInt64();
                    }
                    Check.True(fanSession!=Guid.Empty&&fanGeneration>0,"Fan journey requires a tracked session.");
                    await Exec($"SELECT hub.admin_training_fan_age_review({adminDigest},'verify',{fanIdentity},{version},'U12','reviewed_guardian','in_person_document',{reviewCase},true)");
                    await SeedRenewal(parentRenewal,"parent");
                    await VerifyRenewalPayment(parentRenewal,"parent","capture");
                    await Read(403);await Start(403); // Captured Parent-only track cannot open learner classroom.
                    await Deliver(new{operation="read"},403);
                    await VerifyRenewalPayment(parentRenewal,"parent","refund");
                    await SeedRenewal(mainPlayerCheckout,"player");
                    await Read(403);await Start(403); // Independently reviewed, but Player payment still pending.
                    await Deliver(new{operation="read"},403);
                    Check.True(!await db.Database.SqlQuery<bool>($"""
                        SELECT EXISTS(SELECT 1 FROM hub.training_learners WHERE fan_identity_id={fanIdentity}) AS "Value"
                        """).SingleAsync(),"Denied Fan track checks created a learner.");
                    await VerifyRenewalPayment(mainPlayerCheckout,"player","capture");
                    Status(await Read(200),"not_started");
                    subjectEnrollment=await Start(200);
                    Status(subjectEnrollment,"enrolled");
                    Check.True(subjectEnrollment.GetProperty("created").GetBoolean()&&
                        subjectEnrollment.GetProperty("age_band").GetString()=="U12"&&
                        subjectEnrollment.GetProperty("verified_position").GetString()=="all"&&
                        subjectEnrollment.GetProperty("policy_version").GetInt32()==version&&
                        subjectEnrollment.GetProperty("learner_id").GetGuid()!=academy.GetProperty("learner_id").GetGuid(),
                        "Captured synthetic Player checkout did not open the independently reviewed Fan classroom.");
                    Stable(subjectEnrollment,await Read(200));
                }
                var learner=subjectEnrollment.GetProperty("learner_id").GetGuid();
                var position=subjectEnrollment.GetProperty("verified_position").GetString()!;
                for(var week=1;week<=4;week++)
                    await SeedUnit(band,paidFanFourWeeks?11:9,paidFanFourWeeks?12:10,week,position);

                async Task ShiftCurrent(Guid assignment,Guid subject,int week,int hours)
                {
                    Check.True(subject==learner&&week is >=1 and <=4&&hours is >=0 and <=170,
                        "Clock shift must target the current synthetic four-week unit.");
                    // Keep the shipped trigger active outside this isolated fixture
                    // transaction; never move any previous week's evidence.
                    await using var shift=await db.Database.BeginTransactionAsync();
                    await db.Database.ExecuteSqlRawAsync("ALTER TABLE hub.training_learner_units DISABLE TRIGGER training_learner_unit_immutable");
                    var updated=await db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE hub.training_learner_units a
                        SET released_at=statement_timestamp()-{hours}*interval '1 hour'
                        FROM hub.training_learners l,hub.training_unit_versions v
                        WHERE a.id={assignment} AND a.learner_id={subject} AND a.unit_number={week}
                            AND l.id=a.learner_id AND l.organization_id='lefteria_fc_academy'
                            AND ((NOT {paidFanFourWeeks} AND l.kind='academy_player' AND l.academy_player_id={player} AND l.fan_identity_id IS NULL)
                                OR ({paidFanFourWeeks} AND l.kind='fan_player' AND l.fan_identity_id={fanIdentity} AND l.academy_player_id IS NULL))
                            AND v.id=a.unit_version_id AND v.policy_version={version} AND v.reviewed_by={owner}
                            AND v.age_band={band} AND v.locale='el' AND v.position={position}
                            AND NOT EXISTS(SELECT 1 FROM hub.training_learner_units later
                                WHERE later.learner_id=a.learner_id AND later.unit_number>a.unit_number)
                        """);
                    Check.Equal(1,updated,"Clock shift did not match exactly one current synthetic unit.");
                    await db.Database.ExecuteSqlRawAsync("ALTER TABLE hub.training_learner_units ENABLE TRIGGER training_learner_unit_immutable");
                    await shift.CommitAsync();
                }

                Task<string> SnapshotThrough(int week,CancellationToken cancel=default)=>db.Database.SqlQuery<string>($"""
                    SELECT jsonb_build_object(
                        'enrollment',(SELECT to_jsonb(e) FROM hub.training_enrollments e WHERE e.learner_id={learner}),
                        'units',coalesce(jsonb_agg(jsonb_build_array(to_jsonb(a),to_jsonb(c),to_jsonb(g))
                            ORDER BY a.unit_number,a.attempt,a.id),'[]'::jsonb))::text AS "Value"
                    FROM hub.training_learner_units a
                    LEFT JOIN hub.training_unit_lesson_completions c ON c.assignment_id=a.id
                    LEFT JOIN hub.training_unit_assessments g ON g.assignment_id=a.id
                    WHERE a.learner_id={learner} AND a.unit_number<={week}
                    """).SingleAsync(cancel);

                await VerifyFourWeekJourneyAsync(paidFanFourWeeks?"Paid Fan":"Academy",subjectEnrollment,Deliver,()=>Read(200),ShiftCurrent,week=>SnapshotThrough(week),
                    async ()=>
                    {
                        if(paidFanFourWeeks)
                        {
                            await VerifyRenewalPayment(mainPlayerCheckout,"player","refund");
                            Check.True(await db.Database.SqlQuery<bool>($"""
                                SELECT EXISTS(SELECT 1 FROM identity.training_mobile_sessions s
                                    JOIN identity.mobile_identities i ON i.id=s.identity_id
                                    WHERE s.identity_id={fanIdentity} AND s.device_session_id={fanSession}
                                        AND s.generation={fanGeneration} AND i.role='fan' AND i.is_active AND s.revoked_at IS NULL
                                        AND s.expires_at>clock_timestamp()) AS "Value"
                                """).SingleAsync(),"Fan refund test unexpectedly revoked the tracked session.");
                            await Read(403);await Start(403);
                        }
                        else
                        {
                            var current=await db.Database.SqlQuery<string>($"""
                                SELECT jsonb_build_object('assignment',a.id,'revision',a.unit_version_id)::text AS "Value"
                                FROM hub.training_learner_units a
                                JOIN hub.training_learners l ON l.id=a.learner_id
                                WHERE a.learner_id={learner} AND a.unit_number=4
                                  AND l.organization_id='lefteria_fc_academy' AND l.kind='academy_player'
                                  AND l.academy_player_id={player} AND l.fan_identity_id IS NULL
                                """).SingleAsync();
                            using var currentUnit=JsonDocument.Parse(current);
                            async Task<string> SnapshotForTiming(CancellationToken cancel)
                            {
                                var history=await SnapshotThrough(4,cancel);
                                var notices=await db.Database.SqlQuery<string>($"""
                                    SELECT jsonb_build_array(
                                      (SELECT coalesce(jsonb_agg(to_jsonb(n) ORDER BY n.assignment_id),'[]'::jsonb)
                                       FROM hub.training_lesson_ready_notices n JOIN hub.training_learner_units a ON a.id=n.assignment_id
                                       WHERE a.learner_id={learner}),
                                      (SELECT coalesce(jsonb_agg(to_jsonb(n) ORDER BY n.assignment_id),'[]'::jsonb)
                                       FROM hub.training_quiz_notice_queue n WHERE n.learner_id={learner}),
                                      (SELECT coalesce(jsonb_agg(to_jsonb(n) ORDER BY n.assignment_id),'[]'::jsonb)
                                       FROM hub.training_quiz_reminders n WHERE n.learner_id={learner}))::text AS "Value"
                                    """).SingleAsync(cancel);
                                return history+"\n"+notices;
                            }
                            var authorization=client.DefaultRequestHeaders.Authorization
                                ?? throw new InvalidOperationException("The Academy timing fixture requires a tracked session.");
                            await MeasureAcademyInProcessReadsAsync(tracked.Server,authorization,number,
                                currentUnit.RootElement.GetProperty("assignment").GetGuid(),
                                currentUnit.RootElement.GetProperty("revision").GetGuid(),4,SnapshotForTiming);
                            await PostAsync(client,"/api/mobile/auth/training-session/logout",new{},200);
                            await Read(403);
                        }
                    });
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT count(*)=4 AND count(c.assignment_id)=4 AND count(g.assignment_id)=4 AS "Value"
                    FROM hub.training_learner_units a
                    LEFT JOIN hub.training_unit_lesson_completions c ON c.assignment_id=a.id
                    LEFT JOIN hub.training_unit_assessments g ON g.assignment_id=a.id
                    WHERE a.learner_id={learner}
                    """).SingleAsync(),"Exact four-week fixture must retain just four lessons and grades.");
                return;
            }
            if(guardianShare||guardianSummary)
            {
                var parentPhone=database.NewPhone();
                var guardian=new GuardianEducationAuthorityFixture(player,parentPhone.Digits,owner,adminDigest);
                var position=academy.GetProperty("verified_position").GetString()!;
                await guardian.SeedAsync(db,city,site,scope,group,enableSharing:guardianShare);
                guardianFixture=guardian;
                using var parentClient=tracked.CreateClient(new(){AllowAutoRedirect=false});
                var parentNumber=++clientSequence;
                database.TrackClient(parentNumber);
                parentClient.DefaultRequestHeaders.Add("X-Identity-Test-Client",parentNumber.ToString());
                var parent=await LoginAsync(parentClient,parentPhone,"parent");
                await guardian.AssertTrackedOriginalParentAsync(db);
                var parentToken=parent.GetProperty("token").GetString()!;
                var learner=academy.GetProperty("learner_id").GetGuid();
                var summary=new GuardianLearningSummaryHttpChecks(parentClient,parentToken,player,guardian.UnrelatedPlayer,playerToken);
                if(guardianSummary)
                {
                    await summary.DeniedAsync(503);
                    await Exec($"UPDATE hub.training_delivery_release SET guardian_learning_summary_enabled=true WHERE approved_by={owner} AND enabled");
                    // Turn off only the host override while the exact disposable DB gate is on.
                    var testConfiguration=tracked.Services.GetRequiredService<IConfiguration>();
                    const string summaryFlag="TrainingHub:GuardianLearningSummaryEnabled";
                    try
                    {
                        testConfiguration[summaryFlag]="false";
                        await summary.DeniedAsync(503);
                    }
                    finally {testConfiguration[summaryFlag]="true";}
                    var before=await guardian.SummaryStateAsync(db,learner);
                    using(var state=JsonDocument.Parse(before))
                    {
                        Check.Equal(0,state.RootElement.GetProperty("consent_decisions").GetInt32(),"Summary fixture must have no sharing consent.");
                        Check.True(!state.RootElement.GetProperty("sharing_enabled").GetBoolean(),"Summary must be tested with sharing disabled.");
                        Check.Equal(0,state.RootElement.GetProperty("assignments").GetInt32(),"Summary fixture must begin before assignment.");
                    }
                    await summary.VerifyReadBoundaryAsync();
                    await summary.ProjectionAsync("not_started");
                    Check.Equal(before,await guardian.SummaryStateAsync(db,learner),"Summary created learning or consent data.");
                }
                await SeedUnit("U10",9,10,1,position);
                var release=await Deliver(new{operation="release",locale="el"});
                Status(release,"released");
                var assignmentId=release.GetProperty("assignment_id").GetGuid();
                var unitVersionId=release.GetProperty("unit_version_id").GetGuid();
                if(guardianSummary)await summary.ProjectionAsync("available",1,false,false);
                var complete=await Deliver(new{operation="complete",assignmentId,unitVersionId});
                Check.True(complete.GetProperty("lesson_completed_at").ValueKind==JsonValueKind.String,
                    "The real Academy learner did not complete the exact reviewed first lesson.");
                if(guardianShare)
                {
                    await GuardianSportingConsentHttpChecks.CheckAsync(parentClient,parentToken,player,
                        guardian.UnrelatedPlayer,playerToken,tracked.Services.GetRequiredService<IConfiguration>(),
                        enabled=>guardian.SetSportingIntakeAsync(db,enabled));
                    await GuardianEducationalShareHttpChecks.CheckAsync(parentClient,parentToken,player,
                        guardian.UnrelatedPlayer,playerToken,()=>guardian.RevokeProofAsync(db));
                    await GuardianSportingConsentHttpChecks.AssertRevokedAsync(parentClient,parentToken,player);
                }
                else
                {
                    await summary.ProjectionAsync("available",1,true,false);
                    await AgeSyntheticAssignment(assignmentId,learner,97);
                    var quiz=await Deliver(new{operation="assessment",assignmentId,unitVersionId});
                    Status(quiz,"ready");
                    var answers=quiz.GetProperty("questions").EnumerateArray().Select((question,index)=>
                        new{questionId=question.GetProperty("id").GetGuid(),selectedIndex=index==0?0:1}).ToArray();
                    var grade=await Deliver(new{operation="submit",assignmentId,unitVersionId,answers});
                    Status(grade,"assessed");
                    Check.Equal(1,grade.GetProperty("score").GetInt32(),"Synthetic quiz must have an actual private grade.");
                    var assessed=await guardian.SummaryStateAsync(db,learner);
                    await summary.ProjectionAsync("available",1,true,true);
                    await summary.ProjectionAsync("available",1,true,true);
                    Check.Equal(assessed,await guardian.SummaryStateAsync(db,learner),"Repeated summary read changed assignment, progress, or consent.");
                    await Exec($"UPDATE club.academy_player_private_profiles SET birth_date_override=((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '11 years')::date WHERE player_id={player}");
                    await summary.ProjectionAsync("on_hold");
                    await Exec($"UPDATE club.academy_player_private_profiles SET birth_date_override=((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '9 years')::date WHERE player_id={player}");
                    await summary.ProjectionAsync("available",1,true,true);
                    await Exec($"SELECT hub.admin_review_training_unit({adminDigest},'withdraw',{version},'U10','el',{position},1,1,NULL,NULL,NULL,NULL,NULL,NULL,{reviewReason},true)");
                    await summary.ProjectionAsync("on_hold");
                    await guardian.RevokeProofAsync(db);
                    await summary.DeniedAsync(403);
                    Check.Equal(assessed,await guardian.SummaryStateAsync(db,learner),"Guardian summary changed progress or created consent on hold or revocation.");
                }
                return;
            }
            if(!beforeFirst&&!transferFan)
            {
                await CheckTrainingPushQuietPreferenceAsync(client,playerIdentity,fanIdentity);
                await FanQuietPreference(client,new{hash=fanQuietHash,operation="read"},403);
            }
            var academyPosition=academy.GetProperty("verified_position").GetString()!;
            if(beforeFirst)
            {
                await SeedUnit("U10",9,10,1,academyPosition);
                if(footballIqAgeCutoff)
                {
                    // A fixed reviewed U18 classification on both sides of
                    // the birthday makes the new civil-age fence decisive.
                    await Exec($"UPDATE hub.training_age_policies SET age_reference_date=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-7 WHERE version={version} AND reviewed_by={owner}");
                    await Exec($"UPDATE club.academy_player_private_profiles SET birth_date_override=((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '18 years'+interval '1 day')::date WHERE player_id={player} AND updated_by={owner}");
                }
                else await Exec($"UPDATE club.academy_player_private_profiles SET birth_date_override=((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '11 years')::date WHERE player_id={player}");
                var targetBand=footballIqAgeCutoff?"U18":"U12";
                var updated=await Read(200);
                Stable(academy,updated);
                Check.True(!updated.GetProperty("classification_changed").GetBoolean(),"First unit cannot be held by a stale classification.");
                Check.Equal(targetBand,updated.GetProperty("age_band").GetString(),"Before the first unit, canonical age should win.");
                Status(await Deliver(new{operation="read"}),"not_released");
                Status(await Deliver(new{operation="release",locale="el"}),"no_approved_unit");
                if(footballIqAgeCutoff) await SeedUnit("U18",17,18,1,academyPosition);
                else await SeedUnit("U12",11,12,1,academyPosition);
                var first=await Deliver(new{operation="release",locale="el"});
                Status(first,"released");
                Check.Equal(1,first.GetProperty("unit_number").GetInt32(),"Before-first reclassification skipped a unit.");
                var pinned=first.GetProperty("unit_version_id").GetGuid();
                var learner=updated.GetProperty("learner_id").GetGuid();
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM hub.training_learner_units a
                      JOIN hub.training_unit_versions v ON v.id=a.unit_version_id
                      JOIN hub.training_enrollments e ON e.learner_id=a.learner_id
                      WHERE a.learner_id={learner} AND a.unit_number=1 AND v.id={pinned}
                        AND v.age_band={targetBand} AND e.age_band='U10') AS "Value"
                    """).SingleAsync(),"First assignment used stale material or rewrote enrollment evidence.");
                Stable(academy,await Read(200));
                // The existing disposable fixture has an actual reviewed U12 unit and
                // live mobile session. Exercise the real Npgsql verifier using a
                // distinct generated login, not the owner or mobile connection.
                await AgeSyntheticAssignment(first.GetProperty("assignment_id").GetGuid(),learner,49);
                await FootballIqPostgresChecks.RunAsync(tracked,client,db,database.AppConnectionStringForTest(),owner,
                    adminDigest,passingScenario,version,academyPosition,phone.Digits,playerIdentity,
                    first.GetProperty("assignment_id").GetGuid(),pinned,passingArticle,passingArticleRevision,passingArticleBrief,safeSupportCalibration,footballIqAgeCutoff);
                if(safeSupportCalibration||footballIqAgeCutoff) return;
                await CheckTrainingMaterialPushClaimContentionAsync(first.GetProperty("assignment_id").GetGuid(),
                    pinned,curriculum[^1].Revision);
                return;
            }
            await SeedUnit("U10",9,10,1,academyPosition);
            await SeedUnit("U10",9,10,2,academyPosition);
            await Deliver(new{operation="read_auto_release"},403,4);
            var academyAssignment=await VerifyJourney(academy.GetProperty("learner_id").GetGuid(),!transferFan,academyPosition);
            using(var rejected=await client.GetAsync("/api/mobile/hub/training-achievements?learner_id="+Guid.NewGuid()))
                await ExpectAsync(rejected,422);
            var academyAwards=await EducationalAwards(playerIdentity,"player",true);
            var initialCelebrations=await Celebration(playerIdentity,"player","read");
            const string celebrationsEndpoint="/api/mobile/hub/training-achievements/celebrations";
            using(var response=await client.GetAsync(celebrationsEndpoint))
            {
                Check.True(response.Headers.CacheControl?.NoStore==true,"Celebrations must never be cached.");
                Check.True(JsonElement.DeepEquals(initialCelebrations,await ExpectAsync(response,200)),
                    "Mobile celebration projection differs from owner authority.");
            }
            using(var response=await client.GetAsync(celebrationsEndpoint+"?learner_id="+player))
                await ExpectAsync(response,422);
            await PostAsync(client,celebrationsEndpoint+"/acknowledge",new{code="mvp"},422);
            await PostAsync(client,celebrationsEndpoint+"/acknowledge",new{code="first_lesson",learner_id=player},422);
            await PostAsync(client,celebrationsEndpoint+"/acknowledge",new{code="football_scholar"},403);
            var acknowledgedHttp=await PostAsync(client,celebrationsEndpoint+"/acknowledge",new{code="first_lesson"},200);

            Check.True(Pending(initialCelebrations,"first_lesson")&&Pending(initialCelebrations,"first_assessment"),
                "Earned educational milestones must be pending before acknowledgment.");
            Check.True(!Pending(initialCelebrations,"football_scholar"),"Locked badge entered celebration queue.");
            var acknowledged=await Celebration(playerIdentity,"player","acknowledge","first_lesson");
            Check.True(JsonElement.DeepEquals(acknowledged,acknowledgedHttp),
                "HTTP acknowledgment did not preserve the exact pending queue.");

            Check.True(!Pending(acknowledged,"first_lesson")&&Pending(acknowledged,"first_assessment"),
                "Acknowledgment must remove only the selected earned badge.");
            var replayed=await Celebration(playerIdentity,"player","acknowledge","first_lesson");
            Check.True(JsonElement.DeepEquals(acknowledged,replayed),"Celebration acknowledgment was not idempotent.");
            try
            {
                await Celebration(playerIdentity,"player","acknowledge","football_scholar");
                throw new Exception("Locked badge was acknowledged.");
            }
            catch(PostgresException ex) when(ex.SqlState=="42501"){}

            AwardProgress(academyAwards,"first_assessment",1);
            await Exec($"UPDATE club.football_locations SET is_active=false WHERE id={site}");
            await Read(403);await Start(403);
            await EducationalAwards(playerIdentity,"player",false);
            await Exec($"UPDATE club.football_locations SET is_active=true WHERE id={site}");
            Stable(academy,await Read(200));

            var fanToken=(await PostAsync(client,"/api/mobile/auth/switch-role",new{role="fan"},200)).GetProperty("token").GetString()!;
            client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",playerToken);
            await Read(403);await Start(403);
            client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",fanToken);
            await Exec($"UPDATE hub.training_delivery_release SET passing_game_enabled=true WHERE approved_by={owner}");
            using(var session=JsonDocument.Parse(await db.Database.SqlQuery<string>($"""
                SELECT jsonb_build_object('sid',device_session_id,'generation',generation,'expires',expires_at)::text AS "Value"
                FROM identity.training_mobile_sessions WHERE identity_id={fanIdentity} AND revoked_at IS NULL
                """).SingleAsync()))
            {
                fanSession=session.RootElement.GetProperty("sid").GetGuid();
                fanGeneration=session.RootElement.GetProperty("generation").GetInt64();
                fanExpires=session.RootElement.GetProperty("expires").GetDateTimeOffset().ToUniversalTime();
            }
            await Read(403);await Start(403); // uncaptured payment
            await EducationalAwards(playerIdentity,"player",false);
            await EducationalAwards(fanIdentity,"fan",false);
            await FanRecommendation(null);
            await Exec($"SELECT finance.apply_payabl_notification({payment},{digest},{capture},'capture',0,{DateTimeOffset.UtcNow.ToUnixTimeSeconds()},{order},'',1800,'EUR')");
            await Read(403);await Start(403); // paid is not guardian verification
            await EducationalAwards(fanIdentity,"fan",false);
            await FanRecommendation(null);
            await Exec($"SELECT hub.admin_training_fan_age_review({adminDigest},'verify',{fanIdentity},{version},'U12','reviewed_guardian','in_person_document',{reviewCase},true)");
            if(transferFan)
            {
                await Exec($"INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,age_min,age_max,provenance,approved_by,approved_at,published_at) VALUES({legacyContent},'lefteria_fc_academy','article','published','Synthetic legacy Fan content',true,11,12,'human',{owner},{oldStarted},{oldStarted})");
                await Exec($"INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review) VALUES({legacyRevision},{legacyContent},1,'Previously completed Fan lesson','passed','passed')");
                await Exec($"INSERT INTO hub.fan_learning_completions(identity_id,organization_id,audience,content_id,revision_id,completed_at) VALUES({fanIdentity},'lefteria_fc_academy','player',{legacyContent},{legacyRevision},{oldStarted.AddDays(1)})");
                await Exec($"INSERT INTO hub.fan_lesson_schedules(identity_id,organization_id,audience,started_at,next_due_at) VALUES({fanIdentity},'lefteria_fc_academy','player',{oldStarted},{oldDue}),({fanIdentity},'lefteria_fc_academy','parent',{oldStarted},{oldDue})");
                Status(await Read(200),"legacy_review_required");
                Status(await Start(200),"legacy_review_required");
                await ApproveLegacyFan();
            }
            else Status(await Read(200),"not_started");
            JsonElement fan;
            if(transferFan)
            {
                // Invalid Academy review must not affect paid Fan Start or transfer.
                await Exec($"""
                    UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
                      academy_youth_cutoff_approved_by={owner},academy_youth_cutoff_approved_at=clock_timestamp()+interval '1 hour'
                    WHERE singleton AND approved_by={owner}
                    """);
                try { fan=await Start(200); }
                finally
                {
                    await Exec($"""
                        UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=false,
                          academy_youth_cutoff_approved_by=NULL,academy_youth_cutoff_approved_at=NULL
                        WHERE singleton AND approved_by={owner}
                        """);
                }
            }
            else fan=await Start(200);
            Status(fan,"enrolled");
            Check.True(fan.GetProperty("created").GetBoolean(),"Explicit Fan Start did not create an enrollment.");
            Check.Equal("U12",fan.GetProperty("age_band").GetString(),"Reviewed Fan band differs.");
            Check.Equal("all",fan.GetProperty("verified_position").GetString(),"Fan inherited a roster position.");
            Check.True(fan.GetProperty("learner_id").GetGuid()!=academy.GetProperty("learner_id").GetGuid(),"Same phone merged distinct subjects.");
            Stable(fan,await Read(200));Stable(fan,await Start(200));
            if(!transferFan)await QuietPreference(client,new{hash=new string('a',64),operation="read"},403);
            if(!transferFan)
                await CheckFanTrainingPushQuietPreferenceAsync(client,fanIdentity,fanSession,fanGeneration,
                    fanQuietEndpoint,fanQuietForeignEndpoint);
            // Separate educational fan device consent; no actual browser or provider.
            await using(var push=await db.Database.BeginTransactionAsync())
            {
                var fanPushEndpoint="https://fcm.googleapis.com/fcm/send/ci-"+Guid.NewGuid().ToString("N");
                var hash=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(fanPushEndpoint)));
                async Task<bool> Preference(bool? enabled,string? url=null,long? generation=null,string role="fan",string? overrideHash=null)
                {
                    await using var cmd=new NpgsqlCommand(
                        "SELECT hub.training_fan_material_push_registration(@sid,@generation,@identity,@phone,@role,@expires,@hash,@enabled,@endpoint)::text",
                        (NpgsqlConnection)db.Database.GetDbConnection(),(NpgsqlTransaction)push.GetDbTransaction());
                    cmd.Parameters.AddWithValue("sid",fanSession);
                    cmd.Parameters.AddWithValue("generation",generation??fanGeneration);
                    cmd.Parameters.AddWithValue("identity",fanIdentity);
                    cmd.Parameters.AddWithValue("phone",phone.Digits);
                    cmd.Parameters.AddWithValue("role",role);
                    cmd.Parameters.AddWithValue("expires",fanExpires.ToUniversalTime());
                    cmd.Parameters.AddWithValue("hash",overrideHash??hash);
                    cmd.Parameters.Add("enabled",NpgsqlTypes.NpgsqlDbType.Boolean).Value=(object?)enabled??DBNull.Value;
                    cmd.Parameters.Add("endpoint",NpgsqlTypes.NpgsqlDbType.Text).Value=(object?)url??DBNull.Value;
                    using var json=JsonDocument.Parse((string)(await cmd.ExecuteScalarAsync())!);
                    Check.Equal(1,json.RootElement.EnumerateObject().Count(),"Fan push preference leaked private data.");
                    return json.RootElement.GetProperty("enabled").GetBoolean();
                }
                async Task RejectPreference(Func<Task<bool>> action,string state)
                {
                    await push.CreateSavepointAsync("fan_push_denial");
                    try{await action();throw new InvalidOperationException("Unauthorized fan push preference was accepted.");}
                    catch(PostgresException e) when(e.SqlState==state)
                    {
                        await push.RollbackToSavepointAsync("fan_push_denial");
                        await push.ReleaseSavepointAsync("fan_push_denial");
                    }
                }
                Check.True(!await Preference(null),"Fan educational push was enabled by default.");
                await RejectPreference(()=>Preference(true,fanPushEndpoint,generation:fanGeneration+1),"42501");
                await RejectPreference(()=>Preference(true,fanPushEndpoint,role:"player"),"42501");
                await RejectPreference(()=>Preference(true,fanPushEndpoint,overrideHash:new string('a',64)),"22023");
                Check.True(await Preference(true,fanPushEndpoint),"Reviewed paid Fan could not explicitly register.");
                Check.True(await Preference(true,fanPushEndpoint),"Identical registration was not idempotent.");
                Check.True(await Preference(null),"Confirmed Fan preference did not persist.");
                Check.Equal(1,await db.Database.SqlQuery<int>($"""
                    SELECT count(*)::integer AS "Value" FROM hub.training_fan_material_push_devices
                    WHERE endpoint_hash={hash} AND identity_id={fanIdentity} AND endpoint={fanPushEndpoint}
                    """).SingleAsync(),"Fan device registration duplicated or changed identity.");
                Check.True(!await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM club.mobile_push_subscriptions WHERE endpoint_hash={hash}) AS "Value"
                    """).SingleAsync(),"Fan was subscribed to club announcements.");
                Check.True(!await db.Database.SqlQuery<bool>($"""
                    SELECT hub.training_fan_material_push_eligible(id) AS "Value"
                    FROM hub.training_fan_material_push_devices WHERE endpoint_hash={hash}
                    """).SingleAsync(),"Fan without available supplemental reading was eligible for a wake.");
                // Empty Fan path must also hold with an eligible quiet window:
                // consent + reviewed payment must not synthesize a wake.
                var pushDevice=await db.Database.SqlQuery<Guid>($"""
                    SELECT id AS "Value" FROM hub.training_fan_material_push_devices
                    WHERE endpoint_hash={hash} AND identity_id={fanIdentity}
                      AND device_session_id={fanSession} AND generation={fanGeneration}
                    """).SingleAsync();
                var utcMinute=await db.Database.SqlQueryRaw<int>("""
                    SELECT (extract(hour FROM clock_timestamp() AT TIME ZONE 'UTC')::integer*60+
                      extract(minute FROM clock_timestamp() AT TIME ZONE 'UTC')::integer) AS "Value"
                    """).SingleAsync();
                var quietStart=(utcMinute+120)%1440;var quietEnd=(utcMinute+180)%1440;
                var configured=await db.Database.SqlQuery<string>($"""
                    SELECT hub.mobile_training_fan_material_push_quiet_preference({fanSession},{fanGeneration},
                      {fanIdentity},{phone.Digits},'fan',{fanExpires},{hash},'set','UTC',{quietStart},{quietEnd})::text AS "Value"
                    """).SingleAsync();
                using(var quiet=JsonDocument.Parse(configured))
                    Check.True(quiet.RootElement.GetProperty("configured").GetBoolean(),
                        "Paid Fan no-material rehearsal did not configure the exact device.");
                await Exec($"UPDATE hub.training_material_push_scan_state SET fan_after=NULL,queue_after=NULL,claim_after=NULL WHERE singleton");
                Check.True(await db.Database.SqlQueryRaw<bool>("SELECT hub.scan_training_material_push(25) AS \"Value\"").SingleAsync(),
                    "Owner scan did not complete in the paid Fan rehearsal.");
                await Exec($"SELECT hub.enqueue_training_material_push('fan',{pushDevice})");
                Check.True(!await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM hub.training_material_push_queue
                      WHERE device_kind='fan' AND device_id={pushDevice}) AS "Value"
                    """).SingleAsync(),"Paid Fan no-material rehearsal created a queue row.");
                var otherPending=await db.Database.SqlQueryRaw<bool>("""
                    SELECT EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE status='pending') AS "Value"
                    """).SingleAsync();
                var claims=await db.Database.SqlQuery<Guid>($"""
                    SELECT c.queue_id AS "Value" FROM hub.claim_training_material_push(25) c
                    LEFT JOIN hub.training_material_push_queue q ON q.id=c.queue_id
                    WHERE NOT {otherPending} OR (q.device_kind='fan' AND q.device_id={pushDevice})
                    """).ToArrayAsync();
                Check.Equal(0,claims.Length,"Owner claim returned the Fan without reviewed material or a row from an otherwise empty queue.");
                await Exec($"UPDATE hub.training_fan_age_reviews SET revoked_at=clock_timestamp() WHERE fan_identity_id={fanIdentity} AND policy_version={version} AND evidence_reference={reviewCase}");
                await RejectPreference(()=>Preference(true,fanPushEndpoint),"42501");
                await RejectPreference(()=>Preference(null),"42501");
                Check.True(!await Preference(false),"Fan could not opt out after eligibility ended.");
                Check.True(await db.Database.SqlQuery<bool>($"""
                    SELECT endpoint IS NULL AS "Value" FROM hub.training_fan_material_push_devices WHERE endpoint_hash={hash}
                    """).SingleAsync(),"Fan opt-out retained the raw fanPushEndpoint.");
                await push.RollbackAsync();
            }
            var newFanAwards=await EducationalAwards(fanIdentity,"fan",true);
            AwardProgress(newFanAwards,"first_lesson",0);
            AwardProgress(newFanAwards,"first_assessment",0);
            AwardProgress(newFanAwards,"learning_consistency",0);
            var fanCelebrations=await Celebration(fanIdentity,"fan","read");
            Check.Equal(0,fanCelebrations.GetProperty("pending").GetArrayLength(),"Fan inherited Academy celebration evidence.");

            const string shareEndpoint="/api/mobile/hub/training-achievements/share";
            using(var response=await client.PostAsJsonAsync(shareEndpoint,new{code="first_lesson",format="story"}))
            {
                Check.True(response.Headers.CacheControl?.NoStore==true,"Sharing authority must never be cached.");
                await ExpectAsync(response,403);
            }
            await PostAsync(client,shareEndpoint,new{code="mvp",format="story"},422);
            await PostAsync(client,shareEndpoint,new{code="first_lesson",format="landscape"},422);
            await PostAsync(client,shareEndpoint,new{code="first_lesson",format="story",player_id=player},422);
            await PostAsync(client,shareEndpoint+"?identity="+fanIdentity,new{code="first_lesson",format="story"},422);
            client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",playerToken);
            await PostAsync(client,shareEndpoint,new{code="first_lesson",format="story"},403);
            client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",fanToken);

            await FanRecommendation("current_unit_first");
            if(transferFan)
            {
                await using(var disabled=await db.Database.BeginTransactionAsync())
                {
                    await Exec($"UPDATE hub.training_delivery_release SET enabled=false WHERE approved_by={owner}");
                    await Exec($"SELECT hub.process_due_fan_lesson_schedules(50)");
                    Check.True(await LegacyDue("player")>oldDue,"Default-off Fan worker wrongly reserved a legacy schedule.");
                    await disabled.RollbackAsync();
                }
                await using(var revoked=await db.Database.BeginTransactionAsync())
                {
                    await Exec($"SELECT hub.admin_training_fan_age_review({adminDigest},'revoke',{fanIdentity},{version},NULL,NULL,NULL,{reviewCase},NULL)");
                    await Exec($"SELECT hub.process_due_fan_lesson_schedules(50)");
                    Check.True(await LegacyDue("player")>oldDue,"A revoked age review wrongly paused the still-paid legacy schedule.");
                    await revoked.RollbackAsync();
                }
                await Exec($"SELECT hub.process_due_fan_lesson_schedules(50)");
                Check.Equal(oldDue,await LegacyDue("player"),"Worker moved the reviewed Fan player clock.");
                Check.True(await LegacyDue("parent")>oldDue,"Fan parent delivery was wrongly reserved.");
                await Exec($"UPDATE hub.fan_lesson_schedules SET next_due_at={revisedDue} WHERE identity_id={fanIdentity} AND organization_id='lefteria_fc_academy' AND audience='player'");
                Status(await Deliver(new{operation="read"}),"legacy_transition_required");
                await ApproveLegacyFan();
            }
            Status(await PostAsync(client,"/api/mobile/hub/training-delivery",new{operation="read"},200),"not_released");
            await SeedUnit("U12",11,12,1,"all");
            if(transferFan||academyPosition!="all")await SeedUnit("U12",11,12,2,"all");
            var fanPreference=await Deliver(new{operation="read"},noticeVersion:3);
            Check.True(!fanPreference.GetProperty("quiz_reminders_enabled").GetBoolean(),"Switching from Academy inherited its opt-in on the Fan track.");
            await Deliver(new{operation="read_auto_release"},403,5);
            var fanAssignment=await VerifyJourney(fan.GetProperty("learner_id").GetGuid(),recoverWithdrawn:transferFan,fanScope:true);
            Check.True(academyAssignment!=fanAssignment,"Fan and Academy journeys reused the same assignment.");
            if(renewFan)return; // The existing separate fixture still tests permanent refund.
            // Exercise the share authority against earned Fan evidence in an
            // isolated, rolled-back owner transaction. Replace only this synthetic
            // review's classification to model an adult; the normal admin review
            // lifecycle is tested separately and never overwrites a real case.
            await using(var sharing=await db.Database.BeginTransactionAsync())
            {
                await Exec($"UPDATE identity.mobile_identities SET birthday=((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '18 years')::date WHERE id={fanIdentity}");
                await Exec($"UPDATE hub.training_fan_age_reviews SET authorization_kind='reviewed_adult',age_band='U18' WHERE fan_identity_id={fanIdentity} AND policy_version={version} AND evidence_reference={reviewCase}");
                await Exec($"""
                    SELECT hub.admin_fan_subscription_age({adminDigest},'verify_player',{phone.Digits},{fanIdentity},
                        ((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '18 years')::date,{Guid.NewGuid()},true)
                    """);
                // The raw command deliberately preserves PostgreSQL SQLSTATE
                // for expected denials; EF may wrap provider transient errors.
                async Task<string> Share(string code,string format,long generation,DateTimeOffset expires)
                {
                    await using var command=new NpgsqlCommand(
                        "SELECT hub.authorize_training_educational_share(@sid,@generation,@identity,@phone,'fan',@expires,@code,@format)::text",
                        (NpgsqlConnection)db.Database.GetDbConnection(),
                        (NpgsqlTransaction)sharing.GetDbTransaction());
                    command.Parameters.AddWithValue("sid",fanSession);
                    command.Parameters.AddWithValue("generation",generation);
                    command.Parameters.AddWithValue("identity",fanIdentity);
                    command.Parameters.AddWithValue("phone",phone.Digits);
                    command.Parameters.AddWithValue("expires",expires.ToUniversalTime());
                    command.Parameters.AddWithValue("code",code);
                    command.Parameters.AddWithValue("format",format);
                    return (string)(await command.ExecuteScalarAsync())!;
                }
                async Task Denied(string code,string format,long generation,DateTimeOffset expires,string state)
                {
                    await sharing.CreateSavepointAsync("share_denial");
                    try
                    {
                        await Share(code,format,generation,expires);
                        throw new Exception("Invalid educational share unexpectedly authorized: "+code);
                    }
                    catch(PostgresException e) when(e.SqlState==state)
                    {
                        await sharing.RollbackToSavepointAsync("share_denial");
                        await sharing.ReleaseSavepointAsync("share_denial");
                    }
                    catch(PostgresException e)
                    {
                        throw new Exception("Unexpected educational share SQLSTATE: "+e.SqlState+"; expected "+state,e);
                    }
                }
                await Denied("first_lesson","story",fanGeneration,fanExpires,"55000");
                await Exec($"UPDATE hub.training_delivery_release SET educational_sharing_enabled=true WHERE approved_by={owner}");
                foreach(var format in new[]{"story","square"})
                {
                    using var authorized=JsonDocument.Parse(await Share("first_lesson",format,fanGeneration,fanExpires));
                    var result=authorized.RootElement;
                    Check.True(result.EnumerateObject().Select(x=>x.Name).ToHashSet().SetEquals(new[]{"status","catalog_version","code","format"}),
                        "Educational share authority leaked private fields.");
                    Check.Equal("authorized",result.GetProperty("status").GetString(),"Earned adult badge not authorized.");
                    Check.Equal(1,result.GetProperty("catalog_version").GetInt32(),"Wrong share catalog.");
                    Check.Equal("first_lesson",result.GetProperty("code").GetString(),"Wrong authorized badge.");
                    Check.Equal(format,result.GetProperty("format").GetString(),"Wrong authorized format.");
                }
                await Denied("football_scholar","story",fanGeneration,fanExpires,"42501");
                await Denied("mvp","story",fanGeneration,fanExpires,"22023");
                await Denied("first_lesson","landscape",fanGeneration,fanExpires,"22023");
                await Denied("first_lesson","story",fanGeneration+1,fanExpires,"42501");
                await Denied("first_lesson","story",fanGeneration,DateTimeOffset.UtcNow.AddMinutes(-1),"42501");
                await Exec($"UPDATE hub.training_fan_age_reviews SET revoked_at=clock_timestamp() WHERE fan_identity_id={fanIdentity} AND policy_version={version} AND evidence_reference={reviewCase}");
                await Denied("first_lesson","story",fanGeneration,fanExpires,"42501");
                await sharing.RollbackAsync();
            }

            if(transferFan)
            {
                var history=await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM hub.fan_learning_completions WHERE identity_id={fanIdentity}
                      AND organization_id='lefteria_fc_academy' AND audience='player'
                      AND content_id={legacyContent} AND revision_id={legacyRevision} AND completed_at={oldStarted.AddDays(1)})
                    AND EXISTS(SELECT 1 FROM hub.fan_lesson_schedules WHERE identity_id={fanIdentity}
                      AND organization_id='lefteria_fc_academy' AND audience='player'
                      AND started_at={oldStarted} AND next_due_at={revisedDue} AND NOT enabled)
                    AND EXISTS(SELECT 1 FROM hub.training_fan_legacy_cutovers WHERE source_identity_id={fanIdentity}
                      AND assignment_id={fanAssignment}) AS "Value"
                    """).SingleAsync();
                Check.True(history,"Fan transfer changed historical evidence or did not pin the existing subject.");
                await PostAsync(client,"/api/mobile/hub/fan-learning/schedule",new{organization_id="lefteria_fc_academy",audience="player"},403);
                await PostAsync(client,"/api/mobile/hub/fan-learning/schedule",new{organization_id="lefteria_fc_academy",audience="parent"},403);
            }
            await Exec($"SELECT finance.apply_payabl_notification({payment},{digest},{capture},'refund',0,{DateTimeOffset.UtcNow.ToUnixTimeSeconds()},{order},'',1800,'EUR')");
            await Read(403);await Start(403);
            if(!transferFan)await CheckFanQuietAfterRefundAsync(client,fanQuietHash);
            await EducationalAwards(fanIdentity,"fan",false);
            await PostAsync(client,shareEndpoint,new{code="first_lesson",format="story"},403);
            using(var denied=await client.GetAsync("/api/mobile/hub/training-achievements"))
                await ExpectAsync(denied,403);
            await FanRecommendation(null);
            if(!transferFan)await FanMaterialHttpChecks.VerifyRefundDeniedAsync(client);
            await PostAsync(client,"/api/mobile/hub/training-delivery",new{operation="read"},403);
            await Deliver(new{operation="read"},403,3);
            await Deliver(new{operation="set_reminders",remindersEnabled=false},403,3);
            AssertNoFeedback(await DeliverFeedback(fanFeedbackReplay??throw new InvalidOperationException("No submitted Fan fixture."),403));
            await Deliver(new{operation="read_auto_release"},403,4);
            await Deliver(new{operation="set_auto_release",autoReleaseEnabled=false},403,4);
            var returned=(await PostAsync(client,"/api/mobile/auth/switch-role",new{role="player"},200)).GetProperty("token").GetString()!;
            client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",returned);
            Stable(academy,await Read(200));
            var returnedAwards=await EducationalAwards(playerIdentity,"player",true);
            var returnedCelebrations=await Celebration(playerIdentity,"player","read");
            Check.True(!Pending(returnedCelebrations,"first_lesson")&&Pending(returnedCelebrations,"first_assessment"),
                "Role switching resurrected an acknowledged Academy celebration.");

            Check.True(academyAwards!.Value.GetRawText()==returnedAwards!.Value.GetRawText(),"Fan learning changed the Academy badge collection.");
            await PostAsync(client,"/api/mobile/auth/training-session/logout",new{},200);
            await Read(403);await Start(403);
            await EducationalAwards(playerIdentity,"player",false);
        }
        finally
        {
            // Exact-owned synthetic rows only. The immutable review ledger is
            // normally never deleted. This test-only owner transaction restores
            // its trigger before commit, and rolls everything back on failure.
            await using var cleanup=await db.Database.BeginTransactionAsync();
            if(guardianFixture is not null)await guardianFixture.CleanupAsync(db);
            // All affected rows belong to the synthetic learner or material IDs.
            if(!beforeFirst&&!transferFan)
            {
                await Exec($"""
                    DELETE FROM hub.training_material_push_quiet_hours q
                    USING hub.training_fan_material_push_devices d
                    WHERE q.device_kind='fan' AND q.device_id=d.id AND d.endpoint_hash IN ({fanQuietHash},{fanQuietForeignHash})
                    """);
                await Exec($"DELETE FROM hub.training_fan_material_push_devices WHERE endpoint_hash IN ({fanQuietHash},{fanQuietForeignHash})");
            }
            if(beforeFirst||!transferFan)
            {
                var passingIdentity=beforeFirst||academyPassingSupplemental?playerIdentity:fanIdentity;
                await db.Database.ExecuteSqlRawAsync("""
                    ALTER TABLE hub.training_passing_results DISABLE TRIGGER training_passing_result_immutable;
                    ALTER TABLE hub.training_passing_runs DISABLE TRIGGER training_passing_run_immutable;
                    ALTER TABLE hub.training_passing_unit_mappings DISABLE TRIGGER training_passing_unit_mapping_immutable;
                    ALTER TABLE hub.training_passing_scenario_decisions DISABLE TRIGGER training_passing_scenario_decision_immutable;
                    ALTER TABLE hub.training_passing_scenario_versions DISABLE TRIGGER training_passing_scenario_version_immutable;
                    """);
                await Exec($"DELETE FROM hub.training_passing_results r USING hub.training_passing_runs p,hub.training_passing_scenario_versions v WHERE r.run_id=p.id AND p.scenario_version_id=v.id AND v.scenario_id={passingScenario} AND v.prepared_by={owner} AND p.identity_id={passingIdentity}");
                await Exec($"DELETE FROM hub.training_passing_runs p USING hub.training_passing_scenario_versions v WHERE p.scenario_version_id=v.id AND v.scenario_id={passingScenario} AND v.prepared_by={owner} AND p.identity_id={passingIdentity}");
                await Exec($"DELETE FROM hub.training_passing_unit_mappings m USING hub.training_passing_scenario_versions v WHERE m.scenario_version_id=v.id AND v.scenario_id={passingScenario} AND v.prepared_by={owner} AND m.reviewed_by={owner}");
                await Exec($"DELETE FROM hub.training_passing_scenario_decisions d USING hub.training_passing_scenario_versions v WHERE d.scenario_version_id=v.id AND v.scenario_id={passingScenario} AND v.prepared_by={owner} AND d.reviewed_by={owner}");
                await Exec($"DELETE FROM hub.training_passing_scenario_versions WHERE scenario_id={passingScenario} AND prepared_by={owner}");
                await db.Database.ExecuteSqlRawAsync("""
                    ALTER TABLE hub.training_passing_results ENABLE TRIGGER training_passing_result_immutable;
                    ALTER TABLE hub.training_passing_runs ENABLE TRIGGER training_passing_run_immutable;
                    ALTER TABLE hub.training_passing_unit_mappings ENABLE TRIGGER training_passing_unit_mapping_immutable;
                    ALTER TABLE hub.training_passing_scenario_decisions ENABLE TRIGGER training_passing_scenario_decision_immutable;
                    ALTER TABLE hub.training_passing_scenario_versions ENABLE TRIGGER training_passing_scenario_version_immutable;
                    """);
            }
            if(transferFan)
            {
                await db.Database.ExecuteSqlRawAsync("""
                    ALTER TABLE hub.training_fan_legacy_cutovers DISABLE TRIGGER training_fan_legacy_cutover_immutable;
                    ALTER TABLE hub.training_legacy_links DISABLE TRIGGER training_legacy_link_immutable;
                    ALTER TABLE hub.training_legacy_reviews DISABLE TRIGGER training_legacy_review_immutable;
                    """);
                await Exec($"DELETE FROM hub.training_fan_legacy_cutovers WHERE source_identity_id={fanIdentity}");
                await Exec($"DELETE FROM hub.training_legacy_links WHERE source_identity_id={fanIdentity}");
                await Exec($"DELETE FROM hub.training_legacy_reviews WHERE source_identity_id={fanIdentity} AND reviewed_by={owner}");
                await db.Database.ExecuteSqlRawAsync("""
                    ALTER TABLE hub.training_fan_legacy_cutovers ENABLE TRIGGER training_fan_legacy_cutover_immutable;
                    ALTER TABLE hub.training_legacy_links ENABLE TRIGGER training_legacy_link_immutable;
                    ALTER TABLE hub.training_legacy_reviews ENABLE TRIGGER training_legacy_review_immutable;
                    """);
                await Exec($"DELETE FROM hub.fan_lesson_delivery_inbox WHERE identity_id={fanIdentity} AND organization_id='lefteria_fc_academy'");
                await Exec($"DELETE FROM hub.fan_lesson_schedules WHERE identity_id={fanIdentity} AND organization_id='lefteria_fc_academy'");
                await Exec($"DELETE FROM hub.fan_learning_completions WHERE identity_id={fanIdentity} AND content_id={legacyContent} AND revision_id={legacyRevision}");
                await Exec($"DELETE FROM hub.revisions WHERE id={legacyRevision} AND content_id={legacyContent}");
                await Exec($"DELETE FROM hub.content WHERE id={legacyContent} AND approved_by={owner}");
            }
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE hub.training_quiz_reminders DISABLE TRIGGER training_quiz_reminder_immutable;
                ALTER TABLE hub.training_unit_assessments DISABLE TRIGGER training_unit_assessment_immutable;
                ALTER TABLE hub.training_unit_lesson_completions DISABLE TRIGGER training_unit_lesson_completion_immutable;
                ALTER TABLE hub.training_lesson_ready_notices DISABLE TRIGGER training_lesson_ready_notice_immutable;
                ALTER TABLE hub.training_learner_units DISABLE TRIGGER training_learner_unit_immutable;
                ALTER TABLE hub.training_unit_versions DISABLE TRIGGER training_unit_version_immutable;
                ALTER TABLE hub.training_lesson_band_events DISABLE TRIGGER training_lesson_band_events_immutable;
                """);
            await Exec($"DELETE FROM hub.training_material_acknowledgments a USING hub.training_learner_units u,hub.training_learners l WHERE a.assignment_id=u.id AND a.unit_version_id=u.unit_version_id AND u.learner_id=l.id AND (l.academy_player_id={player} OR l.fan_identity_id={fanIdentity})");
            await Exec($"DELETE FROM hub.training_unit_assessments a USING hub.training_learner_units u,hub.training_learners l WHERE a.assignment_id=u.id AND u.learner_id=l.id AND (l.academy_player_id={player} OR l.fan_identity_id={fanIdentity})");
            await Exec($"DELETE FROM hub.training_academy_auto_release p USING hub.training_learners l WHERE p.learner_id=l.id AND l.academy_player_id={player}");
            await Exec($"DELETE FROM hub.training_fan_auto_release p USING hub.training_learners l WHERE p.learner_id=l.id AND l.fan_identity_id={fanIdentity}");
            await Exec($"DELETE FROM hub.training_quiz_reminders n USING hub.training_learners l WHERE n.learner_id=l.id AND (l.academy_player_id={player} OR l.fan_identity_id={fanIdentity})");
            await Exec($"DELETE FROM hub.training_quiz_reminder_preferences p USING hub.training_learners l WHERE p.learner_id=l.id AND (l.academy_player_id={player} OR l.fan_identity_id={fanIdentity})");
            await Exec($"DELETE FROM hub.training_quiz_notice_queue n USING hub.training_learners l WHERE n.learner_id=l.id AND (l.academy_player_id={player} OR l.fan_identity_id={fanIdentity})");
            await Exec($"DELETE FROM hub.training_unit_lesson_completions c USING hub.training_learner_units u,hub.training_learners l WHERE c.assignment_id=u.id AND u.learner_id=l.id AND (l.academy_player_id={player} OR l.fan_identity_id={fanIdentity})");
            await Exec($"DELETE FROM hub.training_lesson_ready_notices n USING hub.training_learner_units u,hub.training_learners l WHERE n.assignment_id=u.id AND u.learner_id=l.id AND (l.academy_player_id={player} OR l.fan_identity_id={fanIdentity})");
            await Exec($"DELETE FROM hub.training_learner_units u USING hub.training_learners l WHERE u.learner_id=l.id AND (l.academy_player_id={player} OR l.fan_identity_id={fanIdentity})");
            // Exact IDs allocated before the HTTP fixture executes, including
            // failures partway through article preparation or review.
            if(beforeFirst||!transferFan)
            {
                await Exec($"DELETE FROM hub.training_lesson_band_events WHERE content_id={passingArticle} AND revision_id={passingArticleRevision} AND policy_version={version} AND reviewed_by={owner}");
                await Exec($"DELETE FROM hub.ai_education_briefs WHERE id={passingArticleBrief} AND content_id={passingArticle} AND requested_by={owner}");
                await Exec($"DELETE FROM hub.revisions r USING hub.content c WHERE r.id={passingArticleRevision} AND r.content_id={passingArticle} AND c.id=r.content_id AND c.approved_by={owner}");
                await Exec($"DELETE FROM hub.content WHERE id={passingArticle} AND approved_by={owner}");
            }
            foreach(var material in curriculum)
            {
                await Exec($"""
                    DO $fixture$ BEGIN
                      IF current_database()<>'lefteria_rewrite_identity_tests' OR current_user<>'lefteria_tests'
                        OR NOT EXISTS(SELECT 1 FROM pg_catalog.pg_trigger WHERE tgrelid='hub.training_unit_delivery_shapes'::regclass
                           AND tgname='training_unit_delivery_shape_immutable' AND tgenabled='O')
                      THEN RAISE EXCEPTION 'Refusing legacy seal cleanup outside the disposable owner fixture'; END IF;
                    END $fixture$;
                    ALTER TABLE hub.training_unit_delivery_shapes DISABLE TRIGGER training_unit_delivery_shape_immutable;
                    DELETE FROM hub.training_unit_delivery_shapes s USING hub.training_unit_versions v
                      WHERE s.unit_version_id=v.id AND s.delivery_mode='legacy' AND s.item_count=0
                        AND s.reviewed_by IS NULL AND s.reviewed_at IS NULL AND s.review_reason IS NULL
                        AND v.lesson_content_id={material.Content} AND v.quiz_id={material.Quiz} AND v.policy_version={version} AND v.reviewed_by={owner}
                        AND NOT EXISTS(SELECT 1 FROM hub.training_learner_units a WHERE a.unit_version_id=v.id)
                        AND NOT EXISTS(SELECT 1 FROM hub.training_unit_pack_items p WHERE p.unit_version_id=v.id);
                    ALTER TABLE hub.training_unit_delivery_shapes ENABLE TRIGGER training_unit_delivery_shape_immutable;
                    """);
                await Exec($"DELETE FROM hub.training_unit_versions WHERE lesson_content_id={material.Content} AND quiz_id={material.Quiz} AND policy_version={version} AND reviewed_by={owner}");
                await Exec($"DELETE FROM hub.training_lesson_band_events WHERE content_id={material.Content} AND policy_version={version} AND reviewed_by={owner}");
                await Exec($"DELETE FROM hub.revisions WHERE id={material.Revision} AND content_id={material.Content}");
                await Exec($"DELETE FROM hub.content WHERE id={material.Content} AND approved_by={owner}");
            }
            foreach(var quizId in quizzes.Values)
            {
                await Exec($"DELETE FROM hub.player_quiz_questions WHERE quiz_id={quizId}");
                await Exec($"DELETE FROM hub.player_quizzes WHERE id={quizId} AND created_by={owner}");
            }
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE hub.training_quiz_reminders ENABLE TRIGGER training_quiz_reminder_immutable;
                ALTER TABLE hub.training_unit_assessments ENABLE TRIGGER training_unit_assessment_immutable;
                ALTER TABLE hub.training_unit_lesson_completions ENABLE TRIGGER training_unit_lesson_completion_immutable;
                ALTER TABLE hub.training_lesson_ready_notices ENABLE TRIGGER training_lesson_ready_notice_immutable;
                ALTER TABLE hub.training_learner_units ENABLE TRIGGER training_learner_unit_immutable;
                ALTER TABLE hub.training_unit_versions ENABLE TRIGGER training_unit_version_immutable;
                ALTER TABLE hub.training_lesson_band_events ENABLE TRIGGER training_lesson_band_events_immutable;
                """);
            await Exec($"DELETE FROM hub.training_review_release WHERE approved_by={owner}");
            await Exec($"DELETE FROM hub.training_enrollments e USING hub.training_learners l WHERE e.learner_id=l.id AND (l.academy_player_id={player} OR l.fan_identity_id={fanIdentity})");
            await Exec($"DELETE FROM hub.training_educational_celebration_receipts r USING hub.training_learners l WHERE r.learner_id=l.id AND (l.academy_player_id={player} OR l.fan_identity_id={fanIdentity})");
            await Exec($"DELETE FROM hub.training_learners WHERE academy_player_id={player} OR fan_identity_id={fanIdentity}");
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE hub.training_fan_review_events DISABLE TRIGGER training_fan_review_event_immutable");
            await Exec($"DELETE FROM hub.training_fan_review_events WHERE fan_identity_id={fanIdentity} AND policy_version={version} AND evidence_reference={reviewCase}");
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE hub.training_fan_review_events ENABLE TRIGGER training_fan_review_event_immutable");
            await Exec($"DELETE FROM hub.training_fan_age_reviews WHERE fan_identity_id={fanIdentity} AND policy_version={version} AND evidence_reference={reviewCase}");
            await Exec($"DELETE FROM hub.training_age_policy_bands WHERE policy_version={version} AND EXISTS(SELECT 1 FROM hub.training_age_policies WHERE version={version} AND reviewed_by={owner})");
            await Exec($"DELETE FROM hub.training_age_policies WHERE version={version} AND reviewed_by={owner}");
            if(renewFan||paidFanFourWeeks)
            {
                foreach(var entry in renewFan?new[]{parentRenewal,playerRenewal}:new[]{parentRenewal})
                {
                    await Exec($"DELETE FROM hub.fan_checkout_links l USING hub.fan_subscriptions s,finance.payment_requests p WHERE l.subscription_id=s.id AND l.payment_request_id=p.id AND s.id={entry.Subscription} AND s.subscriber_identity_id={fanIdentity} AND s.organization_id='lefteria_fc_academy' AND p.id={entry.Payment} AND p.actor_id={fanIdentity} AND p.organization_id=s.organization_id");
                    await Exec($"DELETE FROM hub.fan_subscriptions WHERE id={entry.Subscription} AND subscriber_identity_id={fanIdentity} AND organization_id='lefteria_fc_academy'");
                    await Exec($"DELETE FROM finance.payment_notifications n USING finance.payment_requests p WHERE n.request_id=p.id AND p.id={entry.Payment} AND p.actor_id={fanIdentity} AND p.organization_id='lefteria_fc_academy'");
                    await Exec($"DELETE FROM finance.payment_requests WHERE id={entry.Payment} AND actor_id={fanIdentity} AND organization_id='lefteria_fc_academy'");
                }
            }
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
