using System.Text;
using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.TrainingHub;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.TrainingHub;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Api.Hub;

// Explicitly isolated connection, never a fallback to the normal DbContext.
// The database operator must provision the restricted grants separately.
public sealed class PassingVerifierConnection(IConfiguration configuration):IDisposable
{
    private readonly object gate=new();
    private NpgsqlDataSource? source;
    public NpgsqlDataSource Get(string? runtimeConnection)
    {
        lock(gate)
        {
            var configured=configuration.GetConnectionString("PassingVerifier");
            if(string.IsNullOrWhiteSpace(configured)||string.IsNullOrWhiteSpace(runtimeConnection))
                throw MobilePassingGameStore.Unavailable();
            try
            {
                var verifier=new NpgsqlConnectionStringBuilder(configured);
                var runtime=new NpgsqlConnectionStringBuilder(runtimeConnection);
                if(string.IsNullOrWhiteSpace(verifier.Username)||string.IsNullOrWhiteSpace(verifier.Password)||
                   string.IsNullOrWhiteSpace(runtime.Username)||
                   string.Equals(verifier.Username,runtime.Username,StringComparison.OrdinalIgnoreCase)||
                   !string.Equals(verifier.Host,runtime.Host,StringComparison.OrdinalIgnoreCase)||
                   verifier.Port!=runtime.Port||verifier.Database!=runtime.Database||
                   string.IsNullOrWhiteSpace(verifier.Database))throw MobilePassingGameStore.Unavailable();
                // Use a single bounded pool for this process. Changing credentials
                // requires restart rather than silently accumulating pools.
                if(source is not null)return source;
                verifier.MaxPoolSize=Math.Min(verifier.MaxPoolSize,8);
                verifier.MinPoolSize=0;
                verifier.Timeout=Math.Min(verifier.Timeout,5);
                verifier.CommandTimeout=10;
                source=NpgsqlDataSource.Create(verifier.ConnectionString);
                return source;
            }
            catch(ArgumentException){throw MobilePassingGameStore.Unavailable();}
        }
    }
    public void Dispose(){lock(gate){source?.Dispose();source=null;}}
}

public sealed class MobilePassingSubmissionStore(LefteriaDbContext database,IConfiguration configuration,
    PassingVerifierConnection connection,TimeProvider clock)
{
    private static readonly SemaphoreSlim Capacity=new(8,8);
    public async Task<object> ExecuteAsync(MobileSession actor,PassingSubmissionTarget target,string commands,CancellationToken ct)
    {
        MobilePassingGameStore.Authorize(actor,configuration);
        if(configuration["TrainingHub:PassingSubmissionEnabled"]!="true")throw MobilePassingGameStore.Unavailable();
        if(!await Capacity.WaitAsync(0,ct))throw MobilePassingGameStore.Unavailable();
        try
        {
            var source=connection.Get(database.Database.GetConnectionString());
            var service=new PassingResultSubmission(new PostgresPassingResultStore(source),clock);
            var result=await service.SubmitAsync(actor,target,commands,ct);
            var r=result.Receipt;
            // Deliberate projection: no digest, raw commands, internal authority,
            // account details or unbounded replay frames in the response.
            return new{status="completed",run_id=r.RunId,rule_version=r.RuleVersion,ticks=r.Ticks,
                opportunities=r.Opportunities,received=r.Received,intercepted=r.Intercepted,
                decision_points=r.DecisionPoints,execution_points=r.ExecutionPoints,completed_at=r.CompletedAt};
        }
        catch(UnauthorizedAccessException){throw MobilePassingGameStore.Denied();}
        catch(ArgumentException){throw MobilePassingGameStore.Invalid();}
        catch(NpgsqlException){throw MobilePassingGameStore.Unavailable();}
        catch(InvalidOperationException){throw MobilePassingGameStore.Unavailable();}
        finally{Capacity.Release();}
    }

    internal static async Task<(PassingSubmissionTarget Target,string Commands)> ReadRequestAsync(HttpRequest request,CancellationToken ct)
    {
        const int limit=PassingReplayVerifier.MaxCommandBytes+2048;
        if(request.Query.Count!=0||!request.HasJsonContentType()||request.ContentLength is >limit)
            throw MobilePassingGameStore.Invalid();
        var buffer=new byte[limit+1];var total=0;
        while(total<buffer.Length)
        {
            var n=await request.Body.ReadAsync(buffer.AsMemory(total),ct);
            if(n==0)break;
            total+=n;
        }
        if(total==0||total>limit)throw MobilePassingGameStore.Invalid();
        try
        {
            using var doc=JsonDocument.Parse(buffer.AsMemory(0,total),new JsonDocumentOptions{MaxDepth=8});
            var e=doc.RootElement;
            if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=4||
               !e.TryGetProperty("assignment_id",out var a)||!MobilePassingGameStore.Id(a,out var assignment)||
               !e.TryGetProperty("unit_version_id",out var v)||!MobilePassingGameStore.Id(v,out var version)||
               !e.TryGetProperty("run_id",out var r)||!MobilePassingGameStore.Id(r,out var run)||
               !e.TryGetProperty("commands",out var c)||c.ValueKind!=JsonValueKind.Array)
                throw MobilePassingGameStore.Invalid();
            var commands=c.GetRawText();
            if(Encoding.UTF8.GetByteCount(commands)>PassingReplayVerifier.MaxCommandBytes)
                throw MobilePassingGameStore.Invalid();
            return(new(assignment,version,run),commands);
        }
        catch(JsonException){throw MobilePassingGameStore.Invalid();}
    }
}

public static class MobilePassingSubmissionEndpoints
{
    public static IEndpointRouteBuilder MapMobilePassingSubmission(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/mobile/hub/football-iq/passing/submit",
            (HttpContext context,MobilePassingSubmissionStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    var actor=MobilePrincipal.Read(context.User);
                    var (target,commands)=await MobilePassingSubmissionStore.ReadRequestAsync(context.Request,ct);
                    return await store.ExecuteAsync(actor,target,commands,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileFootballIqPassingSubmit")
            .ExcludeFromDescription().WithMobileErrors();
        return endpoints;
    }
}
