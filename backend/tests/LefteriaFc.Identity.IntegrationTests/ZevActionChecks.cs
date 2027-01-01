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
            const string debtorsSql="SELECT zev.admin_read_debtors(@digest,DATE '2099-12-01',@offset)::text";
            await Refuse("42501",debtorsSql,("digest",manager.Digest),("offset",0));
            await Refuse("42501",debtorsSql,("digest",narrow.Digest),("offset",0));
            await Refuse("22023",debtorsSql,("digest",owner.Digest),("offset",-1));
            await Refuse("22023","SELECT zev.admin_read_debtors(@digest,DATE '2099-12-02',0)",("digest",owner.Digest));
            var parent=Guid.NewGuid();
            var prefix="zev-debtor-"+Guid.NewGuid().ToString("N")+"-";
            await Run("""
                INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at)
                  VALUES(@parent,'35799000123','parent','Synthetic ZEV payer',true,'mobile',clock_timestamp());
                INSERT INTO club.players(id,organization_id,name,number,position,team_type,is_active,is_archived,is_transferred,has_explicit_picker_fields)
                  SELECT @prefix||lpad(n::text,3,'0'),'lefteria_fc_academy','Synthetic ZEV player '||lpad(n::text,3,'0'),
                    1,'Forward','Academy',true,false,false,true FROM generate_series(1,103) n;
                INSERT INTO finance.training_fee_issues(id,organization_id,player_id,payer_identity_id,fee_month,amount_cents,
                  payer_phone,payer_email,payer_first_name,payer_last_name,issued_by)
                  SELECT gen_random_uuid(),'lefteria_fc_academy',@prefix||lpad(n::text,3,'0'),@parent,DATE '2099-12-01',6000,
                    '+35799000123','zev@example.invalid','Synthetic','Payer',@actor FROM generate_series(1,103) n;
                UPDATE finance.training_fee_issues SET status='review_required' WHERE player_id=@prefix||'101';
                SELECT finance.record_admin_training_fee_cash(@digest,'lefteria_fc_academy',
                  (SELECT id FROM finance.training_fee_issues WHERE player_id=@prefix||'102'),gen_random_uuid(),'');
                SELECT finance.cancel_admin_future_training_fee(@digest,'lefteria_fc_academy',
                  (SELECT id FROM finance.training_fee_issues WHERE player_id=@prefix||'103'),gen_random_uuid(),'Synthetic test cancellation');
                """,("parent",parent),("prefix",prefix),("actor",owner.Id),("digest",owner.Digest));
            var page=await Read<ZevDebtorReport>(debtorsSql,("digest",owner.Digest),("offset",0));
            var last=await Read<ZevDebtorReport>(debtorsSql,("digest",owner.Digest),("offset",100));
            Check.True(ZevDebtorPolicy.Valid(page,new DateOnly(2099,12,1),0)&&
                ZevDebtorPolicy.Valid(last,new DateOnly(2099,12,1),100)&&page.Total==101&&
                page.OpenCount==100&&page.ReviewCount==1&&page.OpenCents==600000&&page.ReviewCents==6000&&
                page.NextOffset==100&&last.Rows.Single().Status=="review_required"&&last.NextOffset is null,
                "Debtor report lost a page or mixed open, review, paid and cancelled fees.");
            var empty=await Read<ZevDebtorReport>(debtorsSql,("digest",owner.Digest),("offset",200));
            Check.True(ZevDebtorPolicy.Valid(empty,new DateOnly(2099,12,1),200)&&empty.Rows.Count==0&&empty.Total==101,
                "Debtor report beyond last page was inconsistent.");
            Check.True((await Read<ZevActionBoard>(boardSql,("digest",owner.Digest))).Total==0,
                "Private debtor details created an action history receipt.");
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
            await Refuse("42501",debtorsSql,("digest",owner.Digest),("offset",0));
        }
        finally{await transaction.RollbackAsync();}
    }
}
