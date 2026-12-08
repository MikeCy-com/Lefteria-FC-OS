using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task TrainingAdultLearnerReleaseLifecycleAsync()
    {
        const string endpoint = "/api/admin/hub/training-adult-learner-release";
        const string draft = "/api/admin/hub/training-adult-editorial";
        const string publication = "/api/admin/hub/training-adult-publication";
        const string inspect = """{"operation":"inspect"}""";
        const string sample = "Fictional lesson not allowed in release response";
        const string adminFlag = "TrainingHub:AcademyAdultLearnerReleaseAdminEnabled";
        const string enableFlag = "TrainingHub:AcademyAdultLearnerReleaseEnableEnabled";
        using var onHost = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_,config) =>
            config.AddInMemoryCollection(new Dictionary<string,string?>
            {
                [adminFlag]="true", [enableFlag]="true",
                ["TrainingHub:AcademyAdultEditorialAdminEnabled"]="true",
                ["TrainingHub:AcademyAdultEditorialPublishEnabled"]="true"
            })));
        using var maintenanceHost = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_,config) =>
            config.AddInMemoryCollection(new Dictionary<string,string?> { [adminFlag]="true", [enableFlag]="TRUE" })));
        using var on = onHost.CreateClient(new()
        {
            BaseAddress=new Uri(WebAdminApplicationFactory.Origin),AllowAutoRedirect=false,HandleCookies=false
        });
        using var maintenance = maintenanceHost.CreateClient(new()
        {
            BaseAddress=new Uri(WebAdminApplicationFactory.Origin),AllowAutoRedirect=false,HandleCookies=false
        });
        foreach (var client in new[] {on,maintenance})
        {
            var number = ++clientSequence;
            Require(number<=250,"The web-admin fixture client range is exhausted.");
            database.TrackClient(number);
            client.DefaultRequestHeaders.Add("X-WebAdmin-Test-Client",number.ToString(System.Globalization.CultureInfo.InvariantCulture));
            client.Timeout=TimeSpan.FromSeconds(20);
        }
        using var dark = Client();
        var reviewer = await database.SeedAsync("super_admin",organizations:["lefteria_fc_academy"]);
        var operatorAccount = await database.SeedAsync("super_admin",organizations:["lefteria_fc_academy"]);
        var coach = await database.SeedAsync("manager",organizations:["lefteria_fc_academy"]);
        var club = await database.SeedAsync("super_admin",organizations:["lefteria_fc"]);
        var reviewLogin = await LoginAsync(on,reviewer);
        var dutyLogin = await LoginAsync(on,operatorAccount);
        var maintenanceLogin = await LoginAsync(maintenance,operatorAccount);
        var darkLogin = await LoginAsync(dark,operatorAccount);
        var coachLogin = await LoginAsync(on,coach);
        var clubLogin = await LoginAsync(on,club);
        var editorialApproval=Guid.NewGuid();
        var releaseApproval=Guid.NewGuid();
        var prepareApproval=Guid.NewGuid();
        var cutoffApproval=Guid.NewGuid();
        var pairedFixture=false;
        var phase="initial";
        var safeFixture=false;

        async Task<(int Code,JsonElement Item)> Call(HttpClient client,string? cookie,string route,
            string? json,int[] codes,bool foreignOrigin=false,bool omittedHeader=false,bool mobileBearer=false,HttpContent? payload=null)
        {
            using var request=Mutation(route,payload??new StringContent(json!,Encoding.UTF8,"application/json"));
            if(cookie is not null) request.Headers.Add("Cookie",cookie);
            if(mobileBearer)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer","synthetic-mobile-realm");
            if(foreignOrigin)
            {
                request.Headers.Remove("Origin");
                request.Headers.Add("Origin","https://foreign-fixture.invalid");
            }
            if(omittedHeader)request.Headers.Remove("X-Lefteria-Admin");
            using var response=await client.SendAsync(request);
            var code=(int)response.StatusCode;
            Require(codes.Contains(code),$"Adult learner release synthetic fixture ({phase}) expected {string.Join("/",codes)}, got {code}.");
            Require(response.Headers.CacheControl is {NoStore:true} cache&&
                (foreignOrigin||omittedHeader||cache.Private),"Private learner release responses must be no-store.");
            var value=await ExpectJsonAsync(response,code);
            if(route.StartsWith(endpoint,StringComparison.Ordinal))
            {
                var responseText=value.GetRawText();
                Require(!responseText.Contains(sample,StringComparison.Ordinal)
                    &&!responseText.Contains("approval_reference",StringComparison.Ordinal)
                    &&!responseText.Contains(releaseApproval.ToString(),StringComparison.Ordinal)
                    &&!responseText.Contains(editorialApproval.ToString(),StringComparison.Ordinal)
                    &&!responseText.Contains("actor_session_id",StringComparison.Ordinal)
                    &&!responseText.Contains("accessible_text",StringComparison.Ordinal)
                    &&!value.TryGetProperty("body",out _),"Release transport exposed private editorial or approval evidence.");
                if(code>=400) Require(!responseText.Contains("\"digest\"",StringComparison.Ordinal)
                    &&!value.TryGetProperty("publication",out _)&&!value.TryGetProperty("release",out _),
                    "Release denial leaked exact metadata.");
            }
            return(code,value);
        }
        Task<(int Code,JsonElement Item)> Learner(HttpClient client,string? cookie,string json,params int[] codes) =>
            Call(client,cookie,endpoint,json,codes);
        static string Change(string operation,int expected,int revision,string digest,Guid? reference=null,int published=1) =>
            reference.HasValue
                ? JsonSerializer.Serialize(new{operation,expected_sequence=expected,publication_sequence=published,revision,digest,
                    approval_reference=reference.Value,attested=true})
                : JsonSerializer.Serialize(new{operation,expected_sequence=expected,publication_sequence=published,revision,digest});
        static void Metadata(JsonElement item,int sequence,int publicationSequence=0,string? state=null,int revision=0,
            string? digest=null,int releaseSequence=0,bool released=false)
        {
            Require(item.EnumerateObject().Select(x=>x.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(new[]{"publication","release","sequence"}),"Release metadata field set changed.");
            Require(item.GetProperty("sequence").GetInt32()==sequence,"Release decision version mismatch.");
            var p=item.GetProperty("publication");
            var r=item.GetProperty("release");
            Require(publicationSequence==0 ? p.ValueKind==JsonValueKind.Null :
                p.EnumerateObject().Select(x=>x.Name).Order(StringComparer.Ordinal)
                    .SequenceEqual(new[]{"digest","revision","sequence","state"})&&
                p.GetProperty("sequence").GetInt32()==publicationSequence&&p.GetProperty("state").GetString()==state&&
                p.GetProperty("revision").GetInt32()==revision&&p.GetProperty("digest").GetString()==digest,
                "Publication metadata differs from approved exact tuple.");
            Require(releaseSequence==0 ? r.ValueKind==JsonValueKind.Null :
                r.EnumerateObject().Select(x=>x.Name).Order(StringComparer.Ordinal)
                    .SequenceEqual(new[]{"digest","enabled","revision","sequence"})&&
                r.GetProperty("sequence").GetInt32()==releaseSequence&&r.GetProperty("enabled").GetBoolean()==released&&
                r.GetProperty("revision").GetInt32()==revision&&r.GetProperty("digest").GetString()==digest,
                "Learner release latch metadata differs.");
        }

        try
        {
            await database.VerifyAdultEditorialEmptyAsync(reviewer);
            await database.VerifyAdultPublicationEmptyAsync(operatorAccount);
            await database.VerifyAdultLearnerReleaseEmptyAsync(operatorAccount);
            safeFixture=true;
            phase="dark defaults, request and current role boundaries";
            await Learner(dark,darkLogin.Cookie,inspect,503);
            await Call(on,null,endpoint,inspect,[401],mobileBearer:true);
            await Learner(on,coachLogin.Cookie,inspect,403);
            await Learner(on,clubLogin.Cookie,inspect,403);
            await Call(on,dutyLogin.Cookie,endpoint,inspect,[403],foreignOrigin:true);
            await Call(on,dutyLogin.Cookie,endpoint,inspect,[403],omittedHeader:true);
            await Call(on,dutyLogin.Cookie,endpoint+"?owner=lefteria_fc",inspect,[422]);
            await Call(on,dutyLogin.Cookie,endpoint+"/",inspect,[404]);
            await Learner(on,dutyLogin.Cookie,"""{"operation":"inspect","operation":"inspect"}""",422);
            await Learner(on,dutyLogin.Cookie,"""{"Operation":"inspect"}""",422);
            await Learner(on,dutyLogin.Cookie,"""{"operation":"inspect","approval_reference":null}""",422);
            await Learner(on,dutyLogin.Cookie,inspect+new string(' ',1024),422);
            using(var malformed=new ByteArrayContent([0xff,0xff]))
            {
                malformed.Headers.ContentType=new MediaTypeHeaderValue("application/json");
                await Call(on,dutyLogin.Cookie,endpoint,null,[422],payload:malformed);
            }
            using(var wrongType=new StringContent(inspect,Encoding.UTF8,"application/problem+json"))
                await Call(on,dutyLogin.Cookie,endpoint,null,[422],payload:wrongType);
            Metadata((await Learner(on,dutyLogin.Cookie,inspect,200)).Item,0);

            phase="a published private pointer is not a learner release";
            var saved=await Call(on,reviewLogin.Cookie,draft,JsonSerializer.Serialize(new
            {
                operation="save_draft",expected_revision=0,expected_approved=false,title="Fictional title",body=sample,
                accessible_text="Fictional independent equivalent"
            }),[200]);
            var digest=saved.Item.GetProperty("digest").GetString()!;
            await Learner(on,dutyLogin.Cookie,Change("enable",0,1,digest,releaseApproval),409);
            await Call(on,reviewLogin.Cookie,draft,JsonSerializer.Serialize(new
            {
                operation="approve",expected_revision=1,expected_digest=digest,approval_reference=editorialApproval,attested=true
            }),[200]);
            await Call(on,dutyLogin.Cookie,publication,JsonSerializer.Serialize(new
            {
                operation="publish",expected_sequence=0,revision=1,digest
            }),[200]);
            Metadata((await Learner(on,dutyLogin.Cookie,inspect,200)).Item,0,1,"published",1,digest);

            phase="current exact independent approval and no stale latch";
            var valid=Change("enable",0,1,digest,releaseApproval);
            await Learner(maintenance,maintenanceLogin.Cookie,valid,503);
            await Learner(on,dutyLogin.Cookie,valid.Replace("\"attested\":true", "\"attested\":false",StringComparison.Ordinal),422);
            await Learner(on,dutyLogin.Cookie,valid.Replace("\"attested\":true", "\"attested\":\"true\"",StringComparison.Ordinal),422);
            await Learner(on,dutyLogin.Cookie,Change("enable",0,1,digest,Guid.Empty),422);
            await Learner(on,dutyLogin.Cookie,Change("enable",0,1,digest,editorialApproval),409);
            await Learner(on,dutyLogin.Cookie,Change("enable",0,1,digest,releaseApproval,published:2),409);
            await Learner(on,dutyLogin.Cookie,Change("enable",0,1,new string('0',64),releaseApproval),409);
            var competitors=await Task.WhenAll(Learner(on,dutyLogin.Cookie,valid,200,409),Learner(on,dutyLogin.Cookie,valid,200,409));
            Require(competitors.Select(x=>x.Code).Order().SequenceEqual(new[]{200,409}),
                "Concurrent identical exact release commands must not replay.");
            Metadata(competitors.Single(x=>x.Code==200).Item,1,1,"published",1,digest,1,true);

            phase="paired cutoff uses the exact private release, preparation and restricted admin session";
            await VerifyPairedAcademyCutoffWebAdminAsync(operatorAccount,dutyLogin.Cookie,maintenanceLogin.Cookie,
                darkLogin.Cookie,coachLogin.Cookie,clubLogin.Cookie,digest,releaseApproval,prepareApproval,cutoffApproval);
            pairedFixture=true;

            phase="release latch can be disabled with enable flag off and history revoked";
            await database.RevokeOrganizationAsync(reviewer,"lefteria_fc_academy");
            await Learner(on,reviewLogin.Cookie,inspect,403);
            await Call(on,dutyLogin.Cookie,publication,JsonSerializer.Serialize(new
            {
                operation="withdraw",expected_sequence=1,revision=1,digest
            }),[200]);
            var stop=Change("disable",1,1,digest);
            await Learner(maintenance,maintenanceLogin.Cookie,stop[..^1]+",\"attested\":null}",422);
            await Learner(maintenance,maintenanceLogin.Cookie,Change("disable",1,1,digest,published:2),409);
            Metadata((await Learner(maintenance,maintenanceLogin.Cookie,stop,200)).Item,2,2,"withdrawn",1,digest,1,false);
            await Learner(on,dutyLogin.Cookie,valid,409);
            await Learner(maintenance,maintenanceLogin.Cookie,stop,409);
            Metadata((await Learner(maintenance,maintenanceLogin.Cookie,inspect,200)).Item,2,2,"withdrawn",1,digest,1,false);
            await database.VerifyAdultLearnerReleaseEventsAsync(operatorAccount,digest,releaseApproval);
            await database.VerifyPairedAcademyDecisionAsync(operatorAccount,prepareApproval,cutoffApproval);
        }
        finally
        {
            if(safeFixture)
            {
                if(pairedFixture) await database.CleanupPairedAcademyDeliveryBaseAsync(operatorAccount,prepareApproval,cutoffApproval);
                await database.CleanupAdultLearnerReleaseAsync(operatorAccount);
                await database.CleanupAdultPublicationAsync(reviewer,operatorAccount);
            }
        }
    }
}

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task VerifyAdultLearnerReleaseEmptyAsync(Account actor)
    {
        RequireOwned(actor);
        await using var connection=await OwnerAsync();
        await using var q=new NpgsqlCommand("""
          SELECT NOT EXISTS(SELECT 1 FROM hub.training_academy_adult_learner_release_events)
            AND NOT EXISTS(SELECT 1 FROM hub.training_academy_adult_learner_release)
          """,connection);
        Check.True(await q.ExecuteScalarAsync() is true,"Expected empty dedicated adult learner release fixture.");
    }

    public async Task VerifyAdultLearnerReleaseEventsAsync(Account actor,string digest,Guid approval)
    {
        RequireOwned(actor);
        await using var connection=await OwnerAsync();
        await using var q=new NpgsqlCommand("""
          SELECT (SELECT count(*) FROM hub.training_academy_adult_learner_release_events)=2
            AND EXISTS (SELECT 1 FROM hub.training_academy_adult_learner_release_events
              WHERE sequence=1 AND operation='enable' AND actor_id=@actor AND digest=@digest AND approval_reference=@approval)
            AND EXISTS (SELECT 1 FROM hub.training_academy_adult_learner_release_events
              WHERE sequence=2 AND operation='disable' AND actor_id=@actor AND digest=@digest AND approval_reference IS NULL)
            AND EXISTS (SELECT 1 FROM hub.training_academy_adult_learner_release
              WHERE singleton AND NOT enabled AND approved_by=@actor AND digest=@digest AND approval_reference=@approval)
          """,connection);
        q.Parameters.AddWithValue("actor",actor.Id);
        q.Parameters.AddWithValue("digest",digest);
        q.Parameters.AddWithValue("approval",approval);
        Check.True(await q.ExecuteScalarAsync() is true,"Release projection and actor audit were not preserved exactly.");
    }

    public async Task CleanupAdultLearnerReleaseAsync(Account actor)
    {
        RequireOwned(actor);
        await using var connection=await OwnerAsync();
        await using var tx=await connection.BeginTransactionAsync();
        await using var q=new NpgsqlCommand("""
          ALTER TABLE hub.training_academy_adult_learner_release_events
            DISABLE TRIGGER training_academy_adult_learner_release_event_immutable;
          DELETE FROM hub.training_academy_adult_learner_release_events WHERE actor_id=@actor;
          ALTER TABLE hub.training_academy_adult_learner_release_events
            ENABLE TRIGGER training_academy_adult_learner_release_event_immutable;
          DELETE FROM hub.training_academy_adult_learner_release WHERE approved_by=@actor;
          """,connection,tx);
        q.Parameters.AddWithValue("actor",actor.Id);
        await q.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }
}
