using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LefteriaFc.Application.Marketing;

/// <summary>Server-only discovered Page; token is excluded from serialization
/// and diagnostic string output. Tasks are hints, not granted OAuth scopes.</summary>
public sealed record MetaPageCandidate(string Id,string Name,string[] Tasks,
    string? InstagramId,string? InstagramUsername,[property:JsonIgnore] string AccessToken)
{
    public override string ToString()=>"Meta Page candidate (credential redacted)";
}
public sealed record MetaAuthorizationStart(string State,string StateDigest,Uri AuthorizationUrl)
{
    public override string ToString()=>"Meta authorization challenge (state redacted)";
}

/// <summary>Fixed-origin Facebook Login for Business initiation and Page
/// discovery. No browser-supplied redirect or provider URL is accepted.
/// Caller must persist and atomically consume an owner/session-bound state
/// before exchanging a callback code. Discovery does not connect any Page.</summary>
public sealed class MetaBusinessAuthorization : IDisposable
{
    private readonly string version,appId,configurationId;
    private readonly Uri callback;
    private readonly HttpClient client;
    private static readonly Regex NumericId=new(@"\A[0-9]{1,32}\z",RegexOptions.CultureInvariant);

    public MetaBusinessAuthorization(string version,string appId,string configurationId,Uri callback)
        :this(version,appId,configurationId,callback,new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){}

    public MetaBusinessAuthorization(string version,string appId,string configurationId,Uri callback,HttpMessageHandler transport)
    {
        if(!Regex.IsMatch(version,@"\Av[0-9]{1,2}\.[0-9]{1,2}\z",RegexOptions.CultureInvariant)||
            !NumericId.IsMatch(appId)||!NumericId.IsMatch(configurationId)||!callback.IsAbsoluteUri||
            callback.Scheme!="https"||callback.UserInfo.Length!=0||callback.Query.Length!=0||callback.Fragment.Length!=0||
            callback.AbsolutePath!="/api/admin/settings/social/meta/callback")
            throw new ArgumentException("Invalid Meta business authorization configuration.");
        this.version=version;this.appId=appId;this.configurationId=configurationId;this.callback=callback;
        client=new HttpClient(transport){Timeout=TimeSpan.FromSeconds(25),MaxResponseContentBufferSize=1024*1024};
    }
    private static string Query(IEnumerable<KeyValuePair<string,string>> fields)=>
        string.Join("&",fields.Select(p=>Uri.EscapeDataString(p.Key)+"="+Uri.EscapeDataString(p.Value)));

    public MetaAuthorizationStart Begin()
    {
        var state=SocialCredentialVault.NewState();
        var url=new Uri("https://www.facebook.com/"+version+"/dialog/oauth?"+Query(new Dictionary<string,string>{
            ["client_id"]=appId,["config_id"]=configurationId,["redirect_uri"]=callback.AbsoluteUri,
            ["response_type"]="code",["override_default_response_type"]="true",["state"]=state
        }));
        return new(state,SocialCredentialVault.StateDigest(state),url);
    }
    /// <summary>Exchange a single-use code only after the caller has consumed
    /// the exact persisted state. Meta's documented exchange uses GET; do not
    /// log this request URI, response body or exceptions containing either.</summary>
    public async Task<string?> ExchangeCodeAsync(string code,string appSecret,CancellationToken ct=default)
    {
        if(!ValidToken(code)||!ValidToken(appSecret))return null;
        try
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,new Uri("https://graph.facebook.com/"+version+
                "/oauth/access_token?"+Query(new Dictionary<string,string>{
                    ["client_id"]=appId,["redirect_uri"]=callback.AbsoluteUri,["client_secret"]=appSecret,["code"]=code
                })));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var response=await client.SendAsync(request,ct);
            if(!response.IsSuccessStatusCode)return null;
            using var doc=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
            if(doc.RootElement.ValueKind!=JsonValueKind.Object||doc.RootElement.TryGetProperty("error",out _)||
                !ReadString(doc.RootElement,"access_token",out var token)||!ValidToken(token))return null;
            return token;
        }
        catch(HttpRequestException){return null;}
        catch(JsonException){return null;}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return null;}
    }
    private static bool ValidToken(string value)=>!string.IsNullOrWhiteSpace(value)&&value.Length<=8192&&value.All(c=>c is >= '!' and <= '~');
    private static bool ReadString(JsonElement obj,string key,out string value)
    {
        value="";
        if(obj.ValueKind!=JsonValueKind.Object||!obj.TryGetProperty(key,out var p)||p.ValueKind!=JsonValueKind.String)return false;
        value=p.GetString()??"";
        return !string.IsNullOrWhiteSpace(value);
    }
    private static bool SafeLabel(string s,int max)=>s.Length<=max&&!s.Any(char.IsControl);

    /// <summary>Return all bounded, explicitly eligible Pages from a server-side
    /// user token. Never follow provider next URLs (which may contain secrets).
    /// A failed or truncated discovery is not a valid partial selection list.</summary>
    public async Task<IReadOnlyList<MetaPageCandidate>?> DiscoverPagesAsync(string userToken,string appSecret,CancellationToken ct=default)
    {
        if(!ValidToken(userToken)||!ValidToken(appSecret))return null;
        var proof=Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret),Encoding.UTF8.GetBytes(userToken)));
        var seen=new HashSet<string>(StringComparer.Ordinal);
        var cursors=new HashSet<string>(StringComparer.Ordinal);
        var pages=new List<MetaPageCandidate>();
        string? after=null;
        try
        {
            for(int i=0;i<5;i++)
            {
                var query=new Dictionary<string,string>{
                    ["fields"]="id,name,access_token,tasks,instagram_business_account{id,username}",
                    ["limit"]="100",["appsecret_proof"]=proof
                };
                if(after is not null)query["after"]=after;
                using var request=new HttpRequestMessage(HttpMethod.Get,new Uri("https://graph.facebook.com/"+version+"/me/accounts?"+Query(query)));
                request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",userToken);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                using var response=await client.SendAsync(request,ct);
                if(!response.IsSuccessStatusCode)return null;
                using var doc=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
                var root=doc.RootElement;
                if(root.ValueKind!=JsonValueKind.Object||root.TryGetProperty("error",out _)||
                    !root.TryGetProperty("data",out var data)||data.ValueKind!=JsonValueKind.Array||data.GetArrayLength()>100)return null;
                foreach(var row in data.EnumerateArray())
                {
                    if(!ReadString(row,"id",out var id)||!NumericId.IsMatch(id)||!seen.Add(id)||
                        !ReadString(row,"name",out var name)||!SafeLabel(name,200)||
                        !ReadString(row,"access_token",out var token)||!ValidToken(token)||
                        !row.TryGetProperty("tasks",out var tasks)||tasks.ValueKind!=JsonValueKind.Array||tasks.GetArrayLength()>50)return null;
                    var taskList=new List<string>();
                    foreach(var task in tasks.EnumerateArray())
                    {
                        if(task.ValueKind!=JsonValueKind.String||!Regex.IsMatch(task.GetString()??"",@"\A[A-Z_]{1,64}\z"))return null;
                        taskList.Add(task.GetString()!);
                    }
                    string? instagramId=null,username=null;
                    if(row.TryGetProperty("instagram_business_account",out var instagram)&&instagram.ValueKind!=JsonValueKind.Null)
                    {
                        if(!ReadString(instagram,"id",out var ig)||!NumericId.IsMatch(ig))return null;
                        instagramId=ig;
                        if(ReadString(instagram,"username",out var handle)&&SafeLabel(handle,100))username=handle;
                    }
                    pages.Add(new(id,name,taskList.Distinct(StringComparer.Ordinal).ToArray(),instagramId,username,token));
                }
                if(!root.TryGetProperty("paging",out var paging)||paging.ValueKind!=JsonValueKind.Object||
                    !paging.TryGetProperty("next",out var next)||next.ValueKind==JsonValueKind.Null)
                    return pages;
                if(next.ValueKind!=JsonValueKind.String||!paging.TryGetProperty("cursors",out var cursor)||
                    !ReadString(cursor,"after",out var newAfter)||newAfter.Length>4096||!cursors.Add(newAfter))return null;
                after=newAfter;
            }
            return null;
        }
        catch(HttpRequestException){return null;}
        catch(JsonException){return null;}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return null;}
    }

    /// <summary>Selection is by exact returned ID, never by display name or
    /// first list element. No browser-supplied token enters this method.</summary>
    public static MetaPageCandidate? SelectPage(IReadOnlyList<MetaPageCandidate> candidates,string selectedId)
    {
        if(!NumericId.IsMatch(selectedId))return null;
        var matches=candidates.Where(x=>x.Id==selectedId).Take(2).ToArray();
        return matches.Length==1?matches[0]:null;
    }
    public void Dispose()=>client.Dispose();
}
