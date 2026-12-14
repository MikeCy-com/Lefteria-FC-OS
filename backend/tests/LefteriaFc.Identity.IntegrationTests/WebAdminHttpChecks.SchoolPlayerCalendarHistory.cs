using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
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
    private async Task SchoolPlayerCalendarHistoryBoundaryAsync()
    {
        const string path="/api/admin/hub/players/";
        const string invalid="training_school_player_history_invalid";
        const string denied="training_school_player_history_denied";
        const string unavailable="training_school_player_history_unavailable";
        using var client=Client();
        var admin=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc_academy"]);
        var manager=await database.SeedAsync(role:"manager",organizations:["lefteria_fc_academy"]);
        var other=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc"]);
        var coach=await database.SeedAsync(role:"coach",organizations:["lefteria_fc_academy"]);
        var editor=await database.SeedAsync(role:"editor",organizations:["lefteria_fc_academy"]);
        var revoked=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc_academy"]);
        var expired=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc_academy"]);
        var login=await LoginAsync(client,admin);
        var deniedCookies=new[]{(await LoginAsync(client,manager)).Cookie,(await LoginAsync(client,other)).Cookie,
            (await LoginAsync(client,coach)).Cookie,(await LoginAsync(client,editor)).Cookie};
        var revokedLogin=await LoginAsync(client,revoked);var expiredLogin=await LoginAsync(client,expired);
        var audience=await database.SeedAudienceAsync();
        var seed=new WebAdminDatabaseFixture.SchoolPlayerHistoryFixture(audience,admin);
        WebAdminDatabaseFixture.AnnouncementTerritoryFixture? topology=null;
        var config=factory.Services.GetRequiredService<IConfiguration>();
        string[] flags=["TrainingHub:Player360ProgressEnabled","TrainingHub:EducationalAchievementsEnabled",
            "TrainingHub:DeliveryEnabled","TrainingHub:EnrollmentEnabled"];
        var previousFlags=flags.Select(key=>config[key]).ToArray();
        var cyprus=TimeZoneInfo.FindSystemTimeZoneById("Asia/Nicosia");
        var future=DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()/60*60).AddDays(3);
        var stage="pristine authorization";
        string Target(string player,int? before=null)=>path+Uri.EscapeDataString(player)+"/school-calendar-history"+
            (before is {} cursor?"?before_revision="+cursor.ToString(CultureInfo.InvariantCulture):"");
        async Task<JsonElement> Read(string? cookie,string target,int status=200,string? code=null)
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,target);
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var response=await client.SendAsync(request,deadline.Token);
            var value=await ExpectJsonAsync(response,status,code);
            Require(response.Headers.CacheControl?.NoStore==true,"Player history must never enter a browser or shared cache.");
            if(status==200)Require(response.Headers.CacheControl?.Private==true,"Successful player history must be explicitly private.");
            else Require(!value.TryGetProperty("entries",out _)&&!value.TryGetProperty("initial_values",out _)
                &&!value.TryGetProperty("player_id",out _),"A failed player-history read exposed a partial private projection.");
            return value;
        }
        static bool Keys(JsonElement value,params string[] keys)=>value.ValueKind==JsonValueKind.Object
            &&value.EnumerateObject().Count()==keys.Length&&value.EnumerateObject().Select(p=>p.Name).ToHashSet().SetEquals(keys);
        static bool Values(JsonElement value,string mode,DateTimeOffset? date)=>Keys(value,"mode","not_before")
            &&value.GetProperty("mode").GetString()==mode&&(date is {} instant
                ?value.GetProperty("not_before").GetDateTimeOffset().Offset==TimeSpan.Zero
                    &&value.GetProperty("not_before").GetDateTimeOffset()==instant
                :value.GetProperty("not_before").ValueKind==JsonValueKind.Null);
        void Projection(JsonElement value,string player,int head,int? before=null)
        {
            Require(Keys(value,"organization_id","can_view_reasons","player_id","latest_revision","initial_values","next_before_revision","entries")
                &&value.GetProperty("organization_id").GetString()=="lefteria_fc_academy"
                &&value.GetProperty("can_view_reasons").ValueKind==JsonValueKind.True
                &&value.GetProperty("player_id").GetString()==player&&value.GetProperty("latest_revision").GetInt32()==head
                &&Values(value.GetProperty("initial_values"),"normal",null),"History changed its exact player, authority or default projection.");
            var upper=Math.Min(head,before is {} cursor?cursor-1:head);
            var expected=seed.Decisions.Where(d=>d.Player==player&&d.Revision<=upper).OrderByDescending(d=>d.Revision).Take(25).ToArray();
            var rows=value.GetProperty("entries").EnumerateArray().ToArray();
            Require(rows.Length==Math.Min(25,upper)&&rows.Length==expected.Length,"Player history changed bounded page size.");
            for(var n=0;n<rows.Length;n++)
            {
                var row=rows[n];var decision=expected[n];
                Require(Keys(row,"revision","recorded_at","reason","before","after")
                    &&row.GetProperty("revision").GetInt32()==decision.Revision
                    &&row.GetProperty("recorded_at").GetDateTimeOffset().Offset==TimeSpan.Zero
                    &&decision.RecordedAt is {} recorded&&row.GetProperty("recorded_at").GetDateTimeOffset()==recorded
                    &&row.GetProperty("reason").GetString()==decision.Reason
                    &&Values(row.GetProperty("after"),decision.Mode,decision.NotBefore),
                    "Player history lost the exact recorded decision or disclosed additional fields.");
                var previous=seed.Decisions.SingleOrDefault(d=>d.Player==player&&d.Revision==decision.Revision-1);
                Require(decision.Revision==1?Values(row.GetProperty("before"),"normal",null)
                    :previous is not null&&Values(row.GetProperty("before"),previous.Mode,previous.NotBefore),
                    "Player history did not use the true revision predecessor.");
            }
            var next=rows.Length>0&&expected[^1].Revision>1?(int?)expected[^1].Revision:null;
            Require(next is {} bound?value.GetProperty("next_before_revision").GetInt32()==bound
                :value.GetProperty("next_before_revision").ValueKind==JsonValueKind.Null,"Player history changed the exclusive page cursor.");
        }
        async Task Save(WebAdminDatabaseFixture.SchoolPlayerHistoryDecision decision)
        {
            decision.HasAudit=true;
            var local=decision.NotBefore is {} instant?TimeZoneInfo.ConvertTime(instant,cyprus).ToString("yyyy-MM-dd'T'HH:mm",CultureInfo.InvariantCulture):null;
            using var request=Mutation(path+Uri.EscapeDataString(decision.Player)+"/school-calendar",JsonContent.Create(new{
                expected_revision=decision.Revision-1,mode=decision.Mode,not_before_local=local,
                reason=decision.Reason,request_id=decision.RequestId,confirmed=true}));
            request.Headers.Add("Cookie",login.Cookie);
            using var response=await client.SendAsync(request);
            var result=await ExpectJsonAsync(response,200);var rule=result.GetProperty("rule");
            Require(rule.GetProperty("player_id").GetString()==decision.Player&&rule.GetProperty("revision").GetInt32()==decision.Revision
                &&rule.GetProperty("mode").GetString()==decision.Mode&&rule.GetProperty("reason").GetString()==decision.Reason,
                "The actual player save did not return its recorded decision.");
            decision.RecordedAt=rule.GetProperty("changed_at").GetDateTimeOffset().ToUniversalTime();
        }
        try
        {
            topology=await database.SeedAnnouncementTerritoriesAsync(audience,manager);
            await database.RequirePristineSchoolPlayerHistoryAsync(seed);
            foreach(var key in flags)config[key]="false";
            var nativeBefore=await database.PlayerUnitTimingStateAsync();
            var pristine=await database.SchoolPlayerHistoryStateAsync();
            await database.VerifySchoolPlayerCalendarRuntimeAsync();
            await Read(null,Target(audience.Player(4)),401,"not_authenticated");
            Projection(await Read(login.Cookie,Target(audience.Player(4))),audience.Player(4),0);
            Projection(await Read(login.Cookie,Target(audience.Player(6))),audience.Player(6),0);
            Projection(await Read(login.Cookie,Target(audience.Player(7))),audience.Player(7),0);
            await Read(login.Cookie,path+Uri.EscapeDataString(audience.Player(4))+"/training-progress",503,"training_progress_disabled");
            foreach(var cookie in deniedCookies)await Read(cookie,Target(audience.Player(4)),403,denied);
            foreach(var target in new[]{Target(" "+audience.Player(4)),Target(audience.Player(4)+" "),Target("bad\nvalue"),Target(new string('x',129)),
                Target(audience.Player(4))+"?player_id="+audience.Player(4),Target(audience.Player(4))+"?scope=all",
                Target(audience.Player(4))+"?organization_id=lefteria_fc",Target(audience.Player(4))+"?limit=1",
                Target(audience.Player(4),2)+"&before_revision=2"})
                await Read(login.Cookie,target,422,invalid);
            foreach(var cursor in new[]{"","0","-1","01","%2B1","1.0","1e1","2147483647","99999999999"})
                await Read(login.Cookie,Target(audience.Player(4))+"?before_revision="+cursor,422,invalid);
            foreach(var player in new[]{audience.Player(1),audience.Player(5),"missing-"+Guid.NewGuid().ToString("N")})
                await Read(login.Cookie,Target(player),403,denied);
            foreach(var streamed in new[]{false,true})
            {
                using var request=new HttpRequestMessage(HttpMethod.Get,Target(audience.Player(4))){
                    Content=streamed?new UnknownLengthJsonContent(Encoding.UTF8.GetBytes("{}")):new StringContent("{}",Encoding.UTF8,"application/json")};
                request.Headers.Add("Cookie",login.Cookie);
                if(streamed)request.Headers.TransferEncodingChunked=true;
                using var response=await client.SendAsync(request);
                await ExpectJsonAsync(response,422,invalid);
            }
            using(var request=Mutation(Target(audience.Player(4)),JsonContent.Create(new{})))
            {
                request.Headers.Add("Cookie",login.Cookie);
                using var response=await client.SendAsync(request);await ExpectStatusAsync(response,405);
            }
            Require(pristine==await database.SchoolPlayerHistoryStateAsync(),"Empty or rejected history reads wrote settings or learning evidence.");
            Require(nativeBefore==await database.PlayerUnitTimingStateAsync(),"Independent calendar-history reads enrolled a player or altered learning evidence.");

            stage="actual saves and pagination";
            WebAdminDatabaseFixture.SchoolPlayerHistoryDecision? last=null;
            for(var revision=1;revision<=27;revision++)
            {
                last=seed.Track(audience.Player(4),revision,revision%2==1?"paused":"not_before",revision%2==1?null:future,
                    "Synthetic player history decision "+revision);
                await Save(last);
            }
            if(last is null)throw new InvalidOperationException("Missing player history fixture.");
            await Save(last); // Exact request replay creates no second event.
            var first=await Read(login.Cookie,Target(audience.Player(4)));Projection(first,audience.Player(4),27);
            var reset=seed.Track(audience.Player(4),28,"normal",null,"Synthetic player history recorded reset");await Save(reset);
            var older=await Read(login.Cookie,Target(audience.Player(4),3));Projection(older,audience.Player(4),28,3);
            Require(JsonElement.DeepEquals(first.GetProperty("entries")[24].GetProperty("before"),older.GetProperty("entries")[0].GetProperty("after")),
                "An intervening save changed the older page's actual predecessor.");
            var current=await Read(login.Cookie,Target(audience.Player(4)));Projection(current,audience.Player(4),28);
            Projection(await Read(login.Cookie,Target(audience.Player(4),1)),audience.Player(4),28,1);
            Require(JsonElement.DeepEquals(current,await Read(login.Cookie,Target(audience.Player(4),2147483646))),"Valid maximum cursor changed the newest player page.");

            stage="concurrent first save and update";
            for(var revision=1;revision<=2;revision++)
            {
                var decision=seed.Track(audience.Player(6),revision,revision==1?"paused":"not_before",revision==1?null:future,
                    "Synthetic concurrent player history decision "+revision);
                await database.WithPendingSchoolPlayerHistorySaveAsync(seed,decision,login.Token,async()=>
                {
                    // This restricted HTTP read must finish while the owner
                    // still holds its uncommitted first row/update and key.
                    Projection(await Read(login.Cookie,Target(audience.Player(6))),audience.Player(6),revision-1);
                },async()=>
                {
                    var racing=await Read(login.Cookie,Target(audience.Player(6)));
                    var head=racing.GetProperty("latest_revision").GetInt32();
                    Require(head==revision-1||head==revision,"Concurrent history returned an impossible head.");
                    Projection(racing,audience.Player(6),head);
                });
                Projection(await Read(login.Cookie,Target(audience.Player(6))),audience.Player(6),revision);
            }
            stage="historical values and canonical player continuity";
            var past=DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).AddDays(-10);
            var historical=seed.Track(audience.Player(6),3,"not_before",past,"Synthetic expired player calendar decision");
            await database.SeedSchoolPlayerHistoryDecisionAsync(seed,historical,past.AddDays(-2));
            var historicalReset=seed.Track(audience.Player(6),4,"normal",null,"Synthetic equal-time player reset decision");
            await database.SeedSchoolPlayerHistoryDecisionAsync(seed,historicalReset,past.AddDays(-2));
            var second=await Read(login.Cookie,Target(audience.Player(6)));Projection(second,audience.Player(6),4);
            Require(second.GetProperty("entries")[0].GetProperty("recorded_at").GetDateTimeOffset()
                ==second.GetProperty("entries")[1].GetProperty("recorded_at").GetDateTimeOffset()
                &&second.GetProperty("entries")[1].GetProperty("recorded_at").GetDateTimeOffset()
                <second.GetProperty("entries")[2].GetProperty("recorded_at").GetDateTimeOffset(),
                "Fixture did not exercise equal and backward recorded timestamps.");
            await database.RenameAndRelocateSchoolPlayerAsync(audience);
            await database.SetAnnouncementSiteActiveAsync(topology.SecondLocation,false);
            try
            {
                Require(JsonElement.DeepEquals(current,await Read(login.Cookie,Target(audience.Player(4))))
                    &&JsonElement.DeepEquals(second,await Read(login.Cookie,Target(audience.Player(6)))),
                    "Canonical player rename, position, membership or inactive geography hid decision history.");
                foreach(var key in flags)config[key]="true";
                await database.WithSchoolPlayerDeliveryReleaseAsync(admin,async()=>
                {
                    await Read(login.Cookie,path+Uri.EscapeDataString(audience.Player(4))+"/training-progress",403,"training_progress_denied");
                    Require(JsonElement.DeepEquals(current,await Read(login.Cookie,Target(audience.Player(4)))),
                        "A progress-only authority denial hid the independently authorized personal history.");
                });
            }
            finally
            {
                await database.SetAnnouncementSiteActiveAsync(topology.SecondLocation,true);
                foreach(var key in flags)config[key]="false";
            }
            foreach(var state in new[]{"inactive","archived","transferred"})
                await database.WithSchoolPlayerStatusAsync(audience,state,async()=>
                    await Read(login.Cookie,Target(audience.Player(4)),403,denied));
            Require(nativeBefore==await database.PlayerUnitTimingStateAsync(),"History or its authority checks changed enrollment, source or learning state.");

            stage="read-only integrity and populated recovery";
            await database.SeedSchoolPlayerHistoryGapAsync(seed,past);
            await Read(login.Cookie,Target(audience.Player(7),27),503,unavailable);
            var beforeReads=await database.SchoolPlayerHistoryStateAsync();
            await database.WithSchoolPlayerHistoryMismatchedHeadAsync(seed,async()=>
                await Read(login.Cookie,Target(audience.Player(4)),503,unavailable));
            Require(beforeReads==await database.SchoolPlayerHistoryStateAsync(),"History failure handling changed rules, events, pins, grades or notices.");
            await database.VerifyPopulatedSchoolPlayerHistoryRecoveryAsync(seed);
            Require(beforeReads==await database.SchoolPlayerHistoryStateAsync()
                &&JsonElement.DeepEquals(current,await Read(login.Cookie,Target(audience.Player(4))))
                &&JsonElement.DeepEquals(second,await Read(login.Cookie,Target(audience.Player(6)))),
                "Populated history recovery lost data or the actual restricted HTTP projection.");
            await Read(login.Cookie,Target(audience.Player(7),27),503,unavailable);
            stage="authority revocation after success";
            await Read(revokedLogin.Cookie,Target(audience.Player(4)));
            await database.RevokeSchoolHistorySessionAsync(revoked,revokedLogin.Token);
            await Read(revokedLogin.Cookie,Target(audience.Player(4),3),401,"not_authenticated");
            await Read(expiredLogin.Cookie,Target(audience.Player(6)));
            await database.ExpireSessionAsync(expired,expiredLogin.Token);
            await Read(expiredLogin.Cookie,Target(audience.Player(6)),401,"not_authenticated");
            await database.RevokeOrganizationAsync(admin,"lefteria_fc_academy");
            await Read(login.Cookie,Target(audience.Player(4),3),403,denied);
            Require(beforeReads==await database.SchoolPlayerHistoryStateAsync(),"Revoked history access changed stored decisions or learning evidence.");
        }
        catch
        {
            // Only a fixed stage label: never exception bodies, tokens, SQL
            // parameters, saved reasons or private payloads in suite output.
            Console.Error.WriteLine("Player history fixture stage: "+stage);throw;
        }
        finally
        {
            for(var i=0;i<flags.Length;i++)config[flags[i]]=previousFlags[i];
            await database.CleanupSchoolPlayerHistoryAsync(seed);
            if(topology is not null)await database.CleanupAnnouncementTerritoriesAsync(manager,topology);
            await database.CleanupAudienceAsync(audience);
        }
    }
}

internal sealed partial class WebAdminDatabaseFixture
{
    private const string SchoolPlayerHistorySignature="hub.admin_training_school_player_calendar_history(text,text,integer)";
    private const string SchoolPlayerHistoryStateSql="SELECT md5(jsonb_build_array(("+SchoolGroupHistoryStateSql+"""
        ),(SELECT jsonb_agg(to_jsonb(r) ORDER BY player_id) FROM hub.training_school_player_calendar r),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY player_id,revision) FROM hub.training_school_player_calendar_events e),
          (SELECT jsonb_agg(to_jsonb(a) ORDER BY id) FROM audit.security_events a
            WHERE action='admin.training.school_player_calendar.save'))::text)
        """;
    internal sealed record SchoolPlayerHistoryDecision(string Player,int Revision,string Mode,DateTimeOffset? NotBefore,string Reason,Guid RequestId)
    {
        public DateTimeOffset? RecordedAt {get;set;}
        public bool HasAudit {get;set;}
    }
    internal sealed class SchoolPlayerHistoryFixture(AudienceFixture audience,Account actor)
    {
        public AudienceFixture Audience {get;}=audience;
        public Account Actor {get;}=actor;
        public List<SchoolPlayerHistoryDecision> Decisions {get;}=[];
        public SchoolPlayerHistoryDecision Track(string player,int revision,string mode,DateTimeOffset? date,string reason)
        {
            if(player!=Audience.Player(4)&&player!=Audience.Player(6)||revision!=Decisions.Count(d=>d.Player==player)+1
                ||mode is not ("normal" or "paused" or "not_before")||(mode=="not_before")!=(date is not null)
                ||date is {} instant&&instant.Offset!=TimeSpan.Zero)
                throw new InvalidOperationException("Only the next exact owned player decision may be tracked.");
            var decision=new SchoolPlayerHistoryDecision(player,revision,mode,date,reason,Guid.NewGuid());
            Decisions.Add(decision);return decision;
        }
        public SchoolPlayerHistoryDecision[] TrackMissingPredecessor(DateTimeOffset recorded)
        {
            var player=Audience.Player(7);
            if(recorded.Offset!=TimeSpan.Zero||Decisions.Any(d=>d.Player==player))
                throw new InvalidOperationException("The incomplete chain requires the pristine owned player and a UTC instant.");
            var rows=Enumerable.Range(2,25).Select(revision=>new SchoolPlayerHistoryDecision(player,revision,"normal",null,
                "Synthetic missing predecessor decision "+revision,Guid.NewGuid()){RecordedAt=recorded}).ToArray();
            Decisions.AddRange(rows);return rows;
        }
    }
    public async Task RequirePristineSchoolPlayerHistoryAsync(SchoolPlayerHistoryFixture seed)
    {
        RequireSchoolPlayerFixture(seed.Audience,seed.Actor);
        await using var con=await OwnerAsync();
        await using var cmd=new NpgsqlCommand("""
            SELECT NOT EXISTS(SELECT 1 FROM hub.training_school_player_calendar WHERE organization_id='lefteria_fc_academy' AND player_id=ANY(@players))
              AND NOT EXISTS(SELECT 1 FROM hub.training_school_player_calendar_events WHERE organization_id='lefteria_fc_academy' AND player_id=ANY(@players))
              AND NOT EXISTS(SELECT 1 FROM audit.security_events WHERE actor_realm='admin' AND actor_identity_id=@actor
                AND action='admin.training.school_player_calendar.save')
            """,con);
        cmd.Parameters.AddWithValue("players",new[]{seed.Audience.Player(4),seed.Audience.Player(6),seed.Audience.Player(7)});
        cmd.Parameters.AddWithValue("actor",seed.Actor.Id);
        if(await cmd.ExecuteScalarAsync() is not true)throw new InvalidOperationException("Refusing to overwrite pre-existing player decision history.");
    }
    public async Task<string> SchoolPlayerHistoryStateAsync()
    {
        await using var con=await OwnerAsync();await using var cmd=new NpgsqlCommand(SchoolPlayerHistoryStateSql,con);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }
    private void RequirePlayerHistoryDecision(SchoolPlayerHistoryFixture seed,SchoolPlayerHistoryDecision decision)
    {
        RequireSchoolPlayerFixture(seed.Audience,seed.Actor);
        if(!seed.Decisions.Contains(decision)||decision.Player!=seed.Audience.Player(4)&&decision.Player!=seed.Audience.Player(6))
            throw new InvalidOperationException("Refusing an untracked player decision.");
    }
    private static void PlayerHistoryParameters(NpgsqlCommand cmd,SchoolPlayerHistoryFixture seed,SchoolPlayerHistoryDecision decision)
    {
        cmd.Parameters.AddWithValue("player",decision.Player);cmd.Parameters.AddWithValue("revision",decision.Revision);
        cmd.Parameters.AddWithValue("mode",decision.Mode);cmd.Parameters.AddWithValue("reason",decision.Reason);
        cmd.Parameters.AddWithValue("request",decision.RequestId);cmd.Parameters.AddWithValue("actor",seed.Actor.Id);
        cmd.Parameters.Add("date",NpgsqlDbType.TimestampTz).Value=decision.NotBefore is {} instant?instant:DBNull.Value;
    }
    public async Task WithPendingSchoolPlayerHistorySaveAsync(SchoolPlayerHistoryFixture seed,SchoolPlayerHistoryDecision decision,
        string token,Func<Task> whilePending,Func<Task> racingCommit)
    {
        RequirePlayerHistoryDecision(seed,decision);
        decision.HasAudit=true;
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await using(var cmd=new NpgsqlCommand("""
            SELECT hub.admin_training_school_player_calendar(@digest,'save',@player,@revision-1,@mode,@date,@reason,@request)::text
            """,con,tx))
        {
            PlayerHistoryParameters(cmd,seed,decision);
            cmd.Parameters.AddWithValue("digest",Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token))).ToLowerInvariant());
            using var saved=JsonDocument.Parse((string)(await cmd.ExecuteScalarAsync())!);
            decision.RecordedAt=saved.RootElement.GetProperty("rule").GetProperty("changed_at").GetDateTimeOffset().ToUniversalTime();
        }
        await whilePending(); // Read completes before the saving connection commits.
        var pending=racingCommit();
        try { await tx.CommitAsync(); }
        finally { await pending; }
    }
    public async Task SeedSchoolPlayerHistoryDecisionAsync(SchoolPlayerHistoryFixture seed,SchoolPlayerHistoryDecision decision,DateTimeOffset recorded)
    {
        RequirePlayerHistoryDecision(seed,decision);
        if(decision.Revision is not (3 or 4)||decision.Player!=seed.Audience.Player(6)||recorded.Offset!=TimeSpan.Zero)
            throw new InvalidOperationException("Historical player seed must match its exact owned revisions.");
        var previous=seed.Decisions.Single(d=>d.Player==decision.Player&&d.Revision==decision.Revision-1);
        if(previous.RecordedAt is null)throw new InvalidOperationException("Historical seed requires the previous recorded decision.");
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await using var cmd=new NpgsqlCommand("""
            UPDATE hub.training_school_player_calendar SET revision=@revision,mode=@mode,not_before=@date,reason=@reason,
              changed_by=@actor,changed_at=@recorded WHERE organization_id='lefteria_fc_academy' AND player_id=@player
                AND revision=@revision-1 AND changed_by=@actor AND mode=@previous_mode
                AND not_before IS NOT DISTINCT FROM @previous_date AND reason=@previous_reason AND changed_at=@previous_recorded
                AND EXISTS(SELECT 1 FROM hub.training_school_player_calendar_events e
                  WHERE e.organization_id='lefteria_fc_academy' AND e.player_id=@player AND e.revision=@revision-1
                    AND e.request_id=@previous_request AND e.actor_id=@actor AND e.mode=@previous_mode
                    AND e.not_before IS NOT DISTINCT FROM @previous_date AND e.reason=@previous_reason AND e.recorded_at=@previous_recorded);
            INSERT INTO hub.training_school_player_calendar_events(request_id,player_id,revision,mode,not_before,reason,actor_id,recorded_at)
              SELECT @request,@player,@revision,@mode,@date,@reason,@actor,@recorded
              WHERE EXISTS(SELECT 1 FROM hub.training_school_player_calendar WHERE organization_id='lefteria_fc_academy' AND player_id=@player AND revision=@revision
                AND changed_by=@actor AND mode=@mode AND not_before IS NOT DISTINCT FROM @date AND reason=@reason AND changed_at=@recorded)
            """,con,tx);
        PlayerHistoryParameters(cmd,seed,decision);cmd.Parameters.AddWithValue("recorded",recorded);
        cmd.Parameters.AddWithValue("previous_mode",previous.Mode);cmd.Parameters.AddWithValue("previous_reason",previous.Reason);
        cmd.Parameters.AddWithValue("previous_recorded",previous.RecordedAt.Value);cmd.Parameters.AddWithValue("previous_request",previous.RequestId);
        cmd.Parameters.Add("previous_date",NpgsqlDbType.TimestampTz).Value=previous.NotBefore is {} priorDate?priorDate:DBNull.Value;
        if(await cmd.ExecuteNonQueryAsync()!=2)throw new InvalidOperationException("Historical player seed did not match exactly its owned current rule.");
        await tx.CommitAsync();decision.RecordedAt=recorded;
    }
    public async Task SeedSchoolPlayerHistoryGapAsync(SchoolPlayerHistoryFixture seed,DateTimeOffset recorded)
    {
        RequireSchoolPlayerFixture(seed.Audience,seed.Actor);
        var rows=seed.TrackMissingPredecessor(recorded);var head=rows[^1];
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await using(var guard=new NpgsqlCommand("""
            SELECT p.id FROM club.players p WHERE p.organization_id='lefteria_fc_academy' AND p.id=@player
              AND p.team_type='Academy' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
              AND NOT EXISTS(SELECT 1 FROM hub.training_school_player_calendar r
                WHERE r.organization_id=p.organization_id AND r.player_id=p.id)
              AND NOT EXISTS(SELECT 1 FROM hub.training_school_player_calendar_events e
                WHERE e.organization_id=p.organization_id AND e.player_id=p.id) FOR UPDATE OF p
            """,con,tx))
        {
            guard.Parameters.AddWithValue("player",head.Player);
            if(await guard.ExecuteScalarAsync() is not string player||player!=head.Player)
                throw new InvalidOperationException("Refusing an incomplete history on a non-pristine owned player.");
        }
        await using(var cmd=new NpgsqlCommand("""
            INSERT INTO hub.training_school_player_calendar(organization_id,player_id,revision,mode,not_before,reason,changed_by,changed_at)
              VALUES('lefteria_fc_academy',@player,@revision,@mode,@date,@reason,@actor,@recorded)
            """,con,tx))
        {
            PlayerHistoryParameters(cmd,seed,head);cmd.Parameters.AddWithValue("recorded",recorded);
            if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("The owned incomplete history head was not inserted.");
        }
        // A wholly synthetic, FK-valid stream: its full 25-row page is ordered
        // and contiguous, but the last row's predecessor is deliberately absent.
        // No immutable event, trigger or foreign key is changed for this case.
        foreach(var decision in rows)
        {
            await using var cmd=new NpgsqlCommand("""
                INSERT INTO hub.training_school_player_calendar_events(request_id,organization_id,player_id,revision,mode,not_before,reason,actor_id,recorded_at)
                  VALUES(@request,'lefteria_fc_academy',@player,@revision,@mode,@date,@reason,@actor,@recorded)
                """,con,tx);
            PlayerHistoryParameters(cmd,seed,decision);cmd.Parameters.AddWithValue("recorded",recorded);
            if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("The owned incomplete history event was not inserted.");
        }
        await tx.CommitAsync();
    }
    public async Task WithSchoolPlayerHistoryMismatchedHeadAsync(SchoolPlayerHistoryFixture seed,Func<Task> callback)
    {
        var decision=seed.Decisions.Last(d=>d.Player==seed.Audience.Player(4));RequirePlayerHistoryDecision(seed,decision);
        if(decision.Revision!=28||decision.Mode!="normal"||decision.RecordedAt is null)
            throw new InvalidOperationException("Unexpected synthetic player history reset.");
        await using var con=await OwnerAsync();
        async Task Change(string from,string to)
        {
            await using var cmd=new NpgsqlCommand("""
                UPDATE hub.training_school_player_calendar r SET mode=@to WHERE organization_id='lefteria_fc_academy' AND player_id=@player AND revision=@revision
                  AND mode=@from AND not_before IS NULL AND changed_by=@actor AND reason=@reason AND changed_at=@recorded
                  AND EXISTS(SELECT 1 FROM hub.training_school_player_calendar_events e WHERE e.organization_id=r.organization_id AND e.player_id=r.player_id
                    AND e.revision=r.revision AND e.request_id=@request AND e.actor_id=@actor AND e.mode='normal'
                    AND e.not_before IS NULL AND e.reason=@reason AND e.recorded_at=@recorded)
                """,con);
            PlayerHistoryParameters(cmd,seed,decision);cmd.Parameters.AddWithValue("from",from);cmd.Parameters.AddWithValue("to",to);
            cmd.Parameters.AddWithValue("recorded",decision.RecordedAt.Value);
            if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Refusing to change an unexpected player history head.");
        }
        await Change("normal","paused");
        try { await callback(); }
        finally { await Change("paused","normal"); }
    }
    public async Task VerifyPopulatedSchoolPlayerHistoryRecoveryAsync(SchoolPlayerHistoryFixture seed)
    {
        RequireSchoolPlayerFixture(seed.Audience,seed.Actor);
        if(seed.Decisions.Count!=57)throw new InvalidOperationException("Player reader recovery requires the exact populated owned histories and incomplete chain.");
        string webRole;
        await using(var restricted=await factory.Services.GetRequiredService<WebAdminConnections>().OpenAsync(CancellationToken.None))
        await using(var who=new NpgsqlCommand("SELECT current_user",restricted))webRole=(string)(await who.ExecuteScalarAsync())!;
        if(webRole==fixture.AdminUsername||webRole==fixture.AppUsername)
            throw new InvalidOperationException("Player history recovery requires the independently restricted WebAdmin role.");
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        async Task<object?> Scalar(string sql)
        {
            await using var cmd=new NpgsqlCommand(sql,con,tx);
            cmd.Parameters.AddWithValue("signature",SchoolPlayerHistorySignature);cmd.Parameters.AddWithValue("web",webRole);
            cmd.Parameters.AddWithValue("mobile",fixture.AppUsername);return await cmd.ExecuteScalarAsync();
        }
        const string body="SELECT pg_get_functiondef(@signature::regprocedure)";
        const string acl="SELECT coalesce(proacl::text,'') FROM pg_proc WHERE oid=@signature::regprocedure";
        const string dependencies="""
            SELECT jsonb_agg(jsonb_build_array(signature,pg_get_functiondef(signature::regprocedure),coalesce(p.proacl::text,'')) ORDER BY signature)::text
              FROM unnest(ARRAY['hub.admin_training_school_player_calendar(text,text,text,integer,text,timestamptz,text,uuid)',
                'hub.training_school_player_release_permitted(uuid,boolean)','hub.enforce_training_school_calendar()',
                'hub.process_due_training_academy_auto_release(integer)','club.authorize_academy_private_profile(text,text,boolean)',
                'club.authorize_admin_football(text,text)']) AS signatures(signature)
              JOIN pg_proc p ON p.oid=signature::regprocedure
            """;
        var original=await Scalar(body);var originalAcl=await Scalar(acl);var before=await Scalar(SchoolPlayerHistoryStateSql);
        var originalDependencies=await Scalar(dependencies);
        async Task Migrate(bool down)
        {
            var migration=new TrainingSchoolPlayerCalendarHistory();
            foreach(var operation in down?migration.DownOperations:migration.UpOperations)
            {
                if(operation is not SqlOperation {SuppressTransaction:false} sql)
                    throw new InvalidOperationException("Player history recovery must use the actual transactional migration.");
                await using var cmd=new NpgsqlCommand(sql.Sql,con,tx);await cmd.ExecuteNonQueryAsync();
            }
        }
        try
        {
            await Migrate(true);
            if(await Scalar("SELECT to_regprocedure(@signature) IS NULL") is not true||!Equals(before,await Scalar(SchoolPlayerHistoryStateSql))
                ||!Equals(originalDependencies,await Scalar(dependencies)))
                throw new InvalidOperationException("Removing player history reader changed populated rules or learning evidence.");
            await Migrate(false);
            if(!Equals(original,await Scalar(body))||await Scalar("""
                SELECT NOT has_function_privilege(@web,@signature,'EXECUTE')
                  AND NOT has_function_privilege(@mobile,@signature,'EXECUTE')
                  AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                    coalesce(p.proacl,acldefault('f',p.proowner))) a
                    WHERE p.oid=@signature::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE')
                """) is not true)throw new InvalidOperationException("Player reader reapplication changed its body or granted unintended execution.");
            await using(var grant=new NpgsqlCommand("GRANT EXECUTE ON FUNCTION "+SchoolPlayerHistorySignature+" TO "+
                new NpgsqlCommandBuilder().QuoteIdentifier(webRole),con,tx))await grant.ExecuteNonQueryAsync();
            if(!Equals(originalAcl,await Scalar(acl))||!Equals(before,await Scalar(SchoolPlayerHistoryStateSql))
                ||!Equals(originalDependencies,await Scalar(dependencies))||await Scalar("""
                SELECT has_function_privilege(@web,@signature,'EXECUTE')
                  AND NOT has_function_privilege(@mobile,@signature,'EXECUTE')
                  AND NOT has_table_privilege(@web,'hub.training_school_player_calendar','SELECT,INSERT,UPDATE,DELETE')
                  AND NOT has_table_privilege(@web,'hub.training_school_player_calendar_events','SELECT,INSERT,UPDATE,DELETE')
                  AND NOT has_function_privilege(@web,'hub.training_school_player_release_permitted(uuid,boolean)','EXECUTE')
                  AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                    coalesce(p.proacl,acldefault('f',p.proowner))) a
                    WHERE p.oid=@signature::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE')
                """) is not true)throw new InvalidOperationException("Player reader recovery failed to restore exact ACLs and preserve data.");
        }
        finally { await tx.RollbackAsync(); }
    }
    public async Task CleanupSchoolPlayerHistoryAsync(SchoolPlayerHistoryFixture seed)
    {
        RequireSchoolPlayerFixture(seed.Audience,seed.Actor);
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        foreach(var player in new[]{seed.Audience.Player(4),seed.Audience.Player(6),seed.Audience.Player(7)}.Order(StringComparer.Ordinal))
        {
            await using(var canonical=new NpgsqlCommand("""
                SELECT id FROM club.players WHERE organization_id='lefteria_fc_academy' AND id=@player FOR UPDATE
                """,con,tx))
            {
                canonical.Parameters.AddWithValue("player",player);
                if(await canonical.ExecuteScalarAsync() is not string id||id!=player)
                    throw new InvalidOperationException("Refusing history cleanup for an unrecognized canonical player.");
            }
            await using(var gate=new NpgsqlCommand("""
                SELECT pg_advisory_xact_lock(hashtextextended('training-school-player-calendar:lefteria_fc_academy:'||@player,0))
                """,con,tx))
            { gate.Parameters.AddWithValue("player",player);await gate.ExecuteNonQueryAsync(); }
            var expected=seed.Decisions.Where(d=>d.Player==player).OrderBy(d=>d.Revision).ToArray();
            var actual=new List<(SchoolPlayerHistoryDecision Decision,DateTimeOffset Recorded)>();
            int? revision=null;string? mode=null,reason=null;DateTimeOffset? date=null,changed=null;Guid? actor=null;
            await using(var cmd=new NpgsqlCommand("""
                SELECT revision,mode,not_before,reason,changed_by,changed_at
                  FROM hub.training_school_player_calendar WHERE organization_id='lefteria_fc_academy' AND player_id=@player FOR UPDATE
                """,con,tx))
            {
                cmd.Parameters.AddWithValue("player",player);
                await using var reader=await cmd.ExecuteReaderAsync();
                if(await reader.ReadAsync())
                {
                    revision=reader.GetInt32(0);mode=reader.GetString(1);date=reader.IsDBNull(2)?null:reader.GetFieldValue<DateTimeOffset>(2).ToUniversalTime();
                    reason=reader.GetString(3);actor=reader.GetGuid(4);changed=reader.GetFieldValue<DateTimeOffset>(5).ToUniversalTime();
                }
            }
            await using(var cmd=new NpgsqlCommand("""
                SELECT request_id,revision,mode,not_before,reason,actor_id,recorded_at
                  FROM hub.training_school_player_calendar_events WHERE organization_id='lefteria_fc_academy' AND player_id=@player ORDER BY revision
                """,con,tx))
            {
                cmd.Parameters.AddWithValue("player",player);await using var reader=await cmd.ExecuteReaderAsync();
                while(await reader.ReadAsync())
                {
                    var index=actual.Count;var recorded=reader.GetFieldValue<DateTimeOffset>(6).ToUniversalTime();
                    var recordedDate=reader.IsDBNull(3)?(DateTimeOffset?)null:reader.GetFieldValue<DateTimeOffset>(3).ToUniversalTime();
                    if(index>=expected.Length||reader.GetGuid(0)!=expected[index].RequestId
                        ||reader.GetInt32(1)!=expected[index].Revision||reader.GetString(2)!=expected[index].Mode
                        ||recordedDate!=expected[index].NotBefore||reader.GetString(4)!=expected[index].Reason||reader.GetGuid(5)!=seed.Actor.Id
                        ||expected[index].RecordedAt is {} known&&recorded!=known)
                        throw new InvalidOperationException("Unexpected player history evidence; refusing cleanup.");
                    actual.Add((expected[index],recorded));
                }
            }
            if(actual.Count==0)
            {
                if(revision is not null)throw new InvalidOperationException("Unexpected player history head without owned events.");
                continue;
            }
            var last=actual[^1];
            if(revision!=last.Decision.Revision||mode!=last.Decision.Mode||date!=last.Decision.NotBefore||reason!=last.Decision.Reason
                ||actor!=seed.Actor.Id||changed!=last.Recorded)
                throw new InvalidOperationException("Current player rule does not match the owned event head; refusing cleanup.");
            await using(var disable=new NpgsqlCommand("ALTER TABLE hub.training_school_player_calendar_events DISABLE TRIGGER training_school_player_calendar_event_immutable",con,tx))
                await disable.ExecuteNonQueryAsync();
            foreach(var row in actual)
            {
                await using(var audit=new NpgsqlCommand("""
                    DELETE FROM audit.security_events a WHERE a.actor_realm='admin' AND a.actor_identity_id=@actor
                      AND a.action='admin.training.school_player_calendar.save' AND a.organization_id='lefteria_fc_academy'
                      AND a.outcome='succeeded' AND a.reason_code='prospective_native_player_lesson_calendar'
                      AND a.occurred_at=@recorded AND EXISTS(
                        SELECT 1 FROM hub.training_school_player_calendar_events e
                          WHERE e.organization_id='lefteria_fc_academy' AND e.player_id=@player AND e.request_id=@request
                            AND e.revision=@revision AND e.actor_id=@actor AND e.mode=@mode
                            AND e.not_before IS NOT DISTINCT FROM @date AND e.reason=@reason AND e.recorded_at=@recorded)
                    """,con,tx))
                {
                    PlayerHistoryParameters(audit,seed,row.Decision);audit.Parameters.AddWithValue("recorded",row.Recorded);
                    if(await audit.ExecuteNonQueryAsync()!=(row.Decision.HasAudit?1:0))
                        throw new InvalidOperationException("Player audit evidence differs from its owned decision; refusing cleanup.");
                }
                await using var cmd=new NpgsqlCommand("""
                    DELETE FROM hub.training_school_player_calendar_events WHERE organization_id='lefteria_fc_academy' AND player_id=@player AND request_id=@request
                      AND revision=@revision AND actor_id=@actor AND mode=@mode AND not_before IS NOT DISTINCT FROM @date
                      AND reason=@reason AND recorded_at=@recorded
                    """,con,tx);
                PlayerHistoryParameters(cmd,seed,row.Decision);cmd.Parameters.AddWithValue("recorded",row.Recorded);
                if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Cleanup did not match its exact player decision.");
            }
            await using(var enable=new NpgsqlCommand("ALTER TABLE hub.training_school_player_calendar_events ENABLE TRIGGER training_school_player_calendar_event_immutable",con,tx))
                await enable.ExecuteNonQueryAsync();
            await using(var cmd=new NpgsqlCommand("""
                DELETE FROM hub.training_school_player_calendar WHERE organization_id='lefteria_fc_academy' AND player_id=@player AND revision=@revision
                  AND changed_by=@actor AND mode=@mode AND not_before IS NOT DISTINCT FROM @date AND reason=@reason AND changed_at=@recorded
                """,con,tx))
            {
                PlayerHistoryParameters(cmd,seed,last.Decision);cmd.Parameters.AddWithValue("recorded",last.Recorded);
                if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Cleanup did not match its exact current player rule.");
            }
        }
        await using(var verify=new NpgsqlCommand("""
            SELECT NOT EXISTS(SELECT 1 FROM hub.training_school_player_calendar WHERE organization_id='lefteria_fc_academy' AND player_id=ANY(@players))
              AND NOT EXISTS(SELECT 1 FROM hub.training_school_player_calendar_events WHERE organization_id='lefteria_fc_academy' AND player_id=ANY(@players))
              AND NOT EXISTS(SELECT 1 FROM audit.security_events WHERE actor_realm='admin' AND actor_identity_id=@actor
                AND action='admin.training.school_player_calendar.save')
            """,con,tx))
        {
            verify.Parameters.AddWithValue("players",new[]{seed.Audience.Player(4),seed.Audience.Player(6),seed.Audience.Player(7)});
            verify.Parameters.AddWithValue("actor",seed.Actor.Id);
            if(await verify.ExecuteScalarAsync() is not true)
                throw new InvalidOperationException("Player history cleanup left unexpected owned evidence and was rolled back.");
        }
        await tx.CommitAsync();
    }
}
