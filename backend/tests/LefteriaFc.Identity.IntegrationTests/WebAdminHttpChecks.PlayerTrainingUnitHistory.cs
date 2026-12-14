using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence.Migrations;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task PlayerTrainingUnitHistoryBoundaryAsync()
    {
        const string invalid="training_unit_history_invalid",denied="training_unit_history_denied";
        const string unavailable="training_unit_history_unavailable",disabled="training_unit_history_disabled";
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
        var customGrades=new List<WebAdminDatabaseFixture.PlayerHistoryGrade>();
        var issued=new HashSet<Guid>();var completed=new HashSet<Guid>();
        var grades=new Dictionary<Guid,(int Score,int Total)>();
        var config=factory.Services.GetRequiredService<IConfiguration>();
        string[] flags=["TrainingHub:Player360ProgressEnabled","TrainingHub:EducationalAchievementsEnabled",
            "TrainingHub:DeliveryEnabled","TrainingHub:EnrollmentEnabled"];
        var previous=flags.Select(key=>config[key]).ToArray();
        var stage="authority and strict request boundary";
        string Target(string player,(int Unit,int Attempt)? before=null)=>
            "/api/admin/hub/players/"+Uri.EscapeDataString(player)+"/training-unit-history"+
            (before is {} cursor?"?before_unit_number="+cursor.Unit+"&before_attempt="+cursor.Attempt:"");
        async Task<JsonElement> Read(string? cookie,string target,int status=200,string? code=null)
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,target);
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var response=await client.SendAsync(request,deadline.Token);
            var value=await ExpectJsonAsync(response,status,code);
            Require(response.Headers.CacheControl?.NoStore==true,"Player history must remain uncacheable.");
            if(status==200)Require(response.Headers.CacheControl?.Private==true,"Player history must remain explicitly private.");
            else Require(value.EnumerateObject().Count()==2&&!value.TryGetProperty("entries",out _)
                &&!value.TryGetProperty("player_id",out _),"Denied or unavailable history exposed partial private rows.");
            return value;
        }
        static bool Keys(JsonElement value,params string[] keys)=>value.ValueKind==JsonValueKind.Object
            &&value.EnumerateObject().Count()==keys.Length&&value.EnumerateObject().Select(p=>p.Name).ToHashSet().SetEquals(keys);
        JsonElement Entry(WebAdminDatabaseFixture.PlayerTimingAssignment a,Guid? pendingCompletion=null)
        {
            var grade=pendingCompletion==a.Id?(Score:2,Total:3):grades.TryGetValue(a.Id,out var own)?own:((int Score,int Total)?)null;
            return JsonSerializer.SerializeToElement(new{unit_number=a.Source.Number,attempt=a.Attempt,released_at=a.Released,
                lesson_completed=completed.Contains(a.Id)||pendingCompletion==a.Id,
                assessment=grade is {} g?new{score=g.Score,total=g.Total}:null});
        }
        (JsonElement Entries,JsonElement Next) Expected((int Unit,int Attempt)? before=null,
            WebAdminDatabaseFixture.PlayerTimingAssignment? pendingAssignment=null,Guid? pendingCompletion=null)
        {
            var all=seed.Assignments.Where(a=>issued.Contains(a.Id)||pendingAssignment?.Id==a.Id)
                .Where(a=>before is not {} cursor||a.Source.Number<cursor.Unit||a.Source.Number==cursor.Unit&&a.Attempt<cursor.Attempt)
                .OrderByDescending(a=>a.Source.Number).ThenByDescending(a=>a.Attempt).Take(26).ToArray();
            var page=all.Take(25).ToArray();
            return (JsonSerializer.SerializeToElement(page.Select(a=>Entry(a,pendingCompletion)).ToArray()),
                all.Length>25?JsonSerializer.SerializeToElement(new{unit_number=page[^1].Source.Number,attempt=page[^1].Attempt}):
                    JsonSerializer.SerializeToElement<object?>(null));
        }
        void Projection(JsonElement value,string player,string status,(JsonElement Entries,JsonElement Next)? expected=null)
        {
            Require(Keys(value,"organization_id","player_id","evaluated_at","status","next_before","entries")
                &&value.GetProperty("organization_id").GetString()=="lefteria_fc_academy"
                &&value.GetProperty("player_id").GetString()==player&&value.GetProperty("status").GetString()==status
                &&value.GetProperty("evaluated_at").GetDateTimeOffset().Offset==TimeSpan.Zero,
                "History changed its exact subject, native state or UTC evaluation instant.");
            if(expected is {} page)
            {
                Require(JsonElement.DeepEquals(value.GetProperty("entries"),page.Entries)
                    &&JsonElement.DeepEquals(value.GetProperty("next_before"),page.Next),
                    "History lost exact own evidence, replacement order or exclusive page boundary.");
                foreach(var entry in value.GetProperty("entries").EnumerateArray())
                    Require(Keys(entry,"unit_number","attempt","released_at","lesson_completed","assessment")
                        &&entry.GetProperty("released_at").GetDateTimeOffset()<=value.GetProperty("evaluated_at").GetDateTimeOffset(),
                        "History returned extra private fields or a future release anchor.");
            }
            else Require(value.GetProperty("entries").GetArrayLength()==0&&value.GetProperty("next_before").ValueKind==JsonValueKind.Null,
                "An empty native history fabricated an assignment or page.");
        }
        void Either(JsonElement value,(JsonElement Entries,JsonElement Next) before,(JsonElement Entries,JsonElement Next) after)
        {
            var old=JsonElement.DeepEquals(value.GetProperty("entries"),before.Entries)
                &&JsonElement.DeepEquals(value.GetProperty("next_before"),before.Next);
            var current=JsonElement.DeepEquals(value.GetProperty("entries"),after.Entries)
                &&JsonElement.DeepEquals(value.GetProperty("next_before"),after.Next);
            Require(old||current,"A concurrent history read mixed assignment, completion, result or cursor snapshots.");
            Projection(value,seed.Player,"recorded",old?before:after);
        }
        async Task Save(WebAdminDatabaseFixture.SchoolHistoryDecision decision)
        {
            var body=decision.Kind=="cadence"?JsonSerializer.SerializeToElement(new{
                scope="U14",expected_revision=decision.Revision-1,next_days=decision.Values.GetProperty("next_days").GetInt32(),
                practice_hours=decision.Values.GetProperty("practice_hours").GetInt32(),reason=decision.Reason,
                request_id=decision.RequestId,confirmed=true}):JsonSerializer.SerializeToElement(new{
                scope="U14",expected_revision=decision.Revision-1,quiz_hours=decision.Values.GetProperty("quiz_hours").GetInt32(),
                reason=decision.Reason,request_id=decision.RequestId,confirmed=true});
            using var request=Mutation("/api/admin/hub/school-"+decision.Kind,JsonContent.Create(body));
            request.Headers.Add("Cookie",login.Cookie);
            using var response=await client.SendAsync(request);
            var saved=await ExpectJsonAsync(response,200);
            var rule=saved.GetProperty("rules").EnumerateArray().Single(r=>r.GetProperty("scope").GetString()=="U14");
            Require(rule.GetProperty("revision").GetInt32()==decision.Revision&&rule.GetProperty("reason").GetString()==decision.Reason,
                "Actual settings save did not preserve the owned history fixture decision.");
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
            foreach(var player in new[]{" "+seed.Player,seed.Player+" ","bad\nplayer",new string('x',129)})
                await Read(login.Cookie,Target(player),422,invalid);
            foreach(var query in new[]{"?before_unit_number=515","?before_attempt=0","?before_unit_number=0&before_attempt=0",
                "?before_unit_number=521&before_attempt=0","?before_unit_number=515&before_attempt=-1",
                "?before_unit_number=0515&before_attempt=0","?before_unit_number=515&before_attempt=00",
                "?before_unit_number=515&before_attempt=2147483648","?before_unit_number=2147483648&before_attempt=0",
                "?before_unit_number=515.0&before_attempt=0","?before_unit_number=515&before_attempt=%2B0",
                "?before_unit_number=515&before_attempt=-0","?before_unit_number=&before_attempt=0",
                "?before_unit_number=515&before_attempt=0&before_attempt=0",
                "?before_unit_number=515&before_unit_number=515&before_attempt=0",
                "?before_unit_number=515&before_attempt=0&limit=25","?organization_id=lefteria_fc","?learner_id=x","?page_size=25"})
                await Read(login.Cookie,Target(seed.Player)+query,422,invalid);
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
            using(var request=new HttpRequestMessage(HttpMethod.Get,Target(seed.Player)+"/extra"))
            {
                request.Headers.Add("Cookie",login.Cookie);
                using var response=await client.SendAsync(request);await ExpectStatusAsync(response,404);
            }
            await Read(login.Cookie,Target(seed.Player),503,unavailable);
            await database.WithSchoolSettingsHistoryAsync(admin,async school=>
            {
                try
                {
                    await database.PreparePlayerUnitTimingAsync(seed);
                    var noEnrollment=await database.PlayerUnitTimingStateAsync();
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"not_enrolled");
                    Projection(await Read(login.Cookie,Target(audience.Player(6))),audience.Player(6),"not_enrolled");
                    foreach(var player in new[]{audience.Player(1),audience.Player(5),audience.Player(7),"missing-"+Guid.NewGuid().ToString("N")})
                        await Read(login.Cookie,Target(player),403,denied);
                    Require(noEnrollment==await database.PlayerUnitTimingStateAsync(),"Empty or denied history reads wrote learning evidence.");
                    await database.EnrollPlayerUnitTimingAsync(seed);
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"not_assigned");

                    stage="exact terminal page and original replacement evidence";
                    var first=seed.Track(0,0,null,new(168,48,null,0,0),new(96,null,0,0));
                    await database.InsertPlayerUnitTimingAsync(seed,first);issued.Add(first.Id);
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",Expected());
                    await database.CompletePlayerUnitTimingAsync(seed,first,false);completed.Add(first.Id);
                    var last=first;
                    for(var n=1;n<=24;n++)
                    {
                        last=database.TrackPlayerUnitHistoryReplacement(seed,last);
                        await database.InsertPlayerUnitTimingAsync(seed,last);issued.Add(last.Id);
                    }
                    customGrades.Add(await database.CompletePlayerUnitHistoryAsync(seed,last,0,3));
                    completed.Add(last.Id);grades.Add(last.Id,(0,3));
                    var terminal=Expected();
                    Require(terminal.Entries.GetArrayLength()==25&&terminal.Next.ValueKind==JsonValueKind.Null,
                        "History fixture did not establish the exact25 terminal boundary.");
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",terminal);
                    Projection(await Read(login.Cookie,Target(seed.Player,(520,int.MaxValue))),seed.Player,"recorded",terminal);
                    Projection(await Read(login.Cookie,Target(seed.Player,(515,int.MaxValue))),seed.Player,"recorded",terminal);
                    Projection(await Read(login.Cookie,Target(seed.Player,(515,25))),seed.Player,"recorded",terminal);
                    Projection(await Read(login.Cookie,Target(seed.Player,(515,0))),seed.Player,"recorded",Expected((515,0)));
                    Projection(await Read(login.Cookie,Target(seed.Player,(1,0))),seed.Player,"recorded",Expected((1,0)));

                    stage="current settings and concurrent successor snapshot";
                    await Save(school.Track("cadence",1,JsonSerializer.SerializeToElement(new{next_days=7,practice_hours=168}),
                        "Synthetic history independent practice timing"));
                    await Save(school.Track("assessment",1,JsonSerializer.SerializeToElement(new{quiz_hours=672}),
                        "Synthetic history later assessment threshold"));
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",terminal);
                    // Skip source516: a native history can start above1 and have
                    // legitimate unit gaps without fabricating missing rows.
                    var second=seed.Track(2,0,null,new(168,168,"U14",0,1),new(672,"U14",0,1));
                    var beforeSecond=Expected();var afterSecond=Expected(pendingAssignment:second);
                    await database.WithPendingPlayerUnitAssignmentAsync(seed,second,
                        async()=>Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",beforeSecond),
                        async()=>Either(await Read(login.Cookie,Target(seed.Player)),beforeSecond,afterSecond));
                    issued.Add(second.Id);
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",Expected());
                    Projection(await Read(login.Cookie,Target(seed.Player,(516,0))),seed.Player,"recorded",Expected((516,0)));

                    stage="concurrent own completion and assessment snapshot";
                    var beforeCompletion=Expected();var afterCompletion=Expected(pendingCompletion:second.Id);
                    await database.WithPendingPlayerUnitCompletionAsync(seed,second,
                        async()=>Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",beforeCompletion),
                        async()=>Either(await Read(login.Cookie,Target(seed.Player)),beforeCompletion,afterCompletion));
                    completed.Add(second.Id);grades.Add(second.Id,(2,3));
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",Expected());

                    var third=seed.Track(3,0,null,new(168,168,"U14",0,1),new(672,"U14",0,1));
                    var beforeThird=Expected();var afterThird=Expected(pendingAssignment:third);
                    await database.WithPendingPlayerUnitAssignmentAsync(seed,third,
                        async()=>Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",beforeThird),
                        async()=>Either(await Read(login.Cookie,Target(seed.Player)),beforeThird,afterThird));
                    issued.Add(third.Id);
                    var firstPage=await Read(login.Cookie,Target(seed.Player));
                    Projection(firstPage,seed.Player,"recorded",Expected());
                    var cursor=firstPage.GetProperty("next_before");
                    var bound=(Unit:cursor.GetProperty("unit_number").GetInt32(),Attempt:cursor.GetProperty("attempt").GetInt32());
                    Require(bound==(515,2),"The fixture did not split the replacement chain at its page boundary.");
                    var older=Expected(bound);
                    Projection(await Read(login.Cookie,Target(seed.Player,bound)),seed.Player,"recorded",older);
                    Require(older.Entries.GetArrayLength()==2&&older.Entries[0].GetProperty("lesson_completed").GetBoolean()==false
                        &&older.Entries[1].GetProperty("lesson_completed").GetBoolean(),
                        "The original completion was incorrectly inherited by its replacement.");

                    stage="concurrent replacement and intervening append across pages";
                    var replacement=database.TrackPlayerUnitHistoryReplacement(seed,third);
                    var beforeReplacement=Expected();var afterReplacement=Expected(pendingAssignment:replacement);
                    await database.WithPendingPlayerUnitAssignmentAsync(seed,replacement,
                        async()=>
                        {
                            Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",beforeReplacement);
                            Projection(await Read(login.Cookie,Target(seed.Player,bound)),seed.Player,"recorded",older);
                        },async()=>
                        {
                            Either(await Read(login.Cookie,Target(seed.Player)),beforeReplacement,afterReplacement);
                            Projection(await Read(login.Cookie,Target(seed.Player,bound)),seed.Player,"recorded",older);
                        });
                    issued.Add(replacement.Id);
                    Projection(await Read(login.Cookie,Target(seed.Player,bound)),seed.Player,"recorded",older);
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",Expected());
                    customGrades.Add(await database.CompletePlayerUnitHistoryAsync(seed,replacement,20,20));
                    completed.Add(replacement.Id);grades.Add(replacement.Id,(20,20));
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",Expected());

                    stage="nonfirst malformed evidence and recorded source independence";
                    var beforeMalformed=await database.PlayerUnitTimingStateAsync();
                    Require(Expected().Entries[2].GetProperty("unit_number").GetInt32()==517,
                        "Malformed evidence must be in a selected non-first row.");
                    await database.WithMalformedPlayerUnitTimingAsync(seed,second,
                        async()=>await Read(login.Cookie,Target(seed.Player),503,unavailable));
                    Require(beforeMalformed==await database.PlayerUnitTimingStateAsync(),"Malformed history validation changed recorded evidence.");
                    await Save(school.Track("cadence",2,JsonSerializer.SerializeToElement(new{next_days=7,practice_hours=48}),
                        "Synthetic history future cadence reset"));
                    await Save(school.Track("assessment",2,JsonSerializer.SerializeToElement(new{quiz_hours=96}),
                        "Synthetic history future assessment reset"));
                    var finalPage=Expected();var beforeReads=await database.PlayerUnitTimingStateAsync();
                    await database.WithHeldPlayerUnitTimingSourcesAsync(seed,replacement,
                        async()=>Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",finalPage));
                    Require(beforeReads==await database.PlayerUnitTimingStateAsync(),"Recorded history inspection changed learning or source evidence.");
                    await database.VerifyPlayerUnitHistoryRuntimeDenialAsync();
                    await database.VerifyPopulatedPlayerUnitHistoryRecoveryAsync(seed);
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",finalPage);
                    Projection(await Read(login.Cookie,Target(seed.Player,bound)),seed.Player,"recorded",older);
                    Require(beforeReads==await database.PlayerUnitTimingStateAsync(),"History reader recovery or refresh changed populated evidence.");

                    stage="live geography release and revoked session denial";
                    await database.SetAnnouncementSiteActiveAsync(topology!.SecondLocation,false);
                    await Read(login.Cookie,Target(seed.Player),403,denied);
                    await database.SetAnnouncementSiteActiveAsync(topology!.SecondLocation,true);
                    Projection(await Read(login.Cookie,Target(seed.Player)),seed.Player,"recorded",finalPage);
                    await database.SetPlayerUnitTimingReleaseAsync(seed,false);
                    await Read(login.Cookie,Target(seed.Player),503,unavailable);
                    await database.SetPlayerUnitTimingReleaseAsync(seed,true);
                    await Read(revokedLogin.Cookie,Target(seed.Player));
                    await database.RevokeSchoolHistorySessionAsync(revoked,revokedLogin.Token);
                    await Read(revokedLogin.Cookie,Target(seed.Player),401,"not_authenticated");
                    await Read(expiredLogin.Cookie,Target(seed.Player));
                    await database.ExpireSessionAsync(expired,expiredLogin.Token);
                    await Read(expiredLogin.Cookie,Target(seed.Player),401,"not_authenticated");
                    await database.RevokeOrganizationAsync(admin,"lefteria_fc_academy");
                    await Read(login.Cookie,Target(seed.Player),403,denied);
                    Require(beforeReads==await database.PlayerUnitTimingStateAsync(),"Denied history access wrote stored learning or scheduling evidence.");
                }
                finally
                {
                    await database.CleanupPlayerUnitHistoryGradesAsync(seed,customGrades);
                    await database.CleanupPlayerUnitTimingAsync(seed);
                }
            });
        }
        catch { Console.Error.WriteLine("Player unit history fixture stage: "+stage);throw; } // Fixed labels only.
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
    private const string PlayerUnitHistorySignature="hub.read_admin_player_training_unit_history(text,text,text,integer,integer)";
    internal sealed record PlayerHistoryGrade(PlayerTimingAssignment Assignment,int Score,int Total);

    public PlayerTimingAssignment TrackPlayerUnitHistoryReplacement(PlayerUnitTimingFixture f,PlayerTimingAssignment previous)
    {
        RequirePlayerUnitTiming(f,previous);
        if(!f.Prepared||previous.Attempt is <0 or >=24
            ||f.Assignments.Any(a=>a.Source==previous.Source&&a.Attempt>previous.Attempt))
            throw new InvalidOperationException("Only the bounded owned history chain may receive another replacement.");
        var a=new PlayerTimingAssignment(Guid.NewGuid(),previous.Source,previous.Attempt+1,previous.Released,previous.Id,
            DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),previous.Cadence,previous.Assessment);
        f.Assignments.Add(a);return a;
    }

    public async Task<PlayerHistoryGrade> CompletePlayerUnitHistoryAsync(PlayerUnitTimingFixture f,PlayerTimingAssignment a,int score,int total)
    {
        RequirePlayerUnitTiming(f,a);
        if(score is <0 or >20||total is <3 or >20||score>total)
            throw new InvalidOperationException("Invalid owned history grade boundary.");
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await CompletePlayerTimingRowAsync(con,tx,f,a,false);
        await using var cmd=new NpgsqlCommand("""
            INSERT INTO hub.training_unit_assessments(assignment_id,unit_version_id,score,total,submitted_at,answer_digest)
              VALUES(@assignment,@unit,@score,@total,@assessed,repeat('c',64))
            """,con,tx);
        PlayerTimingParameters(cmd,f,a);cmd.Parameters.AddWithValue("score",score);cmd.Parameters.AddWithValue("total",total);
        if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Owned history result did not match one assessment.");
        await tx.CommitAsync();return new(a,score,total);
    }

    public async Task CleanupPlayerUnitHistoryGradesAsync(PlayerUnitTimingFixture f,IReadOnlyList<PlayerHistoryGrade> grades)
    {
        RequirePlayerUnitTiming(f);
        if(grades.Count==0)return;
        if(!f.Prepared||grades.Select(g=>g.Assignment.Id).Distinct().Count()!=grades.Count)
            throw new InvalidOperationException("Unknown owned history result ledger.");
        foreach(var grade in grades)RequirePlayerUnitTiming(f,grade.Assignment);
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await using(var anchor=new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended('training-learner-unit:'||@learner::text,0))",con,tx))
        {
            anchor.Parameters.AddWithValue("learner",f.Learner);await anchor.ExecuteNonQueryAsync();
        }
        // Only this file's exact tracked boundary scores are removed here.
        // The existing fixture then checks/deletes every owned assignment,
        // source, pin and ordinary concurrency grade using its strict guards.
        await using(var disable=new NpgsqlCommand("ALTER TABLE hub.training_unit_assessments DISABLE TRIGGER training_unit_assessment_immutable",con,tx))
            await disable.ExecuteNonQueryAsync();
        foreach(var grade in grades)
        {
            await using var cmd=new NpgsqlCommand("""
                DELETE FROM hub.training_unit_assessments g WHERE assignment_id=@assignment AND unit_version_id=@unit
                  AND score=@score AND total=@total AND submitted_at=@assessed AND answer_digest=repeat('c',64)
                  AND EXISTS(SELECT 1 FROM hub.training_learner_units a WHERE a.id=g.assignment_id
                    AND a.learner_id=@learner AND a.unit_version_id=@unit AND a.unit_number=@number
                    AND a.attempt=@attempt AND a.released_at=@released
                    AND a.replaces_assignment_id IS NOT DISTINCT FROM @replaces
                    AND a.replacement_recorded_at IS NOT DISTINCT FROM @replacement)
                """,con,tx);
            PlayerTimingParameters(cmd,f,grade.Assignment);cmd.Parameters.AddWithValue("score",grade.Score);cmd.Parameters.AddWithValue("total",grade.Total);
            if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Refusing to delete an unexpected owned history result.");
        }
        await using(var enable=new NpgsqlCommand("ALTER TABLE hub.training_unit_assessments ENABLE TRIGGER training_unit_assessment_immutable",con,tx))
            await enable.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    public async Task VerifyPlayerUnitHistoryRuntimeDenialAsync()
    {
        await using var con=await factory.Services.GetRequiredService<WebAdminConnections>().OpenAsync(CancellationToken.None);
        foreach(var sql in new[]{"SELECT * FROM hub.training_learner_units LIMIT 1","SELECT * FROM hub.training_unit_assessments LIMIT 1",
            "SELECT hub.training_school_assignment_clock(gen_random_uuid(),NULL,NULL,clock_timestamp())"})
        {
            try
            {
                await using var cmd=new NpgsqlCommand(sql,con);await cmd.ExecuteScalarAsync();
                throw new InvalidOperationException("Restricted WebAdmin could read raw learning evidence or execute the private clock.");
            }
            catch(PostgresException e) when(e.SqlState=="42501") { }
        }
    }

    public async Task VerifyPopulatedPlayerUnitHistoryRecoveryAsync(PlayerUnitTimingFixture f)
    {
        RequirePlayerUnitTiming(f);
        if(!f.Prepared||f.Assignments.Count!=28)throw new InvalidOperationException("History recovery requires the complete owned native record set.");
        string webRole;
        await using(var restricted=await factory.Services.GetRequiredService<WebAdminConnections>().OpenAsync(CancellationToken.None))
        await using(var who=new NpgsqlCommand("SELECT current_user",restricted))webRole=(string)(await who.ExecuteScalarAsync())!;
        if(webRole==fixture.AdminUsername||webRole==fixture.AppUsername)
            throw new InvalidOperationException("History recovery requires the independently restricted WebAdmin role.");
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        async Task<object?> Scalar(string sql)
        {
            await using var cmd=new NpgsqlCommand(sql,con,tx);
            cmd.Parameters.AddWithValue("signature",PlayerUnitHistorySignature);cmd.Parameters.AddWithValue("web",webRole);
            cmd.Parameters.AddWithValue("mobile",fixture.AppUsername);return await cmd.ExecuteScalarAsync();
        }
        const string body="SELECT pg_get_functiondef(@signature::regprocedure)";
        const string acl="SELECT coalesce(proacl::text,'') FROM pg_proc WHERE oid=@signature::regprocedure";
        const string authority="SELECT pg_get_functiondef('hub.read_admin_player_training_progress(text,text,text)'::regprocedure)";
        const string clock="SELECT pg_get_functiondef('hub.training_school_assignment_clock(uuid,timestamptz,timestamptz,timestamptz)'::regprocedure)";
        const string timing="SELECT pg_get_functiondef('hub.read_admin_player_training_unit_timing(text,text,text)'::regprocedure)";
        var original=await Scalar(body);var originalAcl=await Scalar(acl);
        var originalAuthority=await Scalar(authority);var originalClock=await Scalar(clock);var originalTiming=await Scalar(timing);
        var before=await Scalar(PlayerUnitTimingStateSql);
        async Task Migrate(bool down)
        {
            var migration=new TrainingHubPlayerUnitHistory();
            foreach(var operation in down?migration.DownOperations:migration.UpOperations)
            {
                if(operation is not SqlOperation {SuppressTransaction:false} sql)
                    throw new InvalidOperationException("History recovery must use the actual transactional migration.");
                await using var cmd=new NpgsqlCommand(sql.Sql,con,tx);await cmd.ExecuteNonQueryAsync();
            }
        }
        try
        {
            await Migrate(true);
            if(await Scalar("SELECT to_regprocedure(@signature) IS NULL") is not true||!Equals(before,await Scalar(PlayerUnitTimingStateSql)))
                throw new InvalidOperationException("Removing history reader changed populated learning evidence.");
            await Migrate(false);
            if(!Equals(original,await Scalar(body))||await Scalar("""
                SELECT NOT has_function_privilege(@web,@signature,'EXECUTE')
                  AND NOT has_function_privilege(@mobile,@signature,'EXECUTE')
                  AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                    coalesce(p.proacl,acldefault('f',p.proowner))) a
                    WHERE p.oid=@signature::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE')
                """) is not true)throw new InvalidOperationException("History reapplication changed its body or granted unintended access.");
            await using(var grant=new NpgsqlCommand("GRANT EXECUTE ON FUNCTION "+PlayerUnitHistorySignature+" TO "+
                new NpgsqlCommandBuilder().QuoteIdentifier(webRole),con,tx))await grant.ExecuteNonQueryAsync();
            if(!Equals(originalAcl,await Scalar(acl))||!Equals(before,await Scalar(PlayerUnitTimingStateSql))
                ||!Equals(originalAuthority,await Scalar(authority))||!Equals(originalClock,await Scalar(clock))||!Equals(originalTiming,await Scalar(timing))
                ||await Scalar("""
                    SELECT has_function_privilege(@web,@signature,'EXECUTE')
                      AND NOT has_function_privilege(@mobile,@signature,'EXECUTE')
                      AND NOT has_table_privilege(@web,'hub.training_learner_units','SELECT,INSERT,UPDATE,DELETE')
                      AND NOT has_table_privilege(@web,'hub.training_unit_assessments','SELECT,INSERT,UPDATE,DELETE')
                      AND NOT has_function_privilege(@web,'hub.training_school_assignment_clock(uuid,timestamptz,timestamptz,timestamptz)','EXECUTE')
                      AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                        coalesce(p.proacl,acldefault('f',p.proowner))) a
                        WHERE p.oid=@signature::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE')
                    """) is not true)throw new InvalidOperationException("History recovery failed to restore exact ACL, existing readers and data.");
        }
        finally { await tx.RollbackAsync(); }
    }
}
