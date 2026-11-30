using System.Net;
using System.Security.Cryptography;
using System.Text;
using LefteriaFc.Application.Marketing;

namespace LefteriaFc.PolicyChecks;

internal static class FacebookDispatchCycleChecks
{
    private static readonly DateTimeOffset Now=new(2026,11,30,10,0,0,TimeSpan.Zero);
    private const string Page="123456789",Owner="lefteria_fc_academy",Token="fixture-only-not-real";
    private sealed class Clock:TimeProvider
    {
        public override DateTimeOffset GetUtcNow()=>Now;
    }
    private sealed class Store(FacebookDispatchClaim claim,bool complete=true):IFacebookDispatchStore
    {
        private int reserved;
        public int Claims,Completions;
        public FacebookScheduleResult? Result;
        public Task<FacebookDispatchClaim?> TryClaimNextAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref Claims);
            return Task.FromResult<FacebookDispatchClaim?>(Interlocked.Exchange(ref reserved,1)==0?claim:null);
        }
        public Task<bool> CompleteAsync(Guid jobId,Guid attemptId,FacebookScheduleResult result,CancellationToken ct)
        {
            Require(jobId==claim.JobId&&attemptId==claim.AttemptId,"Wrong durable attempt.");
            Require(!ct.IsCancellationRequested,"Completion reused dispatch cancellation.");
            Interlocked.Increment(ref Completions);Result=result;
            return Task.FromResult(complete);
        }
    }
    private sealed class Transport(Store store,bool unknown=false):HttpMessageHandler
    {
        public int Calls,Posts;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            Require(store.Claims>0,"Provider called before reservation.");
            Require(request.Headers.Authorization?.Parameter==Token,"Wrong scoped credential.");
            if(request.Method==HttpMethod.Post)
            {
                Interlocked.Increment(ref Posts);
                if(unknown)throw new HttpRequestException("Fixture lost response");
                return Task.FromResult(Reply("{\"id\":\"123456789_987654321\"}"));
            }
            Require(request.Method==HttpMethod.Get,"Unexpected mutation.");
            return Task.FromResult(Reply("{\"id\":\"123456789\",\"name\":\"Fixture\",\"category\":\"Club\"}"));
        }
    }
    private static HttpResponseMessage Reply(string json)=>new(HttpStatusCode.OK)
        {Content=new StringContent(json,Encoding.UTF8,"application/json")};
    private static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    private static FacebookDispatchClaim Claim(SocialCredentialVault vault,string owner=Owner)=>
        new(Guid.NewGuid(),Guid.NewGuid(),owner,Page,vault.Seal(Owner,"facebook",Page,Token),"Fixture text",Now.AddHours(2));
    public static IEnumerable<(string Name,Action Check)> Checks()
    {
        yield return ("Disabled Facebook worker never claims or calls provider",()=>{
            using var vault=new SocialCredentialVault(RandomNumberGenerator.GetBytes(32));
            var store=new Store(Claim(vault));
            using var transport=new Transport(store);
            using var publisher=new FacebookPagePublisher("v27.0",transport,new Clock());
            var runner=new FacebookDispatchCycleRunner(store,vault,publisher);
            Require(runner.RunOnceAsync().GetAwaiter().GetResult()==FacebookDispatchCycle.Disabled&&
                store.Claims==0&&transport.Calls==0,"Default dispatch was enabled.");
        });
        yield return ("Facebook worker reserves once and persists only native scheduling acceptance",()=>{
            using var vault=new SocialCredentialVault(RandomNumberGenerator.GetBytes(32));
            var store=new Store(Claim(vault));
            using var transport=new Transport(store);
            using var publisher=new FacebookPagePublisher("v27.0",transport,new Clock());
            var runner=new FacebookDispatchCycleRunner(store,vault,publisher,true);
            var results=Task.WhenAll(runner.RunOnceAsync(),runner.RunOnceAsync()).GetAwaiter().GetResult();
            Require(results.Contains(FacebookDispatchCycle.Scheduled)&&results.Contains(FacebookDispatchCycle.Idle)&&
                transport.Posts==1&&store.Completions==1&&store.Result?.ProviderPostId=="123456789_987654321"&&
                store.Result?.Reason=="scheduled_not_published","Duplicate or false publication.");
        });
        yield return ("Cross-owner encrypted credentials never reach the provider",()=>{
            using var vault=new SocialCredentialVault(RandomNumberGenerator.GetBytes(32));
            var store=new Store(Claim(vault,"lefteria_fc"));
            using var transport=new Transport(store);
            using var publisher=new FacebookPagePublisher("v27.0",transport,new Clock());
            var runner=new FacebookDispatchCycleRunner(store,vault,publisher,true);
            Require(runner.RunOnceAsync().GetAwaiter().GetResult()==FacebookDispatchCycle.Rejected&&transport.Calls==0&&
                store.Result?.Reason=="credential_unavailable","Credential scope failed open.");
        });
        yield return ("Lost provider response or failed completion never resubmits a reserved job",()=>{
            foreach(var unknown in new[]{true,false})
            {
                using var vault=new SocialCredentialVault(RandomNumberGenerator.GetBytes(32));
                var store=new Store(Claim(vault),complete:unknown);
                using var transport=new Transport(store,unknown);
                using var publisher=new FacebookPagePublisher("v27.0",transport,new Clock());
                var runner=new FacebookDispatchCycleRunner(store,vault,publisher,true);
                Require(runner.RunOnceAsync().GetAwaiter().GetResult()==FacebookDispatchCycle.ReconciliationRequired&&
                    runner.RunOnceAsync().GetAwaiter().GetResult()==FacebookDispatchCycle.Idle&&transport.Posts==1&&
                    store.Completions==1,"Uncertain attempt was retried.");
            }
        });
    }
}
