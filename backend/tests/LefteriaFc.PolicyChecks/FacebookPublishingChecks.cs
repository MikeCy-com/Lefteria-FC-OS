using System.Net;
using System.Text;
using LefteriaFc.Application.Marketing;

namespace LefteriaFc.PolicyChecks;

internal static class FacebookPublishingChecks
{
    private static readonly DateTimeOffset Now=new(2026,11,30,10,0,0,TimeSpan.Zero);
    private const string Token="fixture-only-not-a-real-token";
    private const string Page="123456789";
    private const string Verified="{\"id\":\"123456789\",\"name\":\"Fixture Club\",\"category\":\"Sports club\"}";
    private sealed class Clock:TimeProvider
    {
        public override DateTimeOffset GetUtcNow()=>Now;
    }
    private sealed class Transport(params Func<HttpRequestMessage,HttpResponseMessage>[] replies):HttpMessageHandler
    {
        public int Calls {get;private set;}
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Require(Calls<replies.Length,"Unexpected provider call or retry.");
            Require(request.RequestUri?.Host=="graph.facebook.com"&&request.RequestUri.Scheme=="https","Unexpected host.");
            Require(request.Headers.Authorization?.Scheme=="Bearer"&&request.Headers.Authorization.Parameter==Token,"Missing bearer authorization.");
            Require(!request.RequestUri!.ToString().Contains(Token,StringComparison.Ordinal),"Credential in URL.");
            return Task.FromResult(replies[Calls++](request));
        }
    }
    private static HttpResponseMessage Reply(string json,HttpStatusCode status=HttpStatusCode.OK)=>
        new(status){Content=new StringContent(json,Encoding.UTF8,"application/json")};
    private static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    public static IEnumerable<(string Name,Action Check)> Checks()
    {
        yield return ("Facebook schedules an exact Page post without claiming publication",()=>{
            using var transport=new Transport(
                request=>{Require(request.Method==HttpMethod.Get&&request.RequestUri!.AbsolutePath=="/v27.0/me","Page verification missing.");return Reply(Verified);},
                request=>{
                    Require(request.Method==HttpMethod.Post&&request.RequestUri!.AbsolutePath=="/v27.0/"+Page+"/feed","Wrong destination.");
                    var body=request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                    Require(body.Contains("published=false")&&body.Contains("scheduled_publish_time="+Now.AddHours(2).ToUnixTimeSeconds())&&body.Contains("message=Training+update")&&!body.Contains(Token),"Incorrect native schedule.");
                    return Reply("{\"id\":\"123456789_987654321\"}");
                });
            using var publisher=new FacebookPagePublisher("v27.0",transport,new Clock());
            var result=publisher.ScheduleTextAsync(Page,Token,"Training update",Now.AddHours(2)).GetAwaiter().GetResult();
            Require(result.State==SocialDeliveryState.Accepted&&result.ProviderPostId=="123456789_987654321"&&result.Reason=="scheduled_not_published"&&transport.Calls==2,"Incorrect accepted state.");
        });
        yield return ("Facebook refuses unsafe times and non-Page or mismatched identities before write",()=>{
            using var transport=new Transport(_=>Reply("{\"id\":\"999\",\"name\":\"Other\",\"category\":\"Sports\"}"),_=>Reply("{\"id\":\"123456789\",\"name\":\"Personal account\"}"));
            using var publisher=new FacebookPagePublisher("v27.0",transport,new Clock());
            Require(publisher.ScheduleTextAsync(Page,Token,"A",Now.AddMinutes(2)).GetAwaiter().GetResult().State==SocialDeliveryState.Rejected&&transport.Calls==0,"Invalid time contacted provider.");
            Require(publisher.ScheduleTextAsync(Page,Token,"A",Now.AddDays(80)).GetAwaiter().GetResult().State==SocialDeliveryState.Rejected&&transport.Calls==0,"Out of range time contacted provider.");
            Require(publisher.ScheduleTextAsync(Page,Token,"A",Now.AddHours(2)).GetAwaiter().GetResult().Reason=="page_not_verified"&&transport.Calls==1,"Mismatched identity reached write.");
            Require(publisher.ScheduleTextAsync(Page,Token,"A",Now.AddHours(2)).GetAwaiter().GetResult().Reason=="page_not_verified"&&transport.Calls==2,"Non-Page identity reached write.");
        });
        yield return ("Facebook ambiguous delivery is never retried or treated as published",()=>{
            foreach(var reply in new Func<HttpRequestMessage,HttpResponseMessage>[]{
                _=>Reply("{}",HttpStatusCode.ServiceUnavailable),
                _=>Reply("{\"id\":\"999_111\"}"),
                _=>Reply("not-json"),
                _=>throw new HttpRequestException("Fixture failure")})
            {
                using var transport=new Transport(_=>Reply(Verified),reply);
                using var publisher=new FacebookPagePublisher("v27.0",transport,new Clock());
                var result=publisher.ScheduleTextAsync(Page,Token,"A",Now.AddHours(2)).GetAwaiter().GetResult();
                Require(result.State==SocialDeliveryState.OutcomeUnknown&&result.ProviderPostId is null&&transport.Calls==2,"Uncertain provider response was mishandled.");
            }
        });
    }
}
