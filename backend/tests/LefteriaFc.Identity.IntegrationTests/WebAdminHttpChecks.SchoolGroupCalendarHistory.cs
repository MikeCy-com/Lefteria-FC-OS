using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence.Migrations;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task SchoolGroupCalendarHistoryBoundaryAsync()
    {
        const string path="/api/admin/hub/school-group-calendar-history";
        const string invalid="training_school_group_history_invalid";
        const string denied="training_school_group_history_denied";
        const string unavailable="training_school_group_history_unavailable";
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
        var seed=new WebAdminDatabaseFixture.SchoolGroupHistoryFixture(audience,admin);
        WebAdminDatabaseFixture.AnnouncementTerritoryFixture? topology=null;
        var cyprus=TimeZoneInfo.FindSystemTimeZoneById("Asia/Nicosia");
        var future=DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()/60*60).AddDays(3);
        var stage="pristine authorization";
        string Target(string group,int? before=null)=>path+"?group_id="+Uri.EscapeDataString(group)+
            (before is {} cursor?"&before_revision="+cursor.ToString(CultureInfo.InvariantCulture):"");
        async Task<JsonElement> Read(string? cookie,string target,int status=200,string? code=null)
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,target);
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var response=await client.SendAsync(request,deadline.Token);
            var value=await ExpectJsonAsync(response,status,code);
            Require(response.Headers.CacheControl?.NoStore==true,"Group history must never enter a browser or shared cache.");
            if(status==200)Require(response.Headers.CacheControl?.Private==true,"Successful group history must be explicitly private.");
            else Require(!value.TryGetProperty("entries",out _)&&!value.TryGetProperty("initial_values",out _)
                &&!value.TryGetProperty("group_id",out _),"A failed group-history read exposed a partial private projection.");
            return value;
        }
        static bool Keys(JsonElement value,params string[] keys)=>value.ValueKind==JsonValueKind.Object
            &&value.EnumerateObject().Count()==keys.Length&&value.EnumerateObject().Select(p=>p.Name).ToHashSet().SetEquals(keys);
        static bool Values(JsonElement value,string mode,DateTimeOffset? date)=>Keys(value,"mode","not_before")
            &&value.GetProperty("mode").GetString()==mode&&(date is {} instant
                ?value.GetProperty("not_before").GetDateTimeOffset().Offset==TimeSpan.Zero
                    &&value.GetProperty("not_before").GetDateTimeOffset()==instant
                :value.GetProperty("not_before").ValueKind==JsonValueKind.Null);
        void Projection(JsonElement value,string group,int head,int? before=null)
        {
            Require(Keys(value,"organization_id","can_view_reasons","group_id","latest_revision","initial_values","next_before_revision","entries")
                &&value.GetProperty("organization_id").GetString()=="lefteria_fc_academy"
                &&value.GetProperty("can_view_reasons").ValueKind==JsonValueKind.True
                &&value.GetProperty("group_id").GetString()==group&&value.GetProperty("latest_revision").GetInt32()==head
                &&Values(value.GetProperty("initial_values"),"normal",null),"History changed its exact group, authority or default projection.");
            var upper=Math.Min(head,before is {} cursor?cursor-1:head);
            var expected=seed.Decisions.Where(d=>d.Group==group&&d.Revision<=upper).OrderByDescending(d=>d.Revision).Take(25).ToArray();
            var rows=value.GetProperty("entries").EnumerateArray().ToArray();
            Require(rows.Length==Math.Min(25,upper)&&rows.Length==expected.Length,"Group history changed bounded page size.");
            for(var n=0;n<rows.Length;n++)
            {
                var row=rows[n];var decision=expected[n];
                Require(Keys(row,"revision","recorded_at","reason","before","after")
                    &&row.GetProperty("revision").GetInt32()==decision.Revision
                    &&row.GetProperty("recorded_at").GetDateTimeOffset().Offset==TimeSpan.Zero
                    &&decision.RecordedAt is {} recorded&&row.GetProperty("recorded_at").GetDateTimeOffset()==recorded
                    &&row.GetProperty("reason").GetString()==decision.Reason
                    &&Values(row.GetProperty("after"),decision.Mode,decision.NotBefore),
                    "Group history lost the exact recorded decision or disclosed additional fields.");
                var previous=seed.Decisions.SingleOrDefault(d=>d.Group==group&&d.Revision==decision.Revision-1);
                Require(decision.Revision==1?Values(row.GetProperty("before"),"normal",null)
                    :previous is not null&&Values(row.GetProperty("before"),previous.Mode,previous.NotBefore),
                    "Group history did not use the true revision predecessor.");
            }
            var next=rows.Length>0&&expected[^1].Revision>1?(int?)expected[^1].Revision:null;
            Require(next is {} bound?value.GetProperty("next_before_revision").GetInt32()==bound
                :value.GetProperty("next_before_revision").ValueKind==JsonValueKind.Null,"Group history changed the exclusive page cursor.");
        }
        async Task Save(WebAdminDatabaseFixture.SchoolGroupHistoryDecision decision)
        {
            var local=decision.NotBefore is {} instant?TimeZoneInfo.ConvertTime(instant,cyprus).ToString("yyyy-MM-dd'T'HH:mm",CultureInfo.InvariantCulture):null;
            using var request=Mutation("/api/admin/hub/school-group-calendar",JsonContent.Create(new{
                group_id=decision.Group,expected_revision=decision.Revision-1,mode=decision.Mode,not_before_local=local,
                reason=decision.Reason,request_id=decision.RequestId,confirmed=true}));
            request.Headers.Add("Cookie",login.Cookie);
            using var response=await client.SendAsync(request);
            var result=await ExpectJsonAsync(response,200);var rule=result.GetProperty("rule");
            Require(rule.GetProperty("group_id").GetString()==decision.Group&&rule.GetProperty("revision").GetInt32()==decision.Revision
                &&rule.GetProperty("mode").GetString()==decision.Mode&&rule.GetProperty("reason").GetString()==decision.Reason,
                "The actual group save did not return its recorded decision.");
            decision.RecordedAt=rule.GetProperty("changed_at").GetDateTimeOffset().ToUniversalTime();
        }
        try
        {
            topology=await database.SeedAnnouncementTerritoriesAsync(audience,manager);
            await database.RequirePristineSchoolGroupHistoryAsync(seed);
            var pristine=await database.SchoolGroupHistoryStateAsync();
            await Read(null,Target(audience.Group1),401,"not_authenticated");
            Projection(await Read(login.Cookie,Target(audience.Group1)),audience.Group1,0);
            Projection(await Read(login.Cookie,Target(audience.Group2)),audience.Group2,0);
            foreach(var cookie in deniedCookies)await Read(cookie,Target(audience.Group1),403,denied);
            foreach(var target in new[]{path,path+"?group_id=",Target(" "+audience.Group1),Target("bad\nvalue"),Target(new string('x',129)),
                Target(audience.Group1)+"&group_id="+audience.Group1,Target(audience.Group1)+"&scope=all",
                Target(audience.Group1)+"&organization_id=lefteria_fc",Target(audience.Group1)+"&limit=1",
                Target(audience.Group1)+"&before_revision=2&before_revision=2"})
                await Read(login.Cookie,target,422,invalid);
            foreach(var cursor in new[]{"","0","-1","01","%2B1","1.0","1e1","2147483647","99999999999"})
                await Read(login.Cookie,Target(audience.Group1)+"&before_revision="+cursor,422,invalid);
            foreach(var group in new[]{audience.Team1,"missing-"+Guid.NewGuid().ToString("N")})
                await Read(login.Cookie,Target(group),403,denied);
            foreach(var streamed in new[]{false,true})
            {
                using var request=new HttpRequestMessage(HttpMethod.Get,Target(audience.Group1)){
                    Content=streamed?new UnknownLengthJsonContent(Encoding.UTF8.GetBytes("{}")):new StringContent("{}",Encoding.UTF8,"application/json")};
                request.Headers.Add("Cookie",login.Cookie);
                if(streamed)request.Headers.TransferEncodingChunked=true;
                using var response=await client.SendAsync(request);
                await ExpectJsonAsync(response,422,invalid);
            }
            using(var request=Mutation(Target(audience.Group1),JsonContent.Create(new{})))
            {
                request.Headers.Add("Cookie",login.Cookie);
                using var response=await client.SendAsync(request);await ExpectStatusAsync(response,405);
            }
            Require(pristine==await database.SchoolGroupHistoryStateAsync(),"Empty or rejected history reads wrote settings or learning evidence.");

            stage="actual saves and pagination";
            WebAdminDatabaseFixture.SchoolGroupHistoryDecision? last=null;
            for(var revision=1;revision<=27;revision++)
            {
                last=seed.Track(audience.Group1,revision,revision%2==1?"paused":"not_before",revision%2==1?null:future,
                    "Synthetic group history decision "+revision);
                await Save(last);
            }
            if(last is null)throw new InvalidOperationException("Missing group history fixture.");
            await Save(last); // Exact request replay creates no second event.
            var first=await Read(login.Cookie,Target(audience.Group1));Projection(first,audience.Group1,27);
            var reset=seed.Track(audience.Group1,28,"normal",null,"Synthetic group history recorded reset");await Save(reset);
            var older=await Read(login.Cookie,Target(audience.Group1,3));Projection(older,audience.Group1,28,3);
            Require(JsonElement.DeepEquals(first.GetProperty("entries")[24].GetProperty("before"),older.GetProperty("entries")[0].GetProperty("after")),
                "An intervening save changed the older page's actual predecessor.");
            var current=await Read(login.Cookie,Target(audience.Group1));Projection(current,audience.Group1,28);
            Projection(await Read(login.Cookie,Target(audience.Group1,1)),audience.Group1,28,1);
            Require(JsonElement.DeepEquals(current,await Read(login.Cookie,Target(audience.Group1,2147483646))),"Valid maximum cursor changed the newest group page.");

            stage="concurrent first save and update";
            for(var revision=1;revision<=2;revision++)
            {
                var decision=seed.Track(audience.Group2,revision,revision==1?"paused":"not_before",revision==1?null:future,
                    "Synthetic concurrent group history decision "+revision);
                await database.WithPendingSchoolGroupHistorySaveAsync(seed,decision,login.Token,async()=>
                {
                    // This restricted HTTP read must finish while the owner
                    // still holds its uncommitted first row/update and key.
                    Projection(await Read(login.Cookie,Target(audience.Group2)),audience.Group2,revision-1);
                },async()=>
                {
                    var racing=await Read(login.Cookie,Target(audience.Group2));
                    var head=racing.GetProperty("latest_revision").GetInt32();
                    Require(head==revision-1||head==revision,"Concurrent history returned an impossible head.");
                    Projection(racing,audience.Group2,head);
                });
                Projection(await Read(login.Cookie,Target(audience.Group2)),audience.Group2,revision);
            }
            stage="historical values and canonical group continuity";
            var past=DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).AddDays(-10);
            var historical=seed.Track(audience.Group2,3,"not_before",past,"Synthetic expired group calendar decision");
            await database.SeedSchoolGroupHistoryDecisionAsync(seed,historical,past.AddDays(-2));
            var historicalReset=seed.Track(audience.Group2,4,"normal",null,"Synthetic equal-time group reset decision");
            await database.SeedSchoolGroupHistoryDecisionAsync(seed,historicalReset,past.AddDays(-2));
            var second=await Read(login.Cookie,Target(audience.Group2));Projection(second,audience.Group2,4);
            Require(second.GetProperty("entries")[0].GetProperty("recorded_at").GetDateTimeOffset()
                ==second.GetProperty("entries")[1].GetProperty("recorded_at").GetDateTimeOffset()
                &&second.GetProperty("entries")[1].GetProperty("recorded_at").GetDateTimeOffset()
                <second.GetProperty("entries")[2].GetProperty("recorded_at").GetDateTimeOffset(),
                "Fixture did not exercise equal and backward recorded timestamps.");
            await database.RenameAndRelocateSchoolGroupAsync(audience,topology);
            await database.SetAnnouncementSiteActiveAsync(topology.SecondLocation,false);
            Require(JsonElement.DeepEquals(current,await Read(login.Cookie,Target(audience.Group1)))
                &&JsonElement.DeepEquals(second,await Read(login.Cookie,Target(audience.Group2))),
                "Canonical group rename, relocation or inactive geography hid decision history.");
            await database.SetAnnouncementSiteActiveAsync(topology.SecondLocation,true);

            stage="read-only integrity and populated recovery";
            var beforeReads=await database.SchoolGroupHistoryStateAsync();
            await database.WithSchoolGroupHistoryMismatchedHeadAsync(seed,async()=>
                await Read(login.Cookie,Target(audience.Group1),503,unavailable));
            Require(beforeReads==await database.SchoolGroupHistoryStateAsync(),"History failure handling changed rules, events, pins, grades or notices.");
            await database.VerifyPopulatedSchoolGroupHistoryRecoveryAsync(seed);
            Require(beforeReads==await database.SchoolGroupHistoryStateAsync()
                &&JsonElement.DeepEquals(current,await Read(login.Cookie,Target(audience.Group1)))
                &&JsonElement.DeepEquals(second,await Read(login.Cookie,Target(audience.Group2))),
                "Populated history recovery lost data or the actual restricted HTTP projection.");
            stage="authority revocation after success";
            await Read(revokedLogin.Cookie,Target(audience.Group1));
            await database.RevokeSchoolHistorySessionAsync(revoked,revokedLogin.Token);
            await Read(revokedLogin.Cookie,Target(audience.Group1,3),401,"not_authenticated");
            await Read(expiredLogin.Cookie,Target(audience.Group2));
            await database.ExpireSessionAsync(expired,expiredLogin.Token);
            await Read(expiredLogin.Cookie,Target(audience.Group2),401,"not_authenticated");
            await database.RevokeOrganizationAsync(admin,"lefteria_fc_academy");
            await Read(login.Cookie,Target(audience.Group1,3),403,denied);
            Require(beforeReads==await database.SchoolGroupHistoryStateAsync(),"Revoked history access changed stored decisions or learning evidence.");
        }
        catch
        {
            // Only a fixed stage label: never exception bodies, tokens, SQL
            // parameters, saved reasons or private payloads in suite output.
            Console.Error.WriteLine("Group history fixture stage: "+stage);throw;
        }
        finally
        {
            await database.CleanupSchoolGroupHistoryAsync(seed);
            if(topology is not null)await database.CleanupAnnouncementTerritoriesAsync(manager,topology);
            await database.CleanupAudienceAsync(audience);
        }
    }
}

internal sealed partial class WebAdminDatabaseFixture
{
    private const string SchoolGroupHistorySignature="hub.admin_training_school_group_calendar_history(text,text,integer)";
    private const string SchoolGroupHistoryStateSql="SELECT md5(jsonb_build_array(("+SchoolHistoryStateSql+"""
        ),(SELECT jsonb_agg(to_jsonb(r) ORDER BY group_id) FROM hub.training_school_group_calendar r),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY group_id,revision) FROM hub.training_school_group_calendar_events e),
          (SELECT count(*) FROM audit.security_events WHERE action='admin.training.school_group_calendar.save'))::text)
        """;
    internal sealed record SchoolGroupHistoryDecision(string Group,int Revision,string Mode,DateTimeOffset? NotBefore,string Reason,Guid RequestId)
    {
        public DateTimeOffset? RecordedAt {get;set;}
    }
    internal sealed class SchoolGroupHistoryFixture(AudienceFixture audience,Account actor)
    {
        public AudienceFixture Audience {get;}=audience;
        public Account Actor {get;}=actor;
        public List<SchoolGroupHistoryDecision> Decisions {get;}=[];
        public SchoolGroupHistoryDecision Track(string group,int revision,string mode,DateTimeOffset? date,string reason)
        {
            if(group!=Audience.Group1&&group!=Audience.Group2||revision!=Decisions.Count(d=>d.Group==group)+1
                ||mode is not ("normal" or "paused" or "not_before")||(mode=="not_before")!=(date is not null)
                ||date is {} instant&&instant.Offset!=TimeSpan.Zero)
                throw new InvalidOperationException("Only the next exact owned group decision may be tracked.");
            var decision=new SchoolGroupHistoryDecision(group,revision,mode,date,reason,Guid.NewGuid());
            Decisions.Add(decision);return decision;
        }
    }
    public async Task RequirePristineSchoolGroupHistoryAsync(SchoolGroupHistoryFixture seed)
    {
        RequireSchoolGroupFixture(seed.Audience,seed.Actor);
        await using var con=await OwnerAsync();
        await using var cmd=new NpgsqlCommand("""
            SELECT NOT EXISTS(SELECT 1 FROM hub.training_school_group_calendar WHERE group_id=ANY(@groups))
              AND NOT EXISTS(SELECT 1 FROM hub.training_school_group_calendar_events WHERE group_id=ANY(@groups))
            """,con);
        cmd.Parameters.AddWithValue("groups",new[]{seed.Audience.Group1,seed.Audience.Group2});
        if(await cmd.ExecuteScalarAsync() is not true)throw new InvalidOperationException("Refusing to overwrite pre-existing group decision history.");
    }
    public async Task<string> SchoolGroupHistoryStateAsync()
    {
        await using var con=await OwnerAsync();await using var cmd=new NpgsqlCommand(SchoolGroupHistoryStateSql,con);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }
    private void RequireGroupHistoryDecision(SchoolGroupHistoryFixture seed,SchoolGroupHistoryDecision decision)
    {
        RequireSchoolGroupFixture(seed.Audience,seed.Actor);
        if(!seed.Decisions.Contains(decision)||decision.Group!=seed.Audience.Group1&&decision.Group!=seed.Audience.Group2)
            throw new InvalidOperationException("Refusing an untracked group decision.");
    }
    private static void GroupHistoryParameters(NpgsqlCommand cmd,SchoolGroupHistoryFixture seed,SchoolGroupHistoryDecision decision)
    {
        cmd.Parameters.AddWithValue("group",decision.Group);cmd.Parameters.AddWithValue("revision",decision.Revision);
        cmd.Parameters.AddWithValue("mode",decision.Mode);cmd.Parameters.AddWithValue("reason",decision.Reason);
        cmd.Parameters.AddWithValue("request",decision.RequestId);cmd.Parameters.AddWithValue("actor",seed.Actor.Id);
        cmd.Parameters.Add("date",NpgsqlDbType.TimestampTz).Value=decision.NotBefore is {} instant?instant:DBNull.Value;
    }
    public async Task WithPendingSchoolGroupHistorySaveAsync(SchoolGroupHistoryFixture seed,SchoolGroupHistoryDecision decision,
        string token,Func<Task> whilePending,Func<Task> racingCommit)
    {
        RequireGroupHistoryDecision(seed,decision);
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await using(var cmd=new NpgsqlCommand("""
            SELECT hub.admin_training_school_group_calendar(@digest,'save',@group,@revision-1,@mode,@date,@reason,@request)::text
            """,con,tx))
        {
            GroupHistoryParameters(cmd,seed,decision);
            cmd.Parameters.AddWithValue("digest",Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token))).ToLowerInvariant());
            using var saved=JsonDocument.Parse((string)(await cmd.ExecuteScalarAsync())!);
            decision.RecordedAt=saved.RootElement.GetProperty("rule").GetProperty("changed_at").GetDateTimeOffset().ToUniversalTime();
        }
        await whilePending(); // Read completes before the saving connection commits.
        var pending=racingCommit();
        try { await tx.CommitAsync(); }
        finally { await pending; }
    }
    public async Task SeedSchoolGroupHistoryDecisionAsync(SchoolGroupHistoryFixture seed,SchoolGroupHistoryDecision decision,DateTimeOffset recorded)
    {
        RequireGroupHistoryDecision(seed,decision);
        if(decision.Revision is not (3 or 4)||decision.Group!=seed.Audience.Group2||recorded.Offset!=TimeSpan.Zero)
            throw new InvalidOperationException("Historical group seed must match its exact owned revisions.");
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await using var cmd=new NpgsqlCommand("""
            UPDATE hub.training_school_group_calendar SET revision=@revision,mode=@mode,not_before=@date,reason=@reason,
              changed_by=@actor,changed_at=@recorded WHERE group_id=@group AND revision=@revision-1 AND changed_by=@actor;
            INSERT INTO hub.training_school_group_calendar_events(request_id,group_id,revision,mode,not_before,reason,actor_id,recorded_at)
              SELECT @request,@group,@revision,@mode,@date,@reason,@actor,@recorded
              WHERE EXISTS(SELECT 1 FROM hub.training_school_group_calendar WHERE group_id=@group AND revision=@revision
                AND changed_by=@actor AND reason=@reason AND changed_at=@recorded)
            """,con,tx);
        GroupHistoryParameters(cmd,seed,decision);cmd.Parameters.AddWithValue("recorded",recorded);
        if(await cmd.ExecuteNonQueryAsync()!=2)throw new InvalidOperationException("Historical group seed did not match exactly its owned current rule.");
        await tx.CommitAsync();decision.RecordedAt=recorded;
    }
    public async Task WithSchoolGroupHistoryMismatchedHeadAsync(SchoolGroupHistoryFixture seed,Func<Task> callback)
    {
        var decision=seed.Decisions.Last(d=>d.Group==seed.Audience.Group1);RequireGroupHistoryDecision(seed,decision);
        if(decision.Revision!=28||decision.Mode!="normal"||decision.RecordedAt is null)
            throw new InvalidOperationException("Unexpected synthetic group history reset.");
        await using var con=await OwnerAsync();
        async Task Change(string from,string to)
        {
            await using var cmd=new NpgsqlCommand("""
                UPDATE hub.training_school_group_calendar r SET mode=@to WHERE group_id=@group AND revision=@revision
                  AND mode=@from AND not_before IS NULL AND changed_by=@actor AND reason=@reason AND changed_at=@recorded
                  AND EXISTS(SELECT 1 FROM hub.training_school_group_calendar_events e WHERE e.group_id=r.group_id
                    AND e.revision=r.revision AND e.request_id=@request AND e.actor_id=@actor AND e.mode='normal'
                    AND e.not_before IS NULL AND e.reason=@reason AND e.recorded_at=@recorded)
                """,con);
            GroupHistoryParameters(cmd,seed,decision);cmd.Parameters.AddWithValue("from",from);cmd.Parameters.AddWithValue("to",to);
            cmd.Parameters.AddWithValue("recorded",decision.RecordedAt.Value);
            if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Refusing to change an unexpected group history head.");
        }
        await Change("normal","paused");
        try { await callback(); }
        finally { await Change("paused","normal"); }
    }
    public async Task VerifyPopulatedSchoolGroupHistoryRecoveryAsync(SchoolGroupHistoryFixture seed)
    {
        RequireSchoolGroupFixture(seed.Audience,seed.Actor);
        if(seed.Decisions.Count!=32)throw new InvalidOperationException("Group reader recovery requires both populated owned histories.");
        string webRole;
        await using(var restricted=await factory.Services.GetRequiredService<WebAdminConnections>().OpenAsync(CancellationToken.None))
        await using(var who=new NpgsqlCommand("SELECT current_user",restricted))webRole=(string)(await who.ExecuteScalarAsync())!;
        if(webRole==fixture.AdminUsername||webRole==fixture.AppUsername)
            throw new InvalidOperationException("Group history recovery requires the independently restricted WebAdmin role.");
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        async Task<object?> Scalar(string sql)
        {
            await using var cmd=new NpgsqlCommand(sql,con,tx);
            cmd.Parameters.AddWithValue("signature",SchoolGroupHistorySignature);cmd.Parameters.AddWithValue("web",webRole);
            cmd.Parameters.AddWithValue("mobile",fixture.AppUsername);return await cmd.ExecuteScalarAsync();
        }
        const string body="SELECT pg_get_functiondef(@signature::regprocedure)";
        const string acl="SELECT coalesce(proacl::text,'') FROM pg_proc WHERE oid=@signature::regprocedure";
        var original=await Scalar(body);var originalAcl=await Scalar(acl);var before=await Scalar(SchoolGroupHistoryStateSql);
        async Task Migrate(bool down)
        {
            var migration=new TrainingSchoolGroupCalendarHistory();
            foreach(var operation in down?migration.DownOperations:migration.UpOperations)
            {
                if(operation is not SqlOperation {SuppressTransaction:false} sql)
                    throw new InvalidOperationException("Group history recovery must use the actual transactional migration.");
                await using var cmd=new NpgsqlCommand(sql.Sql,con,tx);await cmd.ExecuteNonQueryAsync();
            }
        }
        try
        {
            await Migrate(true);
            if(await Scalar("SELECT to_regprocedure(@signature) IS NULL") is not true||!Equals(before,await Scalar(SchoolGroupHistoryStateSql)))
                throw new InvalidOperationException("Removing group history reader changed populated rules or learning evidence.");
            await Migrate(false);
            if(!Equals(original,await Scalar(body))||await Scalar("""
                SELECT NOT has_function_privilege(@web,@signature,'EXECUTE')
                  AND NOT has_function_privilege(@mobile,@signature,'EXECUTE')
                  AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                    coalesce(p.proacl,acldefault('f',p.proowner))) a
                    WHERE p.oid=@signature::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE')
                """) is not true)throw new InvalidOperationException("Group reader reapplication changed its body or granted unintended execution.");
            await using(var grant=new NpgsqlCommand("GRANT EXECUTE ON FUNCTION "+SchoolGroupHistorySignature+" TO "+
                new NpgsqlCommandBuilder().QuoteIdentifier(webRole),con,tx))await grant.ExecuteNonQueryAsync();
            if(!Equals(originalAcl,await Scalar(acl))||!Equals(before,await Scalar(SchoolGroupHistoryStateSql))||await Scalar("""
                SELECT has_function_privilege(@web,@signature,'EXECUTE')
                  AND NOT has_function_privilege(@mobile,@signature,'EXECUTE')
                  AND NOT has_table_privilege(@web,'hub.training_school_group_calendar','SELECT,INSERT,UPDATE,DELETE')
                  AND NOT has_table_privilege(@web,'hub.training_school_group_calendar_events','SELECT,INSERT,UPDATE,DELETE')
                  AND NOT has_function_privilege(@web,'hub.training_school_group_release_permitted(uuid,boolean)','EXECUTE')
                  AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                    coalesce(p.proacl,acldefault('f',p.proowner))) a
                    WHERE p.oid=@signature::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE')
                """) is not true)throw new InvalidOperationException("Group reader recovery failed to restore exact ACLs and preserve data.");
        }
        finally { await tx.RollbackAsync(); }
    }
    public async Task CleanupSchoolGroupHistoryAsync(SchoolGroupHistoryFixture seed)
    {
        RequireSchoolGroupFixture(seed.Audience,seed.Actor);
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        foreach(var group in new[]{seed.Audience.Group1,seed.Audience.Group2}.Order(StringComparer.Ordinal))
        {
            await using(var gate=new NpgsqlCommand("""
                SELECT pg_advisory_xact_lock(hashtextextended('training-school-group-calendar:lefteria_fc_academy:'||@group,0))
                """,con,tx))
            { gate.Parameters.AddWithValue("group",group);await gate.ExecuteNonQueryAsync(); }
            var expected=seed.Decisions.Where(d=>d.Group==group).OrderBy(d=>d.Revision).ToArray();
            var actual=new List<(SchoolGroupHistoryDecision Decision,DateTimeOffset Recorded)>();
            int? revision=null;string? mode=null,reason=null;DateTimeOffset? date=null,changed=null;Guid? actor=null;
            await using(var cmd=new NpgsqlCommand("""
                SELECT revision,mode,not_before,reason,changed_by,changed_at
                  FROM hub.training_school_group_calendar WHERE group_id=@group FOR UPDATE
                """,con,tx))
            {
                cmd.Parameters.AddWithValue("group",group);
                await using var reader=await cmd.ExecuteReaderAsync();
                if(await reader.ReadAsync())
                {
                    revision=reader.GetInt32(0);mode=reader.GetString(1);date=reader.IsDBNull(2)?null:reader.GetFieldValue<DateTimeOffset>(2).ToUniversalTime();
                    reason=reader.GetString(3);actor=reader.GetGuid(4);changed=reader.GetFieldValue<DateTimeOffset>(5).ToUniversalTime();
                }
            }
            await using(var cmd=new NpgsqlCommand("""
                SELECT request_id,revision,mode,not_before,reason,actor_id,recorded_at
                  FROM hub.training_school_group_calendar_events WHERE group_id=@group ORDER BY revision
                """,con,tx))
            {
                cmd.Parameters.AddWithValue("group",group);await using var reader=await cmd.ExecuteReaderAsync();
                while(await reader.ReadAsync())
                {
                    var index=actual.Count;var recorded=reader.GetFieldValue<DateTimeOffset>(6).ToUniversalTime();
                    var recordedDate=reader.IsDBNull(3)?(DateTimeOffset?)null:reader.GetFieldValue<DateTimeOffset>(3).ToUniversalTime();
                    if(index>=expected.Length||reader.GetGuid(0)!=expected[index].RequestId||reader.GetInt32(1)!=index+1
                        ||reader.GetInt32(1)!=expected[index].Revision||reader.GetString(2)!=expected[index].Mode
                        ||recordedDate!=expected[index].NotBefore||reader.GetString(4)!=expected[index].Reason||reader.GetGuid(5)!=seed.Actor.Id
                        ||expected[index].RecordedAt is {} known&&recorded!=known)
                        throw new InvalidOperationException("Unexpected group history evidence; refusing cleanup.");
                    actual.Add((expected[index],recorded));
                }
            }
            if(actual.Count==0)
            {
                if(revision is not null)throw new InvalidOperationException("Unexpected group history head without owned events.");
                continue;
            }
            var last=actual[^1];
            if(revision!=actual.Count||mode!=last.Decision.Mode||date!=last.Decision.NotBefore||reason!=last.Decision.Reason
                ||actor!=seed.Actor.Id||changed!=last.Recorded)
                throw new InvalidOperationException("Current group rule does not match the owned event head; refusing cleanup.");
            await using(var disable=new NpgsqlCommand("ALTER TABLE hub.training_school_group_calendar_events DISABLE TRIGGER training_school_group_calendar_event_immutable",con,tx))
                await disable.ExecuteNonQueryAsync();
            foreach(var row in actual)
            {
                await using var cmd=new NpgsqlCommand("""
                    DELETE FROM hub.training_school_group_calendar_events WHERE group_id=@group AND request_id=@request
                      AND revision=@revision AND actor_id=@actor AND mode=@mode AND not_before IS NOT DISTINCT FROM @date
                      AND reason=@reason AND recorded_at=@recorded
                    """,con,tx);
                GroupHistoryParameters(cmd,seed,row.Decision);cmd.Parameters.AddWithValue("recorded",row.Recorded);
                if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Cleanup did not match its exact group decision.");
            }
            await using(var enable=new NpgsqlCommand("ALTER TABLE hub.training_school_group_calendar_events ENABLE TRIGGER training_school_group_calendar_event_immutable",con,tx))
                await enable.ExecuteNonQueryAsync();
            await using(var cmd=new NpgsqlCommand("""
                DELETE FROM hub.training_school_group_calendar WHERE group_id=@group AND revision=@revision
                  AND changed_by=@actor AND mode=@mode AND not_before IS NOT DISTINCT FROM @date AND reason=@reason AND changed_at=@recorded
                """,con,tx))
            {
                GroupHistoryParameters(cmd,seed,last.Decision);cmd.Parameters.AddWithValue("recorded",last.Recorded);
                if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Cleanup did not match its exact current group rule.");
            }
        }
        await tx.CommitAsync();
    }
}
