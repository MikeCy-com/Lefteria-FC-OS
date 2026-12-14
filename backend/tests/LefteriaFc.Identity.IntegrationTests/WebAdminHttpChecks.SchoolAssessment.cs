using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task SchoolAssessmentBoundaryAsync()
    {
        const string path="/api/admin/hub/school-assessment";
        using var client=Client();
        using(var response=await client.GetAsync(path))await ExpectStatusAsync(response,401);
        var admin=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc_academy"]);
        var manager=await database.SeedAsync(role:"manager",organizations:["lefteria_fc_academy"]);
        var coach=await database.SeedAsync(role:"coach",organizations:["lefteria_fc_academy"]);
        var coachLogin=await LoginAsync(client,coach);
        var other=await database.SeedAsync(role:"super_admin",organizations:["lefteria_fc"]);
        var login=await LoginAsync(client,admin);
        var managerLogin=await LoginAsync(client,manager);
        var otherLogin=await LoginAsync(client,other);
        async Task<JsonElement> Read(string cookie,string target,int status,string? code=null)
        {
            using var response=await GetAsync(client,target,cookie);
            return await ExpectJsonAsync(response,status,code);
        }
        async Task Send(string cookie,object payload,int status,string code,bool foreignOrigin=false)
        {
            using var request=Mutation(path,JsonContent.Create(payload));
            request.Headers.Add("Cookie",cookie);
            if(foreignOrigin){request.Headers.Remove("Origin");request.Headers.Add("Origin","https://foreign-fixture.invalid");}
            using var response=await client.SendAsync(request);
            await ExpectJsonAsync(response,status,code);
        }
        var initial=await Read(login.Cookie,path,200);
        Require(initial.EnumerateObject().Count()==3&&initial.GetProperty("organization_id").GetString()=="lefteria_fc_academy"
            &&initial.GetProperty("can_edit").GetBoolean(),"Assessment timing must be the exact Academy projection.");
        var rules=initial.GetProperty("rules").EnumerateArray().ToArray();
        Require(rules.Select(r=>r.GetProperty("scope").GetString()).SequenceEqual(new[]{"all","U6","U8","U10","U12","U14","U16","U18"})
            &&rules.All(r=>r.EnumerateObject().Count()==5&&r.GetProperty("revision").GetInt32()==0
                &&r.GetProperty("quiz_hours").GetInt32()==96),"Fresh assessment timing must preserve existing four-day assessment opening.");
        var visible=await Read(managerLogin.Cookie,path,200);
        Require(!visible.GetProperty("can_edit").GetBoolean()&&visible.GetProperty("rules").EnumerateArray()
            .All(r=>r.GetProperty("reason").ValueKind==JsonValueKind.Null),"Territory managers must not gain global write authority.");
        await Read(otherLogin.Cookie,path,403,"training_school_assessment_denied");
        await Read(coachLogin.Cookie,path,403,"training_school_assessment_denied");
        await Read(login.Cookie,path+"?organization_id=lefteria_fc",422,"training_school_assessment_invalid");
        var stale=new{scope="all",expected_revision=1,quiz_hours=192,reason="Synthetic assessment timing decision",request_id=Guid.NewGuid(),confirmed=true};
        await Send(login.Cookie,stale,409,"training_school_assessment_conflict");
        await Send(managerLogin.Cookie,stale,403,"training_school_assessment_denied");
        await Send(coachLogin.Cookie,stale,403,"training_school_assessment_denied");
        await Send(otherLogin.Cookie,stale,403,"training_school_assessment_denied");
        await Send(login.Cookie,stale,403,"request_origin_denied",foreignOrigin:true);
        foreach(var hours in new double[]{95,673,96.5})
            await Send(login.Cookie,new{scope="U10",expected_revision=0,quiz_hours=hours,
                reason="Synthetic invalid assessment delay",request_id=Guid.NewGuid(),confirmed=true},422,"training_school_assessment_invalid");
        await Send(login.Cookie,new{scope="all",expected_revision=0,quiz_hours=192,
            reason="Synthetic unconfirmed change",request_id=Guid.NewGuid(),confirmed=false},422,"training_school_assessment_invalid");
        using(var request=Mutation(path,new StringContent(
            "{\"scope\":\"all\",\"expected_revision\":0,\"quiz_hours\":192,\"reason\":\"Synthetic duplicate fields\",\"request_id\":\"11111111-2222-4333-8444-555555555555\",\"confirmed\":true,\"confirmed\":true}",
            Encoding.UTF8,"application/json")))
        {
            request.Headers.Add("Cookie",login.Cookie);
            using var response=await client.SendAsync(request);
            await ExpectJsonAsync(response,422,"training_school_assessment_invalid");
        }
        Require(JsonElement.DeepEquals(initial,await Read(login.Cookie,path,200)),"Rejected requests changed assessment timing settings.");
        var accepted=new{scope="U10",expected_revision=0,quiz_hours=192,
            reason="Synthetic practice and assessment timing decision",request_id=Guid.NewGuid(),confirmed=true};
        await database.WithSchoolAssessmentSaveAsync(admin,accepted.request_id,async()=>
        {
            async Task<JsonElement> Save()
            {
                using var request=Mutation(path,JsonContent.Create(accepted));
                request.Headers.Add("Cookie",login.Cookie);
                using var response=await client.SendAsync(request);
                return await ExpectJsonAsync(response,200);
            }
            var saved=await Save();
            var changed=saved.GetProperty("rules").EnumerateArray().Single(r=>r.GetProperty("scope").GetString()=="U10");
            Require(changed.GetProperty("revision").GetInt32()==1&&changed.GetProperty("quiz_hours").GetInt32()==192&&changed.GetProperty("reason").GetString()==accepted.reason,
                "Accepted HTTP save did not return the exact persisted timing decision.");
            Require(JsonElement.DeepEquals(saved,await Read(login.Cookie,path,200)),"Saved timing did not persist across reads.");
            Require(JsonElement.DeepEquals(saved,await Save()),"Exact request replay changed the saved timing revision.");
            await Send(login.Cookie,new{scope="U10",expected_revision=0,quiz_hours=288,
                reason=accepted.reason,request_id=accepted.request_id,confirmed=true},409,"training_school_assessment_conflict");
            await Send(login.Cookie,new{scope="U10",expected_revision=0,quiz_hours=96,
                reason="Synthetic conflicting stale timing",request_id=Guid.NewGuid(),confirmed=true},409,"training_school_assessment_conflict");
            var managerView=await Read(managerLogin.Cookie,path,200);
            var visibleTiming=managerView.GetProperty("rules").EnumerateArray().Single(r=>r.GetProperty("scope").GetString()=="U10");
            Require(visibleTiming.GetProperty("quiz_hours").GetInt32()==192
                &&visibleTiming.GetProperty("reason").ValueKind==JsonValueKind.Null,"Read-only manager timing or reason isolation is incorrect.");
            Require(JsonElement.DeepEquals(saved,await Read(login.Cookie,path,200)),"Stale mutation changed the accepted timing.");
        });
        Require(JsonElement.DeepEquals(initial,await Read(login.Cookie,path,200)),"Disposable timing fixture did not restore its pristine settings.");
        await database.RevokeOrganizationAsync(admin,"lefteria_fc_academy");
        await Read(login.Cookie,path,403,"training_school_assessment_denied");
    }
}


internal sealed partial class WebAdminDatabaseFixture
{
    // Successful HTTP mutations commit through the actual restricted role.
    // Restore only the exact synthetic decision after verifying the pristine,
    // loopback-only fixture. Never use this cleanup for a hosted database.
    public async Task WithSchoolAssessmentSaveAsync(Account actor,Guid request,Func<Task> callback)
    {
        RequireOwned(actor);
        if(request==Guid.Empty)throw new InvalidOperationException("Missing exact fixture request.");
        await using var con=await OwnerAsync();
        const string pristine="""
            SELECT EXISTS(SELECT 1 FROM hub.training_school_assessment WHERE scope='U10'
              AND revision=0 AND quiz_hours=96
              AND reason IS NULL AND changed_by IS NULL AND changed_at IS NULL)
            AND NOT EXISTS(SELECT 1 FROM hub.training_school_assessment_events WHERE scope='U10')
            """;
        const string pins="""
            SELECT md5(coalesce(string_agg(jsonb_build_array(id,unit_version_id,released_at,
              school_next_hours,school_practice_hours,school_assessment_hours,school_assessment_band,
              school_assessment_all_revision,school_assessment_band_revision)::text,'|' ORDER BY id),''))
              FROM hub.training_learner_units
            """;
        async Task<object?> Scalar(string sql)
        {
            await using var command=new NpgsqlCommand(sql,con);
            return await command.ExecuteScalarAsync();
        }
        if(await Scalar(pristine) is not true)throw new InvalidOperationException("Refusing to overwrite existing assessment timing history.");
        var before=await Scalar(pins);
        try
        {
            await callback();
            if(!Equals(before,await Scalar(pins)))throw new InvalidOperationException("A settings save changed issued assignment pins.");
        }
        finally
        {
            await using var tx=await con.BeginTransactionAsync();
            async Task<int> Execute(string sql)
            {
                await using var cmd=new NpgsqlCommand(sql,con,tx);
                cmd.Parameters.AddWithValue("actor",actor.Id);
                cmd.Parameters.AddWithValue("request",request);
                return await cmd.ExecuteNonQueryAsync();
            }
            var reset=await Execute("""
                UPDATE hub.training_school_assessment SET revision=0,quiz_hours=96,
                  reason=NULL,changed_by=NULL,changed_at=NULL
                WHERE scope='U10' AND revision=1 AND changed_by=@actor
                  AND quiz_hours=192
                  AND EXISTS(SELECT 1 FROM hub.training_school_assessment_events e
                    WHERE e.scope='U10' AND e.revision=1 AND e.actor_id=@actor AND e.request_id=@request)
                """);
            if(reset==1)
            {
                await Execute("ALTER TABLE hub.training_school_assessment_events DISABLE TRIGGER training_school_assessment_event_immutable");
                var deleted=await Execute("""
                    DELETE FROM hub.training_school_assessment_events
                    WHERE scope='U10' AND revision=1 AND actor_id=@actor AND request_id=@request
                    """);
                await Execute("ALTER TABLE hub.training_school_assessment_events ENABLE TRIGGER training_school_assessment_event_immutable");
                if(deleted!=1)throw new InvalidOperationException("Assessment timing fixture cleanup did not match its own request.");
            }
            await using(var check=new NpgsqlCommand(pristine,con,tx))
                if(await check.ExecuteScalarAsync() is not true)throw new InvalidOperationException("Unexpected assessment timing history; refusing cleanup.");
            await tx.CommitAsync();
        }
    }
}
