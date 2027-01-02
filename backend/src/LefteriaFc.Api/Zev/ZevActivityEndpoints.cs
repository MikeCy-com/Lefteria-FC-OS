using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using Microsoft.AspNetCore.Http.Features;

namespace LefteriaFc.Api.Zev;

/// <summary>Only this exact authenticated cache read may downgrade an observation lease.</summary>
public sealed class ZevPassiveObservationMetadata
{
    private ZevPassiveObservationMetadata() { }
    public static ZevPassiveObservationMetadata Instance { get; }=new();
}

public sealed class ZevActivityCache(TimeProvider clock)
{
    private readonly Lock gate=new();
    private ZevActivitySource? latest;
    private bool unavailable;
    private static readonly JsonSerializerOptions Wire=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,AllowDuplicateProperties=false,MaxDepth=5,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,Converters={new UtcTimestamp()}
    };
    private sealed class UtcTimestamp:JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)
        {
            if(reader.GetString() is not {} text||!(text.EndsWith('Z')||text.EndsWith("+00:00",StringComparison.Ordinal))||
                !reader.TryGetDateTimeOffset(out var value))throw new JsonException();
            return value;
        }
        public override void Write(Utf8JsonWriter writer,DateTimeOffset value,JsonSerializerOptions options)=>writer.WriteStringValue(value);
    }
    private sealed record Acknowledgement(bool Accepted,ZevActivitySource? Snapshot);
    public void Clear() { lock(gate)unavailable=true; }
    public bool Observe(byte[] bytes)
    {
        try
        {
            if(bytes.Length>8192)throw new InvalidDataException();
            var value=JsonSerializer.Deserialize<Acknowledgement>(bytes,Wire);
            var now=clock.GetUtcNow();
            if(value is not {Accepted:true,Snapshot:{} next}||!ZevActivityPolicy.Valid(next,now)||
                now-next.SourceObservedAt>=TimeSpan.FromSeconds(ZevActivityPolicy.FreshSeconds))throw new InvalidDataException();
            lock(gate)
            {
                if(latest is {} old&&old.SourceId==next.SourceId&&
                    (next.Revision<old.Revision||next.SourceObservedAt<old.SourceObservedAt||
                     next.ChangedAt<old.ChangedAt||next.Revision==old.Revision&&!SameState(old,next)))
                    throw new InvalidDataException();
                latest=next;
                unavailable=false;
            }
            return true;
        }
        catch(Exception) { Clear();return false; }
    }
    private static bool SameState(ZevActivitySource a,ZevActivitySource b)=>a.ChangedAt==b.ChangedAt&&
        a.Cycle==b.Cycle&&a.Admission==b.Admission&&(a.Code with{CheckedTargets=b.Code.CheckedTargets})==b.Code&&
        a.Code.CheckedTargets.SequenceEqual(b.Code.CheckedTargets);
    public ZevActivityBoard Read(bool enabled)
    {
        var now=clock.GetUtcNow();
        lock(gate)
        {
            if(!enabled||unavailable||latest is null)return new(now,enabled?"unavailable":"off",null,null,null,null,null,null,null);
            var fresh=now>=latest.SourceObservedAt&&now-latest.SourceObservedAt<TimeSpan.FromSeconds(ZevActivityPolicy.FreshSeconds);
            return new(now,fresh?"fresh":"stale",latest.SourceId,latest.SourceObservedAt,latest.Revision,
                latest.ChangedAt,latest.Cycle,latest.Admission,latest.Code);
        }
    }
}

public static class ZevActivityEndpoints
{
    public const string Path="/api/admin/zev/activity";
    public static bool HasPayload(HttpContext http)=>http.Request.ContentLength is >0||
        http.Request.Headers.ContainsKey("Transfer-Encoding")||
        http.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody==true;
    public static void MapZevActivity(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path,Read).RequireAuthorization(WebAdminServices.Policy).WithTags("ZEV")
            .WithMetadata(ZevPassiveObservationMetadata.Instance).WithName("ReadZevActivity")
            .Produces<ZevActivityBoard>().Produces<WebAdminError>(400).Produces<WebAdminError>(401)
            .Produces<WebAdminError>(403).Produces<WebAdminError>(503);
    }
    public static IResult Read(HttpContext http,IWebAdminSecrets secrets,ZevActivityCache cache,
        ZevBackgroundActivitySettings settings)
    {
        http.Response.Headers.CacheControl="private, no-store";
        http.RequestAborted.ThrowIfCancellationRequested();
        if(http.Request.Query.Count!=0||HasPayload(http))
            throw new WebAdminException(400,"zev_invalid","Unexpected ZEV observation input.");
        if(http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session||
            http.Request.Cookies[WebAdminServices.CookieName] is not {} cookie||!secrets.IsToken(cookie))
            throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(!ZevMonitorPolicy.Allows(session.User))throw new WebAdminException(403,"zev_denied","ZEV access is required.");
        var board=cache.Read(settings.Enabled);
        http.RequestAborted.ThrowIfCancellationRequested();
        ZevBackgroundActivityMiddleware.ConfirmObservation(http);
        return TypedResults.Ok(board);
    }
}
