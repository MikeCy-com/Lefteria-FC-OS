using System.Text.Json;
using LefteriaFc.Application.WebAdmin;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevMonitorAdminChecks
{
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
        async Task<(Guid Id,string Digest)> Seed(string role,bool both)
        {
            var id=Guid.NewGuid();
            var digest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
            await Run("""
                INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
                VALUES(@id,@username,'Synthetic ZEV',@role,true,'$2b$12$'||repeat('A',53),false,false);
                INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
                VALUES(@id,'lefteria_fc');
                INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
                SELECT gen_random_uuid(),@digest,@id,repeat('2',64),t,t+interval '1 hour' FROM (SELECT clock_timestamp() AS t) q;
                """,("id",id),("username","ZevFixture-"+id.ToString("N")),("role",role),("digest",digest));
            if(both)await Run("INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(@id,'lefteria_fc_academy')",("id",id));
            return (id,digest);
        }
        async Task Denied(string digest,string sql)
        {
            await transaction.SaveAsync("zev_denied");
            try{await Run(sql,("digest",digest));}
            catch(PostgresException error) when(error.SqlState=="42501")
            {
                await transaction.RollbackAsync("zev_denied");
                await transaction.ReleaseAsync("zev_denied");
                return;
            }
            throw new InvalidOperationException("ZEV accepted an unauthorized session.");
        }
        try
        {
            var owner=await Seed("super_admin",true);
            var manager=await Seed("manager",true);
            var narrow=await Seed("super_admin",false);
            const string read="SELECT zev.admin_read_monitor(@digest)::text";
            await Denied(manager.Digest,read);
            await Denied(narrow.Digest,read);
            await Denied(new string('f',64),read);
            await Denied(manager.Digest,"SELECT zev.admin_configure_monitor(@digest,true,5,0)");
            await Denied(narrow.Digest,"SELECT zev.admin_enqueue_monitor(@digest,gen_random_uuid())");
            var snapshot=await Run(read,("digest",owner.Digest)) as string;
            using(var doc=JsonDocument.Parse(snapshot??"null"))
                Check.True(doc.RootElement.GetProperty("revision").GetInt64()==0 &&
                    !doc.RootElement.GetProperty("enabled").GetBoolean(),"ZEV board must begin paused.");
            var id=Guid.NewGuid();
            const string enqueue="SELECT zev.admin_enqueue_monitor(@digest,@request)";
            await Run(enqueue,("digest",owner.Digest),("request",id));
            await Run(enqueue,("digest",owner.Digest),("request",id));
            Check.True(await Run("SELECT count(*)=1 FROM zev.monitor_admin_events WHERE actor_id=@actor AND request_id=@request AND action='enqueue'",
                ("actor",owner.Id),("request",id)) is true,"Duplicate request changed audit.");
            await Run("SELECT zev.admin_configure_monitor(@digest,true,15,0)",("digest",owner.Digest));
            await Run("SELECT zev.admin_configure_monitor(@digest,true,15,1)",("digest",owner.Digest));
            await Run("SELECT zev.admin_cancel_monitor(@digest,@request)",("digest",owner.Digest),("request",id));
            await Run("SELECT zev.admin_cancel_monitor(@digest,@request)",("digest",owner.Digest),("request",id));
            Check.True(await Run("SELECT count(*)=3 FROM zev.monitor_admin_events WHERE actor_id=@actor",("actor",owner.Id)) is true,
                "ZEV mutations must audit only actual changes.");
            await Run("SELECT zev.monitor_tick()");
            snapshot=await Run(read,("digest",owner.Digest)) as string;
            var board=JsonSerializer.Deserialize<ZevMonitorSnapshot>(snapshot??"null",new JsonSerializerOptions
              {PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true});
            Check.True(board is not null && ZevMonitorPolicy.Valid(board) && board.LastTickState=="completed" &&
                board.Jobs.Any(j=>j.State=="completed" && j.FootversSchema==true),"Invalid persisted ZEV board.");
            await Run("DELETE FROM identity.admin_organization_grants WHERE admin_account_id=@actor AND organization_id='lefteria_fc_academy'",("actor",owner.Id));
            await Denied(owner.Digest,read);
            await Run("INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(@actor,'lefteria_fc_academy')",("actor",owner.Id));
            await Run("UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=@digest",("digest",owner.Digest));
            await Denied(owner.Digest,read);
            await Denied(owner.Digest,"SELECT zev.admin_cancel_monitor(@digest,gen_random_uuid())");
        }
        finally{await transaction.RollbackAsync();}
    }
}
