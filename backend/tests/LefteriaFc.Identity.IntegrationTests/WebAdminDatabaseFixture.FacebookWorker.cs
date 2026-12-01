using System.Security.Cryptography;
using LefteriaFc.Application.Marketing;
using LefteriaFc.Infrastructure.Marketing;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    // Only the exact disposable owner fixture may create a temporary worker.
    // No production configuration, external HTTP, or real credential is used.
    public async Task CheckFacebookWorkerConcurrencyAsync(Account approver,string organization,Guid plan,Guid job,Guid connection)
    {
        RequireOwned(approver);
        var role="fixture_social_"+Guid.NewGuid().ToString("N");
        var password=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        // Both interpolated literals consist only of generated ASCII hex and
        // the fixed safe role prefix. No arbitrary identifiers are accepted.
        await using var db=await OwnerAsync();
        async Task<object?> Run(string sql,NpgsqlTransaction? tx=null,params (string Name,object Value)[] extra)
        {
            await using var cmd=new NpgsqlCommand(sql,db,tx);
            cmd.Parameters.AddWithValue("o",organization);cmd.Parameters.AddWithValue("p",plan);
            cmd.Parameters.AddWithValue("j",job);cmd.Parameters.AddWithValue("c",connection);
            cmd.Parameters.AddWithValue("actor",approver.Id);cmd.Parameters.AddWithValue("role",role);
            foreach(var pair in extra)cmd.Parameters.AddWithValue(pair.Name,pair.Value);
            return await cmd.ExecuteScalarAsync();
        }
        void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
        async Task Denied(Func<Task> work)
        {
            try{await work();}catch(PostgresException e) when(e.SqlState=="42501"){return;}
            throw new InvalidOperationException("Worker operation should have been denied.");
        }
        DateTime originalPlan,originalJob;
        await using(var cmd=new NpgsqlCommand("""
            SELECT p.planned_at,j.planned_at FROM marketing.social_post_plans p
            JOIN marketing.social_delivery_jobs j ON j.plan_id=p.id AND j.plan_revision=p.revision
            JOIN marketing.social_delivery_approvals a ON a.plan_id=p.id AND a.plan_revision=p.revision
            WHERE p.id=@p AND p.organization_id=@o AND j.id=@j AND j.connection_id=@c
              AND a.approved_by=@actor AND j.organization_id=@o AND j.state='held'
              AND NOT EXISTS(SELECT 1 FROM marketing.facebook_dispatch_attempts d WHERE d.job_id=j.id)
              AND NOT EXISTS(SELECT 1 FROM marketing.facebook_dispatch_entitlements e WHERE e.connection_id=@c)
            """,db))
        {
            cmd.Parameters.AddWithValue("p",plan);cmd.Parameters.AddWithValue("o",organization);
            cmd.Parameters.AddWithValue("j",job);cmd.Parameters.AddWithValue("c",connection);
            cmd.Parameters.AddWithValue("actor",approver.Id);
            await using var reader=await cmd.ExecuteReaderAsync();
            Require(await reader.ReadAsync(),"Refusing to provision a worker for an unowned fixture.");
            originalPlan=reader.GetDateTime(0);originalJob=reader.GetDateTime(1);
            Require(!await reader.ReadAsync(),"Fixture reservation is ambiguous.");
        }
        bool provisioned=false;
        try
        {
            await using(var tx=await db.BeginTransactionAsync())
            {
                await Run($"CREATE ROLE {role} LOGIN NOINHERIT NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD '{password}'",tx);
                await Run($"GRANT USAGE ON SCHEMA marketing TO {role}",tx);
                await Run($"GRANT EXECUTE ON FUNCTION marketing.reserve_facebook_dispatch(text,uuid),marketing.complete_facebook_dispatch(text,uuid,uuid,uuid,text,text,text) TO {role}",tx);
                await Run("INSERT INTO marketing.facebook_worker_scopes(login_name,login_oid,organization_id,connection_id) SELECT rolname,oid,@o,@c FROM pg_roles WHERE rolname=@role",tx);
                await Run("UPDATE marketing.social_post_plans SET planned_at=statement_timestamp()+interval '2 hours' WHERE id=@p AND organization_id=@o",tx);
                await Run("UPDATE marketing.social_delivery_jobs j SET planned_at=p.planned_at FROM marketing.social_post_plans p WHERE p.id=@p AND j.plan_id=p.id AND j.id=@j",tx);
                await Run("INSERT INTO marketing.facebook_dispatch_entitlements(connection_id,organization_id,connection_revision,verified_until) SELECT id,organization_id,revision,clock_timestamp()+interval '1 hour' FROM marketing.social_connections WHERE id=@c AND organization_id=@o",tx);
                await tx.CommitAsync();
                provisioned=true;
            }
            var settings=new NpgsqlConnectionStringBuilder(fixture.AdminConnectionString)
            {
                Username=role,Password=password,Pooling=false,IncludeErrorDetail=false,Timeout=5,CommandTimeout=10,
                ApplicationName="lefteria-disposable-social-worker"
            };
            FixtureConfiguration.ValidateConnection(settings.ConnectionString,role);
            await using(var source=NpgsqlDataSource.Create(settings.ConnectionString))
            {
                var store=new PostgresFacebookDispatchStore(source,organization,connection);
                var foreign=new PostgresFacebookDispatchStore(source,organization=="lefteria_fc"?"lefteria_fc_academy":"lefteria_fc",connection);
                var wrongConnection=new PostgresFacebookDispatchStore(source,organization,Guid.NewGuid());
                await Denied(async()=>{await foreign.TryClaimNextAsync(default);});
                await Denied(async()=>{await wrongConnection.TryClaimNextAsync(default);});
                await using(var worker=await source.OpenConnectionAsync())
                {
                    await Denied(async()=>{
                        await using var cmd=new NpgsqlCommand("SELECT credential_envelope FROM marketing.social_connections LIMIT 1",worker);
                        await cmd.ExecuteScalarAsync();
                    });
                }
                // Independent autocommitted calls through separate connections:
                // exactly one reservation survives, even when both race.
                var claims=await Task.WhenAll(store.TryClaimNextAsync(default),store.TryClaimNextAsync(default));
                Require(claims.Count(x=>x is not null)==1,"Concurrent worker reservation duplicated or lost the job.");
                var claim=claims.Single(x=>x is not null)!;
                Require(claim.JobId==job&&claim.OrganizationId==organization,"Worker claim has incorrect scope.");
                var outcome=new FacebookScheduleResult(SocialDeliveryState.OutcomeUnknown,null,"reconcile_required");
                Require(!await store.CompleteAsync(job,Guid.NewGuid(),outcome,default),"Wrong attempt accepted.");
                await Denied(async()=>{await foreign.CompleteAsync(job,claim.AttemptId,outcome,default);});
                Require(await store.CompleteAsync(job,claim.AttemptId,outcome,default),"Exact worker completion failed.");
                Require(!await store.CompleteAsync(job,claim.AttemptId,outcome,default),"Terminal outcome overwritten.");
                Require(await store.TryClaimNextAsync(default) is null,"Unknown attempt was reopened.");
                await Run("DELETE FROM marketing.facebook_worker_scopes WHERE login_name=@role AND organization_id=@o AND connection_id=@c");
                await Denied(async()=>{await store.TryClaimNextAsync(default);});
            }
        }
        finally
        {
            if(provisioned)
            {
                await using var tx=await db.BeginTransactionAsync();
                await Run("DELETE FROM marketing.facebook_dispatch_attempts WHERE job_id=@j",tx);
                await Run("DELETE FROM marketing.facebook_dispatch_entitlements WHERE connection_id=@c AND organization_id=@o",tx);
                await Run("DELETE FROM marketing.facebook_worker_scopes WHERE login_name=@role AND connection_id=@c AND organization_id=@o",tx);
                await Run("UPDATE marketing.social_delivery_jobs SET planned_at=@original WHERE id=@j AND plan_id=@p AND organization_id=@o",tx,("original",originalJob));
                await Run("UPDATE marketing.social_post_plans SET planned_at=@original WHERE id=@p AND organization_id=@o",tx,("original",originalPlan));
                await Run($"REVOKE EXECUTE ON FUNCTION marketing.reserve_facebook_dispatch(text,uuid),marketing.complete_facebook_dispatch(text,uuid,uuid,uuid,text,text,text) FROM {role}",tx);
                await Run($"REVOKE USAGE ON SCHEMA marketing FROM {role}",tx);
                await Run($"DROP ROLE {role}",tx);
                await tx.CommitAsync();
            }
        }
    }
}
