using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Api.Zev;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.Persistence.Migrations;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevTeamChecks
{
    private static readonly JsonSerializerOptions Wire=new(){PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true};
    private static ZevMeetingResult Result()=>new("draft","Check cancellation.\nAdd an observable regression test.",
        "Tasks can be cancelled with",ZevTeamPolicy.Roles.Select(role=>new ZevMeetingStage(role,"completed","Observed stage completed.")).ToArray(),
        [new("https://docs.python.org/3.12/library/asyncio-task.html","Python","3.12",DateTimeOffset.UtcNow)],"review_proposal");
    private static ZevTeamCommand Team(Guid department)=>new(0,[new(department,"Engineering")],
        ZevTeamPolicy.Roles.Select((role,i)=>new ZevTeamMember(Guid.NewGuid(),department,role,role,i%2==0?"female":"male",true)).ToArray());

    internal static async Task RunProviderChecksAsync()
    {
        var department=Guid.NewGuid();var team=Team(department);
        Check.True(ZevTeamPolicy.Valid(team)&&ZevTeamPolicy.Valid(Result()),"Valid team or complete multiline proposal refused.");
        Check.True(ZevTeamPolicy.Text("Catreen \U0001f600",60)&&!ZevTeamPolicy.Text(new string('\ud800',1),60)&&
            !ZevTeamPolicy.Text(string.Concat(Enumerable.Repeat("\U0001f600",31)),60),"UTF-16 text bounds diverged.");
        foreach(var invalid in new[]{team with {ExpectedRevision=-1},team with {Departments=[]},
            team with {Members=[..team.Members,team.Members[0] with {Id=Guid.NewGuid()}]},
            team with {Members=[team.Members[0] with {Role="owner"}]},
            team with {Departments=[new(department,new string('x',61))]}})
            Check.True(!ZevTeamPolicy.Valid(invalid),"Invalid team accepted.");
        var failed=Result() with {Outcome="failed",Draft=null,Evidence=null,Sources=[],NextStep="retry_new_meeting",
            Stages=[new("manager","completed","Assigned roles."),new("researcher","failed","Source unavailable."),
                new("developer","skipped","No evidence."),new("reviewer","skipped","No draft.")]};
        Check.True(ZevTeamPolicy.Valid(failed),"Observed failed prefix was refused.");
        Check.True(ZevTeamPolicy.Valid(failed with {Draft=Result().Draft,Sources=Result().Sources,
            Stages=[new("manager","completed","Assigned roles."),new("researcher","completed","Source read."),
                new("developer","completed","Draft created."),new("reviewer","failed","Review unavailable.")]}),
            "An honestly labelled unreviewed draft was lost.");
        Check.True(ZevTeamPolicy.Valid(failed with {Outcome="needs_revision",NextStep="collect_evidence",
            Stages=[failed.Stages[0],failed.Stages[1] with {State="needs_revision"},failed.Stages[2],failed.Stages[3]]}),
            "Insufficient evidence prefix was refused.");
        using var fake=new Provider();
        var config=new ConfigurationBuilder().AddInMemoryCollection().Build();
        var off=new ZevTeamProvider(config,fake,TimeProvider.System);
        Check.True(!off.Enabled&&await off.MeetAsync("python_async","el-GR",CancellationToken.None) is null&&fake.Calls==0,
            "Disabled meeting reached provider.");
        config["Zev:Web:Enabled"]="true";config["Zev:Web:BridgeToken"]=new string('x',40);
        var provider=new ZevTeamProvider(config,fake,TimeProvider.System);
        Check.True(await provider.MeetAsync("private user input","el-GR",CancellationToken.None) is null&&fake.Calls==0,
            "Unreviewed topic reached provider.");
        fake.Reply=JsonSerializer.Serialize(Result(),Wire);
        Check.True((await provider.MeetAsync("python_async","el-GR",CancellationToken.None))?.Outcome=="draft",
            "Verified meeting result missing.");
        foreach(var bad in new[]{fake.Reply.Replace("\"draft\",","\"installed\","),
            fake.Reply[..^1]+",\"execute\":true}",fake.Reply.Replace("https://docs.python.org/3.12/","https://localhost/"),
            fake.Reply.Replace("\"version\":\"3.12\"","\"version\":\"3.11\""),
            JsonSerializer.Serialize(Result() with {Sources=[Result().Sources[0] with {RetrievedAt=DateTimeOffset.UtcNow.AddDays(-1)}]},Wire),
            JsonSerializer.Serialize(Result() with {Draft=new string('x',901)},Wire),new string('x',24577),
            fake.Reply.Replace("\"outcome\":\"draft\"","\"outcome\":\"draft\",\"outcome\":\"failed\"")})
        {
            fake.Reply=bad;
            Check.True(await provider.MeetAsync("python_async","el-GR",CancellationToken.None) is null,"Unsafe meeting output accepted.");
        }
        using var cancelled=new CancellationTokenSource();cancelled.Cancel();
        try{await provider.MeetAsync("python_async","el-GR",cancelled.Token);throw new InvalidOperationException("Meeting cancellation lost.");}
        catch(OperationCanceledException){}
        await HttpGuardsAsync(team);
        Console.WriteLine("PASS Catreen team bounds, real HTTP authorization, fixed private provider wire and unconfirmed failures.");
    }

    private static async Task HttpGuardsAsync(ZevTeamCommand team)
    {
        const string origin="https://team.example.invalid";
        var builder=WebApplication.CreateSlimBuilder();builder.WebHost.UseTestServer();builder.Logging.ClearProviders();
        builder.Services.Configure<WebAdminOptions>(o=>{o.PublicOrigin=origin;o.Enabled=false;});
        builder.Services.AddSingleton<WebAdminConnections>();builder.Services.AddSingleton<IWebAdminSecrets,WebAdminSecrets>();
        builder.Services.AddSingleton<IZevTeamProvider,Disabled>();
        builder.Services.ConfigureHttpJsonOptions(o=>o.SerializerOptions.PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower);
        builder.Services.AddAuthorizationBuilder().AddPolicy(WebAdminServices.Policy,p=>p.RequireAuthenticatedUser());
        await using var app=builder.Build();app.UseWebAdminGuards();
        WebAdminIdentityDto? actor=null;
        app.Use((http,next)=>{
            http.User=new ClaimsPrincipal(new ClaimsIdentity("synthetic"));
            if(actor is not null)http.Items[typeof(WebAdminSessionDto)]=new WebAdminSessionDto(actor,DateTimeOffset.UtcNow.AddHours(1));
            return next(http);
        });
        app.UseAuthorization();app.MapZevTeam();await app.StartAsync();
        using var client=app.GetTestClient();client.DefaultRequestHeaders.Add("Origin",origin);
        client.DefaultRequestHeaders.Add("X-Lefteria-Admin","1");
        client.DefaultRequestHeaders.Add("Cookie",WebAdminServices.CookieName+"="+new string('a',43));
        async Task Request(HttpMethod method,string path,object? body,int expected)
        {
            using var request=new HttpRequestMessage(method,path);
            if(body is not null)request.Content=new StringContent(JsonSerializer.Serialize(body,Wire),Encoding.UTF8,"application/json");
            using var response=await client.SendAsync(request);
            Check.True((int)response.StatusCode==expected,"Unexpected Catreen team HTTP boundary: "+(int)response.StatusCode);
        }
        const string path="/api/admin/zev/team";
        var meeting=new ZevMeetingCommand(Guid.NewGuid(),1,team.Departments[0].Id,"python_async","el-GR");
        await Request(HttpMethod.Get,path,null,401);
        actor=new(Guid.NewGuid(),"synthetic","Synthetic","manager",["*:*"],
            [new("lefteria_fc","Club"),new("lefteria_fc_academy","Academy")]);
        await Request(HttpMethod.Put,path,team,403);await Request(HttpMethod.Post,path+"/meetings",meeting,403);
        actor=actor with {Role="super_admin",Organizations=[actor.Organizations[0]]};
        await Request(HttpMethod.Get,path,null,403);
        actor=actor with {Organizations=[new("lefteria_fc","Club"),new("lefteria_fc_academy","Academy")]};
        await Request(HttpMethod.Post,path+"/meetings",meeting with {Topic="private question"},422);
        await Request(HttpMethod.Put,path,team with {ExpectedRevision=-1},422);
        await Request(HttpMethod.Post,path+"/meetings?extra=1",meeting,422);
        await Request(HttpMethod.Post,path+"/meetings",meeting,503);
        await Request(HttpMethod.Get,path+"/meetings",null,405);
        await Request(HttpMethod.Post,path+"/execute",meeting,404);
    }

    internal static async Task RunAsync(FixtureConfiguration fixture)
    {
        await RunProviderChecksAsync();
        FixtureConfiguration.ValidateConnection(fixture.AdminConnectionString,fixture.AdminUsername);
        await using var connection=new NpgsqlConnection(fixture.AdminConnectionString);await connection.OpenAsync();
        await using var tx=await connection.BeginTransactionAsync();
        async Task<object?> Run(string sql,params(string Name,object Value)[] p)
        {await using var cmd=new NpgsqlCommand(sql,connection,tx);foreach(var x in p)cmd.Parameters.AddWithValue(x.Name,x.Value);return await cmd.ExecuteScalarAsync();}
        async Task<T> Read<T>(string sql,params(string Name,object Value)[] p)=>
            JsonSerializer.Deserialize<T>((string)(await Run(sql,p)??throw new InvalidOperationException()),Wire)!;
        async Task Refuse(string code,string sql,params(string Name,object Value)[] p)
        {
            await tx.SaveAsync("team_refusal");
            try{await Run(sql,p);}catch(PostgresException e) when(e.SqlState==code)
            {await tx.RollbackAsync("team_refusal");await tx.ReleaseAsync("team_refusal");return;}
            throw new InvalidOperationException("Unsafe Catreen team request accepted: "+code);
        }
        async Task<(Guid Id,string Digest)> Seed(string role,bool both=true)
        {
            var id=Guid.NewGuid();var digest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
            await Run("""
                INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
                  VALUES(@id,@username,'Synthetic Catreen',@role,true,'$2b$12$'||repeat('A',53),false,false);
                INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(@id,'lefteria_fc');
                INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
                  SELECT gen_random_uuid(),@digest,@id,repeat('2',64),t,t+interval '1 hour' FROM(SELECT clock_timestamp() AS t) q;
                """,("id",id),("username","CatreenFixture-"+id.ToString("N")),("role",role),("digest",digest));
            if(both)await Run("INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(@id,'lefteria_fc_academy')",("id",id));
            return(id,digest);
        }
        const string read="SELECT zev.admin_read_team(@digest)::text";
        const string put="SELECT zev.admin_configure_team(@digest,@revision,@departments::jsonb,@members::jsonb)::text";
        const string reserve="SELECT zev.admin_reserve_meeting(@digest,@id,@revision,@department,'python_async','el-GR')::text";
        const string finish="SELECT zev.admin_finish_meeting(@digest,@id,NULLIF(@result::jsonb,'null'::jsonb))::text";
        try
        {
            // Empty down/up recovery is exercised without changing the enclosing fixture/grants.
            await tx.SaveAsync("team_recovery");
            foreach(var op in new ZevTeam().DownOperations.OfType<SqlOperation>())await Run(op.Sql);
            foreach(var op in new ZevTeam().UpOperations.OfType<SqlOperation>())await Run(op.Sql);
            await tx.RollbackAsync("team_recovery");await tx.ReleaseAsync("team_recovery");
            var owner=await Seed("super_admin");var other=await Seed("super_admin");
            var narrow=await Seed("super_admin",false);var denied=await Seed("manager");
            await Refuse("42501",read,("digest",narrow.Digest));await Refuse("42501",read,("digest",denied.Digest));
            var initial=await Read<ZevTeamSnapshot>(read,("digest",owner.Digest));
            Check.True(ZevTeamPolicy.Valid(initial)&&initial.Team.Revision==0&&initial.Team.Members.Count==0,"Team did not start empty.");
            Check.True((bool)(await Run("SELECT zev.team_text_valid(@value,60,false) AND NOT zev.team_text_valid(repeat(@emoji,31),60,false)",
                ("value","Catreen \U0001f600"),("emoji","\U0001f600")))!,"PostgreSQL UTF-16 text bounds diverged.");
            var department=Guid.NewGuid();var team=Team(department);
            var departments=JsonSerializer.Serialize(team.Departments,Wire);var members=JsonSerializer.Serialize(team.Members,Wire);
            async Task<ZevTeamConfiguration> Configure(long revision,string people)=>await Read<ZevTeamConfiguration>(put,
                ("digest",owner.Digest),("revision",revision),("departments",departments),("members",people));
            var configured=await Configure(0,members);Check.True(configured.Revision==1&&ZevTeamPolicy.Valid(configured),"Team configuration failed.");
            await Refuse("40001",put,("digest",owner.Digest),("revision",0L),("departments",departments),("members",members));
            await Refuse("22023",put,("digest",owner.Digest),("revision",1L),("departments",departments),
                ("members",JsonSerializer.Serialize(team.Members.Concat([team.Members[0] with {Id=Guid.NewGuid()}]),Wire)));
            var id=Guid.NewGuid();
            async Task<ZevMeetingIntake> Reserve(string digest,Guid request,long revision=1)=>await Read<ZevMeetingIntake>(reserve,
                ("digest",digest),("id",request),("revision",revision),("department",department));
            var reserved=await Reserve(owner.Digest,id);
            Check.True(reserved.Claimed&&ZevTeamPolicy.Valid(reserved.Meeting)&&reserved.Meeting.Participants.Count==4,"Meeting reservation failed.");
            Check.True(!(await Reserve(owner.Digest,id)).Claimed,"Meeting was re-dispatched.");
            await Refuse("23505",reserve,("digest",other.Digest),("id",id),("revision",1L),("department",department));
            await Refuse("55000",reserve,("digest",other.Digest),("id",Guid.NewGuid()),("revision",1L),("department",department));
            var renamed=JsonSerializer.Serialize(team.Members.Select(m=>m with {Name="Renamed"}),Wire);
            await Configure(1,renamed);
            var result=JsonSerializer.Serialize(Result(),Wire);
            await Refuse("42501",finish,("digest",other.Digest),("id",id),("result",result));
            var completed=await Read<ZevMeeting>(finish,("digest",owner.Digest),("id",id),("result",result));
            Check.True(completed.Status=="draft"&&ZevTeamPolicy.Valid(completed)&&completed.Participants[0].Name=="manager",
                "Participant snapshot changed with configuration.");
            Check.True((await Read<ZevTeamSnapshot>(read,("digest",other.Digest))).Meetings.Count==0,"Another actor read meeting details.");
            Check.True((await Read<ZevMeeting>(finish,("digest",owner.Digest),("id",id),("result","null"))).Result is not null,
                "Meeting completion was overwritten.");
            var expiring=Guid.NewGuid();await Reserve(owner.Digest,expiring,2);
            await Run("UPDATE zev.team_meetings SET requested_at=clock_timestamp()-interval '3 minutes' WHERE id=@id",("id",expiring));
            await Run("SET LOCAL TIME ZONE 'Asia/Nicosia'");
            var stale=(await Read<ZevTeamSnapshot>(read,("digest",owner.Digest))).Meetings.Single(m=>m.Id==expiring);
            Check.True(stale.Status=="unconfirmed"&&ZevTeamPolicy.Valid(stale),"Expired read changed state or lost UTC shape.");
            var expired=await Read<ZevMeeting>(finish,("digest",owner.Digest),("id",expiring),("result",result));
            Check.True(expired.Status=="unconfirmed"&&expired.Result is null,"Expired meeting accepted a late result.");
            var revoked=Guid.NewGuid();await Reserve(owner.Digest,revoked,2);
            await Run("UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=@digest",("digest",owner.Digest));
            await Refuse("42501",finish,("digest",owner.Digest),("id",revoked),("result",result));
            await Run("UPDATE identity.admin_sessions SET revoked_at=NULL WHERE token_digest=@digest",("digest",owner.Digest));
            await Read<ZevMeeting>(finish,("digest",owner.Digest),("id",revoked),("result","null"));
            for(var i=3;i<8;i++)
            {var next=Guid.NewGuid();await Reserve(owner.Digest,next,2);await Read<ZevMeeting>(finish,("digest",owner.Digest),("id",next),("result","null"));}
            await Refuse("55000",reserve,("digest",owner.Digest),("id",Guid.NewGuid()),("revision",2L),("department",department));
            // Existing IDs remain charged even when their full content has been discarded.
            await Run("UPDATE zev.team_meetings SET details=NULL WHERE id=@id",("id",id));
            await Refuse("55000",reserve,("digest",owner.Digest),("id",id),("revision",1L),("department",department));
            var down=string.Join("\n",new ZevTeam().DownOperations.OfType<SqlOperation>().Select(o=>o.Sql));
            await Refuse("P0001",down);
            Console.WriteLine("PASS PostgreSQL Catreen team authority, CAS, snapshots, reservations, budgets, revoked finish, expiry and recovery.");
        }
        finally{await tx.RollbackAsync();}
        await ReservationRacesAsync(fixture);
    }

    private static async Task ReservationRacesAsync(FixtureConfiguration fixture)
    {
        var actors=new[]{Guid.NewGuid(),Guid.NewGuid()};var department=Guid.NewGuid();var team=Team(department);
        var digests=actors.Select(_=>Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N")).ToArray();
        await using(var setup=new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await setup.OpenAsync();await using var transaction=await setup.BeginTransactionAsync();
            await using var check=new NpgsqlCommand("SELECT revision=0 AND departments='[]'::jsonb AND members='[]'::jsonb FROM zev.team_control WHERE singleton",setup,transaction);
            Check.True((bool)(await check.ExecuteScalarAsync())!,"Race fixture refused a nonempty roster.");
            for(var i=0;i<actors.Length;i++)
            {
                await using var seed=new NpgsqlCommand("""
                    INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
                      VALUES(@id,@username,'Synthetic Catreen race','super_admin',true,'$2b$12$'||repeat('A',53),false,false);
                    INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
                      VALUES(@id,'lefteria_fc'),(@id,'lefteria_fc_academy');
                    INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
                      SELECT gen_random_uuid(),@digest,@id,repeat('2',64),t,t+interval '1 hour' FROM(SELECT clock_timestamp() AS t) q;
                    """,setup,transaction);
                seed.Parameters.AddWithValue("id",actors[i]);seed.Parameters.AddWithValue("username","CatreenRace-"+actors[i].ToString("N"));
                seed.Parameters.AddWithValue("digest",digests[i]);await seed.ExecuteNonQueryAsync();
            }
            await using var configure=new NpgsqlCommand("SELECT zev.admin_configure_team(@digest,0,@departments::jsonb,@members::jsonb)",setup,transaction);
            configure.Parameters.AddWithValue("digest",digests[0]);
            configure.Parameters.AddWithValue("departments",JsonSerializer.Serialize(team.Departments,Wire));
            configure.Parameters.AddWithValue("members",JsonSerializer.Serialize(team.Members,Wire));
            await configure.ExecuteScalarAsync();await transaction.CommitAsync();
        }
        try
        {
            async Task<(Guid Id,int Actor,bool? Claimed,string? Error)[]> Race((Guid Id,int Actor) first,(Guid Id,int Actor) second)
            {
                using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(20));
                var ready=0;var start=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                async Task<(Guid Id,int Actor,bool? Claimed,string? Error)> Attempt((Guid Id,int Actor) request)
                {
                    await using var db=new NpgsqlConnection(fixture.AdminConnectionString);await db.OpenAsync(deadline.Token);
                    await using var transaction=await db.BeginTransactionAsync(deadline.Token);
                    if(Interlocked.Increment(ref ready)==2)start.TrySetResult();
                    await start.Task.WaitAsync(deadline.Token);
                    await using var command=new NpgsqlCommand("SELECT zev.admin_reserve_meeting(@digest,@id,1,@department,'python_async','el-GR')::text",db,transaction);
                    command.Parameters.AddWithValue("digest",digests[request.Actor]);command.Parameters.AddWithValue("id",request.Id);
                    command.Parameters.AddWithValue("department",department);
                    try
                    {
                        var result=JsonSerializer.Deserialize<ZevMeetingIntake>((string)(await command.ExecuteScalarAsync(deadline.Token))!,Wire)!;
                        Check.True(ZevTeamPolicy.Valid(result.Meeting),"Race returned an invalid reservation.");
                        await transaction.CommitAsync(deadline.Token);return(request.Id,request.Actor,result.Claimed,null);
                    }
                    catch(PostgresException error) when(error.SqlState=="55000")
                    {await transaction.RollbackAsync(deadline.Token);return(request.Id,request.Actor,null,error.SqlState);}
                }
                return await Task.WhenAll(Attempt(first),Attempt(second));
            }
            async Task Finish(Guid id,int actor)
            {
                await using var db=new NpgsqlConnection(fixture.AdminConnectionString);await db.OpenAsync();
                await using var command=new NpgsqlCommand("SELECT zev.admin_finish_meeting(@digest,@id,NULL)",db);
                command.Parameters.AddWithValue("digest",digests[actor]);command.Parameters.AddWithValue("id",id);await command.ExecuteScalarAsync();
            }
            var sameId=Guid.NewGuid();var duplicate=await Race((sameId,0),(sameId,0));
            Check.True(duplicate.Count(r=>r.Claimed==true)==1&&duplicate.Count(r=>r.Claimed==false)==1,
                "Concurrent duplicate requests could dispatch twice.");
            await Finish(sameId,0);
            var distinct=await Race((Guid.NewGuid(),0),(Guid.NewGuid(),1));
            Check.True(distinct.Count(r=>r.Claimed==true)==1&&distinct.Count(r=>r.Error=="55000")==1,
                "Two independent clients exceeded the global meeting budget.");
            var winner=distinct.Single(r=>r.Claimed==true);await Finish(winner.Id,winner.Actor);
            Console.WriteLine("PASS two-connection PostgreSQL idempotency and global reservation races.");
        }
        finally
        {
            // This method is reachable only after the exact disposable fixture guard and empty-roster check.
            await using var cleanup=new NpgsqlConnection(fixture.AdminConnectionString);await cleanup.OpenAsync();
            await using var transaction=await cleanup.BeginTransactionAsync();
            await using var command=new NpgsqlCommand("""
                DELETE FROM zev.team_meetings WHERE actor_id=ANY(@actors);
                DELETE FROM zev.team_config_events WHERE actor_id=ANY(@actors);
                UPDATE zev.team_control SET revision=0,departments='[]',members='[]'
                  WHERE singleton AND revision=1 AND departments->0->>'id'=@department;
                DELETE FROM identity.admin_sessions WHERE admin_account_id=ANY(@actors);
                DELETE FROM identity.admin_organization_grants WHERE admin_account_id=ANY(@actors);
                DELETE FROM identity.admin_accounts WHERE id=ANY(@actors);
                """,cleanup,transaction);
            command.Parameters.AddWithValue("actors",actors);command.Parameters.AddWithValue("department",department.ToString());
            await command.ExecuteNonQueryAsync();await transaction.CommitAsync();
        }
    }
    private sealed class Disabled:IZevTeamProvider
    {public bool Enabled=>false;public Task<ZevMeetingResult?> MeetAsync(string topic,string language,CancellationToken ct)=>throw new InvalidOperationException();}
    private sealed class Provider:HttpMessageHandler,IHttpClientFactory
    {
        public int Calls;public string Reply="{}";
        public HttpClient CreateClient(string name){Check.True(name=="zev-web","Unexpected meeting client.");return new(this,false);}
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();Calls++;
            var payload=await request.Content!.ReadAsStringAsync(ct);
            Check.True(request.Method==HttpMethod.Post&&request.RequestUri?.AbsoluteUri=="http://zev-web:8090/meeting"&&
                request.Headers.Authorization?.Scheme=="Bearer"&&!request.Headers.Contains("Cookie")&&
                payload=="{\"topic\":\"python_async\",\"language\":\"el-GR\"}","Private data or arbitrary topic escaped meeting boundary.");
            return new(HttpStatusCode.OK){Content=new StringContent(Reply,Encoding.UTF8,"application/json")};
        }
    }
}
