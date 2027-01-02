using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

public interface IZevTeamProvider
{
    bool Enabled {get;}
    Task<ZevMeetingResult?> MeetAsync(string topic,string language,CancellationToken ct);
}

public sealed class ZevTeamProvider(IConfiguration config,IHttpClientFactory clients,TimeProvider clock):IZevTeamProvider
{
    private static readonly Uri Target=new("http://zev-web:8090/meeting");
    private static readonly JsonSerializerOptions Wire=new(){PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,AllowDuplicateProperties=false,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,MaxDepth=8,Converters={new UtcTimestamp()}};
    private readonly string? key=config["Zev:Web:BridgeToken"];
    public bool Enabled=>string.Equals(config["Zev:Web:Enabled"],"true",StringComparison.OrdinalIgnoreCase)&&
        key is {Length:>=32 and <=128}&&key.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_');

    public async Task<ZevMeetingResult?> MeetAsync(string topic,string language,CancellationToken ct)
    {
        if(!Enabled||!ZevTeamPolicy.Topic(topic)||language is not ("el-GR" or "en-US"))return null;
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(80));
            using var client=clients.CreateClient("zev-web");
            using var request=new HttpRequestMessage(HttpMethod.Post,Target);
            request.Headers.Authorization=new("Bearer",key);
            // Only a fixed public topic and language cross this boundary. No roster or account data.
            request.Content=new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(new{topic,language},Wire));
            request.Content.Headers.ContentType=new("application/json");
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            if(response.StatusCode!=HttpStatusCode.OK||response.Content.Headers.ContentType?.MediaType!="application/json")return null;
            await response.Content.LoadIntoBufferAsync(24*1024,timeout.Token);
            var bytes=await response.Content.ReadAsByteArrayAsync(timeout.Token);
            var result=JsonSerializer.Deserialize<ZevMeetingResult>(bytes,Wire);
            var now=clock.GetUtcNow();
            return result is not null&&ZevTeamPolicy.Valid(result)&&
                result.Sources.All(s=>ZevTeamPolicy.SourceMatches(topic,s)&&s.RetrievedAt<=now&&s.RetrievedAt>=now.AddHours(-6))?result:null;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){return null;} // Unconfirmed transport/output is a charged receipt, never automatic retry.
    }

    private sealed class UtcTimestamp:JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)
        {
            if(reader.GetString() is not {} text||!(text.EndsWith('Z')||text.EndsWith("+00:00",StringComparison.Ordinal))||
                !reader.TryGetDateTimeOffset(out var value)||value.Offset!=TimeSpan.Zero)throw new JsonException();
            return value;
        }
        public override void Write(Utf8JsonWriter writer,DateTimeOffset value,JsonSerializerOptions options)=>writer.WriteStringValue(value);
    }
}
