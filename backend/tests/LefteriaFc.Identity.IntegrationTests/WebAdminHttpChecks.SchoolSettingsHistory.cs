using System.Net.Http.Json;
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
    private async Task SchoolSettingsHistoryBoundaryAsync()
    {
        const string path="/api/admin/hub/school-settings-history";
        const string scope="U14";
        string History(string kind,int? before=null)=>path+"?kind="+kind+"&scope="+scope+
            (before is {} cursor?"&before_revision="+cursor:"");
        using var client=Client();
        using(var response=await client.GetAsync(History("calendar")))await ExpectStatusAsync(response,401);
        var admin=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc_academy"]);
        var manager=await database.SeedAsync(role:"manager",organizations:["lefteria_fc_academy"]);
        var other=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc"]);
        var coach=await database.SeedAsync(role:"coach",organizations:["lefteria_fc_academy"]);
        var editor=await database.SeedAsync(role:"editor",organizations:["lefteria_fc_academy"]);
        var revoked=await database.SeedAsync(role:"manager",organizations:["lefteria_fc_academy"]);
        var login=await LoginAsync(client,admin);
        var managerLogin=await LoginAsync(client,manager);
        var otherLogin=await LoginAsync(client,other);
        var coachLogin=await LoginAsync(client,coach);
        var editorLogin=await LoginAsync(client,editor);
        var revokedLogin=await LoginAsync(client,revoked);
        async Task<JsonElement> Read(string cookie,string target,int status=200,string? code=null)
        {
            using var response=await GetAsync(client,target,cookie);
            Require(response.Headers.CacheControl?.NoStore==true,"Private school history must not be cached.");
            var value=await ExpectJsonAsync(response,status,code);
            if(status!=200)Require(!value.TryGetProperty("entries",out _)&&!value.TryGetProperty("initial_values",out _),
                "A failed history read disclosed a private projection.");
            return value;
        }
        async Task<JsonElement> Save(string endpoint,object payload)
        {
            using var request=Mutation(endpoint,JsonContent.Create(payload));
            request.Headers.Add("Cookie",login.Cookie);
            using var response=await client.SendAsync(request);
            return await ExpectJsonAsync(response,200);
        }
        void CheckProjection(JsonElement history,string kind,bool reasons)
        {
            Require(history.EnumerateObject().Count()==8&&history.GetProperty("organization_id").GetString()=="lefteria_fc_academy"
                &&history.GetProperty("kind").GetString()==kind&&history.GetProperty("scope").GetString()==scope
                &&history.GetProperty("can_view_reasons").GetBoolean()==reasons,
                "School history lost its exact family, scope or private projection.");
            Require(history.GetProperty("entries").GetArrayLength()<=25&&history.GetProperty("entries").EnumerateArray().All(e=>
                e.EnumerateObject().Count()==5&&e.GetProperty("revision").GetInt32()>0
                &&e.GetProperty("recorded_at").GetDateTimeOffset().Offset==TimeSpan.Zero
                &&(reasons?e.GetProperty("reason").GetString() is {Length:>=8}:e.GetProperty("reason").ValueKind==JsonValueKind.Null)),
                "School history disclosed identifiers/reasons or lost event bounds.");
        }
        foreach(var cookie in new[]{otherLogin.Cookie,coachLogin.Cookie,editorLogin.Cookie})
            await Read(cookie,History("calendar"),403,"training_school_history_denied");
        foreach(var query in new[]{"","?kind=calendar","?scope=U14","?kind=Calendar&scope=U14",
            "?kind=calendar&scope=u14","?kind=delivery&scope=U14","?kind=calendar&scope=U14&organization_id=lefteria_fc",
            "?kind=calendar&kind=assessment&scope=U14","?kind=calendar&scope=U14&scope=U14",
            "?kind=calendar&scope=U14&before_revision=2&before_revision=2"})
            await Read(login.Cookie,path+query,422,"training_school_history_invalid");
        foreach(var cursor in new[]{"","0","-1","01","%2B1","1.0","1e1","2147483647","99999999999"})
            await Read(login.Cookie,History("calendar")+"&before_revision="+cursor,422,"training_school_history_invalid");
        using(var request=Mutation(History("calendar"),JsonContent.Create(new{})))
        {
            request.Headers.Add("Cookie",login.Cookie);
            using var response=await client.SendAsync(request);
            await ExpectStatusAsync(response,405);
        }

        await database.WithSchoolSettingsHistoryAsync(admin,async seed=>
        {
            foreach(var kind in new[]{"calendar","cadence","assessment"})
            {
                var empty=await Read(login.Cookie,History(kind));
                CheckProjection(empty,kind,true);
                var expected=kind switch
                {
                    "calendar"=>JsonSerializer.SerializeToElement(new{mode="normal",not_before=(DateTimeOffset?)null}),
                    "cadence"=>JsonSerializer.SerializeToElement(new{next_days=7,practice_hours=48}),
                    _=>JsonSerializer.SerializeToElement(new{quiz_hours=96})
                };
                Require(empty.GetProperty("latest_revision").GetInt32()==0&&empty.GetProperty("entries").GetArrayLength()==0
                    &&empty.GetProperty("next_before_revision").ValueKind==JsonValueKind.Null
                    &&JsonElement.DeepEquals(empty.GetProperty("initial_values"),expected),
                    "Fresh history fabricated an event or changed its schema defaults.");
                CheckProjection(await Read(managerLogin.Cookie,History(kind)),kind,false);
            }
            var past=DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).AddDays(-10);
            var calendar=seed.Track("calendar",1,JsonSerializer.SerializeToElement(new{mode="not_before",not_before=past}),
                "Synthetic historical school calendar reason");
            await database.SeedSchoolHistoryCalendarAsync(seed,calendar,past.AddDays(-1));
            var cadence=seed.Track("cadence",1,JsonSerializer.SerializeToElement(new{next_days=10,practice_hours=72}),
                "Synthetic school cadence history reason");
            await Save("/api/admin/hub/school-cadence",new{scope,expected_revision=0,next_days=10,practice_hours=72,
                reason=cadence.Reason,request_id=cadence.RequestId,confirmed=true});
            WebAdminDatabaseFixture.SchoolHistoryDecision? last=null;
            for(var revision=1;revision<=27;revision++)
            {
                var hours=96+4*revision;
                last=seed.Track("assessment",revision,JsonSerializer.SerializeToElement(new{quiz_hours=hours}),
                    "Synthetic assessment history revision "+revision);
                await Save("/api/admin/hub/school-assessment",new{scope,expected_revision=revision-1,quiz_hours=hours,
                    reason=last.Reason,request_id=last.RequestId,confirmed=true});
            }
            if(last is null)throw new InvalidOperationException("Missing synthetic assessment decisions.");
            await Save("/api/admin/hub/school-assessment",new{scope,expected_revision=26,quiz_hours=204,
                reason=last.Reason,request_id=last.RequestId,confirmed=true});
            var first=await Read(login.Cookie,History("assessment"));
            CheckProjection(first,"assessment",true);
            var firstRows=first.GetProperty("entries").EnumerateArray().ToArray();
            Require(first.GetProperty("latest_revision").GetInt32()==27&&firstRows.Length==25
                &&first.GetProperty("next_before_revision").GetInt32()==3
                &&firstRows.Select(e=>e.GetProperty("revision").GetInt32()).SequenceEqual(Enumerable.Range(3,25).Reverse())
                &&firstRows[24].GetProperty("before").GetProperty("quiz_hours").GetInt32()==104,
                "Actual HTTP history lost the page bound, predecessor or idempotent write.");
            var reset=seed.Track("assessment",28,JsonSerializer.SerializeToElement(new{quiz_hours=96}),
                "Synthetic assessment reset for future assignments");
            await Save("/api/admin/hub/school-assessment",new{scope,expected_revision=27,quiz_hours=96,
                reason=reset.Reason,request_id=reset.RequestId,confirmed=true});
            var beforeReads=await database.SchoolHistoryStateAsync();
            var older=await Read(login.Cookie,History("assessment",3));
            var olderRows=older.GetProperty("entries").EnumerateArray().ToArray();
            Require(older.GetProperty("latest_revision").GetInt32()==28&&olderRows.Length==2
                &&olderRows[0].GetProperty("revision").GetInt32()==2&&olderRows[1].GetProperty("revision").GetInt32()==1
                &&older.GetProperty("next_before_revision").ValueKind==JsonValueKind.Null
                &&JsonElement.DeepEquals(firstRows[24].GetProperty("before"),olderRows[0].GetProperty("after"))
                &&JsonElement.DeepEquals(olderRows[1].GetProperty("before"),older.GetProperty("initial_values")),
                "Intervening append changed the older HTTP page or fabricated its baseline.");
            var refreshed=await Read(login.Cookie,History("assessment"));
            Require(refreshed.GetProperty("entries")[0].GetProperty("revision").GetInt32()==28
                &&refreshed.GetProperty("entries")[0].GetProperty("after").GetProperty("quiz_hours").GetInt32()==96
                &&refreshed.GetProperty("entries")[0].GetProperty("before").GetProperty("quiz_hours").GetInt32()==204,
                "Refresh did not show reset as a new decision with its actual predecessor.");
            Require((await Read(login.Cookie,History("assessment",1))).GetProperty("entries").GetArrayLength()==0
                &&JsonElement.DeepEquals(refreshed,await Read(login.Cookie,History("assessment",2147483646))),
                "Valid edge cursors changed bounded HTTP history.");
            foreach(var kind in new[]{"calendar","cadence","assessment"})
            {
                var ownerView=await Read(login.Cookie,History(kind));
                var managerView=await Read(managerLogin.Cookie,History(kind));
                CheckProjection(ownerView,kind,true);CheckProjection(managerView,kind,false);
                var ownerRows=ownerView.GetProperty("entries").EnumerateArray().ToArray();
                var managerRows=managerView.GetProperty("entries").EnumerateArray().ToArray();
                Require(ownerRows.Length==managerRows.Length&&ownerRows.Zip(managerRows).All(pair=>
                    pair.First.GetProperty("revision").GetInt32()==pair.Second.GetProperty("revision").GetInt32()
                    &&JsonElement.DeepEquals(pair.First.GetProperty("before"),pair.Second.GetProperty("before"))
                    &&JsonElement.DeepEquals(pair.First.GetProperty("after"),pair.Second.GetProperty("after"))),
                    "Manager redaction changed the structured school decisions.");
                if(kind=="calendar")Require(ownerRows[0].GetProperty("after").GetProperty("not_before").GetDateTimeOffset()==past
                    &&ownerRows[0].GetProperty("reason").GetString()==calendar.Reason,
                    "Historical calendar dates or the saved reason were rejected.");
                if(kind=="cadence")Require(ownerRows[0].GetProperty("after").GetProperty("next_days").GetInt32()==10
                    &&ownerRows[0].GetProperty("after").GetProperty("practice_hours").GetInt32()==72,
                    "Cadence history lost the real API decision.");
                var otherScope=await Read(login.Cookie,path+"?kind="+kind+"&scope=U18");
                Require(otherScope.GetProperty("entries").GetArrayLength()==0,"History crossed into a different age-band stream.");
            }
            await database.WithSchoolHistoryMismatchedHeadAsync(seed,async()=>
            {
                await Read(login.Cookie,History("assessment"),503,"training_school_history_unavailable");
            });
            Require(await database.SchoolHistoryStateAsync()==beforeReads,
                "History reads or unavailable handling changed settings, evidence, assignments, assessments or notices.");
            await database.VerifyPopulatedSchoolHistoryRecoveryAsync(seed);
            Require(await database.SchoolHistoryStateAsync()==beforeReads
                &&JsonElement.DeepEquals(refreshed,await Read(login.Cookie,History("assessment"))),
                "Populated history recovery lost data or the actual restricted HTTP reader.");
            await Read(revokedLogin.Cookie,History("assessment"));
            await database.RevokeSchoolHistorySessionAsync(revoked,revokedLogin.Token);
            await Read(revokedLogin.Cookie,History("assessment",3),401,"not_authenticated");
            await database.ExpireSessionAsync(manager,managerLogin.Token);
            await Read(managerLogin.Cookie,History("calendar"),401,"not_authenticated");
        });
        foreach(var kind in new[]{"calendar","cadence","assessment"})
            Require((await Read(login.Cookie,History(kind))).GetProperty("latest_revision").GetInt32()==0,
                "The disposable history fixture left recorded decisions behind.");
        await database.RevokeOrganizationAsync(admin,"lefteria_fc_academy");
        await Read(login.Cookie,History("calendar"),403,"training_school_history_denied");
    }
}

internal sealed partial class WebAdminDatabaseFixture
{
    private const string SchoolHistorySignature="hub.admin_training_school_settings_history(text,text,text,integer)";
    internal sealed record SchoolHistoryDecision(string Kind,int Revision,JsonElement Values,string Reason,Guid RequestId);
    internal sealed class SchoolHistoryFixture(Account actor)
    {
        public Account Actor {get;}=actor;
        public List<SchoolHistoryDecision> Decisions {get;}=[];
        public SchoolHistoryDecision Track(string kind,int revision,JsonElement values,string reason)
        {
            if(kind is not ("calendar" or "cadence" or "assessment")||revision!=Decisions.Count(d=>d.Kind==kind)+1)
                throw new InvalidOperationException("Only the next exact synthetic history decision may be tracked.");
            var decision=new SchoolHistoryDecision(kind,revision,values.Clone(),reason,Guid.NewGuid());
            Decisions.Add(decision);return decision;
        }
    }
    private const string SchoolHistoryPristine="""
        SELECT (SELECT count(*)=1 FROM hub.training_school_calendar WHERE scope='U14' AND revision=0 AND mode='normal'
          AND not_before IS NULL AND reason IS NULL AND changed_by IS NULL AND changed_at IS NULL)
        AND (SELECT count(*)=1 FROM hub.training_school_cadence WHERE scope='U14' AND revision=0 AND next_days=7
          AND practice_hours=48 AND reason IS NULL AND changed_by IS NULL AND changed_at IS NULL)
        AND (SELECT count(*)=1 FROM hub.training_school_assessment WHERE scope='U14' AND revision=0 AND quiz_hours=96
          AND reason IS NULL AND changed_by IS NULL AND changed_at IS NULL)
        AND NOT EXISTS(SELECT 1 FROM hub.training_school_calendar_events WHERE scope='U14')
        AND NOT EXISTS(SELECT 1 FROM hub.training_school_cadence_events WHERE scope='U14')
        AND NOT EXISTS(SELECT 1 FROM hub.training_school_assessment_events WHERE scope='U14')
        """;
    private const string SchoolHistoryStateSql="""
        SELECT md5(jsonb_build_array(
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY scope) FROM hub.training_school_calendar r),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY scope) FROM hub.training_school_cadence r),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY scope) FROM hub.training_school_assessment r),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY scope,revision) FROM hub.training_school_calendar_events e),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY scope,revision) FROM hub.training_school_cadence_events e),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY scope,revision) FROM hub.training_school_assessment_events e),
          (SELECT jsonb_agg(to_jsonb(a) ORDER BY id) FROM hub.training_learner_units a),
          (SELECT jsonb_agg(to_jsonb(a) ORDER BY to_jsonb(a)::text) FROM hub.training_unit_assessments a),
          (SELECT jsonb_agg(to_jsonb(a) ORDER BY to_jsonb(a)::text) FROM hub.training_unit_lesson_completions a),
          (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_lesson_ready_notices n),
          (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_quiz_notice_queue n),
          (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_quiz_reminders n),
          (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_quiz_reminder_preferences n))::text)
        """;

    public async Task<string> SchoolHistoryStateAsync()
    {
        await using var con=await OwnerAsync();
        await using var command=new NpgsqlCommand(SchoolHistoryStateSql,con);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    public async Task WithSchoolSettingsHistoryAsync(Account actor,Func<SchoolHistoryFixture,Task> callback)
    {
        RequireOwned(actor);
        await using var con=await OwnerAsync();
        await using(var pristine=new NpgsqlCommand(SchoolHistoryPristine,con))
            if(await pristine.ExecuteScalarAsync() is not true)
                throw new InvalidOperationException("Refusing to overwrite pre-existing school decision history.");
        var seed=new SchoolHistoryFixture(actor);
        try { await callback(seed); }
        finally { await CleanupSchoolHistoryAsync(seed,con); }
    }

    public async Task SeedSchoolHistoryCalendarAsync(SchoolHistoryFixture seed,SchoolHistoryDecision decision,DateTimeOffset recorded)
    {
        RequireOwned(seed.Actor);
        if(decision.Kind!="calendar"||decision.Revision!=1||!seed.Decisions.Contains(decision)||recorded.Offset!=TimeSpan.Zero)
            throw new InvalidOperationException("Only the exact owned historical calendar decision may be seeded.");
        await using var con=await OwnerAsync();
        await using var tx=await con.BeginTransactionAsync();
        await using(var cmd=new NpgsqlCommand("""
            INSERT INTO hub.training_school_calendar_events(request_id,scope,revision,mode,not_before,reason,actor_id,recorded_at)
              SELECT @request,'U14',1,'not_before',@date,@reason,@actor,@recorded
              WHERE EXISTS(SELECT 1 FROM hub.training_school_calendar WHERE scope='U14' AND revision=0)
                AND NOT EXISTS(SELECT 1 FROM hub.training_school_calendar_events WHERE scope='U14');
            UPDATE hub.training_school_calendar SET revision=1,mode='not_before',not_before=@date,reason=@reason,
              changed_by=@actor,changed_at=@recorded WHERE scope='U14' AND revision=0
                AND EXISTS(SELECT 1 FROM hub.training_school_calendar_events WHERE request_id=@request AND actor_id=@actor)
            """,con,tx))
        {
            cmd.Parameters.AddWithValue("request",decision.RequestId);cmd.Parameters.AddWithValue("actor",seed.Actor.Id);
            cmd.Parameters.AddWithValue("date",decision.Values.GetProperty("not_before").GetDateTimeOffset().ToUniversalTime());
            cmd.Parameters.AddWithValue("reason",decision.Reason);cmd.Parameters.AddWithValue("recorded",recorded);
            if(await cmd.ExecuteNonQueryAsync()!=2)throw new InvalidOperationException("Historical calendar seed did not match the pristine owned scope.");
        }
        await tx.CommitAsync();
    }

    public async Task WithSchoolHistoryMismatchedHeadAsync(SchoolHistoryFixture seed,Func<Task> callback)
    {
        RequireOwned(seed.Actor);
        var decision=seed.Decisions.Last(d=>d.Kind=="assessment");
        if(decision.Revision!=28||decision.Values.GetProperty("quiz_hours").GetInt32()!=96)
            throw new InvalidOperationException("Unexpected synthetic history reset.");
        await using var con=await OwnerAsync();
        async Task Change(int from,int to)
        {
            await using var cmd=new NpgsqlCommand("""
                UPDATE hub.training_school_assessment SET quiz_hours=@to WHERE scope='U14'
                  AND revision=28 AND quiz_hours=@from AND changed_by=@actor AND reason=@reason
                  AND EXISTS(SELECT 1 FROM hub.training_school_assessment_events WHERE scope='U14' AND revision=28
                    AND request_id=@request AND actor_id=@actor AND quiz_hours=96 AND reason=@reason)
                """,con);
            cmd.Parameters.AddWithValue("to",to);cmd.Parameters.AddWithValue("from",from);
            cmd.Parameters.AddWithValue("actor",seed.Actor.Id);cmd.Parameters.AddWithValue("reason",decision.Reason);
            cmd.Parameters.AddWithValue("request",decision.RequestId);
            if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Refusing to change an unexpected school history head.");
        }
        await Change(96,120);
        try { await callback(); }
        finally { await Change(120,96); }
    }

    public async Task RevokeSchoolHistorySessionAsync(Account account,string token)
    {
        RequireOwned(account);
        await using var con=await OwnerAsync();
        await using var cmd=new NpgsqlCommand("""
            UPDATE identity.admin_sessions SET revoked_at=clock_timestamp()
              WHERE admin_account_id=@actor AND token_digest=@digest AND revoked_at IS NULL
            """,con);
        cmd.Parameters.AddWithValue("actor",account.Id);
        cmd.Parameters.AddWithValue("digest",Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.ASCII.GetBytes(token))).ToLowerInvariant());
        if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Session revocation did not match its exact owned account.");
    }

    public async Task VerifyPopulatedSchoolHistoryRecoveryAsync(SchoolHistoryFixture seed)
    {
        RequireOwned(seed.Actor);
        if(seed.Decisions.Count!=30)throw new InvalidOperationException("Recovery requires all populated synthetic history streams.");
        string webRole;
        await using(var restricted=await factory.Services.GetRequiredService<WebAdminConnections>().OpenAsync(CancellationToken.None))
        await using(var who=new NpgsqlCommand("SELECT current_user",restricted))webRole=(string)(await who.ExecuteScalarAsync())!;
        if(webRole==fixture.AdminUsername||webRole==fixture.AppUsername)
            throw new InvalidOperationException("History recovery requires the independently restricted WebAdmin role.");
        await using var con=await OwnerAsync();
        await using var tx=await con.BeginTransactionAsync();
        async Task<object?> Scalar(string sql)
        {
            await using var cmd=new NpgsqlCommand(sql,con,tx);
            cmd.Parameters.AddWithValue("signature",SchoolHistorySignature);cmd.Parameters.AddWithValue("web",webRole);
            cmd.Parameters.AddWithValue("mobile",fixture.AppUsername);
            return await cmd.ExecuteScalarAsync();
        }
        const string body="SELECT pg_get_functiondef(@signature::regprocedure)";
        const string acl="SELECT coalesce(proacl::text,'') FROM pg_proc WHERE oid=@signature::regprocedure";
        var original=await Scalar(body);var originalAcl=await Scalar(acl);var before=await Scalar(SchoolHistoryStateSql);
        async Task Migrate(bool down)
        {
            var migration=new TrainingSchoolSettingsHistory();
            foreach(var operation in down?migration.DownOperations:migration.UpOperations)
            {
                if(operation is not SqlOperation {SuppressTransaction:false} sql)
                    throw new InvalidOperationException("History recovery requires the actual transactional SQL migration operations.");
                await using var cmd=new NpgsqlCommand(sql.Sql,con,tx);
                await cmd.ExecuteNonQueryAsync();
            }
        }
        try
        {
            await Migrate(true);
            if(await Scalar("SELECT to_regprocedure(@signature) IS NULL") is not true||!Equals(before,await Scalar(SchoolHistoryStateSql)))
                throw new InvalidOperationException("Dropping the reader changed populated school decision evidence.");
            await Migrate(false);
            await using(var timing=new NpgsqlCommand(PlayerXTimingRecovery.HistoryOnly(),con,tx))
                await timing.ExecuteNonQueryAsync();
            if(!Equals(original,await Scalar(body))||await Scalar("""
                SELECT NOT has_function_privilege(@web,@signature,'EXECUTE')
                  AND NOT has_function_privilege(@mobile,@signature,'EXECUTE')
                  AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                    coalesce(p.proacl,acldefault('f',p.proowner))) a
                    WHERE p.oid=@signature::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE')
                """) is not true)throw new InvalidOperationException("Reader reapplication changed its body or granted unintended execution.");
            await using(var grant=new NpgsqlCommand("GRANT EXECUTE ON FUNCTION "+SchoolHistorySignature+" TO "+
                new NpgsqlCommandBuilder().QuoteIdentifier(webRole),con,tx))await grant.ExecuteNonQueryAsync();
            if(!Equals(originalAcl,await Scalar(acl))||!Equals(before,await Scalar(SchoolHistoryStateSql))||await Scalar("""
                SELECT has_function_privilege(@web,@signature,'EXECUTE')
                  AND NOT has_function_privilege(@mobile,@signature,'EXECUTE')
                  AND NOT EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(
                    coalesce(p.proacl,acldefault('f',p.proowner))) a
                    WHERE p.oid=@signature::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE')
                """) is not true)throw new InvalidOperationException("Populated history recovery failed to restore exact grants or preserve data.");
        }
        finally { await tx.RollbackAsync(); }
    }

    private async Task CleanupSchoolHistoryAsync(SchoolHistoryFixture seed,NpgsqlConnection con)
    {
        RequireOwned(seed.Actor);
        await using var tx=await con.BeginTransactionAsync();
        foreach(var kind in new[]{"calendar","cadence","assessment"})
        {
            // These identifiers are a closed local list, never request input.
            var table="hub.training_school_"+kind;
            var values=kind switch
            {
                "calendar"=>"jsonb_build_object('mode',mode,'not_before',not_before)",
                "cadence"=>"jsonb_build_object('next_days',next_days,'practice_hours',practice_hours)",
                _=>"jsonb_build_object('quiz_hours',quiz_hours)"
            };
            var expected=seed.Decisions.Where(d=>d.Kind==kind).ToArray();
            var actual=new List<(SchoolHistoryDecision Decision,DateTimeOffset Recorded)>();
            int revision;JsonElement current;string? reason;Guid? actor;DateTimeOffset? changed;
            await using(var cmd=new NpgsqlCommand("SELECT revision,"+values+"::text,reason,changed_by,changed_at FROM "+table+
                " WHERE scope='U14' FOR UPDATE",con,tx))
            await using(var reader=await cmd.ExecuteReaderAsync())
            {
                if(!await reader.ReadAsync())throw new InvalidOperationException("Missing school rule during owned cleanup.");
                using var value=JsonDocument.Parse(reader.GetString(1));
                revision=reader.GetInt32(0);current=value.RootElement.Clone();
                reason=reader.IsDBNull(2)?null:reader.GetString(2);actor=reader.IsDBNull(3)?null:reader.GetGuid(3);
                changed=reader.IsDBNull(4)?null:reader.GetFieldValue<DateTimeOffset>(4).ToUniversalTime();
            }
            await using(var cmd=new NpgsqlCommand("SELECT request_id,revision,"+values+"::text,reason,actor_id,recorded_at FROM "+table+
                "_events WHERE scope='U14' ORDER BY revision",con,tx))
            await using(var reader=await cmd.ExecuteReaderAsync())
            {
                while(await reader.ReadAsync())
                {
                    var index=actual.Count;
                    using var value=JsonDocument.Parse(reader.GetString(2));
                    if(index>=expected.Length||reader.GetGuid(0)!=expected[index].RequestId||reader.GetInt32(1)!=expected[index].Revision
                        ||reader.GetInt32(1)!=index+1||reader.GetString(3)!=expected[index].Reason||reader.GetGuid(4)!=seed.Actor.Id
                        ||!SameSchoolHistoryValues(kind,value.RootElement,expected[index].Values))
                        throw new InvalidOperationException("Unexpected school decision evidence; refusing cleanup.");
                    actual.Add((expected[index],reader.GetFieldValue<DateTimeOffset>(5).ToUniversalTime()));
                }
            }
            if(actual.Count==0)
            {
                if(revision!=0||reason is not null||actor is not null||changed is not null)
                    throw new InvalidOperationException("Unexpected school rule without owned events; refusing cleanup.");
                continue;
            }
            var last=actual[^1];
            if(revision!=actual.Count||actor!=seed.Actor.Id||reason!=last.Decision.Reason||changed!=last.Recorded
                ||!SameSchoolHistoryValues(kind,current,last.Decision.Values))
                throw new InvalidOperationException("Current school rule does not match the owned event head; refusing cleanup.");
            var trigger="training_school_"+kind+"_event_immutable";
            await using(var disable=new NpgsqlCommand("ALTER TABLE "+table+"_events DISABLE TRIGGER "+trigger,con,tx))
                await disable.ExecuteNonQueryAsync();
            foreach(var row in actual)
            {
                var predicate=kind switch
                {
                    "calendar"=>"mode=@mode AND not_before IS NOT DISTINCT FROM @date",
                    "cadence"=>"next_days=@days AND practice_hours=@practice",
                    _=>"quiz_hours=@hours"
                };
                await using var delete=new NpgsqlCommand("DELETE FROM "+table+"_events WHERE scope='U14' AND request_id=@request"+
                    " AND revision=@revision AND actor_id=@actor AND reason=@reason AND recorded_at=@recorded AND "+predicate,con,tx);
                delete.Parameters.AddWithValue("request",row.Decision.RequestId);delete.Parameters.AddWithValue("revision",row.Decision.Revision);
                delete.Parameters.AddWithValue("actor",seed.Actor.Id);delete.Parameters.AddWithValue("reason",row.Decision.Reason);
                delete.Parameters.AddWithValue("recorded",row.Recorded);
                if(kind=="calendar")
                {
                    delete.Parameters.AddWithValue("mode",row.Decision.Values.GetProperty("mode").GetString()!);
                    delete.Parameters.Add("date",NpgsqlDbType.TimestampTz).Value=row.Decision.Values.GetProperty("not_before").ValueKind==JsonValueKind.Null
                        ?DBNull.Value:row.Decision.Values.GetProperty("not_before").GetDateTimeOffset().ToUniversalTime();
                }
                else if(kind=="cadence")
                {
                    delete.Parameters.AddWithValue("days",row.Decision.Values.GetProperty("next_days").GetInt32());
                    delete.Parameters.AddWithValue("practice",row.Decision.Values.GetProperty("practice_hours").GetInt32());
                }
                else delete.Parameters.AddWithValue("hours",row.Decision.Values.GetProperty("quiz_hours").GetInt32());
                if(await delete.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Cleanup did not match its exact synthetic school decision.");
            }
            await using(var enable=new NpgsqlCommand("ALTER TABLE "+table+"_events ENABLE TRIGGER "+trigger,con,tx))
                await enable.ExecuteNonQueryAsync();
            var defaults=kind switch{"calendar"=>"mode='normal',not_before=NULL","cadence"=>"next_days=7,practice_hours=48",_=>"quiz_hours=96"};
            await using(var reset=new NpgsqlCommand("UPDATE "+table+" SET revision=0,"+defaults+
                ",reason=NULL,changed_by=NULL,changed_at=NULL WHERE scope='U14' AND revision=@revision"+
                " AND changed_by=@actor AND reason=@reason AND changed_at=@changed",con,tx))
            {
                reset.Parameters.AddWithValue("revision",revision);reset.Parameters.AddWithValue("actor",seed.Actor.Id);
                reset.Parameters.AddWithValue("reason",last.Decision.Reason);reset.Parameters.AddWithValue("changed",last.Recorded);
                if(await reset.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Cleanup did not match its exact synthetic school rule.");
            }
        }
        await using(var pristine=new NpgsqlCommand(SchoolHistoryPristine,con,tx))
            if(await pristine.ExecuteScalarAsync() is not true)throw new InvalidOperationException("History fixture failed to restore pristine rules.");
        await tx.CommitAsync();
    }

    private static bool SameSchoolHistoryValues(string kind,JsonElement first,JsonElement second)
    {
        if(kind!="calendar")return JsonElement.DeepEquals(first,second);
        if(first.GetProperty("mode").GetString()!=second.GetProperty("mode").GetString())return false;
        var a=first.GetProperty("not_before");var b=second.GetProperty("not_before");
        return a.ValueKind==JsonValueKind.Null?b.ValueKind==JsonValueKind.Null:
            b.ValueKind==JsonValueKind.String&&a.GetDateTimeOffset()==b.GetDateTimeOffset();
    }
}
