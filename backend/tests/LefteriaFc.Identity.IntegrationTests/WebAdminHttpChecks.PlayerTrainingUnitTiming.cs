using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence.Migrations;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task PlayerTrainingUnitTimingBoundaryAsync()
    {
        const string invalid="training_unit_timing_invalid",denied="training_unit_timing_denied";
        const string unavailable="training_unit_timing_unavailable",disabled="training_unit_timing_disabled";
        using var client=Client();
        var admin=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc_academy"]);
        var manager=await database.SeedAsync(role:"manager",organizations:["lefteria_fc_academy"]);
        var other=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc"]);
        var coach=await database.SeedAsync(role:"coach",organizations:["lefteria_fc_academy"]);
        var editor=await database.SeedAsync(role:"editor",organizations:["lefteria_fc_academy"]);
        var revoked=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc_academy"]);
        var expired=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc_academy"]);
        var login=await LoginAsync(client,admin);
        var rejected=new[]{(await LoginAsync(client,manager)).Cookie,(await LoginAsync(client,other)).Cookie,
            (await LoginAsync(client,coach)).Cookie,(await LoginAsync(client,editor)).Cookie};
        var revokedLogin=await LoginAsync(client,revoked);var expiredLogin=await LoginAsync(client,expired);
        var audience=await database.SeedAudienceAsync();
        var seed=new WebAdminDatabaseFixture.PlayerUnitTimingFixture(audience,admin);
        WebAdminDatabaseFixture.AnnouncementTerritoryFixture? topology=null;
        var config=factory.Services.GetRequiredService<IConfiguration>();
        string[] flags=["TrainingHub:Player360ProgressEnabled","TrainingHub:EducationalAchievementsEnabled",
            "TrainingHub:DeliveryEnabled","TrainingHub:EnrollmentEnabled"];
        var previous=flags.Select(key=>config[key]).ToArray();
        var stage="authority and strict request boundary";
        string Target(string player)=>"/api/admin/hub/players/"+Uri.EscapeDataString(player)+"/training-unit-timing";
        async Task<JsonElement> Read(string? cookie,string target,int status=200,string? code=null)
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,target);
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var response=await client.SendAsync(request,deadline.Token);
            var value=await ExpectJsonAsync(response,status,code);
            Require(response.Headers.CacheControl?.NoStore==true,"Player unit timing must remain uncacheable.");
            if(status==200)Require(response.Headers.CacheControl?.Private==true,"Recorded player timing must be explicitly private.");
            if(status!=200)Require(value.EnumerateObject().Count()==2&&!value.TryGetProperty("unit",out _)
                &&!value.TryGetProperty("player_id",out _),"Failed timing read exposed a partial private projection.");
            return value;
        }
        static bool Keys(JsonElement value,params string[] keys)=>value.ValueKind==JsonValueKind.Object
            &&value.EnumerateObject().Count()==keys.Length&&value.EnumerateObject().Select(p=>p.Name).ToHashSet().SetEquals(keys);
        void Projection(JsonElement value,string player,string status,JsonElement? expected=null)
        {
            Require(Keys(value,"organization_id","player_id","evaluated_at","status","unit")
                &&value.GetProperty("organization_id").GetString()=="lefteria_fc_academy"
                &&value.GetProperty("player_id").GetString()==player&&value.GetProperty("status").GetString()==status
                &&value.GetProperty("evaluated_at").GetDateTimeOffset().Offset==TimeSpan.Zero,
                "Player timing changed its exact subject, source status or server timestamp.");
            if(expected is {} unit)
            {
                var actual=value.GetProperty("unit");
                Require(JsonElement.DeepEquals(actual,unit)
                    &&actual.GetProperty("released_at").GetDateTimeOffset()<=value.GetProperty("evaluated_at").GetDateTimeOffset(),
                    "Player timing lost exact immutable pins, latest own completion facts or bounded shape.");
            }
            else Require(value.GetProperty("unit").ValueKind==JsonValueKind.Null,"An empty timing state fabricated native work.");
        }
        async Task Save(WebAdminDatabaseFixture.SchoolHistoryDecision decision)
        {
            var body=decision.Kind=="cadence"?JsonSerializer.SerializeToElement(new{
                scope="U14",expected_revision=decision.Revision-1,
                next_days=decision.Values.GetProperty("next_days").GetInt32(),
                practice_hours=decision.Values.GetProperty("practice_hours").GetInt32(),
                reason=decision.Reason,request_id=decision.RequestId,confirmed=true}):
                JsonSerializer.SerializeToElement(new{
                    scope="U14",expected_revision=decision.Revision-1,
                    quiz_hours=decision.Values.GetProperty("quiz_hours").GetInt32(),
                    reason=decision.Reason,request_id=decision.RequestId,confirmed=true});
            using var request=Mutation("/api/admin/hub/school-"+decision.Kind,JsonContent.Create(body));
            request.Headers.Add("Cookie",login.Cookie);
            using var response=await client.SendAsync(request);
            var saved=await ExpectJsonAsync(response,200);
            var rule=saved.GetProperty("rules").EnumerateArray().Single(r=>r.GetProperty("scope").GetString()=="U14");
            Require(rule.GetProperty("revision").GetInt32()==decision.Revision&&rule.GetProperty("reason").GetString()==decision.Reason,
                "Actual school settings save did not record its owned timing decision.");
        }
        try
        {
            topology=await database.SeedAnnouncementTerritoriesAsync(audience,manager);
            await Read(null,Target(seed.Player),401,"not_authenticated");
            foreach(var cookie in rejected)await Read(cookie,Target(seed.Player),403,denied);
            foreach(var key in flags)config[key]="true";
            foreach(var key in flags)
            {
                config[key]="false";await Read(login.Cookie,Target(seed.Player),503,disabled);config[key]="true";
            }
            foreach(var target in new[]{Target(" "+seed.Player),Target(seed.Player+" "),Target("bad\nplayer"),Target(new string('x',129)),
                Target(seed.Player)+"?organization_id=lefteria_fc",Target(seed.Player)+"?scope=all",
                Target(seed.Player)+"?player_id="+seed.Player,Target(seed.Player)+"?x=1&x=2"})
                await Read(login.Cookie,target,422,invalid);
            foreach(var streamed in new[]{false,true})
            {
                using var request=new HttpRequestMessage(HttpMethod.Get,Target(seed.Player)){
                    Content=streamed?new UnknownLengthJsonContent(Encoding.UTF8.GetBytes("{}")):new StringContent("{}",Encoding.UTF8,"application/json")};
                request.Headers.Add("Cookie",login.Cookie);if(streamed)request.Headers.TransferEncodingChunked=true;
                using var response=await client.SendAsync(request);await ExpectJsonAsync(response,422,invalid);
            }
            using(var request=Mutation(Target(seed.Player),JsonContent.Create(new{})))
            {
                request.Headers.Add("Cookie",login.Cookie);
                using var response=await client.SendAsync(request);await ExpectStatusAsync(response,405);
            }
            await Read(login.Cookie,Target(seed.Player),503,unavailable); // No approved database release.

            await database.WithSchoolSettingsHistoryAsync(admin,async history=>
            {
                try
                {
                    await database.PreparePlayerUnitTimingAsync(seed);
                    var noEnrollment=await database.PlayerUnitTimingStateAsync();
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"not_enrolled");
                    Projection(await Read(login.Cookie,Target(audience.Player(6))),audience.Player(6),"not_enrolled");
                    foreach(var player in new[]{audience.Player(1),audience.Player(5),audience.Player(7),"missing-"+Guid.NewGuid().ToString("N")})
                        await Read(login.Cookie,Target(player),403,denied);
                    Require(noEnrollment==await database.PlayerUnitTimingStateAsync(),"Empty or denied timing reads changed stored learning.");
                    await database.EnrollPlayerUnitTimingAsync(seed);
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"not_assigned");

                    stage="default pins and changed settings";
                    var first=seed.Track(0,0,null,new(168,48,null,0,0),new(96,null,0,0));
                    await database.InsertPlayerUnitTimingAsync(seed,first);
                    var initial=WebAdminDatabaseFixture.PlayerTimingUnit(first,false,false);
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",initial);
                    await Save(history.Track("cadence",1,JsonSerializer.SerializeToElement(new{next_days=7,practice_hours=168}),
                        "Synthetic timing later optional practice"));
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",initial);
                    await database.CompletePlayerUnitTimingAsync(seed,first,false);
                    var replacement=seed.Track(0,1,first,new(168,48,null,0,0),new(96,null,0,0));
                    await database.InsertPlayerUnitTimingAsync(seed,replacement);
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",
                        WebAdminDatabaseFixture.PlayerTimingUnit(replacement,false,false));

                    stage="concurrent completion snapshot";
                    var beforeCompletion=WebAdminDatabaseFixture.PlayerTimingUnit(replacement,false,false);
                    var afterCompletion=WebAdminDatabaseFixture.PlayerTimingUnit(replacement,true,true);
                    await database.WithPendingPlayerUnitCompletionAsync(seed,replacement,
                        async()=>Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",beforeCompletion),
                        async()=>
                        {
                            var racing=await Read(login.Cookie,Target(seed.Player));
                            Require(JsonElement.DeepEquals(racing.GetProperty("unit"),beforeCompletion)
                                ||JsonElement.DeepEquals(racing.GetProperty("unit"),afterCompletion),
                                "Concurrent completion exposed mixed old/new evidence.");
                            Projection(racing,seed.Player,"recorded",racing.GetProperty("unit"));
                        });
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",afterCompletion);

                    stage="concurrent successor and independent thresholds";
                    var second=seed.Track(1,0,null,new(168,168,"U14",0,1),new(96,null,0,0));
                    var secondUnit=WebAdminDatabaseFixture.PlayerTimingUnit(second,false,false);
                    await database.WithPendingPlayerUnitAssignmentAsync(seed,second,
                        async()=>Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",afterCompletion),
                        async()=>
                        {
                            var racing=await Read(login.Cookie,Target(seed.Player));
                            Require(JsonElement.DeepEquals(racing.GetProperty("unit"),afterCompletion)
                                ||JsonElement.DeepEquals(racing.GetProperty("unit"),secondUnit),
                                "Concurrent successor exposed mixed assignment, completion or pins.");
                            Projection(racing,seed.Player,"recorded",racing.GetProperty("unit"));
                        });
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",secondUnit);
                    Require(secondUnit.GetProperty("practice_at").GetDateTimeOffset()>secondUnit.GetProperty("quiz_at").GetDateTimeOffset(),
                        "Fixture did not exercise practice after assessment.");
                    await database.CompletePlayerUnitTimingAsync(seed,second,true);
                    await Save(history.Track("cadence",2,JsonSerializer.SerializeToElement(new{next_days=7,practice_hours=48}),
                        "Synthetic timing recorded cadence reset"));
                    await Save(history.Track("assessment",1,JsonSerializer.SerializeToElement(new{quiz_hours=672}),
                        "Synthetic timing assessment beyond cadence"));
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",
                        WebAdminDatabaseFixture.PlayerTimingUnit(second,true,true));
                    var third=seed.Track(2,0,null,new(168,48,"U14",0,2),new(672,"U14",0,1));
                    await database.InsertPlayerUnitTimingAsync(seed,third);
                    var thirdUnit=WebAdminDatabaseFixture.PlayerTimingUnit(third,false,false);
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",thirdUnit);
                    Require(thirdUnit.GetProperty("quiz_at").GetDateTimeOffset()>thirdUnit.GetProperty("next_at").GetDateTimeOffset(),
                        "Fixture did not exercise assessment beyond cadence.");
                    await database.CompletePlayerUnitTimingAsync(seed,third,true);
                    var beforeMalformed=await database.PlayerUnitTimingStateAsync();
                    await database.WithMalformedPlayerUnitTimingAsync(seed,third,async()=>
                        await Read(login.Cookie,Target(seed.Player),503,unavailable));
                    Require(beforeMalformed==await database.PlayerUnitTimingStateAsync(),"Malformed evidence handling changed recorded data.");
                    await Save(history.Track("assessment",2,JsonSerializer.SerializeToElement(new{quiz_hours=96}),
                        "Synthetic timing recorded assessment reset"));
                    var fourth=seed.Track(3,0,null,new(168,48,"U14",0,2),new(96,"U14",0,2));
                    await database.InsertPlayerUnitTimingAsync(seed,fourth);
                    var finalUnit=WebAdminDatabaseFixture.PlayerTimingUnit(fourth,false,false);
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",finalUnit);

                    stage="historical source facts and populated recovery";
                    var beforeReads=await database.PlayerUnitTimingStateAsync();
                    await database.WithHeldPlayerUnitTimingSourcesAsync(seed,fourth,async()=>
                        Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",finalUnit));
                    Require(beforeReads==await database.PlayerUnitTimingStateAsync(),"Source-only timing inspection changed learning evidence.");
                    await database.VerifyPopulatedPlayerUnitTimingRecoveryAsync(seed);
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",finalUnit);
                    Require(beforeReads==await database.PlayerUnitTimingStateAsync(),"Reader recovery or refresh changed populated learning evidence.");
                    // This player has primary Group1 AND additional Group2.
                    await database.SetAnnouncementSiteActiveAsync(topology!.SecondLocation,false);
                    await Read(login.Cookie,Target(seed.Player),403,denied);
                    await database.SetAnnouncementSiteActiveAsync(topology!.SecondLocation,true);
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",finalUnit);
                    await database.SetPlayerUnitTimingReleaseAsync(seed,false);
                    await Read(login.Cookie,Target(seed.Player),503,unavailable);
                    await database.SetPlayerUnitTimingReleaseAsync(seed,true);
                    stage="revoked and expired authority";
                    await Read(revokedLogin.Cookie,Target(seed.Player));
                    await database.RevokeSchoolHistorySessionAsync(revoked,revokedLogin.Token);
                    await Read(revokedLogin.Cookie,Target(seed.Player),401,"not_authenticated");
                    await Read(expiredLogin.Cookie,Target(seed.Player));
                    await database.ExpireSessionAsync(expired,expiredLogin.Token);
                    await Read(expiredLogin.Cookie,Target(seed.Player),401,"not_authenticated");
                    await database.RevokeOrganizationAsync(admin,"lefteria_fc_academy");
                    await Read(login.Cookie,Target(seed.Player),403,denied);
                    Require(beforeReads==await database.PlayerUnitTimingStateAsync(),"Denied timing access changed stored decisions or learning.");
                }
                finally { await database.CleanupPlayerUnitTimingAsync(seed); }
            });
        }
        catch { Console.Error.WriteLine("Player timing fixture stage: "+stage);throw; } // Fixed labels only, no private payloads.
        finally
        {
            for(var i=0;i<flags.Length;i++)config[flags[i]]=previous[i];
            if(topology is not null)await database.CleanupAnnouncementTerritoriesAsync(manager,topology);
            await database.CleanupAudienceAsync(audience);
        }
    }
}

internal sealed partial class WebAdminDatabaseFixture
{
    private const int PlayerUnitTimingPolicy=987654319;
    private const string PlayerUnitTimingSignature="hub.read_admin_player_training_unit_timing(text,text,text)";
    private const string PlayerUnitTimingStateSql="SELECT md5(jsonb_build_array(("+SchoolGroupHistoryStateSql+"""
        ),(SELECT jsonb_agg(to_jsonb(r) ORDER BY id) FROM hub.training_learners r),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY learner_id) FROM hub.training_enrollments r),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY to_jsonb(r)::text) FROM hub.training_delivery_release r),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY learner_id) FROM hub.training_academy_auto_release r))::text)
        """;
    internal sealed record PlayerTimingCadence(int NextHours,int PracticeHours,string? Band,int AllRevision,int BandRevision);
    internal sealed record PlayerTimingAssessment(int QuizHours,string? Band,int AllRevision,int BandRevision);
    internal sealed record PlayerTimingSource(Guid Unit,Guid Quiz,int Number);
    internal sealed record PlayerTimingAssignment(Guid Id,PlayerTimingSource Source,int Attempt,DateTimeOffset Released,
        Guid? Replaces,DateTimeOffset? ReplacementAt,PlayerTimingCadence Cadence,PlayerTimingAssessment Assessment);
    internal sealed class PlayerUnitTimingFixture(AudienceFixture audience,Account actor)
    {
        public AudienceFixture Audience {get;}=audience;
        public Account Actor {get;}=actor;
        public string Player=>Audience.Player(4);
        public Guid Learner {get;}=Guid.NewGuid();
        public Guid Content {get;}=Guid.NewGuid();
        public Guid Revision {get;}=Guid.NewGuid();
        public DateTimeOffset Anchor {get;}=DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).AddDays(-100);
        public DateTimeOffset Published=>Anchor.AddDays(-3);
        public PlayerTimingSource[] Sources {get;}=Enumerable.Range(515,4).Select(n=>new PlayerTimingSource(Guid.NewGuid(),Guid.NewGuid(),n)).ToArray();
        public List<PlayerTimingAssignment> Assignments {get;}=[];
        public bool Prepared {get;set;}
        public JsonElement ReleaseEvidence {get;set;}
        public PlayerTimingAssignment Track(int index,int attempt,PlayerTimingAssignment? previous,PlayerTimingCadence cadence,PlayerTimingAssessment assessment)
        {
            if(index is <0 or >3||attempt is <0 or >1||(attempt==1)!=(previous is not null)
                ||previous is not null&&(!Assignments.Contains(previous)||previous.Source!=Sources[index]||previous.Attempt!=attempt-1))
                throw new InvalidOperationException("Only a tracked owned unit/replacement may be prepared.");
            var release=previous?.Released??Anchor.AddHours(index==3?1200:index*200);
            var row=new PlayerTimingAssignment(Guid.NewGuid(),Sources[index],attempt,release,previous?.Id,
                previous is null?null:DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),cadence,assessment);
            Assignments.Add(row);return row;
        }
    }
    internal static JsonElement PlayerTimingUnit(PlayerTimingAssignment a,bool lesson,bool assessment)=>JsonSerializer.SerializeToElement(new{
        unit_number=a.Source.Number,released_at=a.Released,lesson_completed=lesson,assessment_completed=assessment,
        practice_at=a.Released.AddHours(a.Cadence.PracticeHours),quiz_at=a.Released.AddHours(a.Assessment.QuizHours),
        next_at=a.Released.AddHours(a.Cadence.NextHours),
        cadence=new{next_hours=a.Cadence.NextHours,practice_hours=a.Cadence.PracticeHours,band=a.Cadence.Band,
            all_revision=a.Cadence.AllRevision,band_revision=a.Cadence.BandRevision},
        assessment=new{quiz_hours=a.Assessment.QuizHours,band=a.Assessment.Band,
            all_revision=a.Assessment.AllRevision,band_revision=a.Assessment.BandRevision}});
    private void RequirePlayerUnitTiming(PlayerUnitTimingFixture f,PlayerTimingAssignment? a=null)
    {
        RequireOwned(f.Actor);
        if(f.Audience!=currentAudience||a is not null&&(!f.Assignments.Contains(a)||!f.Sources.Contains(a.Source)))
            throw new InvalidOperationException("Unknown owned player timing fixture.");
    }
    private static void PlayerTimingParameters(NpgsqlCommand cmd,PlayerUnitTimingFixture f,PlayerTimingAssignment? a=null)
    {
        cmd.Parameters.AddWithValue("actor",f.Actor.Id);cmd.Parameters.AddWithValue("player",f.Player);
        cmd.Parameters.AddWithValue("learner",f.Learner);cmd.Parameters.AddWithValue("policy",PlayerUnitTimingPolicy);
        cmd.Parameters.AddWithValue("content",f.Content);cmd.Parameters.AddWithValue("revision",f.Revision);
        cmd.Parameters.AddWithValue("published",f.Published);
        if(a is null)return;
        cmd.Parameters.AddWithValue("assignment",a.Id);cmd.Parameters.AddWithValue("unit",a.Source.Unit);
        cmd.Parameters.AddWithValue("quiz",a.Source.Quiz);cmd.Parameters.AddWithValue("number",a.Source.Number);
        cmd.Parameters.AddWithValue("attempt",a.Attempt);cmd.Parameters.AddWithValue("released",a.Released);
        cmd.Parameters.Add("replaces",NpgsqlDbType.Uuid).Value=a.Replaces is {} prior?prior:DBNull.Value;
        cmd.Parameters.Add("replacement",NpgsqlDbType.TimestampTz).Value=a.ReplacementAt is {} at?at:DBNull.Value;
        cmd.Parameters.AddWithValue("completed",a.Released.AddHours(1));
        cmd.Parameters.AddWithValue("assessed",a.Released.AddHours(a.Assessment.QuizHours));
    }
    public async Task<string> PlayerUnitTimingStateAsync()
    {
        await using var con=await OwnerAsync();await using var cmd=new NpgsqlCommand(PlayerUnitTimingStateSql,con);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }
    public async Task PreparePlayerUnitTimingAsync(PlayerUnitTimingFixture f)
    {
        RequirePlayerUnitTiming(f);
        if(f.Prepared)throw new InvalidOperationException("The owned timing fixture is already prepared.");
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await using(var check=new NpgsqlCommand("""
            SELECT NOT EXISTS(SELECT 1 FROM hub.training_delivery_release)
              AND NOT EXISTS(SELECT 1 FROM hub.training_age_policies WHERE version=@policy)
              AND NOT EXISTS(SELECT 1 FROM hub.training_learners WHERE academy_player_id=@player)
              AND NOT EXISTS(SELECT 1 FROM hub.player_quizzes
                WHERE organization_id='lefteria_fc_academy' AND week_number BETWEEN 515 AND 518 AND position='all' AND status<>'withdrawn')
              AND (SELECT count(*)=2 FROM hub.training_school_calendar WHERE scope IN ('all','U14')
                AND revision=0 AND mode='normal' AND not_before IS NULL)
              AND (SELECT count(*)=1 FROM hub.training_school_cadence WHERE scope='all' AND revision=0 AND next_days=7 AND practice_hours=48)
              AND (SELECT count(*)=1 FROM hub.training_school_assessment WHERE scope='all' AND revision=0 AND quiz_hours=96)
              AND NOT EXISTS(SELECT 1 FROM hub.training_school_group_calendar WHERE group_id=ANY(@groups))
            """,con,tx))
        {
            PlayerTimingParameters(check,f);check.Parameters.AddWithValue("groups",new[]{f.Audience.Group1,f.Audience.Group2});
            if(await check.ExecuteScalarAsync() is not true)
                throw new InvalidOperationException("Player timing fixture requires pristine owned release, policy, content slots and settings.");
        }
        await using(var cmd=new NpgsqlCommand("""
            INSERT INTO hub.training_age_policies(version,season_start,season_end,age_reference_date,reviewed_by,enabled)
              VALUES(@policy,current_date-150,current_date+100,current_date,@actor,false);
            INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,age_min,age_max,
                provenance,approved_by,approved_at,published_at)
              VALUES(@content,'lefteria_fc_academy','article','published','Synthetic recorded timing lesson',true,13,14,
                'human',@actor,@published-interval '1 day',@published);
            INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
              VALUES(@revision,@content,1,'Synthetic timing evidence never returned by the reader','passed','passed');
            INSERT INTO hub.training_lesson_band_events(content_id,policy_version,age_band,locale,decision_version,
                revision_id,content_version,topic,action,reviewed_by,reason)
              VALUES(@content,@policy,'U14','el',1,@revision,1,'passing','approved',@actor,'Synthetic player timing fixture');
            """,con,tx))
        {
            PlayerTimingParameters(cmd,f);
            if(await cmd.ExecuteNonQueryAsync()!=4)throw new InvalidOperationException("Owned timing source seed changed shape.");
        }
        foreach(var source in f.Sources)
        {
            await using var cmd=new NpgsqlCommand("""
                INSERT INTO hub.player_quizzes(id,organization_id,week_number,topic,position,title,status,
                    reviewed_by,reviewed_at,published_at,created_by)
                  VALUES(@quiz,'lefteria_fc_academy',@number,'passing','all','Synthetic recorded timing quiz','published',
                    @actor,@published-interval '1 day',@published,@actor);
                INSERT INTO hub.player_quiz_questions(id,quiz_id,sequence,prompt,choices,correct_index,explanation)
                  SELECT gen_random_uuid(),@quiz,n,'Synthetic timing question '||n,'["One","Two","Three","Four"]'::jsonb,
                    0,'Synthetic timing explanation' FROM generate_series(1,3) n;
                INSERT INTO hub.training_unit_versions(id,policy_version,age_band,locale,position,unit_number,version,action,
                    lesson_content_id,lesson_decision_version,quiz_id,quiz_fingerprint,objective,estimated_minutes,reviewed_by,review_reason)
                  VALUES(@unit,@policy,'U14','el','all',@number,1,'approved',@content,1,@quiz,hub.training_quiz_fingerprint(@quiz),
                    'Synthetic recorded timing objective',10,@actor,'Synthetic player timing fixture');
                """,con,tx);
            PlayerTimingParameters(cmd,f);cmd.Parameters.AddWithValue("quiz",source.Quiz);
            cmd.Parameters.AddWithValue("unit",source.Unit);cmd.Parameters.AddWithValue("number",source.Number);
            if(await cmd.ExecuteNonQueryAsync()!=5)throw new InvalidOperationException("Owned timing unit source seed changed shape.");
        }
        await using(var cmd=new NpgsqlCommand("""
            INSERT INTO hub.training_delivery_release AS r(singleton,approved_by,enabled,quiz_notices_enabled)
              VALUES(true,@actor,true,true) RETURNING to_jsonb(r)::text
            """,con,tx))
        {
            PlayerTimingParameters(cmd,f);
            using var release=JsonDocument.Parse((string)(await cmd.ExecuteScalarAsync())!);
            f.ReleaseEvidence=release.RootElement.Clone();
        }
        await tx.CommitAsync();f.Prepared=true;
    }
    public async Task EnrollPlayerUnitTimingAsync(PlayerUnitTimingFixture f)
    {
        RequirePlayerUnitTiming(f);
        if(!f.Prepared)throw new InvalidOperationException("Player timing seed is not prepared.");
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await using var cmd=new NpgsqlCommand("""
            INSERT INTO hub.training_learners(id,organization_id,kind,academy_player_id)
              VALUES(@learner,'lefteria_fc_academy','academy_player',@player);
            INSERT INTO hub.training_enrollments(learner_id,policy_version,age_band,position)
              VALUES(@learner,@policy,'U14','all');
            """,con,tx);
        PlayerTimingParameters(cmd,f);
        if(await cmd.ExecuteNonQueryAsync()!=2)throw new InvalidOperationException("Owned native enrollment seed changed shape.");
        await tx.CommitAsync();
    }
    private static async Task InsertPlayerTimingRowAsync(NpgsqlConnection con,NpgsqlTransaction tx,PlayerUnitTimingFixture f,PlayerTimingAssignment a)
    {
        await using var cmd=new NpgsqlCommand("""
            INSERT INTO hub.training_learner_units(id,learner_id,unit_version_id,unit_number,released_at,
                attempt,replaces_assignment_id,replacement_recorded_at)
              VALUES(@assignment,@learner,@unit,@number,@released,@attempt,@replaces,@replacement)
            """,con,tx);
        PlayerTimingParameters(cmd,f,a);
        if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Owned assignment insertion did not match one row.");
    }
    public async Task InsertPlayerUnitTimingAsync(PlayerUnitTimingFixture f,PlayerTimingAssignment a)
    {
        RequirePlayerUnitTiming(f,a);
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await InsertPlayerTimingRowAsync(con,tx,f,a);await tx.CommitAsync();
    }
    private static async Task CompletePlayerTimingRowAsync(NpgsqlConnection con,NpgsqlTransaction tx,PlayerUnitTimingFixture f,PlayerTimingAssignment a,bool assess)
    {
        var sql="""
            INSERT INTO hub.training_unit_lesson_completions(assignment_id,unit_version_id,completed_at)
              VALUES(@assignment,@unit,@completed);
            """;
        if(assess)sql+="""
            INSERT INTO hub.training_unit_assessments(assignment_id,unit_version_id,score,total,submitted_at,answer_digest)
              VALUES(@assignment,@unit,2,3,@assessed,repeat('b',64));
            """;
        await using var cmd=new NpgsqlCommand(sql,con,tx);PlayerTimingParameters(cmd,f,a);
        if(await cmd.ExecuteNonQueryAsync()!=(assess?2:1))throw new InvalidOperationException("Owned completion seed changed shape.");
    }
    public async Task CompletePlayerUnitTimingAsync(PlayerUnitTimingFixture f,PlayerTimingAssignment a,bool assess)
    {
        RequirePlayerUnitTiming(f,a);
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await CompletePlayerTimingRowAsync(con,tx,f,a,assess);await tx.CommitAsync();
    }
    public async Task WithPendingPlayerUnitCompletionAsync(PlayerUnitTimingFixture f,PlayerTimingAssignment a,Func<Task> whilePending,Func<Task> racingCommit)
    {
        RequirePlayerUnitTiming(f,a);
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await CompletePlayerTimingRowAsync(con,tx,f,a,true);
        await whilePending(); // Actual restricted HTTP read must finish before this writer commits.
        var read=racingCommit();
        try { await tx.CommitAsync(); }
        finally { await read; }
    }
    public async Task WithPendingPlayerUnitAssignmentAsync(PlayerUnitTimingFixture f,PlayerTimingAssignment a,Func<Task> whilePending,Func<Task> racingCommit)
    {
        RequirePlayerUnitTiming(f,a);
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await InsertPlayerTimingRowAsync(con,tx,f,a);
        await whilePending();
        var read=racingCommit();
        try { await tx.CommitAsync(); }
        finally { await read; }
    }
    public async Task WithMalformedPlayerUnitTimingAsync(PlayerUnitTimingFixture f,PlayerTimingAssignment a,Func<Task> callback)
    {
        RequirePlayerUnitTiming(f,a);
        if(a.Assessment.QuizHours!=672)throw new InvalidOperationException("Malformed grade fixture requires the owned long assessment pin.");
        async Task Change(DateTimeOffset from,DateTimeOffset to)
        {
            await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
            await using var cmd=new NpgsqlCommand("""
                ALTER TABLE hub.training_unit_assessments DISABLE TRIGGER training_unit_assessment_immutable;
                UPDATE hub.training_unit_assessments g SET submitted_at=@to
                  WHERE assignment_id=@assignment AND unit_version_id=@unit AND submitted_at=@from
                    AND score=2 AND total=3 AND answer_digest=repeat('b',64)
                    AND EXISTS(SELECT 1 FROM hub.training_learner_units a WHERE a.id=g.assignment_id
                      AND a.learner_id=@learner AND a.unit_version_id=@unit AND a.released_at=@released);
                ALTER TABLE hub.training_unit_assessments ENABLE TRIGGER training_unit_assessment_immutable;
                """,con,tx);
            PlayerTimingParameters(cmd,f,a);cmd.Parameters.AddWithValue("from",from);cmd.Parameters.AddWithValue("to",to);
            if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Refusing to alter an unexpected synthetic assessment.");
            await tx.CommitAsync();
        }
        var original=a.Released.AddHours(a.Assessment.QuizHours);var bad=a.Released.AddHours(100);
        await Change(original,bad);
        try { await callback(); }
        finally { await Change(bad,original); }
    }
    public async Task WithHeldPlayerUnitTimingSourcesAsync(PlayerUnitTimingFixture f,PlayerTimingAssignment a,Func<Task> callback)
    {
        RequirePlayerUnitTiming(f,a);
        async Task Change(bool hold)
        {
            await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
            await using var cmd=new NpgsqlCommand("""
                UPDATE hub.player_quizzes SET status=@next,published_at=@date WHERE id=@quiz AND created_by=@actor
                  AND organization_id='lefteria_fc_academy' AND week_number=@number AND status=@previous
                  AND published_at IS NOT DISTINCT FROM @old_date;
                UPDATE club.players SET position=@position WHERE id=@player AND organization_id='lefteria_fc_academy'
                  AND team_type='Academy' AND is_active AND NOT is_archived AND NOT is_transferred AND position=@old_position;
                """,con,tx);
            PlayerTimingParameters(cmd,f,a);
            cmd.Parameters.AddWithValue("next",hold?"withdrawn":"published");cmd.Parameters.AddWithValue("previous",hold?"published":"withdrawn");
            cmd.Parameters.Add("date",NpgsqlDbType.TimestampTz).Value=hold?DBNull.Value:f.Published;
            cmd.Parameters.Add("old_date",NpgsqlDbType.TimestampTz).Value=hold?f.Published:DBNull.Value;
            cmd.Parameters.AddWithValue("position",hold?"Defender":"Midfielder");cmd.Parameters.AddWithValue("old_position",hold?"Midfielder":"Defender");
            if(await cmd.ExecuteNonQueryAsync()!=2)throw new InvalidOperationException("Source hold did not match the exact owned quiz and player.");
            await tx.CommitAsync();
        }
        await Change(true);
        try { await callback(); }
        finally { await Change(false); }
    }
    public async Task SetPlayerUnitTimingReleaseAsync(PlayerUnitTimingFixture f,bool enabled)
    {
        RequirePlayerUnitTiming(f);
        await using var con=await OwnerAsync();
        await using var cmd=new NpgsqlCommand("""
            UPDATE hub.training_delivery_release SET enabled=@enabled WHERE singleton AND approved_by=@actor
              AND approved_at=@approved AND enabled<>@enabled AND quiz_notices_enabled
            """,con);
        PlayerTimingParameters(cmd,f);cmd.Parameters.AddWithValue("enabled",enabled);
        cmd.Parameters.AddWithValue("approved",f.ReleaseEvidence.GetProperty("approved_at").GetDateTimeOffset().ToUniversalTime());
        if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Release toggle did not match the exact owned decision.");
    }
    public async Task VerifyPopulatedPlayerUnitTimingRecoveryAsync(PlayerUnitTimingFixture f)
    {
        RequirePlayerUnitTiming(f);
        if(!f.Prepared||f.Assignments.Count!=5)throw new InvalidOperationException("Timing recovery requires the complete owned native history.");
        string webRole;
        await using(var restricted=await factory.Services.GetRequiredService<WebAdminConnections>().OpenAsync(CancellationToken.None))
        await using(var who=new NpgsqlCommand("SELECT current_user",restricted))webRole=(string)(await who.ExecuteScalarAsync())!;
        if(webRole==fixture.AdminUsername||webRole==fixture.AppUsername)
            throw new InvalidOperationException("Timing recovery requires the independently restricted WebAdmin role.");
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        async Task<object?> Scalar(string sql)
        {
            await using var cmd=new NpgsqlCommand(sql,con,tx);
            cmd.Parameters.AddWithValue("signature",PlayerUnitTimingSignature);cmd.Parameters.AddWithValue("web",webRole);
            cmd.Parameters.AddWithValue("mobile",fixture.AppUsername);return await cmd.ExecuteScalarAsync();
        }
        const string body="SELECT pg_get_functiondef(@signature::regprocedure)";
        const string acl="SELECT coalesce(proacl::text,'') FROM pg_proc WHERE oid=@signature::regprocedure";
        const string authority="SELECT pg_get_functiondef('hub.read_admin_player_training_progress(text,text,text)'::regprocedure)";
        const string clock="SELECT pg_get_functiondef('hub.training_school_assignment_clock(uuid,timestamptz,timestamptz,timestamptz)'::regprocedure)";
        var original=await Scalar(body);var originalAcl=await Scalar(acl);
        var originalAuthority=await Scalar(authority);var originalClock=await Scalar(clock);
        var before=await Scalar(PlayerUnitTimingStateSql);
        async Task Migrate(bool down)
        {
            var migration=new TrainingHubPlayerUnitTiming();
            foreach(var operation in down?migration.DownOperations:migration.UpOperations)
            {
                if(operation is not SqlOperation {SuppressTransaction:false} sql)
                    throw new InvalidOperationException("Timing recovery must use the actual transactional migration.");
                await using var cmd=new NpgsqlCommand(sql.Sql,con,tx);await cmd.ExecuteNonQueryAsync();
            }
        }
        try
        {
            await Migrate(true);
            if(await Scalar("SELECT to_regprocedure(@signature) IS NULL") is not true||!Equals(before,await Scalar(PlayerUnitTimingStateSql)))
                throw new InvalidOperationException("Removing timing reader changed populated learning evidence.");
            await Migrate(false);
            if(!Equals(original,await Scalar(body))||await Scalar("""
                SELECT NOT has_function_privilege(@web,@signature,'EXECUTE')
                  AND NOT has_function_privilege(@mobile,@signature,'EXECUTE')
                  AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                    coalesce(p.proacl,acldefault('f',p.proowner))) a
                    WHERE p.oid=@signature::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE')
                """) is not true)throw new InvalidOperationException("Timing reapplication changed its body or granted unintended access.");
            await using(var grant=new NpgsqlCommand("GRANT EXECUTE ON FUNCTION "+PlayerUnitTimingSignature+" TO "+
                new NpgsqlCommandBuilder().QuoteIdentifier(webRole),con,tx))await grant.ExecuteNonQueryAsync();
            if(!Equals(originalAcl,await Scalar(acl))||!Equals(before,await Scalar(PlayerUnitTimingStateSql))
                ||!Equals(originalAuthority,await Scalar(authority))||!Equals(originalClock,await Scalar(clock))
                ||await Scalar("""
                    SELECT has_function_privilege(@web,@signature,'EXECUTE')
                      AND NOT has_function_privilege(@mobile,@signature,'EXECUTE')
                      AND NOT has_table_privilege(@web,'hub.training_learner_units','SELECT,INSERT,UPDATE,DELETE')
                      AND NOT has_table_privilege(@web,'hub.training_unit_assessments','SELECT,INSERT,UPDATE,DELETE')
                      AND NOT has_function_privilege(@web,'hub.training_school_assignment_clock(uuid,timestamptz,timestamptz,timestamptz)','EXECUTE')
                      AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                        coalesce(p.proacl,acldefault('f',p.proowner))) a
                        WHERE p.oid=@signature::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE')
                    """) is not true)throw new InvalidOperationException("Timing recovery failed to restore exact ACL, authority and data.");
        }
        finally { await tx.RollbackAsync(); }
    }
    public async Task CleanupPlayerUnitTimingAsync(PlayerUnitTimingFixture f)
    {
        RequirePlayerUnitTiming(f);
        if(!f.Prepared)return;
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        async Task Execute(string sql,int? expected=null)
        {
            await using var cmd=new NpgsqlCommand(sql,con,tx);PlayerTimingParameters(cmd,f);
            cmd.Parameters.AddWithValue("ids",f.Assignments.Select(a=>a.Id).ToArray());
            cmd.Parameters.AddWithValue("release",f.ReleaseEvidence.GetRawText());
            var count=await cmd.ExecuteNonQueryAsync();
            if(expected is {} n&&count!=n)throw new InvalidOperationException("Cleanup did not match exact owned timing rows.");
        }
        await Execute("SELECT pg_advisory_xact_lock(hashtextextended('training-learner-unit:'||@learner::text,0))");
        await using(var guard=new NpgsqlCommand("""
            SELECT NOT EXISTS(SELECT 1 FROM hub.training_learner_units WHERE learner_id=@learner AND NOT(id=ANY(@ids)))
              AND NOT EXISTS(SELECT 1 FROM hub.training_learners WHERE id=@learner
                AND (organization_id<>'lefteria_fc_academy' OR kind<>'academy_player'
                  OR academy_player_id IS DISTINCT FROM @player OR fan_identity_id IS NOT NULL))
              AND EXISTS(SELECT 1 FROM hub.training_delivery_release r WHERE singleton
                AND approved_by=@actor AND to_jsonb(r)=@release::jsonb)
            """,con,tx))
        {
            PlayerTimingParameters(guard,f);guard.Parameters.AddWithValue("ids",f.Assignments.Select(a=>a.Id).ToArray());
            guard.Parameters.AddWithValue("release",f.ReleaseEvidence.GetRawText());
            if(await guard.ExecuteScalarAsync() is not true)
                throw new InvalidOperationException("Unexpected native history or release; refusing timing cleanup.");
        }
        await Execute("""
            ALTER TABLE hub.training_lesson_ready_notices DISABLE TRIGGER training_lesson_ready_notice_immutable;
            ALTER TABLE hub.training_unit_assessments DISABLE TRIGGER training_unit_assessment_immutable;
            ALTER TABLE hub.training_unit_lesson_completions DISABLE TRIGGER training_unit_lesson_completion_immutable;
            ALTER TABLE hub.training_learner_units DISABLE TRIGGER training_learner_unit_immutable;
            """);
        foreach(var a in f.Assignments.OrderByDescending(a=>a.Source.Number).ThenByDescending(a=>a.Attempt))
        {
            await using(var guard=new NpgsqlCommand("""
                SELECT NOT EXISTS(SELECT 1 FROM hub.training_learner_units WHERE id=@assignment AND
                  ROW(learner_id,unit_version_id,unit_number,released_at,attempt,replaces_assignment_id,replacement_recorded_at,
                    school_next_hours,school_practice_hours,school_cadence_band,school_cadence_all_revision,school_cadence_band_revision,
                    school_assessment_hours,school_assessment_band,school_assessment_all_revision,school_assessment_band_revision)
                  IS DISTINCT FROM ROW(@learner,@unit,@number,@released,@attempt,@replaces,@replacement,
                    @next,@practice,@cadence_band,@cadence_all,@cadence_revision,@hours,@assessment_band,@assessment_all,@assessment_revision))
                """,con,tx))
            {
                PlayerTimingParameters(guard,f,a);
                guard.Parameters.AddWithValue("next",a.Cadence.NextHours);guard.Parameters.AddWithValue("practice",a.Cadence.PracticeHours);
                guard.Parameters.Add("cadence_band",NpgsqlDbType.Text).Value=(object?)a.Cadence.Band??DBNull.Value;
                guard.Parameters.AddWithValue("cadence_all",a.Cadence.AllRevision);guard.Parameters.AddWithValue("cadence_revision",a.Cadence.BandRevision);
                guard.Parameters.AddWithValue("hours",a.Assessment.QuizHours);
                guard.Parameters.Add("assessment_band",NpgsqlDbType.Text).Value=(object?)a.Assessment.Band??DBNull.Value;
                guard.Parameters.AddWithValue("assessment_all",a.Assessment.AllRevision);guard.Parameters.AddWithValue("assessment_revision",a.Assessment.BandRevision);
                if(await guard.ExecuteScalarAsync() is not true)
                    throw new InvalidOperationException("Unexpected assignment or immutable pin; refusing timing cleanup.");
            }
            await using var cmd=new NpgsqlCommand("""
                DELETE FROM hub.training_quiz_notice_queue WHERE assignment_id=@assignment AND unit_version_id=@unit
                  AND learner_id=@learner AND unit_number=@number AND next_check_at=@assessed AND ready_at IS NULL AND surfaced_at IS NULL;
                DELETE FROM hub.training_lesson_ready_notices WHERE assignment_id=@assignment AND unit_version_id=@unit;
                DELETE FROM hub.training_unit_assessments WHERE assignment_id=@assignment AND unit_version_id=@unit
                  AND submitted_at=@assessed AND score=2 AND total=3 AND answer_digest=repeat('b',64);
                DELETE FROM hub.training_unit_lesson_completions WHERE assignment_id=@assignment AND unit_version_id=@unit AND completed_at=@completed;
                DELETE FROM hub.training_learner_units WHERE id=@assignment AND learner_id=@learner AND unit_version_id=@unit
                  AND unit_number=@number AND attempt=@attempt AND released_at=@released
                  AND replaces_assignment_id IS NOT DISTINCT FROM @replaces AND replacement_recorded_at IS NOT DISTINCT FROM @replacement;
                """,con,tx);
            PlayerTimingParameters(cmd,f,a);await cmd.ExecuteNonQueryAsync();
        }
        await Execute("""
            ALTER TABLE hub.training_lesson_ready_notices ENABLE TRIGGER training_lesson_ready_notice_immutable;
            ALTER TABLE hub.training_unit_assessments ENABLE TRIGGER training_unit_assessment_immutable;
            ALTER TABLE hub.training_unit_lesson_completions ENABLE TRIGGER training_unit_lesson_completion_immutable;
            ALTER TABLE hub.training_learner_units ENABLE TRIGGER training_learner_unit_immutable;
            DELETE FROM hub.training_enrollments WHERE learner_id=@learner AND policy_version=@policy AND age_band='U14' AND position='all';
            DELETE FROM hub.training_learners WHERE id=@learner AND organization_id='lefteria_fc_academy'
              AND kind='academy_player' AND academy_player_id=@player AND fan_identity_id IS NULL;
            ALTER TABLE hub.training_unit_versions DISABLE TRIGGER training_unit_version_immutable;
            """);
        foreach(var source in f.Sources)
        {
            await Execute("""
                DO $fixture$ BEGIN
                  IF current_database()<>'lefteria_rewrite_identity_tests' OR current_user<>'lefteria_tests'
                    OR NOT EXISTS(SELECT 1 FROM pg_catalog.pg_trigger WHERE tgrelid='hub.training_unit_delivery_shapes'::regclass
                       AND tgname='training_unit_delivery_shape_immutable' AND tgenabled='O')
                  THEN RAISE EXCEPTION 'Refusing legacy seal cleanup outside the disposable owner fixture'; END IF;
                END $fixture$;
                ALTER TABLE hub.training_unit_delivery_shapes DISABLE TRIGGER training_unit_delivery_shape_immutable;
                """);
            await using(var seal=new NpgsqlCommand("""
                DELETE FROM hub.training_unit_delivery_shapes s USING hub.training_unit_versions v
                  WHERE s.unit_version_id=v.id AND s.delivery_mode='legacy' AND s.item_count=0
                    AND s.reviewed_by IS NULL AND s.reviewed_at IS NULL AND s.review_reason IS NULL
                    AND v.id=@unit AND v.policy_version=@policy AND v.age_band='U14'
                  AND v.locale='el' AND v.position='all' AND v.unit_number=@number AND v.version=1 AND v.action='approved'
                  AND v.lesson_content_id=@content AND v.lesson_decision_version=1 AND v.quiz_id=@quiz
                  AND v.reviewed_by=@actor AND v.review_reason='Synthetic player timing fixture'
                    AND NOT EXISTS(SELECT 1 FROM hub.training_learner_units a WHERE a.unit_version_id=v.id)
                    AND NOT EXISTS(SELECT 1 FROM hub.training_unit_pack_items p WHERE p.unit_version_id=v.id);
                """,con,tx))
            {
                PlayerTimingParameters(seal,f);seal.Parameters.AddWithValue("unit",source.Unit);
                seal.Parameters.AddWithValue("quiz",source.Quiz);seal.Parameters.AddWithValue("number",source.Number);
                if(await seal.ExecuteNonQueryAsync()>1)throw new InvalidOperationException("Unexpected legacy shape count; refusing timing cleanup.");
            }
            await Execute("""
                ALTER TABLE hub.training_unit_delivery_shapes ENABLE TRIGGER training_unit_delivery_shape_immutable;
                """);
            await using var cmd=new NpgsqlCommand("""
                DELETE FROM hub.training_unit_versions WHERE id=@unit AND policy_version=@policy AND age_band='U14'
                  AND locale='el' AND position='all' AND unit_number=@number AND version=1 AND action='approved'
                  AND lesson_content_id=@content AND lesson_decision_version=1 AND quiz_id=@quiz
                  AND reviewed_by=@actor AND review_reason='Synthetic player timing fixture';
                DELETE FROM hub.player_quiz_questions WHERE quiz_id=@quiz AND sequence BETWEEN 1 AND 3
                  AND prompt='Synthetic timing question '||sequence AND choices='["One","Two","Three","Four"]'::jsonb
                  AND correct_index=0 AND explanation='Synthetic timing explanation';
                DELETE FROM hub.player_quizzes WHERE id=@quiz AND created_by=@actor AND reviewed_by=@actor
                  AND organization_id='lefteria_fc_academy' AND week_number=@number AND position='all'
                  AND status='published' AND published_at=@published AND title='Synthetic recorded timing quiz';
                """,con,tx);
            PlayerTimingParameters(cmd,f);cmd.Parameters.AddWithValue("unit",source.Unit);
            cmd.Parameters.AddWithValue("quiz",source.Quiz);cmd.Parameters.AddWithValue("number",source.Number);
            if(await cmd.ExecuteNonQueryAsync()!=5)throw new InvalidOperationException("Unexpected curriculum source; refusing timing cleanup.");
        }
        await Execute("""
            ALTER TABLE hub.training_unit_versions ENABLE TRIGGER training_unit_version_immutable;
            ALTER TABLE hub.training_lesson_band_events DISABLE TRIGGER training_lesson_band_events_immutable;
            DELETE FROM hub.training_lesson_band_events WHERE content_id=@content AND policy_version=@policy
              AND age_band='U14' AND locale='el' AND decision_version=1 AND revision_id=@revision AND content_version=1
              AND topic='passing' AND action='approved' AND reviewed_by=@actor AND reason='Synthetic player timing fixture';
            ALTER TABLE hub.training_lesson_band_events ENABLE TRIGGER training_lesson_band_events_immutable;
            DELETE FROM hub.revisions WHERE id=@revision AND content_id=@content AND revision=1
              AND body_text='Synthetic timing evidence never returned by the reader';
            DELETE FROM hub.content WHERE id=@content AND organization_id='lefteria_fc_academy' AND approved_by=@actor
              AND title='Synthetic recorded timing lesson' AND status='published' AND published_at=@published;
            DELETE FROM hub.training_age_policies WHERE version=@policy AND reviewed_by=@actor AND NOT enabled;
            DELETE FROM hub.training_delivery_release r WHERE singleton AND approved_by=@actor AND to_jsonb(r)=@release::jsonb;
            """,5);
        await tx.CommitAsync();f.Prepared=false;
    }
}
