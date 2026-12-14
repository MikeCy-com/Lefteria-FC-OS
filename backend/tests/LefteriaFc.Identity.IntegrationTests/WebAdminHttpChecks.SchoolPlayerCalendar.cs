using System.Globalization;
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
    private async Task SchoolPlayerCalendarBoundaryAsync()
    {
        const string path="/api/admin/hub/players/";
        const string invalid="training_school_player_calendar_invalid";
        const string denied="training_school_player_calendar_denied";
        const string conflict="training_school_player_calendar_conflict";
        using var client=Client();
        var admin=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc_academy"]);
        var manager=await database.SeedAsync(role:"manager",organizations:["lefteria_fc_academy"]);
        var clubOnly=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc"]);
        var editor=await database.SeedAsync(role:"editor",organizations:["lefteria_fc_academy"]);
        var coach=await database.SeedAsync(role:"coach",organizations:["lefteria_fc_academy"]);
        var secondAdmin=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc_academy"]);
        var login=await LoginAsync(client,admin);
        var secondLogin=await LoginAsync(client,secondAdmin);
        var deniedCookies=new[]{(await LoginAsync(client,manager)).Cookie,(await LoginAsync(client,clubOnly)).Cookie,
            (await LoginAsync(client,editor)).Cookie,(await LoginAsync(client,coach)).Cookie};
        var audience=await database.SeedAudienceAsync();
        WebAdminDatabaseFixture.AnnouncementTerritoryFixture? topology=null;
        var requests=new Dictionary<Guid,WebAdminDatabaseFixture.SchoolPlayerCalendarDecision>();
        var config=factory.Services.GetRequiredService<IConfiguration>();
        string[] flags=["TrainingHub:Player360ProgressEnabled","TrainingHub:EducationalAchievementsEnabled",
            "TrainingHub:DeliveryEnabled","TrainingHub:EnrollmentEnabled"];
        var previous=flags.Select(key=>config[key]).ToArray();
        Dictionary<string,object?> Body(int revision=0,string mode="paused",string? date=null,
            string reason="Synthetic player lesson decision",Guid? requestId=null,bool confirmed=true,string? player=null)
        {
            var id=requestId??Guid.NewGuid();
            requests.TryAdd(id,new(player??audience.Player(4),revision+1,mode,date,reason));
            return new(){["expected_revision"]=revision,["mode"]=mode,
                ["not_before_local"]=date,["reason"]=reason,["request_id"]=id,["confirmed"]=confirmed};
        }
        string Target(string player)=>path+Uri.EscapeDataString(player)+"/school-calendar";
        async Task<JsonElement> Read(string? cookie,string target,int status=200,string? code=null)
        {
            using var response=cookie is null?await client.GetAsync(target):await GetAsync(client,target,cookie);
            var result=await ExpectJsonAsync(response,status,code);
            if(status==200)Require(response.Headers.CacheControl is {NoStore:true,Private:true},
                "Player decisions must not enter shared or browser caches.");
            if(status!=200)Require(result.EnumerateObject().Count()==2&&!result.TryGetProperty("rule",out _),
                "A failed personal-calendar read exposed a private rule.");
            return result;
        }
        async Task<JsonElement> Send(string? cookie,object body,int status=200,string? code=null,
            string? target=null,bool foreignOrigin=false)
        {
            using var request=Mutation(target??Target(audience.Player(4)),JsonContent.Create(body));
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            if(foreignOrigin){request.Headers.Remove("Origin");request.Headers.Add("Origin","https://foreign-fixture.invalid");}
            using var response=await client.SendAsync(request);
            if(status==200)Require(response.Headers.CacheControl is {NoStore:true,Private:true},
                "Saved individual decisions must remain private and uncacheable.");
            return await ExpectJsonAsync(response,status,code);
        }
        static JsonElement Rule(JsonElement result)=>result.GetProperty("rule");
        static void Projection(JsonElement result,string group,int revision,string mode)
        {
            var rule=Rule(result);
            Require(result.EnumerateObject().Select(p=>p.Name).Order().SequenceEqual(
                new[]{"can_edit","evaluated_at","organization_id","rule"})&&
                result.GetProperty("organization_id").GetString()=="lefteria_fc_academy"&&result.GetProperty("can_edit").GetBoolean()&&
                result.GetProperty("evaluated_at").GetDateTimeOffset().Offset==TimeSpan.Zero&&
                result.GetProperty("evaluated_at").GetDateTimeOffset()<=DateTimeOffset.UtcNow.AddSeconds(5)&&
                rule.EnumerateObject().Select(p=>p.Name).Order().SequenceEqual(
                    new[]{"changed_at","mode","not_before","not_before_local","player_id","reason","revision"})&&
                rule.GetProperty("player_id").GetString()==group&&rule.GetProperty("revision").GetInt32()==revision&&
                rule.GetProperty("mode").GetString()==mode,
                "Player settings exposed private identities/counts or changed their exact selected-player projection.");
        }
        try
        {
            topology=await database.SeedAnnouncementTerritoriesAsync(audience,manager);
            foreach(var key in flags)config[key]="false";
            var nativeBefore=await database.PlayerUnitTimingStateAsync();
            await Read(null,Target(audience.Player(4)),401,"not_authenticated");
            await Send(null,Body(),401,"not_authenticated");
            var initial=await Read(login.Cookie,Target(audience.Player(4)));
            Projection(initial,audience.Player(4),0,"normal");
            Require(new[]{"not_before","not_before_local","reason","changed_at"}.All(k=>Rule(initial).GetProperty(k).ValueKind==JsonValueKind.Null),
                "An absent player rule must project an unwritten default.");
            var pristine=await database.SchoolPlayerCalendarStateAsync(audience,admin);
            await database.VerifySchoolPlayerCalendarRuntimeAsync();
            foreach(var cookie in deniedCookies)
            {
                await Read(cookie,Target(audience.Player(4)),403,denied);
                await Send(cookie,Body(),403,denied);
            }
            foreach(var target in new[]{Target(audience.Player(4))+"?player_id="+audience.Player(4),
                Target(audience.Player(4))+"?organization_id=lefteria_fc",Target(audience.Player(4))+"?x=1&x=2",
                Target(" "+audience.Player(4)),Target(audience.Player(4)+" "),Target("bad\nvalue"),Target(new string('x',129))})
            {
                await Read(login.Cookie,target,422,invalid);
                await Send(login.Cookie,Body(),422,invalid,target:target);
            }
            foreach(var group in new[]{audience.Player(1),audience.Player(5),"missing-"+Guid.NewGuid().ToString("N")})
            {
                await Read(login.Cookie,Target(group),403,denied);
                await Send(login.Cookie,Body(),403,denied,target:Target(group));
            }
            foreach(var streamed in new[]{false,true})
            {
                using var request=new HttpRequestMessage(HttpMethod.Get,Target(audience.Player(4))){
                    Content=streamed?new UnknownLengthJsonContent(Encoding.UTF8.GetBytes("{}")):
                        new StringContent("{}",Encoding.UTF8,"application/json")};
                request.Headers.Add("Cookie",login.Cookie);if(streamed)request.Headers.TransferEncodingChunked=true;
                using var response=await client.SendAsync(request);await ExpectJsonAsync(response,422,invalid);
            }
            using(var request=Mutation(Target(audience.Player(4)),JsonContent.Create(new{})))
            {
                request.Method=HttpMethod.Put;
                request.Headers.Add("Cookie",login.Cookie);
                using var response=await client.SendAsync(request);await ExpectStatusAsync(response,405);
            }
            await Send(login.Cookie,Body(),403,"request_origin_denied",foreignOrigin:true);
            await Send(login.Cookie,Body(),422,invalid,target:Target(audience.Player(4))+"?x=1");
            foreach(var body in new[]{Body(confirmed:false),Body(revision:-1),Body(revision:2147483646),
                Body(mode:"unknown"),Body(reason:"short"),Body(reason:" padded reason "),Body(reason:"control\nreason"),
                Body(reason:new string('x',251)),
                Body(requestId:Guid.Empty),Body(mode:"normal",date:"2027-01-01T12:00"),Body(mode:"not_before")})
                await Send(login.Cookie,body,422,invalid);
            foreach(var date in new[]{"2027-03-28T03:30","2027-10-31T03:30","2027-02-30T12:00",
                DateTime.UtcNow.AddDays(-2).ToString("yyyy-MM-dd'T'12:00",CultureInfo.InvariantCulture),
                DateTime.UtcNow.AddDays(732).ToString("yyyy-MM-dd'T'12:00",CultureInfo.InvariantCulture)})
                await Send(login.Cookie,Body(mode:"not_before",date:date),422,invalid);
            var extra=Body();extra["organization_id"]="lefteria_fc_academy";
            await Send(login.Cookie,extra,422,invalid);
            var alternatePlayer=Body();alternatePlayer["player_id"]=audience.Player(6);
            await Send(login.Cookie,alternatePlayer,422,invalid);
            var duplicate=JsonSerializer.Serialize(Body());duplicate=duplicate[..^1]+",\"confirmed\":true}";
            foreach(var (content,status,code) in new[]{(new StringContent(duplicate,Encoding.UTF8,"application/json"),422,invalid),
                (new StringContent(new string('x',4096),Encoding.UTF8,"application/json"),422,invalid),
                (new StringContent("{}",Encoding.UTF8,"text/plain"),415,"json_required")})
            {
                using var request=Mutation(Target(audience.Player(4)),content);request.Headers.Add("Cookie",login.Cookie);
                using var response=await client.SendAsync(request);await ExpectJsonAsync(response,status,code);
            }
            Require(pristine==await database.SchoolPlayerCalendarStateAsync(audience,admin),
                "Reads or rejected player decisions wrote rule, evidence or audit state.");
            Require(nativeBefore==await database.PlayerUnitTimingStateAsync(),
                "Configuration reads or denied requests changed native learning or source settings.");

            var pause=Body();
            var saved=await Send(login.Cookie,pause);Projection(saved,audience.Player(4),1,"paused");
            var firstState=await database.SchoolPlayerCalendarStateAsync(audience,admin);
            using(var state=JsonDocument.Parse(firstState))Require(state.RootElement.GetProperty("rules").GetArrayLength()==1&&
                state.RootElement.GetProperty("events").GetArrayLength()==1&&state.RootElement.GetProperty("audit_count").GetInt32()==1,
                "A successful HTTP pause must atomically record exactly one decision and audit.");
            Require(JsonElement.DeepEquals(Rule(saved),Rule(await Read(login.Cookie,Target(audience.Player(4)))))&&
                JsonElement.DeepEquals(Rule(saved),Rule(await Send(login.Cookie,pause))),
                "Saved readback and exact request retry disagreed with the persisted decision.");
            var altered=new Dictionary<string,object?>(pause){["reason"]="Different retry reason"};
            await Send(login.Cookie,altered,409,conflict);
            await Send(secondLogin.Cookie,pause,409,conflict);
            await Send(login.Cookie,Body(),409,conflict);
            Require(firstState==await database.SchoolPlayerCalendarStateAsync(audience,admin),
                "A replay or stale writer duplicated or changed saved evidence.");
            Projection(await Read(login.Cookie,Target(audience.Player(6))),audience.Player(6),0,"normal");
            Require(nativeBefore==await database.PlayerUnitTimingStateAsync(),
                "A confirmed pre-enrollment restriction created learning, changed pins or enabled release.");
            foreach(var key in flags)config[key]="true";
            foreach(var key in flags)
            {
                config[key]="false";
                await Read(login.Cookie,path+Uri.EscapeDataString(audience.Player(4))+"/training-progress",503,"training_progress_disabled");
                Projection(await Read(login.Cookie,Target(audience.Player(4))),audience.Player(4),1,"paused");
                config[key]="true";
            }
            await Read(login.Cookie,path+Uri.EscapeDataString(audience.Player(4))+"/training-progress",503,"training_progress_unavailable");
            Projection(await Read(login.Cookie,Target(audience.Player(7))),audience.Player(7),0,"normal");
            Projection(await Send(login.Cookie,Body(player:audience.Player(7)),target:Target(audience.Player(7))),audience.Player(7),1,"paused");
            Projection(await Send(login.Cookie,Body(revision:1,mode:"normal",player:audience.Player(7)),target:Target(audience.Player(7))),
                audience.Player(7),2,"normal");

            var local=DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-dd'T'12:00",CultureInfo.InvariantCulture);
            var scheduled=await Send(login.Cookie,Body(revision:1,mode:"not_before",date:local));
            Projection(scheduled,audience.Player(4),2,"not_before");
            var cyprus=TimeZoneInfo.FindSystemTimeZoneById("Asia/Nicosia");
            var civil=DateTime.SpecifyKind(DateTime.ParseExact(local,"yyyy-MM-dd'T'HH:mm",CultureInfo.InvariantCulture),DateTimeKind.Unspecified);
            Require(Rule(scheduled).GetProperty("not_before_local").GetString()==local&&
                Rule(scheduled).GetProperty("not_before").GetDateTimeOffset()==new DateTimeOffset(civil,cyprus.GetUtcOffset(civil)).ToUniversalTime(),
                "Cyprus civil scheduling did not preserve the exact saved instant.");
            await database.RenameAndRelocateSchoolPlayerAsync(audience);
            Require(JsonElement.DeepEquals(Rule(scheduled),Rule(await Read(login.Cookie,Target(audience.Player(4))))),
                "Player rename, position or group change dropped the saved restriction.");
            await database.WithSchoolPlayerDeliveryReleaseAsync(admin,async()=>
            {
                var progressPath=path+Uri.EscapeDataString(audience.Player(4))+"/training-progress";
                Require((await Read(login.Cookie,progressPath)).GetProperty("status").GetString()=="not_enrolled",
                    "Personal configuration unexpectedly enrolled the player.");
                await database.SetAnnouncementSiteActiveAsync(topology.SecondLocation,false);
                try
                {
                    await Read(login.Cookie,progressPath,403,"training_progress_denied");
                    Require(JsonElement.DeepEquals(Rule(scheduled),Rule(await Read(login.Cookie,Target(audience.Player(4))))),
                        "A progress-only geography denial hid the independently authorized calendar.");
                    var reset=await Send(login.Cookie,Body(revision:2,mode:"normal",reason:"Resume additional player scheduling"));
                    Projection(reset,audience.Player(4),3,"normal");
                    Require(Rule(reset).GetProperty("not_before").ValueKind==JsonValueKind.Null&&
                        JsonElement.DeepEquals(Rule(reset),Rule(await Read(login.Cookie,Target(audience.Player(4))))),
                        "The authorized personal rule could not be reset with inactive group geography.");
                }
                finally { await database.SetAnnouncementSiteActiveAsync(topology.SecondLocation,true); }
                Require((await Read(login.Cookie,progressPath)).GetProperty("status").GetString()=="not_enrolled",
                    "Calendar reset changed the independent learning state.");
            });
            Require(nativeBefore==await database.PlayerUnitTimingStateAsync(),
                "Calendar configuration changed enrollment, delivery, source content or recorded learning.");
            foreach(var state in new[]{"inactive","archived","transferred"})
                await database.WithSchoolPlayerStatusAsync(audience,state,async()=>
                {
                    await Read(login.Cookie,Target(audience.Player(4)),403,denied);
                    await Send(login.Cookie,Body(revision:3),403,denied);
                });

            var historicRequest=Guid.NewGuid();
            var past=new DateTimeOffset(DateTime.UtcNow.Date.AddDays(-2).AddHours(12),TimeSpan.Zero);
            var pastLocal=TimeZoneInfo.ConvertTime(past,cyprus).ToString("yyyy-MM-dd'T'HH:mm",CultureInfo.InvariantCulture);
            var historicBody=Body(mode:"not_before",date:pastLocal,reason:"Synthetic historical player decision",
                requestId:historicRequest,player:audience.Player(6));
            await database.SeedHistoricalSchoolPlayerAsync(audience,admin,historicRequest,past);
            var historic=await Read(login.Cookie,Target(audience.Player(6)));Projection(historic,audience.Player(6),1,"not_before");
            Require(Rule(historic).GetProperty("not_before").GetDateTimeOffset()==past&&
                Rule(historic).GetProperty("not_before_local").GetString()==TimeZoneInfo.ConvertTime(past,cyprus).ToString("yyyy-MM-dd'T'HH:mm",CultureInfo.InvariantCulture),
                "An elapsed saved player date became unreadable or was silently cleared.");
            Require(JsonElement.DeepEquals(Rule(historic),Rule(await Send(login.Cookie,historicBody,target:Target(audience.Player(6))))),
                "An exact historical request replay was rejected because its saved date elapsed.");
            var completed=await database.SchoolPlayerCalendarStateAsync(audience,admin);
            await database.VerifyPopulatedSchoolPlayerRecoveryAsync();
            Require(completed==await database.SchoolPlayerCalendarStateAsync(audience,admin),
                "A refused destructive rollback altered populated decisions.");
            await database.RevokeSchoolHistorySessionAsync(secondAdmin,secondLogin.Token);
            await Read(secondLogin.Cookie,Target(audience.Player(4)),401,"not_authenticated");
            await Send(secondLogin.Cookie,pause,401,"not_authenticated");
            await database.RevokeOrganizationAsync(admin,"lefteria_fc_academy");
            await Read(login.Cookie,Target(audience.Player(4)),403,denied);
            await Send(login.Cookie,pause,403,denied);
            await database.ExpireSessionAsync(admin,login.Token);
            await Read(login.Cookie,Target(audience.Player(4)),401,"not_authenticated");
            await Send(login.Cookie,pause,401,"not_authenticated");
            Require(completed==await database.SchoolPlayerCalendarStateAsync(audience,admin),
                "Revoked or expired access changed player decisions through a replay.");
        }
        finally
        {
            for(var i=0;i<flags.Length;i++)config[flags[i]]=previous[i];
            await database.CleanupSchoolPlayerCalendarAsync(audience,admin,requests);
            if(topology is not null)await database.CleanupAnnouncementTerritoriesAsync(manager,topology);
            await database.CleanupAudienceAsync(audience);
        }
    }
}

internal sealed partial class WebAdminDatabaseFixture
{
    internal sealed record SchoolPlayerCalendarDecision(string Player,int Revision,string Mode,string? LocalDate,string Reason);
    private void RequireSchoolPlayerFixture(AudienceFixture audience,Account actor)
    {
        RequireOwned(actor);
        if(audience!=currentAudience)throw new InvalidOperationException("Unknown synthetic player calendar audience.");
    }

    public async Task VerifySchoolPlayerCalendarRuntimeAsync()
    {
        await using var con=await factory.Services.GetRequiredService<WebAdminConnections>().OpenAsync(CancellationToken.None);
        foreach(var sql in new[]{"SELECT * FROM hub.training_school_player_calendar",
            "SELECT * FROM hub.training_school_player_calendar_events",
            "DELETE FROM hub.training_school_player_calendar WHERE false",
            "SELECT hub.training_school_player_release_permitted('00000000-0000-0000-0000-000000000001'::uuid,false)"})
        {
            try
            {
                await using var cmd=new NpgsqlCommand(sql,con);await cmd.ExecuteNonQueryAsync();
                throw new InvalidOperationException("WebAdmin accessed raw personal-calendar data or its internal predicate.");
            }
            catch(PostgresException e)when(e.SqlState=="42501") { }
        }
    }

    public async Task WithSchoolPlayerDeliveryReleaseAsync(Account actor,Func<Task> callback)
    {
        RequireOwned(actor);string evidence;
        await using(var con=await OwnerAsync())
        await using(var tx=await con.BeginTransactionAsync())
        {
            await using var cmd=new NpgsqlCommand("""
                LOCK TABLE hub.training_delivery_release IN SHARE ROW EXCLUSIVE MODE;
                DO $guard$ BEGIN
                  IF EXISTS(SELECT 1 FROM hub.training_delivery_release) THEN
                    RAISE EXCEPTION 'owned_player_calendar_release_fixture_requires_empty_state'; END IF;
                END $guard$;
                INSERT INTO hub.training_delivery_release AS r(singleton,approved_by,enabled,quiz_notices_enabled)
                  VALUES(true,@actor,true,true) RETURNING to_jsonb(r)::text
                """,con,tx);
            cmd.Parameters.AddWithValue("actor",actor.Id);evidence=(string)(await cmd.ExecuteScalarAsync())!;
            await tx.CommitAsync();
        }
        try { await callback(); }
        finally
        {
            await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
            await using var cmd=new NpgsqlCommand("""
                DELETE FROM hub.training_delivery_release r WHERE singleton AND approved_by=@actor
                  AND to_jsonb(r)=@evidence::jsonb
                """,con,tx);
            cmd.Parameters.AddWithValue("actor",actor.Id);cmd.Parameters.AddWithValue("evidence",evidence);
            if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Unexpected release decision; refusing synthetic release cleanup.");
            await tx.CommitAsync();
        }
    }

    public async Task WithSchoolPlayerStatusAsync(AudienceFixture audience,string state,Func<Task> callback)
    {
        if(audience!=currentAudience||state is not ("inactive" or "archived" or "transferred"))
            throw new InvalidOperationException("Unknown personal-calendar status fixture.");
        var column=state=="inactive"?"is_active":state=="archived"?"is_archived":"is_transferred";
        var prior=state=="inactive";
        async Task Change(bool hold)
        {
            await using var con=await OwnerAsync();
            await using var cmd=new NpgsqlCommand("UPDATE club.players SET "+column+"=@next WHERE organization_id='lefteria_fc_academy' AND id=@player AND "+column+"=@previous",con);
            cmd.Parameters.AddWithValue("player",audience.Player(4));
            cmd.Parameters.AddWithValue("next",hold?!prior:prior);cmd.Parameters.AddWithValue("previous",hold?prior:!prior);
            if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Player status no longer matches the exact owned fixture.");
        }
        await Change(true);
        try { await callback(); }
        finally { await Change(false); }
    }

    public async Task<string> SchoolPlayerCalendarStateAsync(AudienceFixture audience,Account actor)
    {
        RequireSchoolPlayerFixture(audience,actor);
        await using var con=await OwnerAsync();
        await using var cmd=new NpgsqlCommand("""
            SELECT jsonb_build_object(
              'rules',(SELECT coalesce(jsonb_agg(to_jsonb(r) ORDER BY player_id),'[]') FROM hub.training_school_player_calendar r WHERE player_id=ANY(@players)),
              'events',(SELECT coalesce(jsonb_agg(to_jsonb(e) ORDER BY player_id,revision),'[]') FROM hub.training_school_player_calendar_events e WHERE player_id=ANY(@players)),
              'audit_count',(SELECT count(*) FROM audit.security_events WHERE actor_identity_id=@actor
                AND actor_realm='admin' AND action='admin.training.school_player_calendar.save'))::text
            """,con);
        cmd.Parameters.AddWithValue("players",new[]{audience.Player(4),audience.Player(6),audience.Player(7)});cmd.Parameters.AddWithValue("actor",actor.Id);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    public async Task RenameAndRelocateSchoolPlayerAsync(AudienceFixture audience)
    {
        if(audience!=currentAudience)throw new InvalidOperationException("Unknown owned player fixture.");
        await using var con=await OwnerAsync();
        await using var cmd=new NpgsqlCommand("""
            UPDATE club.players SET name='Renamed synthetic Academy player',position='Defender',primary_academy_group_id=@next
              WHERE organization_id='lefteria_fc_academy' AND id=@player AND name='Private synthetic roster child 4'
                AND position='Midfielder' AND primary_academy_group_id=@previous AND is_active AND NOT is_archived AND NOT is_transferred
            """,con);
        cmd.Parameters.AddWithValue("player",audience.Player(4));cmd.Parameters.AddWithValue("previous",audience.Group1);
        cmd.Parameters.AddWithValue("next",audience.Group2);
        if(await cmd.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Expected exactly the owned active Academy player.");
    }

    public async Task<DateTimeOffset> SeedHistoricalSchoolPlayerAsync(AudienceFixture audience,Account actor,Guid request,DateTimeOffset past)
    {
        RequireSchoolPlayerFixture(audience,actor);
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await using var cmd=new NpgsqlCommand("""
            INSERT INTO hub.training_school_player_calendar(player_id,revision,mode,not_before,reason,changed_by,changed_at)
              VALUES(@player,1,'not_before',@past,'Synthetic historical player decision',@actor,@recorded);
            INSERT INTO hub.training_school_player_calendar_events(request_id,player_id,revision,mode,not_before,reason,actor_id,recorded_at)
              VALUES(@request,@player,1,'not_before',@past,'Synthetic historical player decision',@actor,@recorded)
            """,con,tx);
        cmd.Parameters.AddWithValue("player",audience.Player(6));cmd.Parameters.AddWithValue("actor",actor.Id);
        cmd.Parameters.AddWithValue("request",request);cmd.Parameters.AddWithValue("past",past);cmd.Parameters.AddWithValue("recorded",past.AddDays(-2));
        if(await cmd.ExecuteNonQueryAsync()!=2)throw new InvalidOperationException("Historical player fixture did not seed its exact two rows.");
        await tx.CommitAsync();return past;
    }

    public async Task VerifyPopulatedSchoolPlayerRecoveryAsync()
    {
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        try
        {
            foreach(var operation in new TrainingSchoolPlayerCalendar().DownOperations)
            {
                if(operation is not SqlOperation {SuppressTransaction:false} sql)
                    throw new InvalidOperationException("Player recovery must execute the real transactional migration.");
                await using var cmd=new NpgsqlCommand(sql.Sql,con,tx);await cmd.ExecuteNonQueryAsync();
            }
            throw new InvalidOperationException("Populated player decisions were destructively downgraded.");
        }
        catch(PostgresException e)when(e.SqlState=="P0001"&&e.MessageText=="training_school_player_calendar_history_requires_forward_recovery") { }
        finally { await tx.RollbackAsync(); }
    }

    public async Task CleanupSchoolPlayerCalendarAsync(AudienceFixture audience,Account actor,IReadOnlyDictionary<Guid,SchoolPlayerCalendarDecision> requests)
    {
        RequireSchoolPlayerFixture(audience,actor);
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await using(var gate=new NpgsqlCommand("""
            LOCK TABLE hub.training_school_player_calendar,hub.training_school_player_calendar_events IN SHARE ROW EXCLUSIVE MODE;
            SELECT NOT EXISTS(SELECT 1 FROM hub.training_school_player_calendar r WHERE player_id=ANY(@players)
              AND (changed_by<>@actor OR NOT EXISTS(SELECT 1 FROM hub.training_school_player_calendar_events e
                WHERE e.player_id=r.player_id AND e.revision=r.revision AND e.actor_id=r.changed_by
                  AND e.mode=r.mode AND e.not_before IS NOT DISTINCT FROM r.not_before
                  AND e.reason=r.reason AND e.recorded_at=r.changed_at)))
              AND NOT EXISTS(SELECT 1 FROM hub.training_school_player_calendar_events WHERE player_id=ANY(@players)
                AND (actor_id<>@actor OR NOT(request_id=ANY(@requests))))
              AND NOT EXISTS(SELECT 1 FROM audit.security_events a WHERE a.actor_realm='admin'
                AND a.actor_identity_id=@actor AND a.action='admin.training.school_player_calendar.save'
                AND (a.organization_id<>'lefteria_fc_academy' OR a.outcome<>'succeeded'
                  OR a.reason_code<>'prospective_native_player_lesson_calendar'
                  OR NOT EXISTS(SELECT 1 FROM hub.training_school_player_calendar_events e
                    WHERE e.player_id=ANY(@players) AND e.actor_id=@actor AND e.recorded_at=a.occurred_at
                      AND e.request_id=ANY(@requests))))
            """,con,tx))
        {
            gate.Parameters.AddWithValue("players",new[]{audience.Player(4),audience.Player(6),audience.Player(7)});gate.Parameters.AddWithValue("actor",actor.Id);
            gate.Parameters.AddWithValue("requests",requests.Keys.ToArray());
            if(await gate.ExecuteScalarAsync() is not true)throw new InvalidOperationException("Unexpected player evidence; refusing fixture cleanup.");
        }
        await using(var verify=new NpgsqlCommand("""
            SELECT coalesce(jsonb_agg(to_jsonb(e)),'[]')::text FROM hub.training_school_player_calendar_events e
              WHERE player_id=ANY(@players)
            """,con,tx))
        {
            verify.Parameters.AddWithValue("players",new[]{audience.Player(4),audience.Player(6),audience.Player(7)});
            using var rows=JsonDocument.Parse((string)(await verify.ExecuteScalarAsync())!);
            var cyprus=TimeZoneInfo.FindSystemTimeZoneById("Asia/Nicosia");
            foreach(var row in rows.RootElement.EnumerateArray())
            {
                if(!requests.TryGetValue(row.GetProperty("request_id").GetGuid(),out var expected))
                    throw new InvalidOperationException("Unowned personal-calendar request; refusing cleanup.");
                DateTimeOffset? instant=null;
                if(expected.LocalDate is {} date)
                {
                    var civil=DateTime.SpecifyKind(DateTime.ParseExact(date,"yyyy-MM-dd'T'HH:mm",CultureInfo.InvariantCulture),DateTimeKind.Unspecified);
                    instant=new DateTimeOffset(civil,cyprus.GetUtcOffset(civil)).ToUniversalTime();
                }
                var actual=row.GetProperty("not_before");
                if(row.GetProperty("organization_id").GetString()!="lefteria_fc_academy"||
                    row.GetProperty("player_id").GetString()!=expected.Player||row.GetProperty("actor_id").GetGuid()!=actor.Id||
                    row.GetProperty("revision").GetInt32()!=expected.Revision||row.GetProperty("mode").GetString()!=expected.Mode||
                    row.GetProperty("reason").GetString()!=expected.Reason||
                    (actual.ValueKind==JsonValueKind.Null?(DateTimeOffset?)null:actual.GetDateTimeOffset().ToUniversalTime())!=instant)
                    throw new InvalidOperationException("Personal-calendar evidence differs from its owned decision ledger; refusing cleanup.");
            }
        }
        // Only this disposable fixture's exact players, actor and decision values
        // may be removed. Trigger changes are transaction-local and restored.
        await using(var cmd=new NpgsqlCommand("""
            DELETE FROM audit.security_events a WHERE a.actor_realm='admin' AND a.actor_identity_id=@actor
              AND a.action='admin.training.school_player_calendar.save' AND a.organization_id='lefteria_fc_academy'
              AND a.outcome='succeeded' AND a.reason_code='prospective_native_player_lesson_calendar'
              AND EXISTS(SELECT 1 FROM hub.training_school_player_calendar_events e WHERE e.player_id=ANY(@players)
                AND e.actor_id=@actor AND e.recorded_at=a.occurred_at AND e.request_id=ANY(@requests));
            ALTER TABLE hub.training_school_player_calendar_events DISABLE TRIGGER training_school_player_calendar_event_immutable;
            DELETE FROM hub.training_school_player_calendar_events WHERE player_id=ANY(@players) AND actor_id=@actor AND request_id=ANY(@requests);
            ALTER TABLE hub.training_school_player_calendar_events ENABLE TRIGGER training_school_player_calendar_event_immutable;
            DELETE FROM hub.training_school_player_calendar WHERE player_id=ANY(@players) AND changed_by=@actor;
            """,con,tx))
        {
            cmd.Parameters.AddWithValue("players",new[]{audience.Player(4),audience.Player(6),audience.Player(7)});cmd.Parameters.AddWithValue("actor",actor.Id);
            cmd.Parameters.AddWithValue("requests",requests.Keys.ToArray());await cmd.ExecuteNonQueryAsync();
        }
        await tx.CommitAsync();
    }
}
