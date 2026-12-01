using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminHttpChecks
{
    private async Task SocialRegistryAsync()
    {
        const string fc="lefteria_fc",academy="lefteria_fc_academy";
        var both=await database.SeedAsync(role:"super_admin",organizations:[fc,academy]);
        var firstOnly=await database.SeedAsync(role:"super_admin",organizations:[fc]);
        var marketer=await database.SeedAsync(role:"marketing",organizations:[academy]);
        using var a=Client();using var b=Client();using var c=Client();
        var login=await LoginAsync(a,both);
        var other=await LoginAsync(b,firstOnly);
        var marketing=await LoginAsync(c,marketer);
        const string settings="/api/admin/settings/social?organization_id=lefteria_fc_academy";
        using(var response=await GetAsync(a,settings,login.Cookie))
        {
            var json=await ExpectJsonAsync(response,200);
            Require(json.GetProperty("organization_id").GetString()==academy&&!json.GetProperty("meta_configured").GetBoolean(),
                "Default environment must not enable live Meta consent.");
        }
        using(var response=await GetAsync(b,settings,other.Cookie))
            await ExpectJsonAsync(response,403,"not_authorized");
        using(var response=await GetAsync(c,settings,marketing.Cookie))
            await ExpectJsonAsync(response,403,"not_authorized");
        using(var request=Mutation("/api/admin/settings/social/meta/start?organization_id=lefteria_fc_academy",
            System.Net.Http.Json.JsonContent.Create(new{})))
        {
            request.Headers.Add("Cookie",login.Cookie);
            using var response=await a.SendAsync(request);
            await ExpectJsonAsync(response,503,"social_meta_unconfigured");
        }
        string Hash(string value)=>Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(value)));
        string State()=>Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        string digest=Hash(login.Token),foreign=Hash(other.Token),nonAdmin=Hash(marketing.Token);
        var state=State();var alternate=State();var rejectedState=State();
        var page=RandomNumberGenerator.GetInt32(100000000,999999999).ToString(System.Globalization.CultureInfo.InvariantCulture)+
            RandomNumberGenerator.GetInt32(100000000,999999999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var secondPage=page+"1";
        // Disposable ciphertext-shaped fixture only. The separate vault tests
        // exercise real authenticated encryption; no provider is contacted here.
        string envelope=Convert.ToBase64String(RandomNumberGenerator.GetBytes(80));
        string Candidates(string id,string name)=>JsonSerializer.Serialize(new[]{new{
            id,name,envelope,tasks=new[]{"CREATE_CONTENT","MODERATE"},instagram_id=(string?)null}});
        using var scope=factory.Services.CreateScope();
        var store=scope.ServiceProvider.GetRequiredService<WebAdminConnections>();
        async Task<object?> Run(string sql,params (string Name,object Value)[] parameters)
        {
            await using var db=await store.OpenAsync(CancellationToken.None);
            await using var cmd=new NpgsqlCommand(sql,db);
            foreach(var p in parameters)cmd.Parameters.AddWithValue(p.Name,p.Value);
            return await cmd.ExecuteScalarAsync();
        }
        async Task Denied(string code,Func<Task<object?>> call)
        {
            try{await call();}
            catch(PostgresException e) when(e.SqlState==code){return;}
            throw new InvalidOperationException("Expected social registry denial.");
        }
        Task<object?> Begin(string d,string owner,string st)=>Run("SELECT marketing.social_authorization_begin(@d,@o,@s)",("d",d),("o",owner),("s",st));
        Task<object?> Consume(string d,string st)=>Run("SELECT marketing.social_authorization_consume(@d,@s)",("d",d),("s",st));
        Task<object?> Stage(string d,string owner,string st,string body)=>Run("SELECT marketing.social_authorization_stage(@d,@o,@s,@j::jsonb)",("d",d),("o",owner),("s",st),("j",body));
        Task<object?> Read(string d,string owner)=>Run("SELECT marketing.social_settings_read(@d,@o)::text",("d",d),("o",owner));
        Task<object?> Select(string d,string owner,string id)=>Run("SELECT marketing.social_authorization_select(@d,@o,@p)::text",("d",d),("o",owner),("p",id));
        Task<object?> Disconnect(string d,string owner,Guid id,int rev)=>Run("SELECT marketing.social_connection_disconnect(@d,@o,@id,@r)",("d",d),("o",owner),("id",id),("r",rev));
        await Denied("42501",()=>Begin(nonAdmin,academy,rejectedState));
        await Denied("42501",()=>Begin(foreign,academy,rejectedState));
        Require(await Begin(digest,academy,state) is true,"Consent state creation failed.");
        await Denied("42501",()=>Consume(foreign,state));
        Require((string?)await Consume(digest,state)==academy,"Consent lost its owner.");
        await Denied("42501",()=>Consume(digest,state));
        await Denied("42501",()=>Stage(digest,fc,state,Candidates(page,"Academy fixture")));
        Require(await Stage(digest,academy,state,Candidates(page,"Academy fixture")) is true,"Candidate stage failed.");
        await Denied("42501",()=>Stage(digest,academy,state,Candidates(page,"Replay")));
        var read=(string)(await Read(digest,academy))!;
        Require(!read.Contains(envelope,StringComparison.Ordinal)&&!read.Contains("envelope",StringComparison.Ordinal),"Credential envelope leaked.");
        using(var doc=JsonDocument.Parse(read))
            Require(doc.RootElement.GetProperty("candidates").EnumerateArray().Any(x=>x.GetProperty("id").GetString()==page),"Exact candidate missing.");
        await Denied("42501",()=>Select(digest,academy,secondPage));
        var selected=(string)(await Select(digest,academy,page))!;
        Guid id;int revision;
        using(var doc=JsonDocument.Parse(selected))
        {
            id=doc.RootElement.GetProperty("id").GetGuid();revision=doc.RootElement.GetProperty("revision").GetInt32();
            Require(doc.RootElement.GetProperty("organization_id").GetString()==academy&&revision==1,"Incorrect selected owner.");
        }
        await Denied("42501",()=>Select(digest,academy,page));
        Require(await Begin(digest,fc,alternate) is true,"First Team state failed.");
        Require((string?)await Consume(digest,alternate)==fc,"First Team callback owner mismatch.");
        Require(await Stage(digest,fc,alternate,Candidates(page,"Wrong organization fixture")) is true,"First Team stage failed.");
        await Denied("40001",()=>Select(digest,fc,page));
        var firstState=State();
        Require(await Begin(digest,fc,firstState) is true,"Second authorization failed.");
        Require((string?)await Consume(digest,firstState)==fc,"First Team state mismatch.");
        Require(await Stage(digest,fc,firstState,Candidates(secondPage,"First Team fixture")) is true,"First Team candidate failed.");
        Require(await Select(digest,fc,secondPage) is string,"First Team connection failed.");
        using(var first=JsonDocument.Parse((string)(await Read(digest,fc))!))
            Require(first.RootElement.GetProperty("connections").EnumerateArray().All(x=>x.GetProperty("external_account_id").GetString()!=page),"Academy connection leaked.");
        // Actual calendar HTTP routes: marketing can plan, but cannot
        // access credentials or attach another organization's account.
        var planId=Guid.NewGuid();
        const string period="&from=2026-12-01T00%3A00%3A00.000Z&to=2027-01-01T00%3A00%3A00.000Z";
        string PlanPath(string owner)=>"/api/admin/marketing/social-plans?organization_id="+owner;
        object Plan(int expected=0,bool archived=false,int accountRevision=1)=>new{
            id=planId,expected_revision=expected,title="Fixture social content",
            planned_at="2026-12-10T12:00:00.000Z",archived,
            targets=new[]{new{connection_id=id,connection_revision=accountRevision,caption="Fixture training announcement"}}
        };
        async Task<JsonElement> SavePlan(HttpClient caller,string cookie,string owner,object payload,int status,string? code=null)
        {
            using var request=Mutation(PlanPath(owner),System.Net.Http.Json.JsonContent.Create(payload));
            request.Headers.Add("Cookie",cookie);
            using var response=await caller.SendAsync(request);
            return await ExpectJsonAsync(response,status,code);
        }
        using(var response=await GetAsync(c,PlanPath(academy)+period,marketing.Cookie))
        {
            var json=await ExpectJsonAsync(response,200);
            Require(json.GetProperty("accounts").EnumerateArray().Any(x=>x.GetProperty("id").GetGuid()==id),"Marketing could not select own verified account.");
            Require(!json.GetRawText().Contains(envelope,StringComparison.Ordinal),"Calendar leaked credential ciphertext.");
        }
        await SavePlan(b,other.Cookie,academy,Plan(),403,"not_authorized");
        await SavePlan(a,login.Cookie,fc,Plan(),409,"social_plan_conflict");
        var plan=await SavePlan(c,marketing.Cookie,academy,Plan(),200);
        Require(plan.GetProperty("id").GetGuid()==planId&&plan.GetProperty("revision").GetInt32()==1&&
            plan.GetProperty("targets")[0].GetProperty("connection_current").GetBoolean(),"Plan was not persisted.");
        Task<object?> Delivery(string operation,string d,string owner,int rev)=>operation switch
        {
            "prepare"=>Run("SELECT marketing.prepare_social_delivery_jobs(@d,@o,@p,@r)::text",("d",d),("o",owner),("p",planId),("r",rev)),
            "read"=>Run("SELECT marketing.read_social_delivery_jobs(@d,@o,@p,@r)::text",("d",d),("o",owner),("p",planId),("r",rev)),
            "cancel"=>Run("SELECT marketing.cancel_held_social_delivery_jobs(@d,@o,@p,@r)::text",("d",d),("o",owner),("p",planId),("r",rev)),
            _=>throw new InvalidOperationException("Unknown test operation.")
        };
        async Task<JsonElement> DeliveryJson(string operation,string d,string owner,int rev)
        {
            using var json=JsonDocument.Parse((string)(await Delivery(operation,d,owner,rev))!);
            Require(!json.RootElement.GetProperty("dispatch_enabled").GetBoolean()&&
                !json.RootElement.GetRawText().Contains(envelope,StringComparison.Ordinal),"Held delivery leaked a credential or enabled dispatch.");
            return json.RootElement.Clone();
        }
        await Denied("42501",()=>Delivery("prepare",foreign,academy,1));
        await Denied("42501",()=>Delivery("read",digest,fc,1));
        await Denied("42501",()=>Delivery("cancel",digest,fc,1));
        string DeliveryPath(string owner)=>"/api/admin/marketing/social-delivery?organization_id="+owner;
        async Task<JsonElement> DeliveryHttp(HttpClient caller,string cookie,string owner,string action,int rev,int status)
        {
            using var request=Mutation(DeliveryPath(owner),System.Net.Http.Json.JsonContent.Create(new{plan_id=planId,plan_revision=rev,action}));
            request.Headers.Add("Cookie",cookie);
            using var response=await caller.SendAsync(request);
            return await ExpectJsonAsync(response,status);
        }
        await DeliveryHttp(b,other.Cookie,academy,"prepare",1,403);
        await DeliveryHttp(a,login.Cookie,fc,"prepare",1,403);
        await DeliveryHttp(c,marketing.Cookie,academy,"dispatch",1,422);
        await DeliveryHttp(a,login.Cookie,academy,"approve",1,409);
        var heldHttp=await DeliveryHttp(c,marketing.Cookie,academy,"prepare",1,200);
        Require(!heldHttp.GetProperty("dispatch_enabled").GetBoolean()&&heldHttp.GetProperty("jobs").GetArrayLength()==1,
            "HTTP preparation did not return a held job.");
        using(var response=await GetAsync(b,DeliveryPath(academy)+"&plan_id="+planId+"&plan_revision=1",other.Cookie))
            await ExpectJsonAsync(response,403);
        using(var response=await GetAsync(c,DeliveryPath(academy)+"&plan_id="+planId+"&plan_revision=1",marketing.Cookie))
        {
            var observed=await ExpectJsonAsync(response,200);
            Require(observed.GetProperty("jobs")[0].GetProperty("id").GetGuid()==heldHttp.GetProperty("jobs")[0].GetProperty("id").GetGuid(),
                "Delivery read did not return persisted job.");
        }
        Require(heldHttp.GetProperty("approval_status").GetString()=="unapproved","Preparation incorrectly approved.");
        await DeliveryHttp(c,marketing.Cookie,academy,"approve",1,403);
        await DeliveryHttp(b,other.Cookie,academy,"approve",1,403);
        await DeliveryHttp(a,login.Cookie,fc,"approve",1,403);
        var approved=await DeliveryHttp(a,login.Cookie,academy,"approve",1,200);
        Require(approved.GetProperty("approval_status").GetString()=="approved"&&
            !approved.GetProperty("dispatch_enabled").GetBoolean(),"Approval incorrectly enabled dispatch or did not persist.");
        var approvedAgain=await DeliveryHttp(a,login.Cookie,academy,"approve",1,200);
        Require(approvedAgain.GetProperty("approval_status").GetString()=="approved","Approval not idempotent.");
        await Denied("42501",()=>Run("SELECT approved_by FROM marketing.social_delivery_approvals LIMIT 1"));
        var prepared=await DeliveryJson("prepare",nonAdmin,academy,1);
        var job=prepared.GetProperty("jobs")[0];
        Require(job.GetProperty("connection_id").GetGuid()==id&&job.GetProperty("state").GetString()=="held"&&
            job.GetProperty("caption").GetString()=="Fixture training announcement"&&job.GetProperty("current").GetBoolean(),"Held snapshot incorrect.");
        var jobId=job.GetProperty("id").GetGuid();
        await Denied("42501",()=>Run("SELECT marketing.reserve_facebook_dispatch(@o,@c)",("o",academy),("c",id)));
        await Denied("42501",()=>Run("SELECT credential_envelope FROM marketing.social_connections LIMIT 1"));
        await Denied("42501",()=>Run("SELECT state FROM marketing.facebook_dispatch_attempts LIMIT 1"));
        await Denied("42501",()=>Run("SELECT login_name FROM marketing.facebook_worker_scopes LIMIT 1"));
        await Denied("42501",()=>Run("SELECT marketing.require_facebook_worker_scope(@o,@c)",("o",academy),("c",id)));
        await database.CheckFacebookReservationAsync(both,academy,planId,jobId,id);
        await database.CheckFacebookWorkerConcurrencyAsync(both,academy,planId,jobId,id);
        var repeated=await DeliveryJson("prepare",nonAdmin,academy,1);
        Require(repeated.GetProperty("jobs").GetArrayLength()==1&&repeated.GetProperty("jobs")[0].GetProperty("id").GetGuid()==jobId,"Duplicate preparation created another job.");
        await Denied("42501",()=>Run("SELECT caption FROM marketing.social_delivery_jobs LIMIT 1"));
        await Denied("42501",()=>Run("SELECT marketing.social_delivery_projection(@o,@p,1)",("o",academy),("p",planId)));
        await SavePlan(c,marketing.Cookie,academy,Plan(),409,"social_plan_conflict");
        var edited=await SavePlan(c,marketing.Cookie,academy,Plan(1),200);
        Require(edited.GetProperty("revision").GetInt32()==2,"Plan revision did not advance.");
        await Denied("40001",()=>Delivery("prepare",nonAdmin,academy,1));
        await Denied("40001",()=>Delivery("prepare",nonAdmin,academy,2));
        var stale=await DeliveryJson("read",nonAdmin,academy,1);
        Require(!stale.GetProperty("jobs")[0].GetProperty("current").GetBoolean()&&stale.GetProperty("approval_status").GetString()=="stale","Edited plan kept old approval current.");
        await DeliveryHttp(a,login.Cookie,academy,"approve",1,409);
        var cancelled=await DeliveryHttp(c,marketing.Cookie,academy,"cancel",1,200);
        Require(cancelled.GetProperty("jobs")[0].GetProperty("state").GetString()=="cancelled","Held job not cancelled.");
        var second=await DeliveryJson("prepare",nonAdmin,academy,2);
        Require(second.GetProperty("jobs")[0].GetProperty("id").GetGuid()!=jobId,"New revision reused prior job.");
        Require(second.GetProperty("approval_status").GetString()=="unapproved","New revision inherited approval.");
        await DeliveryHttp(a,login.Cookie,academy,"approve",2,200);
        var stopped=await DeliveryJson("cancel",nonAdmin,academy,2);
        Require(stopped.GetProperty("approval_status").GetString()=="stale","Cancelled job kept current approval.");
        await DeliveryHttp(a,login.Cookie,academy,"approve",2,409);
        var noResurrection=await DeliveryJson("prepare",nonAdmin,academy,2);
        Require(stopped.GetProperty("jobs")[0].GetProperty("state").GetString()=="cancelled"&&
            noResurrection.GetProperty("jobs")[0].GetProperty("state").GetString()=="cancelled","Cancelled revision was resurrected.");

        using(var response=await GetAsync(a,PlanPath(fc)+period,login.Cookie))
        {
            var json=await ExpectJsonAsync(response,200);
            Require(json.GetProperty("items").EnumerateArray().All(x=>x.GetProperty("id").GetGuid()!=planId),"Academy plan leaked into First Team.");
        }
        await Denied("40001",()=>Disconnect(digest,fc,id,revision));
        await Denied("42501",()=>Disconnect(nonAdmin,academy,id,revision));
        Require(await Disconnect(digest,academy,id,revision) is true,"Local disconnection failed.");
        await Denied("40001",()=>Disconnect(digest,academy,id,revision));
        using(var disconnected=JsonDocument.Parse((string)(await Read(digest,academy))!))
            Require(disconnected.RootElement.GetProperty("connections").EnumerateArray().Any(x=>x.GetProperty("id").GetGuid()==id&&!x.GetProperty("authorized").GetBoolean()),"Connection still authorized.");
        using(var response=await GetAsync(c,PlanPath(academy)+period,marketing.Cookie))
        {
            var json=await ExpectJsonAsync(response,200);
            var row=json.GetProperty("items").EnumerateArray().Single(x=>x.GetProperty("id").GetGuid()==planId);
            Require(!row.GetProperty("targets")[0].GetProperty("connection_current").GetBoolean(),"Disconnected target still current.");
        }
        await SavePlan(c,marketing.Cookie,academy,Plan(2),409,"social_plan_conflict");
        var archivedPlan=await SavePlan(c,marketing.Cookie,academy,Plan(2,true),200);
        Require(archivedPlan.GetProperty("archived").GetBoolean(),"Archiving a disconnected draft failed.");
        // Revocation must win even if the state was issued while authorized.
        var revocationState=State();
        Require(await Begin(digest,academy,revocationState) is true,"Revocation fixture state failed.");
        await database.RevokeOrganizationAsync(both,academy);
        await Denied("42501",()=>Consume(digest,revocationState));
        await Denied("42501",()=>Read(digest,academy));
        await Denied("42501",()=>Run("SELECT credential_envelope FROM marketing.social_connections LIMIT 1"));
        await Denied("42501",()=>Run("SELECT candidates FROM marketing.social_authorizations LIMIT 1"));
    }
}
