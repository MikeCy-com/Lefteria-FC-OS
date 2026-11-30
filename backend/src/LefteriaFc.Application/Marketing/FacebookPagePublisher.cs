using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LefteriaFc.Application.Marketing;

public enum SocialDeliveryState { Rejected, Accepted, OutcomeUnknown }
public sealed record FacebookPageIdentity(string Id,string Name);
public sealed record FacebookScheduleResult(SocialDeliveryState State,string? ProviderPostId,string Reason);

/// <summary>Native Meta Page scheduling transport. A confirmed accepted request is
/// NOT evidence of publication. Callers must persist a single attempt before
/// dispatch and reconcile unknown outcomes, never automatically retry them.</summary>
public sealed class FacebookPagePublisher : IDisposable
{
    private readonly HttpClient client;
    private readonly string version;
    private readonly TimeProvider clock;
    private static readonly Regex PageId=new(@"\A[0-9]{1,32}\z",RegexOptions.CultureInvariant);
    private static readonly Regex PostId=new(@"\A[0-9]{1,32}_[0-9]{1,32}\z",RegexOptions.CultureInvariant);

    public FacebookPagePublisher(string graphVersion,TimeProvider? clock=null)
        : this(graphVersion,new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false},clock) {}

    // Explicit test transport; production uses the no-redirect constructor.
    public FacebookPagePublisher(string graphVersion,HttpMessageHandler transport,TimeProvider? clock=null)
    {
        if(!Regex.IsMatch(graphVersion,@"\Av[0-9]{1,2}\.[0-9]{1,2}\z",RegexOptions.CultureInvariant))
            throw new ArgumentException("Invalid Meta API version.",nameof(graphVersion));
        version=graphVersion;
        this.clock=clock??TimeProvider.System;
        client=new HttpClient(transport){Timeout=TimeSpan.FromSeconds(25),MaxResponseContentBufferSize=65536};
    }

    private static bool ValidToken(string token)=>!string.IsNullOrWhiteSpace(token)&&token.Length<=4096&&
        token.All(c=>c is >= '!' and <= '~');
    private HttpRequestMessage Request(HttpMethod method,string path,string token)
    {
        var request=new HttpRequestMessage(method,new Uri("https://graph.facebook.com/"+version+"/"+path));
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    /// <summary>Verify token identity against an explicitly chosen Page ID.
    /// This does not claim that every publishing permission has been granted.</summary>
    public async Task<FacebookPageIdentity?> VerifyPageAsync(string expectedPageId,string token,CancellationToken ct=default)
    {
        if(!PageId.IsMatch(expectedPageId)||!ValidToken(token))return null;
        try
        {
            using var request=Request(HttpMethod.Get,"me?fields=id,name,category",token);
            using var response=await client.SendAsync(request,ct);
            if(!response.IsSuccessStatusCode)return null;
            using var doc=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object||root.TryGetProperty("error",out _)||
                !StringField(root,"id",out var id)||id!=expectedPageId||
                !StringField(root,"name",out var name)||name.Length>200||
                !StringField(root,"category",out _))return null;
            return new(id,name);
        }
        catch(HttpRequestException){return null;}
        catch(JsonException){return null;}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return null;}
    }

    public async Task<FacebookScheduleResult> ScheduleTextAsync(string pageId,string token,string message,
        DateTimeOffset publishAt,CancellationToken ct=default)
    {
        var now=clock.GetUtcNow();
        if(!PageId.IsMatch(pageId)||!ValidToken(token)||string.IsNullOrWhiteSpace(message)||message.Length>5000||
            message.Any(c=>char.IsControl(c)&&c is not ('\n' or '\r' or '\t'))||
            publishAt<now.AddMinutes(11)||publishAt>now.AddDays(74))
            return new(SocialDeliveryState.Rejected,null,"invalid_schedule");
        if(await VerifyPageAsync(pageId,token,ct) is null)
            return new(SocialDeliveryState.Rejected,null,"page_not_verified");
        using var request=Request(HttpMethod.Post,pageId+"/feed",token);
        request.Content=new FormUrlEncodedContent(new Dictionary<string,string>{
            ["message"]=message,["published"]="false",
            ["scheduled_publish_time"]=publishAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)});
        // Once the POST starts, an interrupted request may already have been
        // accepted upstream. No automatic retry and no raw provider errors.
        try
        {
            using var response=await client.SendAsync(request,ct);
            if(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return new(SocialDeliveryState.Rejected,null,"provider_rejected");
            if(!response.IsSuccessStatusCode)
                return new(SocialDeliveryState.OutcomeUnknown,null,"reconcile_required");
            using var doc=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
            if(doc.RootElement.ValueKind==JsonValueKind.Object&&!doc.RootElement.TryGetProperty("error",out _)&&
                StringField(doc.RootElement,"id",out var id)&&PostId.IsMatch(id)&&id.StartsWith(pageId+"_",StringComparison.Ordinal))
                return new(SocialDeliveryState.Accepted,id,"scheduled_not_published");
            return new(SocialDeliveryState.OutcomeUnknown,null,"reconcile_required");
        }
        catch(HttpRequestException){return new(SocialDeliveryState.OutcomeUnknown,null,"reconcile_required");}
        catch(JsonException){return new(SocialDeliveryState.OutcomeUnknown,null,"reconcile_required");}
        catch(OperationCanceledException){return new(SocialDeliveryState.OutcomeUnknown,null,"reconcile_required");}
    }

    private static bool StringField(JsonElement root,string key,out string value)
    {
        value="";
        if(!root.TryGetProperty(key,out var property)||property.ValueKind!=JsonValueKind.String)return false;
        value=property.GetString()??"";
        return !string.IsNullOrWhiteSpace(value);
    }

    public void Dispose()=>client.Dispose();
}
