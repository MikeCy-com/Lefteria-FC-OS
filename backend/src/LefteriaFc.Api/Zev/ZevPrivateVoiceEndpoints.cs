using System.Globalization;
using System.Text.Json;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

public static class ZevPrivateVoiceEndpoints
{
    public static IServiceCollection AddZevPrivateVoice(this IServiceCollection services)
    {
        services.AddSingleton<ZevPrivateVoice>();
        services.AddHttpClient("zev-private").RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(()=>new SocketsHttpHandler{
            AllowAutoRedirect=false,UseProxy=false,UseCookies=false,ActivityHeadersPropagator=null,
            MaxConnectionsPerServer=ZevPrivateVoice.ConcurrentLimit,ConnectTimeout=TimeSpan.FromSeconds(4),PooledConnectionLifetime=TimeSpan.FromMinutes(2)});
        return services;
    }

    public static void MapZevPrivateVoice(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/admin/zev/private-voice")
            .RequireAuthorization(WebAdminServices.Policy).WithTags("ZEV");
        foreach(var operation in new[]{"transcribe","answer","speak"})
        {
            group.MapPost("/"+operation, async (ZevPrivateVoiceRequest body,HttpContext http,
                ZevPrivateVoice voice,CancellationToken ct)=>{
                http.Response.Headers.CacheControl="private, no-store";
                if(http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session)
                    throw new WebAdminException(401,"not_authenticated","Sign in again.");
                if(http.Request.Query.Count!=0)throw new WebAdminException(400,"zev_invalid","Unexpected ZEV query.");
                return TypedResults.Ok(await voice.RunAsync(session.User,operation,body,ct,
                    seconds=>http.Response.Headers.RetryAfter=seconds.ToString(CultureInfo.InvariantCulture)));
            }).WithName("ZevPrivateVoice"+char.ToUpperInvariant(operation[0])+operation[1..])
                .Produces<ZevPrivateVoiceReply>().Produces<WebAdminError>(400).Produces<WebAdminError>(401)
                .Produces<WebAdminError>(403).Produces<WebAdminError>(413).Produces<WebAdminError>(415)
                .Produces<WebAdminError>(422).Produces<WebAdminError>(429).Produces<WebAdminError>(503);
        }
    }
}

/// <summary>One isolated worker. Never forward cookies, user IDs, history, tools or authentication headers.</summary>
public sealed class ZevPrivateVoice(IConfiguration configuration,IHttpClientFactory clients,TimeProvider clock)
{
    internal const int ConcurrentLimit=2;
    private const int ActorLimit=45,TotalLimit=90;
    private static readonly TimeSpan Window=TimeSpan.FromMinutes(1);
    private static readonly JsonSerializerOptions Wire=new(JsonSerializerDefaults.Web)
        {AllowDuplicateProperties=false,MaxDepth=4,PropertyNameCaseInsensitive=false,
            Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
    private readonly bool enabled=string.Equals(configuration["Zev:PrivateVoice:Enabled"],"true",StringComparison.OrdinalIgnoreCase);
    internal bool Enabled=>enabled;
    private readonly Lock gate=new();
    private readonly Dictionary<Guid,int> calls=[];
    private long started=clock.GetTimestamp();
    private int total,inFlight;

    // Zero reserves a slot. Positive delays are computed under the same lock as the budget.
    private int Reserve(Guid actor)
    {
        lock(gate)
        {
            var now=clock.GetTimestamp();
            var elapsed=clock.GetElapsedTime(started,now);
            if(elapsed>=Window)
            {
                started=now;
                calls.Clear();
                total=0;
            }
            var count=calls.GetValueOrDefault(actor);
            if(count>=ActorLimit||total>=TotalLimit)
                return (int)Math.Ceiling((Window-elapsed).TotalSeconds);
            // In-flight requests can complete at any time. Advise a short pause, not a window reset.
            if(inFlight>=ConcurrentLimit)return 1;
            calls[actor]=count+1;
            total++;
            inFlight++;
            return 0;
        }
    }

    public async Task<ZevPrivateVoiceReply> RunAsync(WebAdminIdentityDto user,string operation,
        ZevPrivateVoiceRequest body,CancellationToken ct,Action<int>? reportRetryAfter=null)
    {
        if(!ZevMonitorPolicy.Allows(user))throw new WebAdminException(403,"zev_denied","ZEV access is required.");
        if(!ZevPrivateVoicePolicy.Valid(operation,body))
            throw new WebAdminException(422,"zev_invalid","Check the ZEV voice request.");
        if(!enabled)throw Unavailable();
        var retryAfter=Reserve(user.Id);
        if(retryAfter>0)
        {
            reportRetryAfter?.Invoke(retryAfter);
            throw new WebAdminException(429,"zev_voice_busy","Please try again later.");
        }
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(operation switch{"answer"=>80,"transcribe"=>45,_=>25}));
            using var client=clients.CreateClient("zev-private");
            using var request=new HttpRequestMessage(HttpMethod.Post,"http://zev-private:8090/"+operation)
                {Content=new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(body,Wire))};
            request.Content.Headers.ContentType=new("application/json");
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            if(response.StatusCode!=System.Net.HttpStatusCode.OK||
                response.Content.Headers.ContentType?.MediaType!="application/json")throw Unavailable();
            // A 2,000-unit transcript can occupy 12,000 bytes when its valid
            // Unicode characters are JSON-escaped. Keep a finite wire bound.
            await response.Content.LoadIntoBufferAsync(operation=="speak"?5_400_000:operation=="transcribe"?16_384:8192,timeout.Token);
            var reply=await response.Content.ReadFromJsonAsync<ZevPrivateVoiceReply>(Wire,timeout.Token);
            if(reply is null||!ZevPrivateVoicePolicy.ValidReply(operation,reply))throw Unavailable();
            return reply;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){throw Unavailable();}
        finally{lock(gate){inFlight--;}}
    }

    private static WebAdminException Unavailable()=>new(503,"zev_voice_unavailable","Private ZEV voice is unavailable.");
}
