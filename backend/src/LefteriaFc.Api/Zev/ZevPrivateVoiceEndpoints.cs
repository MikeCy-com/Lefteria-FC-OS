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
            MaxConnectionsPerServer=2,ConnectTimeout=TimeSpan.FromSeconds(4),PooledConnectionLifetime=TimeSpan.FromMinutes(2)});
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
                return TypedResults.Ok(await voice.RunAsync(session.User,operation,body,ct));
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
    private static readonly JsonSerializerOptions Wire=new(JsonSerializerDefaults.Web)
        {AllowDuplicateProperties=false,MaxDepth=4,PropertyNameCaseInsensitive=false,
            Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
    private readonly bool enabled=string.Equals(configuration["Zev:PrivateVoice:Enabled"],"true",StringComparison.OrdinalIgnoreCase);
    internal bool Enabled=>enabled;
    private readonly Lock gate=new();
    private readonly Dictionary<Guid,int> calls=[];
    private long started=clock.GetTimestamp();
    private int total,inFlight;

    private void Reserve(Guid actor)
    {
        lock(gate)
        {
            if(clock.GetElapsedTime(started)>=TimeSpan.FromMinutes(1))
            {
                started=clock.GetTimestamp();
                calls.Clear();
                total=0;
            }
            var count=calls.GetValueOrDefault(actor);
            if(count>=45||total>=90||inFlight>=2)
                throw new WebAdminException(429,"zev_voice_busy","Please try again later.");
            calls[actor]=count+1;
            total++;
            inFlight++;
        }
    }

    public async Task<ZevPrivateVoiceReply> RunAsync(WebAdminIdentityDto user,string operation,
        ZevPrivateVoiceRequest body,CancellationToken ct)
    {
        if(!ZevMonitorPolicy.Allows(user))throw new WebAdminException(403,"zev_denied","ZEV access is required.");
        if(!ZevPrivateVoicePolicy.Valid(operation,body))
            throw new WebAdminException(422,"zev_invalid","Check the ZEV voice request.");
        if(!enabled)throw Unavailable();
        Reserve(user.Id);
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
            await response.Content.LoadIntoBufferAsync(operation=="speak"?5_400_000:8192,timeout.Token);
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
