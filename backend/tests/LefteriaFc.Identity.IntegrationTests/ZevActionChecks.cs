using System.Text.Json;
using LefteriaFc.Application.WebAdmin;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevActionChecks
{
    private static readonly JsonSerializerOptions Wire=new()
    {PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true};

    internal static async Task RunAsync(FixtureConfiguration fixture)
    {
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
            JsonSerializer.Deserialize<T>((string)(await Run(sql,p)??throw new InvalidOperationException("Missing ZEV action result.")),Wire)
              ??throw new InvalidOperationException("Invalid ZEV action result.");
        async Task<(Guid Id,string Digest)> Seed(string role,bool both)
        {
            var id=Guid.NewGuid();var digest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
            await Run("""
                INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
                VALUES(@id,@username,'Synthetic ZEV actions',@role,true,'$2b$12$'||repeat('A',53),false,false);
                INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(@id,'lefteria_fc');
                INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
                SELECT gen_random_uuid(),@digest,@id,repeat('2',64),t,t+interval '1 hour' FROM (SELECT clock_timestamp() AS t) q;
                """,("id",id),("username","ZevActionFixture-"+id.ToString("N")),("role",role),("digest",digest));
            if(both)await Run("INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(@id,'lefteria_fc_academy')",("id",id));
            return(id,digest);
        }
        async Task Refuse(string state,string sql,params (string Name,object Value)[] p)
        {
            await transaction.SaveAsync("action_refusal");
            try{await Run(sql,p);}
            catch(PostgresException error) when(error.SqlState==state)
            {await transaction.RollbackAsync("action_refusal");await transaction.ReleaseAsync("action_refusal");return;}
            throw new InvalidOperationException("ZEV accepted an invalid action.");
        }
        const string boardSql="SELECT zev.admin_read_actions(@digest)::text";
        const string feeSql="SELECT zev.admin_execute_action(@digest,@id,@plan,'academy_fee_report',DATE '2026-12-01',NULL,NULL,false)::text";
        const string safetySql="SELECT zev.admin_execute_action(@digest,@id,NULL,'footvers_safety_report',NULL,NULL,NULL,false)::text";
        const string draftSql="SELECT zev.admin_execute_action(@digest,@id,@plan,'playerx_draft',NULL,'passing_execution',@revision,@confirmed)::text";
        try
        {
            var owner=await Seed("super_admin",true);var other=await Seed("super_admin",true);
            var manager=await Seed("manager",true);var narrow=await Seed("super_admin",false);
            await Refuse("42501",boardSql,("digest",manager.Digest));
            await Refuse("42501",safetySql,("digest",narrow.Digest),("id",Guid.NewGuid()));
            await Refuse("22023","SELECT zev.admin_execute_action(@digest,gen_random_uuid(),NULL,'shell',NULL,NULL,NULL,false)",("digest",owner.Digest));

            var plan=Guid.NewGuid();
            await Run("SELECT zev.admin_create_brain_plan(@digest,@plan,'club_finance','balanced','local','none')",
                ("digest",owner.Digest),("plan",plan));
            var id=Guid.NewGuid();
            var fees=await Read<ZevActionReceipt>(feeSql,("digest",owner.Digest),("id",id),("plan",plan));
            Check.True(ZevActionPolicy.Valid(fees)&&fees.Fees is not null&&fees.PlanId==plan,"Finance action failed.");
            using(var canonical=JsonDocument.Parse((string)(await Run("""
                SELECT finance.read_admin_accounting_overview(@digest,'lefteria_fc_academy',DATE '2026-12-01')::text
                """,("digest",owner.Digest)))!))
            {
                var t=canonical.RootElement.GetProperty("academy_training_fees");
                var g=canonical.RootElement.GetProperty("general_charges");
                Check.True(fees.Fees!.Training.OpenCents==t.GetProperty("open_cents").GetInt64()&&
                    fees.Fees.Training.ReviewCents==t.GetProperty("review_cents").GetInt64()&&
                    fees.Fees.General.OutstandingCents==g.GetProperty("outstanding_cents").GetInt64(),
                    "ZEV finance report differs from canonical authority.");
            }
            var replay=await Read<ZevActionReceipt>(feeSql,("digest",owner.Digest),("id",id),("plan",plan));
            Check.True(replay==fees,"Financial retry did not retain original observation.");
            await Refuse("23505",feeSql,("digest",other.Digest),("id",id),("plan",plan));
            await Refuse("23505",safetySql,("digest",owner.Digest),("id",id));

            var safety=await Read<ZevActionReceipt>(safetySql,("digest",owner.Digest),("id",Guid.NewGuid()));
            using(var canonical=JsonDocument.Parse((string)(await Run(
                "SELECT club.footvers_safety_inbox(@digest,'lefteria_fc','overview',NULL)::text",("digest",owner.Digest)))!))
                Check.True(ZevActionPolicy.Valid(safety)&&safety.Safety!.Total==canonical.RootElement.GetProperty("total").GetInt64()&&
                    safety.Safety.Urgent==canonical.RootElement.GetProperty("urgent").GetInt64(),"Safety report differs from canonical inbox.");
            Check.True((await Read<ZevActionBoard>(boardSql,("digest",other.Digest))).Total==0,"History crossed actor scope.");

            var schoolPlan=Guid.NewGuid();
            await Run("SELECT zev.admin_create_brain_plan(@digest,@plan,'playerx_content','balanced','local','none')",
                ("digest",owner.Digest),("plan",schoolPlan));
            var current=await Run("""
                SELECT coalesce((SELECT revision FROM hub.playerx_agents
                  WHERE organization_id='lefteria_fc_academy' AND agent='passing_execution'),0)
                """);
            var revision=(long)current!;
            await Run("""
                SELECT hub.configure_playerx_agent(@digest,'lefteria_fc_academy','passing_execution',@revision,true,10::smallint,12::smallint,'el')
                """,("digest",owner.Digest),("revision",revision));
            revision++;
            var draftId=Guid.NewGuid();
            await Refuse("22023",draftSql,("digest",owner.Digest),("id",draftId),("plan",schoolPlan),("revision",revision),("confirmed",false));
            await Refuse("22023",draftSql,("digest",owner.Digest),("id",draftId),("plan",plan),("revision",revision),("confirmed",true));
            var queued=await Read<ZevActionReceipt>(draftSql,("digest",owner.Digest),("id",draftId),("plan",schoolPlan),
                ("revision",revision),("confirmed",true));
            Check.True(ZevActionPolicy.Valid(queued)&&queued.Draft!.BriefId==draftId&&queued.Draft.Status=="pending",
                "Existing PlayerX draft was not queued.");
            var duplicate=await Read<ZevActionReceipt>(draftSql,("digest",owner.Digest),("id",draftId),("plan",schoolPlan),
                ("revision",revision),("confirmed",true));
            Check.True(duplicate==queued,"Draft retry did not retain original receipt.");
            Check.True(await Run("SELECT count(*)=1 FROM hub.ai_education_briefs WHERE id=@id AND status='pending'",("id",draftId)) is true,
                "Draft not recorded exactly once.");
            var board=await Read<ZevActionBoard>(boardSql,("digest",owner.Digest));
            Check.True(ZevActionPolicy.Valid(board)&&board.Total==3,"Action history is incomplete.");
            await Run("DELETE FROM identity.admin_organization_grants WHERE admin_account_id=@id AND organization_id='lefteria_fc_academy'",("id",owner.Id));
            await Refuse("42501",boardSql,("digest",owner.Digest));
            await Refuse("42501",safetySql,("digest",owner.Digest),("id",Guid.NewGuid()));
        }
        finally{await transaction.RollbackAsync();}
    }
}
