using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LefteriaFc.Application.Marketing;

namespace LefteriaFc.PolicyChecks;

internal static class SocialAuthorizationChecks
{
    private const string Owner="lefteria_fc";
    private const string Academy="lefteria_fc_academy";
    private const string Token="fixture-only-page-token";
    private static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    private static void Denied(Action operation)
    {
        try{operation();}
        catch(CryptographicException){return;}
        throw new InvalidOperationException("Foreign or damaged credential envelope was accepted.");
    }
    private sealed class Transport(params string[] replies):HttpMessageHandler
    {
        public int Calls {get;private set;}
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Require(Calls<replies.Length,"Unexpected discovery request.");
            Require(request.RequestUri?.Host=="graph.facebook.com"&&request.RequestUri.AbsolutePath=="/v27.0/me/accounts","Unsafe provider destination.");
            Require(request.Headers.Authorization?.Parameter=="fixture-user-token","Wrong user token.");
            Require(!request.RequestUri!.ToString().Contains("fixture-user-token",StringComparison.Ordinal),"Token in request URL.");
            if(Calls==1)Require(request.RequestUri.Query.Contains("after=cursor-two",StringComparison.Ordinal),"Missing bounded pagination cursor.");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(replies[Calls++],Encoding.UTF8,"application/json")});
        }
    }
    private sealed class ExchangeTransport:HttpMessageHandler
    {
        public int Calls {get;private set;}
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            Require(request.Method==HttpMethod.Get&&request.RequestUri?.Host=="graph.facebook.com"&&request.RequestUri.AbsolutePath=="/v27.0/oauth/access_token","Wrong code exchange destination.");
            Require(request.RequestUri!.Query.Contains("client_id=123")&&request.RequestUri.Query.Contains("code=fixture-code")&&
                request.RequestUri.Query.Contains("redirect_uri=https%3A%2F%2Fexample.test%2Fapi%2Fadmin%2Fsettings%2Fsocial%2Fmeta%2Fcallback"),"Wrong code exchange binding.");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("""{"access_token":"fixture-exchanged-token","token_type":"bearer"}""",Encoding.UTF8,"application/json")});
        }
    }
    private static MetaBusinessAuthorization Provider(HttpMessageHandler transport)=>new("v27.0","123","456",
        new Uri("https://example.test/api/admin/settings/social/meta/callback"),transport);
    public static IEnumerable<(string Name,Action Check)> Checks()
    {
        yield return ("Social credentials cannot cross organizations, platforms or accounts",()=>{
            using var vault=new SocialCredentialVault(RandomNumberGenerator.GetBytes(32));
            var envelope=vault.Seal(Owner,"facebook","123",Token);
            Require(vault.Open(Owner,"facebook","123",envelope)==Token,"Credential did not round-trip.");
            Require(envelope!=vault.Seal(Owner,"facebook","123",Token),"Nonce reused.");
            Denied(()=>vault.Open(Academy,"facebook","123",envelope));
            Denied(()=>vault.Open(Owner,"instagram","123",envelope));
            Denied(()=>vault.Open(Owner,"facebook","456",envelope));
            var raw=Convert.FromBase64String(envelope);raw[^1]^=1;
            Denied(()=>vault.Open(Owner,"facebook","123",Convert.ToBase64String(raw)));
            using var other=new SocialCredentialVault(RandomNumberGenerator.GetBytes(32));
            Denied(()=>other.Open(Owner,"facebook","123",envelope));
        });
        yield return ("Meta authorization starts at the official consent dialog with unpredictable state",()=>{
            using var provider=Provider(new Transport());
            var a=provider.Begin();var b=provider.Begin();
            Require(a.State!=b.State&&a.State.Length==64&&a.StateDigest==SocialCredentialVault.StateDigest(a.State)&&a.StateDigest!=a.State,"Invalid state.");
            var url=a.AuthorizationUrl;
            Require(url.Host=="www.facebook.com"&&url.AbsolutePath=="/v27.0/dialog/oauth"&&
                url.Query.Contains("response_type=code")&&url.Query.Contains("config_id=456")&&url.Query.Contains("state="+a.State),"Incorrect authorization URL.");
            Require(!a.ToString().Contains(a.State),"State leaked in diagnostic output.");
        });
        yield return ("Meta code exchange stays server-side and binds the exact configured callback",()=>{
            using var transport=new ExchangeTransport();
            using var provider=Provider(transport);
            Require(provider.ExchangeCodeAsync("", "fixture-secret").GetAwaiter().GetResult() is null&&transport.Calls==0,"Invalid code reached provider.");
            Require(provider.ExchangeCodeAsync("fixture-code","fixture-secret").GetAwaiter().GetResult()=="fixture-exchanged-token"&&transport.Calls==1,"Code exchange failed.");
        });
        yield return ("Meta discovery uses bounded official pagination, selects exact Page and redacts its credential",()=>{
            using var transport=new Transport(
                """{"data":[{"id":"123","name":"First team","access_token":"fixture-only-page-token","tasks":["CREATE_CONTENT"],"instagram_business_account":{"id":"789","username":"firstteam"}}],"paging":{"next":"https://untrusted.example/?access_token=secret","cursors":{"after":"cursor-two"}}}""",
                """{"data":[{"id":"456","name":"Academy","access_token":"fixture-academy-token","tasks":["MODERATE","ANALYZE"]}]}""");
            using var provider=Provider(transport);
            var pages=provider.DiscoverPagesAsync("fixture-user-token","fixture-app-secret").GetAwaiter().GetResult();
            Require(pages is not null&&pages.Count==2&&transport.Calls==2,"Discovery failed.");
            var selected=MetaBusinessAuthorization.SelectPage(pages!,"456");
            Require(selected?.Name=="Academy"&&selected.AccessToken=="fixture-academy-token","Wrong account selected.");
            Require(MetaBusinessAuthorization.SelectPage(pages!,"999") is null,"Unverified selection accepted.");
            Require(MetaBusinessAuthorization.SelectPage(pages!.Concat(pages!).ToArray(),"123") is null,"Ambiguous selection accepted.");
            Require(!JsonSerializer.Serialize(selected).Contains("fixture-academy-token")&&!selected!.ToString().Contains("fixture-academy-token"),"Credential leak.");
        });
        yield return ("Malformed Meta discovery does not produce a selectable partial result",()=>{
            using var provider=Provider(new Transport("""{"data":[{"id":"123","name":"Page","access_token":"fixture-only-page-token","tasks":["CREATE_CONTENT"]},{"id":"123","name":"Duplicate","access_token":"fixture-only-page-token","tasks":[]}]}"""));
            Require(provider.DiscoverPagesAsync("fixture-user-token","fixture-app-secret").GetAwaiter().GetResult() is null,"Duplicate accepted.");
        });
    }
}
