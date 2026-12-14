using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task SchoolGroupCalendarBoundaryAsync()
    {
        const string path="/api/admin/hub/school-group-calendar";
        const string invalid="training_school_group_calendar_invalid";
        const string denied="training_school_group_calendar_denied";
        const string conflict="training_school_group_calendar_conflict";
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
        var requests=new HashSet<Guid>();
        Dictionary<string,object?> Body(string? group=null,int revision=0,string mode="paused",string? date=null,
            string reason="Synthetic group lesson decision",Guid? requestId=null,bool confirmed=true)
        {
            var id=requestId??Guid.NewGuid();requests.Add(id);
            return new(){["group_id"]=group??audience.Group1,["expected_revision"]=revision,["mode"]=mode,
                ["not_before_local"]=date,["reason"]=reason,["request_id"]=id,["confirmed"]=confirmed};
        }
        string Target(string group)=>path+"?group_id="+Uri.EscapeDataString(group);
        async Task<JsonElement> Read(string? cookie,string target,int status=200,string? code=null)
        {
            using var response=cookie is null?await client.GetAsync(target):await GetAsync(client,target,cookie);
            var result=await ExpectJsonAsync(response,status,code);
            if(status==200)Require(response.Headers.CacheControl is {NoStore:true,Private:true},
                "Group decisions must not enter shared or browser caches.");
            return result;
        }
        async Task<JsonElement> Send(string? cookie,object body,int status=200,string? code=null,
            string? target=null,bool foreignOrigin=false)
        {
            using var request=Mutation(target??path,JsonContent.Create(body));
            if(cookie is not null)request.Headers.Add("Cookie",cookie);
            if(foreignOrigin){request.Headers.Remove("Origin");request.Headers.Add("Origin","https://foreign-fixture.invalid");}
            using var response=await client.SendAsync(request);
            return await ExpectJsonAsync(response,status,code);
        }
        static JsonElement Rule(JsonElement result)=>result.GetProperty("rule");
        static void Projection(JsonElement result,string group,int revision,string mode)
        {
            var rule=Rule(result);
            Require(result.EnumerateObject().Select(p=>p.Name).Order().SequenceEqual(
                new[]{"can_edit","evaluated_at","organization_id","rule"})&&
                result.GetProperty("organization_id").GetString()=="lefteria_fc_academy"&&result.GetProperty("can_edit").GetBoolean()&&
                result.GetProperty("evaluated_at").GetDateTimeOffset()<=DateTimeOffset.UtcNow.AddSeconds(5)&&
                rule.EnumerateObject().Select(p=>p.Name).Order().SequenceEqual(
                    new[]{"changed_at","group_id","mode","not_before","not_before_local","reason","revision"})&&
                rule.GetProperty("group_id").GetString()==group&&rule.GetProperty("revision").GetInt32()==revision&&
                rule.GetProperty("mode").GetString()==mode,
                "Group settings exposed private identities/counts or changed their exact selected-group projection.");
        }
        try
        {
            topology=await database.SeedAnnouncementTerritoriesAsync(audience,manager);
            await Read(null,Target(audience.Group1),401,"not_authenticated");
            await Send(null,Body(),401,"not_authenticated");
            var initial=await Read(login.Cookie,Target(audience.Group1));
            Projection(initial,audience.Group1,0,"normal");
            Require(new[]{"not_before","not_before_local","reason","changed_at"}.All(k=>Rule(initial).GetProperty(k).ValueKind==JsonValueKind.Null),
                "An absent group rule must project an unwritten default.");
            var pristine=await database.SchoolGroupCalendarStateAsync(audience,admin);
            foreach(var cookie in deniedCookies)
            {
                await Read(cookie,Target(audience.Group1),403,denied);
                await Send(cookie,Body(),403,denied);
            }
            foreach(var target in new[]{path,path+"?group_id=",Target(audience.Group1)+"&group_id="+audience.Group1,
                Target(audience.Group1)+"&organization_id=lefteria_fc",Target(" "+audience.Group1),Target("bad\nvalue"),Target(new string('x',129))})
                await Read(login.Cookie,target,422,invalid);
            foreach(var group in new[]{audience.Team1,"missing-"+Guid.NewGuid().ToString("N")})
            {
                await Read(login.Cookie,Target(group),403,denied);
                await Send(login.Cookie,Body(group:group),403,denied);
            }
            await Send(login.Cookie,Body(),403,"request_origin_denied",foreignOrigin:true);
            await Send(login.Cookie,Body(),422,invalid,target:Target(audience.Group1));
            foreach(var body in new[]{Body(confirmed:false),Body(revision:-1),Body(revision:2147483646),
                Body(mode:"unknown"),Body(reason:"short"),Body(reason:" padded reason "),Body(reason:"control\nreason"),
                Body(reason:new string('x',251)),Body(group:" "+audience.Group1),Body(group:new string('x',129)),
                Body(requestId:Guid.Empty),Body(mode:"normal",date:"2027-01-01T12:00"),Body(mode:"not_before")})
                await Send(login.Cookie,body,422,invalid);
            foreach(var date in new[]{"2027-03-28T03:30","2027-10-31T03:30","2027-02-30T12:00",
                DateTime.UtcNow.AddDays(-2).ToString("yyyy-MM-dd'T'12:00",CultureInfo.InvariantCulture),
                DateTime.UtcNow.AddDays(732).ToString("yyyy-MM-dd'T'12:00",CultureInfo.InvariantCulture)})
                await Send(login.Cookie,Body(mode:"not_before",date:date),422,invalid);
            var extra=Body();extra["organization_id"]="lefteria_fc_academy";
            await Send(login.Cookie,extra,422,invalid);
            var duplicate=JsonSerializer.Serialize(Body());duplicate=duplicate[..^1]+",\"confirmed\":true}";
            foreach(var (content,status,code) in new[]{(new StringContent(duplicate,Encoding.UTF8,"application/json"),422,invalid),
                (new StringContent(new string('x',4096),Encoding.UTF8,"application/json"),422,invalid),
                (new StringContent("{}",Encoding.UTF8,"text/plain"),415,"json_required")})
            {
                using var request=Mutation(path,content);request.Headers.Add("Cookie",login.Cookie);
                using var response=await client.SendAsync(request);await ExpectJsonAsync(response,status,code);
            }
            Require(pristine==await database.SchoolGroupCalendarStateAsync(audience,admin),
                "Reads or rejected group decisions wrote rule, evidence or audit state.");

            var pause=Body();
            var saved=await Send(login.Cookie,pause);Projection(saved,audience.Group1,1,"paused");
            var firstState=await database.SchoolGroupCalendarStateAsync(audience,admin);
            using(var state=JsonDocument.Parse(firstState))Require(state.RootElement.GetProperty("rules").GetArrayLength()==1&&
                state.RootElement.GetProperty("events").GetArrayLength()==1&&state.RootElement.GetProperty("audit_count").GetInt32()==1,
                "A successful HTTP pause must atomically record exactly one decision and audit.");
            Require(JsonElement.DeepEquals(Rule(saved),Rule(await Read(login.Cookie,Target(audience.Group1))))&&
                JsonElement.DeepEquals(Rule(saved),Rule(await Send(login.Cookie,pause))),
                "Saved readback and exact request retry disagreed with the persisted decision.");
            var altered=new Dictionary<string,object?>(pause){["reason"]="Different retry reason"};
            await Send(login.Cookie,altered,409,conflict);
            await Send(secondLogin.Cookie,pause,409,conflict);
            await Send(login.Cookie,Body(),409,conflict);
            Require(firstState==await database.SchoolGroupCalendarStateAsync(audience,admin),
                "A replay or stale writer duplicated or changed saved evidence.");
            Projection(await Read(login.Cookie,Target(audience.Group2)),audience.Group2,0,"normal");

            var local=DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-dd'T'12:00",CultureInfo.InvariantCulture);
            var scheduled=await Send(login.Cookie,Body(revision:1,mode:"not_before",date:local));
            Projection(scheduled,audience.Group1,2,"not_before");
            var cyprus=TimeZoneInfo.FindSystemTimeZoneById("Asia/Nicosia");
            var civil=DateTime.SpecifyKind(DateTime.ParseExact(local,"yyyy-MM-dd'T'HH:mm",CultureInfo.InvariantCulture),DateTimeKind.Unspecified);
            Require(Rule(scheduled).GetProperty("not_before_local").GetString()==local&&
                Rule(scheduled).GetProperty("not_before").GetDateTimeOffset()==new DateTimeOffset(civil,cyprus.GetUtcOffset(civil)).ToUniversalTime(),
                "Cyprus civil scheduling did not preserve the exact saved instant.");
            await database.RenameAndRelocateSchoolGroupAsync(audience,topology);
            Require(JsonElement.DeepEquals(Rule(scheduled),Rule(await Read(login.Cookie,Target(audience.Group1)))),
                "Group rename or relocation dropped the saved restriction.");
            await database.SetAnnouncementSiteActiveAsync(topology.SecondLocation,false);
            Require(JsonElement.DeepEquals(Rule(scheduled),Rule(await Read(login.Cookie,Target(audience.Group1)))),
                "Super Admin lost visibility of a saved rule after its location became inactive.");
            var reset=await Send(login.Cookie,Body(revision:2,mode:"normal",reason:"Resume additional group scheduling"));
            Projection(reset,audience.Group1,3,"normal");
            Require(Rule(reset).GetProperty("not_before").ValueKind==JsonValueKind.Null&&
                JsonElement.DeepEquals(Rule(reset),Rule(await Read(login.Cookie,Target(audience.Group1)))),
                "An inactive-location group could not be reset with persisted readback.");
            await database.SetAnnouncementSiteActiveAsync(topology.SecondLocation,true);

            var historicRequest=Guid.NewGuid();requests.Add(historicRequest);
            var past=await database.SeedHistoricalSchoolGroupAsync(audience,admin,historicRequest);
            var historic=await Read(login.Cookie,Target(audience.Group2));Projection(historic,audience.Group2,1,"not_before");
            Require(Rule(historic).GetProperty("not_before").GetDateTimeOffset()==past&&
                Rule(historic).GetProperty("not_before_local").GetString()==TimeZoneInfo.ConvertTime(past,cyprus).ToString("yyyy-MM-dd'T'HH:mm",CultureInfo.InvariantCulture),
                "An elapsed saved group date became unreadable or was silently cleared.");
            var completed=await database.SchoolGroupCalendarStateAsync(audience,admin);
            await database.VerifyPopulatedSchoolGroupRecoveryAsync();
            Require(completed==await database.SchoolGroupCalendarStateAsync(audience,admin),
                "A refused destructive rollback altered populated decisions.");
            await database.RevokeSchoolHistorySessionAsync(secondAdmin,secondLogin.Token);
            await Read(secondLogin.Cookie,Target(audience.Group1),401,"not_authenticated");
            await Send(secondLogin.Cookie,pause,401,"not_authenticated");
            await database.RevokeOrganizationAsync(admin,"lefteria_fc_academy");
            await Read(login.Cookie,Target(audience.Group1),403,denied);
            await Send(login.Cookie,pause,403,denied);
            await database.ExpireSessionAsync(admin,login.Token);
            await Read(login.Cookie,Target(audience.Group1),401,"not_authenticated");
            await Send(login.Cookie,pause,401,"not_authenticated");
            Require(completed==await database.SchoolGroupCalendarStateAsync(audience,admin),
                "Revoked or expired access changed group decisions through a replay.");
        }
        finally
        {
            await database.CleanupSchoolGroupCalendarAsync(audience,admin,requests);
            if(topology is not null)await database.CleanupAnnouncementTerritoriesAsync(manager,topology);
            await database.CleanupAudienceAsync(audience);
        }
    }
}

internal sealed partial class WebAdminDatabaseFixture
{
    private void RequireSchoolGroupFixture(AudienceFixture audience,Account actor)
    {
        RequireOwned(actor);
        if(audience!=currentAudience)throw new InvalidOperationException("Unknown synthetic group calendar audience.");
    }

    public async Task<string> SchoolGroupCalendarStateAsync(AudienceFixture audience,Account actor)
    {
        RequireSchoolGroupFixture(audience,actor);
        await using var con=await OwnerAsync();
        await using var cmd=new NpgsqlCommand("""
            SELECT jsonb_build_object(
              'rules',(SELECT coalesce(jsonb_agg(to_jsonb(r) ORDER BY group_id),'[]') FROM hub.training_school_group_calendar r WHERE group_id=ANY(@groups)),
              'events',(SELECT coalesce(jsonb_agg(to_jsonb(e) ORDER BY group_id,revision),'[]') FROM hub.training_school_group_calendar_events e WHERE group_id=ANY(@groups)),
              'audit_count',(SELECT count(*) FROM audit.security_events WHERE actor_identity_id=@actor
                AND actor_realm='admin' AND action='admin.training.school_group_calendar.save'))::text
            """,con);
        cmd.Parameters.AddWithValue("groups",new[]{audience.Group1,audience.Group2});cmd.Parameters.AddWithValue("actor",actor.Id);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    public async Task RenameAndRelocateSchoolGroupAsync(AudienceFixture audience,AnnouncementTerritoryFixture topology)
    {
        if(audience!=currentAudience)throw new InvalidOperationException("Unknown group relocation fixture.");
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await using var cmd=new NpgsqlCommand("""
            UPDATE club.academy_groups SET name='Renamed synthetic Academy group'
              WHERE organization_id='lefteria_fc_academy' AND id=@group;
            UPDATE club.academy_group_location_assignments SET location_id=@next
              WHERE organization_id='lefteria_fc_academy' AND group_id=@group
                AND city_id=@city AND location_id=@previous AND scope_id=@scope
            """,con,tx);
        cmd.Parameters.AddWithValue("group",audience.Group1);cmd.Parameters.AddWithValue("city",topology.City);
        cmd.Parameters.AddWithValue("scope",topology.AcademyScope);cmd.Parameters.AddWithValue("previous",topology.FirstLocation);
        cmd.Parameters.AddWithValue("next",topology.SecondLocation);
        if(await cmd.ExecuteNonQueryAsync()!=2)throw new InvalidOperationException("Expected exactly the owned group and its geography.");
        await tx.CommitAsync();
    }

    public async Task<DateTimeOffset> SeedHistoricalSchoolGroupAsync(AudienceFixture audience,Account actor,Guid request)
    {
        RequireSchoolGroupFixture(audience,actor);
        var past=new DateTimeOffset(DateTime.UtcNow.Date.AddDays(-2).AddHours(12),TimeSpan.Zero);
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await using var cmd=new NpgsqlCommand("""
            INSERT INTO hub.training_school_group_calendar(group_id,revision,mode,not_before,reason,changed_by,changed_at)
              VALUES(@group,1,'not_before',@past,'Synthetic historical group decision',@actor,@recorded);
            INSERT INTO hub.training_school_group_calendar_events(request_id,group_id,revision,mode,not_before,reason,actor_id,recorded_at)
              VALUES(@request,@group,1,'not_before',@past,'Synthetic historical group decision',@actor,@recorded)
            """,con,tx);
        cmd.Parameters.AddWithValue("group",audience.Group2);cmd.Parameters.AddWithValue("actor",actor.Id);
        cmd.Parameters.AddWithValue("request",request);cmd.Parameters.AddWithValue("past",past);cmd.Parameters.AddWithValue("recorded",past.AddDays(-2));
        if(await cmd.ExecuteNonQueryAsync()!=2)throw new InvalidOperationException("Historical group fixture did not seed its exact two rows.");
        await tx.CommitAsync();return past;
    }

    public async Task VerifyPopulatedSchoolGroupRecoveryAsync()
    {
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        try
        {
            foreach(var operation in new TrainingSchoolGroupCalendar().DownOperations)
            {
                if(operation is not SqlOperation {SuppressTransaction:false} sql)
                    throw new InvalidOperationException("Group recovery must execute the real transactional migration.");
                await using var cmd=new NpgsqlCommand(sql.Sql,con,tx);await cmd.ExecuteNonQueryAsync();
            }
            throw new InvalidOperationException("Populated group decisions were destructively downgraded.");
        }
        catch(PostgresException e)when(e.SqlState=="P0001"&&e.MessageText=="training_school_group_calendar_history_requires_forward_recovery") { }
        finally { await tx.RollbackAsync(); }
    }

    public async Task CleanupSchoolGroupCalendarAsync(AudienceFixture audience,Account actor,IReadOnlyCollection<Guid> requests)
    {
        RequireSchoolGroupFixture(audience,actor);
        await using var con=await OwnerAsync();await using var tx=await con.BeginTransactionAsync();
        await using(var gate=new NpgsqlCommand("""
            LOCK TABLE hub.training_school_group_calendar,hub.training_school_group_calendar_events IN SHARE ROW EXCLUSIVE MODE;
            SELECT NOT EXISTS(SELECT 1 FROM hub.training_school_group_calendar r WHERE group_id=ANY(@groups)
              AND (changed_by<>@actor OR NOT EXISTS(SELECT 1 FROM hub.training_school_group_calendar_events e
                WHERE e.group_id=r.group_id AND e.revision=r.revision AND e.actor_id=r.changed_by
                  AND e.mode=r.mode AND e.not_before IS NOT DISTINCT FROM r.not_before
                  AND e.reason=r.reason AND e.recorded_at=r.changed_at)))
              AND NOT EXISTS(SELECT 1 FROM hub.training_school_group_calendar_events WHERE group_id=ANY(@groups)
                AND (actor_id<>@actor OR NOT(request_id=ANY(@requests))))
            """,con,tx))
        {
            gate.Parameters.AddWithValue("groups",new[]{audience.Group1,audience.Group2});gate.Parameters.AddWithValue("actor",actor.Id);
            gate.Parameters.AddWithValue("requests",requests.ToArray());
            if(await gate.ExecuteScalarAsync() is not true)throw new InvalidOperationException("Unexpected group evidence; refusing fixture cleanup.");
        }
        // Only this disposable fixture's exact groups, actor and request IDs
        // may be removed. Trigger changes are transaction-local and restored.
        await using(var cmd=new NpgsqlCommand("""
            ALTER TABLE hub.training_school_group_calendar_events DISABLE TRIGGER training_school_group_calendar_event_immutable;
            DELETE FROM hub.training_school_group_calendar_events WHERE group_id=ANY(@groups) AND actor_id=@actor AND request_id=ANY(@requests);
            ALTER TABLE hub.training_school_group_calendar_events ENABLE TRIGGER training_school_group_calendar_event_immutable;
            DELETE FROM hub.training_school_group_calendar WHERE group_id=ANY(@groups) AND changed_by=@actor;
            """,con,tx))
        {
            cmd.Parameters.AddWithValue("groups",new[]{audience.Group1,audience.Group2});cmd.Parameters.AddWithValue("actor",actor.Id);
            cmd.Parameters.AddWithValue("requests",requests.ToArray());await cmd.ExecuteNonQueryAsync();
        }
        await tx.CommitAsync();
    }
}
