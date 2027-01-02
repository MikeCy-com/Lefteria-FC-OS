using System.Net;
using System.Text;
using System.Text.Json;
using LefteriaFc.Api.Zev;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevBrainChecks
{
    private static readonly JsonSerializerOptions Wire=new()
    {PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true};

    internal static async Task RunAsync(FixtureConfiguration fixture)
    {
        await ProviderChecksAsync();
        FixtureConfiguration.ValidateConnection(fixture.AdminConnectionString,fixture.AdminUsername);
        await using var connection=new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var transaction=await connection.BeginTransactionAsync();
        async Task<object?> Run(string sql,params (string Name,object Value)[] parameters)
        {
            await using var cmd=new NpgsqlCommand(sql,connection,transaction);
            foreach(var (name,value) in parameters)cmd.Parameters.AddWithValue(name,value);
            return await cmd.ExecuteScalarAsync();
        }
        async Task<T> Read<T>(string sql,params (string Name,object Value)[] p) where T:class =>
            JsonSerializer.Deserialize<T>((string)(await Run(sql,p)??throw new InvalidOperationException("Missing ZEV result.")),Wire)
              ??throw new InvalidOperationException("Invalid ZEV result.");
        async Task<(Guid Id,string Digest)> Seed(string role,bool both)
        {
            var id=Guid.NewGuid();
            var digest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
            await Run("""
                INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
                VALUES(@id,@username,'Synthetic ZEV brain',@role,true,'$2b$12$'||repeat('A',53),false,false);
                INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(@id,'lefteria_fc');
                INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
                SELECT gen_random_uuid(),@digest,@id,repeat('2',64),t,t+interval '1 hour' FROM (SELECT clock_timestamp() AS t) q;
                """,("id",id),("username","ZevBrainFixture-"+id.ToString("N")),("role",role),("digest",digest));
            if(both)await Run("INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(@id,'lefteria_fc_academy')",("id",id));
            return(id,digest);
        }
        async Task Refuse(string state,string sql,params (string Name,object Value)[] p)
        {
            await transaction.SaveAsync("brain_refusal");
            try{await Run(sql,p);}
            catch(PostgresException error) when(error.SqlState==state)
            {
                await transaction.RollbackAsync("brain_refusal");await transaction.ReleaseAsync("brain_refusal");return;
            }
            throw new InvalidOperationException("ZEV accepted an invalid brain request.");
        }
        const string boardSql="SELECT zev.admin_read_brain(@digest,NULL,NULL)::text";
        const string createSql="SELECT zev.admin_create_brain_plan(@digest,@id,@goal,@priority,@mode,@tier)::text";
        const string knowledgeSql="""
            SELECT zev.admin_put_brain_knowledge(@digest,@id,@revision,@scope,'research','Public research',
              'Public coaching summary.','https://example.org/research',@state,NULL)::text
            """;
        async Task<ZevPlanIntake> Plan(string digest,Guid id,string goal="football_research",
            string priority="balanced",string mode="assisted",string tier="economy")=>
            await Read<ZevPlanIntake>(createSql,("digest",digest),("id",id),("goal",goal),("priority",priority),("mode",mode),("tier",tier));
        async Task CheckNoteCreates(string owner,string second,string manager,string narrow)
        {
            const string sql="""
                SELECT zev.admin_put_brain_knowledge(@digest,@id,@revision,@scope,'note',@title,@body,
                  nullif(@source,''),@state,nullif(@expiry,'')::date)::text
                """;
            (string,object)[] Input(Guid id,string? actor=null,long revision=0,string scope="general",
                string title="Compact lesson",string body="Έλεγχος πριν την αλλαγή.",string source="",
                string state="draft",string expiry="") =>
                [("digest",actor??owner),("id",id),("revision",revision),("scope",scope),("title",title),
                 ("body",body),("source",source),("state",state),("expiry",expiry)];
            async Task Put((string Name,object Value)[] args)
            {
                var row=await Read<ZevKnowledge>(sql,args);
                var input=args.ToDictionary(a=>a.Name,a=>a.Value);
                Check.True(row.Id==(Guid)input["id"]&&row.Revision==(long)input["revision"]+1,
                    "Note identity or revision was substituted.");
            }
            var first=Guid.NewGuid();
            const string version="SELECT xmin::text FROM zev.brain_control WHERE singleton";
            var before=await Run(version);
            await Put(Input(first));
            Check.True(before is string&&!Equals(before,await Run(version)),
                "A repeatable-read writer could still use the old control snapshot.");
            // A second transaction cannot pass the control lock while the create is uncommitted.
            await using(var contender=new NpgsqlConnection(fixture.AdminConnectionString))
            {
                await contender.OpenAsync();
                await using var probe=new NpgsqlCommand("SELECT singleton FROM zev.brain_control WHERE singleton FOR UPDATE NOWAIT",contender);
                try{await probe.ExecuteScalarAsync();throw new InvalidOperationException("Note create did not serialize writers.");}
                catch(PostgresException error) when(error.SqlState=="55P03"){}
            }
            await Refuse("42501",sql,Input(Guid.NewGuid(),manager));
            await Refuse("42501",sql,Input(Guid.NewGuid(),narrow));
            await Refuse("40001",sql,Input(first));
            await Refuse("23505",sql,Input(Guid.NewGuid()));
            Check.True(await Run("""
                SELECT (SELECT count(*) FROM zev.brain_knowledge WHERE kind='note')=1
                  AND (SELECT count(*) FROM zev.brain_knowledge_events WHERE knowledge_id=@id)=1
                """,("id",first)) is true,"Duplicate created a note or audit revision.");

            // Exercise just this migration in the disposable transaction. The old schema
            // allows a duplicate, and reapplying must preserve both identities and events.
            var migration=new ZevKnowledgeNoteDuplicates();
            await Run(((SqlOperation)migration.DownOperations.Single()).Sql);
            var historical=Guid.NewGuid();
            await Put(Input(historical));
            await Run(((SqlOperation)migration.UpOperations.Single()).Sql);
            await Refuse("23505",sql,Input(Guid.NewGuid()));
            Check.True(await Run("""
                SELECT count(*)=2 FROM zev.brain_knowledge k
                JOIN zev.brain_knowledge_events e ON e.knowledge_id=k.id AND e.revision=k.revision
                WHERE k.id IN (@first,@historical) AND k.revision=1 AND k.state='draft'
                """,("first",first),("historical",historical)) is true,"Migration changed existing notes or audit events.");

            await Put(Input(Guid.NewGuid(),second));
            await Put(Input(Guid.NewGuid(),scope:"playerx"));
            await Put(Input(Guid.NewGuid(),title:"Another lesson"));
            await Put(Input(Guid.NewGuid(),body:"Έλεγχος μετά την αλλαγή."));
            await Put(Input(Guid.NewGuid(),source:"https://example.org/lesson"));
            await Put(Input(Guid.NewGuid(),expiry:"2099-01-01"));
            await Refuse("23505",sql,Input(Guid.NewGuid(),expiry:"2099-01-01"));
            await Put(Input(Guid.NewGuid(),state:"reviewed"));
            await Refuse("23505",sql,Input(Guid.NewGuid(),state:"reviewed"));
            await Put(Input(first,revision:1,state:"reviewed"));
            await Put(Input(first,revision:2,state:"archived"));
            for(var i=0;i<2;i++)await Put(Input(Guid.NewGuid(),scope:"platform",title:"[ZEV Task] Repeat"));
        }
        try
        {
            var owner=await Seed("super_admin",true);
            var second=await Seed("super_admin",true);
            var third=await Seed("super_admin",true);
            var manager=await Seed("manager",true);
            var narrow=await Seed("super_admin",false);
            await Refuse("42501",boardSql,("digest",manager.Digest));
            await Refuse("42501",boardSql,("digest",narrow.Digest));
            await Refuse("22023","SELECT zev.admin_read_brain(@digest,'foreign',NULL)",("digest",owner.Digest));

            await transaction.SaveAsync("new_note_checks");
            await CheckNoteCreates(owner.Digest,second.Digest,manager.Digest,narrow.Digest);
            await transaction.RollbackAsync("new_note_checks");
            await transaction.ReleaseAsync("new_note_checks");

            var id=Guid.NewGuid();var draftId=Guid.NewGuid();var otherId=Guid.NewGuid();
            async Task<ZevKnowledge> Note(Guid noteId,long revision,string scope,string state)=>
                await Read<ZevKnowledge>(knowledgeSql,("digest",owner.Digest),("id",noteId),("revision",revision),("scope",scope),("state",state));
            var note=await Note(id,0,"football","reviewed");
            Check.True(ZevBrainPolicy.Valid(note)&&note.Revision==1,"Knowledge create failed.");
            await Note(draftId,0,"football","draft");await Note(otherId,0,"club","reviewed");
            await Refuse("40001",knowledgeSql,("digest",owner.Digest),("id",id),("revision",0L),("scope","football"),("state","reviewed"));

            var planId=Guid.NewGuid();
            var local=await Plan(owner.Digest,planId,mode:"local",tier:"none");
            Check.True(!local.Claimed&&ZevBrainPolicy.Valid(local.Plan)&&local.Plan.Approach=="thorough"&&
                local.Plan.KnowledgeRefs.Count==1&&local.Plan.KnowledgeRefs[0].Id==id&&local.Plan.KnowledgeRefs[0].Current,
                "Local planning did not link only relevant reviewed knowledge.");
            var view=ZevBrainPolicy.View(local.Plan);
            Check.True(view.Steps.Last().Code=="research_review"&&view.Steps.Last().Authority=="review","Mandatory approval missing.");
            await Note(id,1,"football","archived");
            var snapshot=await Read<ZevBrainSnapshot>(boardSql,("digest",owner.Digest));
            Check.True(ZevBrainPolicy.Valid(snapshot)&&snapshot.Plans.Single().KnowledgeRefs.Single().Current==false&&
                snapshot.Plans.Single().KnowledgeRefs.Single().Title is null,"Stale reference exposed obsolete knowledge.");
            var filtered=await Read<ZevBrainSnapshot>("SELECT zev.admin_read_brain(@digest,'football','coaching')::text",("digest",owner.Digest));
            Check.True(filtered.KnowledgeTotal==2&&filtered.Knowledge.All(k=>k.Scope=="football"),"Knowledge filter crossed scope.");
            Check.True(await Run("SELECT count(*)=4 FROM zev.brain_knowledge_events") is true,"Missing knowledge revision audit.");

            var assistedId=Guid.NewGuid();
            var first=await Plan(owner.Digest,assistedId);
            Check.True(first.Claimed&&first.Plan.ModelState=="reserved"&&ZevBrainPolicy.Valid(first.Plan),"Model reservation missing.");
            var retry=await Plan(owner.Digest,assistedId);
            Check.True(!retry.Claimed&&retry.Plan.Id==assistedId,"Duplicate request consumed model budget.");
            await Refuse("23505",createSql,("digest",second.Digest),("id",assistedId),("goal","football_research"),
                ("priority","balanced"),("mode","assisted"),("tier","economy"));
            await Refuse("42501","SELECT zev.admin_finish_brain_plan(@digest,@id,'focused')",("digest",second.Digest),("id",assistedId));
            await Refuse("22023","SELECT zev.admin_finish_brain_plan(@digest,@id,'execute')",("digest",owner.Digest),("id",assistedId));
            var complete=await Read<ZevPlanRecord>("SELECT zev.admin_finish_brain_plan(@digest,@id,'focused')::text",("digest",owner.Digest),("id",assistedId));
            Check.True(complete.ModelState=="completed"&&complete.Approach=="focused"&&ZevBrainPolicy.Valid(complete),"Model selection failed.");
            Check.True(ZevBrainPolicy.View(complete).Steps.Last().Authority=="review","Model removed review boundary.");
            for(var i=0;i<7;i++)Check.True((await Plan(owner.Digest,Guid.NewGuid())).Claimed,"Actor reservation failed.");
            Check.True(!(await Plan(owner.Digest,Guid.NewGuid())).Claimed,"Actor model limit bypassed.");
            for(var i=0;i<8;i++)Check.True((await Plan(second.Digest,Guid.NewGuid())).Claimed,"Second actor reservation failed.");
            for(var i=0;i<4;i++)Check.True((await Plan(third.Digest,Guid.NewGuid())).Claimed,"Global reservation failed.");
            Check.True(!(await Plan(third.Digest,Guid.NewGuid())).Claimed,"Global model limit bypassed.");
            Check.True(await Run("SELECT count(*)=20 FROM zev.brain_plans WHERE model_tier<>'none'") is true,"Wrong reservation count.");
            await Run("DELETE FROM identity.admin_organization_grants WHERE admin_account_id=@id AND organization_id='lefteria_fc_academy'",("id",owner.Id));
            await Refuse("42501",boardSql,("digest",owner.Digest));
            Check.True(await Run("""
                SELECT NOT has_schema_privilege(@role,'zev','USAGE') AND
                  NOT has_function_privilege(@role,'zev.admin_read_brain(text,text,text)','EXECUTE') AND
                  NOT has_function_privilege(@role,'zev.guard_new_note()','EXECUTE') AND
                  NOT has_table_privilege(@role,'zev.brain_knowledge','SELECT')
                """,("role",fixture.AppUsername)) is true,"Mobile role gained knowledge authority.");
        }
        finally{await transaction.RollbackAsync();}
    }

    private static async Task ProviderChecksAsync()
    {
        const string key="synthetic-zev-provider-header";
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        {
            ["Zev:Brain:ApiKey"]=key,["Zev:Brain:EconomyModel"]="synthetic-economy",["Zev:Brain:AdvancedModel"]="synthetic-advanced"
        }).Build();
        using var fake=new FakeProvider();
        var disabled=new ZevBrainSettings(config);
        Check.True(!disabled.EconomyAvailable&&!disabled.AdvancedAvailable&&
            await new ZevBrainModel(disabled,fake).SelectApproachAsync("engineering_review","quality","advanced",default) is null&&fake.Calls==0,
            "Disabled brain reached provider.");
        config["Zev:Brain:Enabled"]="true";
        var settings=new ZevBrainSettings(config);var model=new ZevBrainModel(settings,fake);
        var req=new ZevPlanCommand(Guid.NewGuid(),"engineering_review","quality","assisted");
        Check.True(ZevBrainPolicy.SelectTier(req,true,true)=="advanced"&&
            ZevBrainPolicy.SelectTier(req with{Priority="balanced"},true,true)=="economy"&&
            ZevBrainPolicy.SelectTier(req with{Goal="club_finance"},true,true)=="none"&&
            ZevBrainPolicy.SelectTier(req with{Mode="local"},true,true)=="none","Model routing ignored policy.");
        Check.True(await model.SelectApproachAsync("club_finance","quality","economy",default) is null&&fake.Calls==0,
            "Predictable private task reached model.");
        Check.True(await model.SelectApproachAsync("engineering_review","quality","advanced",default)=="thorough","Valid model response rejected.");
        using(var json=JsonDocument.Parse(fake.Body))
        {
            var root=json.RootElement;
            Check.True(root.GetProperty("input").GetString()=="engineering_review quality"&&
                root.GetProperty("model").GetString()=="synthetic-advanced"&&
                !root.GetProperty("store").GetBoolean()&&root.GetProperty("tools").GetArrayLength()==0&&
                !fake.Body.Contains(key)&&!fake.Body.Contains(req.RequestId.ToString()),"Provider saw unexpected private input.");
        }
        foreach(var reply in new[]{"{}",Envelope("""{"approach":"execute"}"""),Envelope("""{"approach":"focused","command":"deploy"}"""),
            Envelope("""{"approach":"focused","approach":"thorough"}"""),new string('x',32769)})
        {
            fake.Reply=reply;
            Check.True(await model.SelectApproachAsync("football_research","balanced","economy",default) is null,"Unsafe model output accepted.");
        }
    }

    private static string Envelope(string text)=>JsonSerializer.Serialize(new{status="completed",
        output=new[]{new{type="message",role="assistant",content=new[]{new{type="output_text",text}}}}});
    private sealed class FakeProvider:HttpMessageHandler,IHttpClientFactory
    {
        public int Calls{get;private set;}
        public string Body{get;private set;}="";
        public string Reply{get;set;}=Envelope("""{"approach":"thorough"}""");
        public HttpClient CreateClient(string name)=>new(this,disposeHandler:false);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            Check.True(request.Method==HttpMethod.Post&&request.RequestUri?.AbsoluteUri=="https://api.openai.com/v1/responses"&&
                request.Headers.Authorization?.Parameter=="synthetic-zev-provider-header"&&!request.Headers.Contains("Cookie"),"Unexpected provider destination.");
            Body=await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(Reply,Encoding.UTF8,"application/json")};
        }
    }
}
