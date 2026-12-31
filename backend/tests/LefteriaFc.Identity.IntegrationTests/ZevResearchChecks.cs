using System.Net;
using System.Text;
using System.Text.Json;
using LefteriaFc.Api.Zev;
using LefteriaFc.Application.WebAdmin;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevResearchChecks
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
            JsonSerializer.Deserialize<T>((string)(await Run(sql,p)??throw new InvalidOperationException("Missing research result.")),Wire)
              ??throw new InvalidOperationException("Invalid research result.");
        async Task<(Guid Id,string Digest)> Seed(string role,bool both)
        {
            var id=Guid.NewGuid();var digest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
            await Run("""
                INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
                VALUES(@id,@username,'Synthetic ZEV research',@role,true,'$2b$12$'||repeat('A',53),false,false);
                INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(@id,'lefteria_fc');
                INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
                SELECT gen_random_uuid(),@digest,@id,repeat('2',64),t,t+interval '1 hour' FROM (SELECT clock_timestamp() AS t) q;
                """,("id",id),("username","ZevResearchFixture-"+id.ToString("N")),("role",role),("digest",digest));
            if(both)await Run("INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(@id,'lefteria_fc_academy')",("id",id));
            return(id,digest);
        }
        async Task Refuse(string state,string sql,params (string Name,object Value)[] p)
        {
            await transaction.SaveAsync("research_refusal");
            try{await Run(sql,p);}
            catch(PostgresException error) when(error.SqlState==state)
            {await transaction.RollbackAsync("research_refusal");await transaction.ReleaseAsync("research_refusal");return;}
            throw new InvalidOperationException("ZEV accepted an invalid research request.");
        }
        const string boardSql="SELECT zev.admin_read_research(@digest)::text";
        const string reserveSql="SELECT zev.admin_reserve_research(@digest,@id,@topic)::text";
        const string finishSql="SELECT zev.admin_finish_research(@digest,@id,1,@articles::jsonb)::text";
        const string importSql="SELECT zev.admin_import_research(@digest,@id,@pmid)::text";
        const string pmid="123456789";
        async Task<ZevResearchIntake> Reserve(string digest,Guid id)=>
            await Read<ZevResearchIntake>(reserveSql,("digest",digest),("id",id),("topic","decision_making"));
        try
        {
            var owner=await Seed("super_admin",true);var other=await Seed("super_admin",true);
            var third=await Seed("super_admin",true);var manager=await Seed("manager",true);
            var narrow=await Seed("super_admin",false);
            await Refuse("42501",boardSql,("digest",manager.Digest));
            await Refuse("42501",reserveSql,("digest",narrow.Digest),("id",Guid.NewGuid()),("topic","youth_training"));
            await Refuse("22023",reserveSql,("digest",owner.Digest),("id",Guid.NewGuid()),("topic","arbitrary_url"));
            var id=Guid.NewGuid();
            var intake=await Reserve(owner.Digest,id);
            Check.True(intake.Claimed&&ZevResearchPolicy.Valid(intake.Search)&&intake.Search.State=="reserved","Research reservation failed.");
            Check.True(!(await Reserve(owner.Digest,id)).Claimed,"Research retry claimed a second dispatch.");
            await Refuse("23505",reserveSql,("digest",other.Digest),("id",id),("topic","decision_making"));
            await Refuse("42501",importSql,("digest",owner.Digest),("id",id),("pmid",pmid));
            await Refuse("22023",finishSql,("digest",owner.Digest),("id",id),("articles","""[{"pmid":"https://evil.invalid","title":"bad","journal":null,"year":null}]"""));
            var articles=JsonSerializer.Serialize(new[]{new ZevResearchArticle(pmid,"Synthetic public research","Synthetic journal",2026)},Wire);
            var completed=await Read<ZevResearchSearch>(finishSql,("digest",owner.Digest),("id",id),("articles",articles));
            Check.True(ZevResearchPolicy.Valid(completed)&&completed.State=="completed"&&completed.Articles.Single().Pmid==pmid,
                "Research source was not persisted.");
            await Refuse("42501",importSql,("digest",other.Digest),("id",id),("pmid",pmid));
            var imported=await Read<ZevResearchImport>(importSql,("digest",owner.Digest),("id",id),("pmid",pmid));
            var duplicate=await Read<ZevResearchImport>(importSql,("digest",owner.Digest),("id",id),("pmid",pmid));
            Check.True(imported.Created&&!duplicate.Created&&imported.KnowledgeId==duplicate.KnowledgeId,
                "Duplicate article created another note.");
            Check.True(await Run("""
                SELECT count(*)=1 FROM zev.brain_knowledge WHERE id=@id AND state='draft' AND scope='football'
                  AND source_url='https://europepmc.org/article/MED/'||@pmid AND kind='research'
                """,("id",imported.KnowledgeId),("pmid",pmid)) is true,"Imported citation was not an unreviewed knowledge draft.");
            var second=Guid.NewGuid();await Reserve(owner.Digest,second);
            await Read<ZevResearchSearch>(finishSql,("digest",owner.Digest),("id",second),("articles",articles));
            Check.True(!(await Read<ZevResearchImport>(importSql,("digest",owner.Digest),("id",second),("pmid",pmid))).Created,
                "Same article was imported again from another search.");
            var failedId=Guid.NewGuid();await Reserve(owner.Digest,failedId);
            var failed=await Read<ZevResearchSearch>("SELECT zev.admin_finish_research(@digest,@id,NULL,NULL)::text",("digest",owner.Digest),("id",failedId));
            Check.True(ZevResearchPolicy.Valid(failed)&&failed.State=="failed","Failed research was not recorded.");
            await Reserve(owner.Digest,Guid.NewGuid());
            await Refuse("55000",reserveSql,("digest",owner.Digest),("id",Guid.NewGuid()),("topic","decision_making"));
            var history=await Read<ZevResearchHistory>(boardSql,("digest",owner.Digest));
            Check.True(ZevResearchPolicy.Valid(history)&&history.Total==4,"Research history/budget inconsistent.");
            Check.True((await Read<ZevResearchHistory>(boardSql,("digest",other.Digest))).Total==0,"Research history crossed actor scope.");
            for(var i=0;i<4;i++){await Reserve(other.Digest,Guid.NewGuid());await Reserve(third.Digest,Guid.NewGuid());}
            var fourth=await Seed("super_admin",true);
            await Refuse("55000",reserveSql,("digest",fourth.Digest),("id",Guid.NewGuid()),("topic","goalkeeping"));
            await Run("DELETE FROM identity.admin_organization_grants WHERE admin_account_id=@id AND organization_id='lefteria_fc_academy'",("id",owner.Id));
            await Refuse("42501",boardSql,("digest",owner.Digest));
            Check.True(await Run("""
                SELECT NOT has_schema_privilege(@role,'zev','USAGE') AND
                  NOT has_function_privilege(@role,'zev.admin_read_research(text)','EXECUTE') AND
                  NOT has_table_privilege(@role,'zev.research_searches','SELECT')
                """,("role",fixture.AppUsername)) is true,"Mobile role gained research authority.");
        }
        finally{await transaction.RollbackAsync();}
    }

    private static async Task ProviderChecksAsync()
    {
        using var fake=new FakeProvider();
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>()).Build();
        var disabled=new ZevResearchProvider(new ZevResearchSettings(config),fake);
        Check.True(await disabled.SearchAsync("youth_training",default) is null&&fake.Calls==0,"Disabled research called provider.");
        config["Zev:Research:Enabled"]="true";
        var provider=new ZevResearchProvider(new ZevResearchSettings(config),fake);
        Check.True(await provider.SearchAsync("https://evil.invalid",default) is null&&fake.Calls==0,"Arbitrary search reached provider.");
        fake.Reply="""
          {"hitCount":4,"resultList":{"result":[
            {"id":"123456789","source":"MED","title":"Synthetic  public article","journalTitle":"Journal","pubYear":"2026"},
            {"id":"123456789","source":"MED","title":"Duplicate"},
            {"id":"234567890","source":"PPR","title":"Preprint"},
            {"id":"345678901","source":"MED","title":"Second article"}]}}
          """;
        var result=await provider.SearchAsync("youth_training",default);
        Check.True(result is not null&&ZevResearchPolicy.Valid(result)&&result.HitCount==4&&result.Articles.Count==2&&
            result.Articles[0].Title=="Synthetic public article"&&result.Articles[1].Year is null,"Metadata validation failed.");
        fake.Reply="""{"hitCount":0,"resultList":{"result":[]}}""";
        Check.True((await provider.SearchAsync("youth_training",default))?.HitCount==0,"Empty result was not verified.");
        foreach(var reply in new[]{"{}", """{"hitCount":0,"hitCount":1,"resultList":{"result":[]}}""",
            """{"hitCount":-1,"resultList":{"result":[]}}""",new string('x',131073)})
        {
            fake.Reply=reply;
            Check.True(await provider.SearchAsync("youth_training",default) is null,"Malformed research response accepted.");
        }
    }

    private sealed class FakeProvider:HttpMessageHandler,IHttpClientFactory
    {
        public int Calls{get;private set;}
        public string Reply{get;set;}="{}";
        public HttpClient CreateClient(string name)=>new(this,disposeHandler:false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            var uri=request.RequestUri!;
            Check.True(request.Method==HttpMethod.Get&&uri.Scheme=="https"&&uri.Host=="www.ebi.ac.uk"&&
                uri.AbsolutePath=="/europepmc/webservices/rest/search"&&
                Uri.UnescapeDataString(uri.Query)=="?query="+ZevResearchPolicy.Query("youth_training")+"&format=json&resultType=lite&pageSize=8"&&
                request.Headers.Authorization is null&&!request.Headers.Contains("Cookie")&&request.Content is null,
                "Research received unexpected input or destination.");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(Reply,Encoding.UTF8,"application/json")});
        }
    }
}
