using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.CompilerServices;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

public sealed class ZevEngineeringSettings
{
    internal string? Token { get; }
    public bool Enabled=>Token is not null;
    public bool SourceEnabled { get; }
    public bool DiagnosticsEnabled { get; }
    public bool PublicationEvidenceEnabled { get; }
    public ZevEngineeringSettings(IConfiguration configuration)
    {
        if(!string.Equals(configuration["Zev:Engineering:Enabled"],"true",StringComparison.OrdinalIgnoreCase))return;
        var token=configuration["Zev:Engineering:Token"];
        if(token is {Length:>=30 and <=256}&&token.StartsWith("github_pat_",StringComparison.Ordinal)&&
            token.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_'))Token=token;
        SourceEnabled=Enabled&&string.Equals(configuration["Zev:Engineering:SourceEnabled"],"true",StringComparison.OrdinalIgnoreCase);
        DiagnosticsEnabled=Enabled&&string.Equals(configuration["Zev:Engineering:DiagnosticsEnabled"],"true",StringComparison.OrdinalIgnoreCase);
        PublicationEvidenceEnabled=Enabled&&string.Equals(configuration["Zev:Engineering:PublicationEvidenceEnabled"],"true",StringComparison.OrdinalIgnoreCase);
    }
}

public interface IZevEngineeringProvider
{
    Task<ZevEngineeringResult?> InspectAsync(CancellationToken ct);
    Task<ZevEngineeringSourceExcerpt?> ReadSourceAsync(ZevEngineeringSourceTarget target,CancellationToken ct);
    Task<ZevEngineeringRepairEvidence?> ReadRepairEvidenceAsync(ZevEngineeringRepairTarget target,int pullNumber,CancellationToken ct);
    Task<bool> IsRepairEvidenceCurrentAsync(ZevEngineeringRepairTarget target,ZevEngineeringRepairEvidence evidence,int pullNumber,CancellationToken ct);
    Task<ZevEngineeringDiagnostic?> DiagnoseAsync(ZevEngineeringDiagnosticTarget target,CancellationToken ct);
    Task<ZevVerifiedPublication?> VerifyPublicationAsync(ZevPublicationTarget target,CancellationToken ct);
}

/// <summary>Fixed repository GETs only. Bounded check evidence and explicit source preview.
/// No messages, logs, arbitrary destinations or repository writes.</summary>
public sealed class ZevEngineeringProvider(ZevEngineeringSettings settings,IHttpClientFactory clients):IZevEngineeringProvider
{
    private const string Root="https://api.github.com/repos/"+ZevEngineeringPolicy.Repository;
    private static readonly JsonDocumentOptions StrictJson=new(){AllowDuplicateProperties=false,MaxDepth=40};
    private int inFlight;
    private readonly ConditionalWeakTable<ZevEngineeringRepairEvidence,ZevCurrentFailure> repairPins=new();
    private readonly object sourceBudgetLock=new();
    private DateOnly sourceBudgetDay;
    private int sourceReads;
    private DateTimeOffset lastSourceRead;
    private bool ReserveSourceRead()
    {
        lock(sourceBudgetLock)
        {
            var now=DateTimeOffset.UtcNow;
            var day=DateOnly.FromDateTime(now.UtcDateTime);
            if(day!=sourceBudgetDay){sourceBudgetDay=day;sourceReads=0;}
            if(sourceReads>=24||now-lastSourceRead<TimeSpan.FromSeconds(3))return false;
            lastSourceRead=now;sourceReads++;
            return true;
        }
    }

    // Share the explicit preview budget with source reads, including failed attempts.
    public async Task<ZevEngineeringDiagnostic?> DiagnoseAsync(ZevEngineeringDiagnosticTarget target,CancellationToken ct)
    {
        if(!settings.DiagnosticsEnabled||settings.Token is not { } token||!ZevEngineeringPolicy.Sha(target.HeadSha)||
            !ZevEngineeringPolicy.CheckId(target.CheckId)||!ZevEngineeringPolicy.FailureConclusion(target.Conclusion))return null;
        if(Interlocked.Increment(ref inFlight)>1){Interlocked.Decrement(ref inFlight);return null;}
        try
        {
            if(!ReserveSourceRead())return null;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            using var client=clients.CreateClient("zev-engineering");
            using var check=await ReadAsync(client,token,"/check-runs/"+target.CheckId,timeout.Token);
            if(check is null)return null;
            var c=check.RootElement;
            if(Id(c,"id")!=target.CheckId||Field(c,"head_sha")!=target.HeadSha||Field(c,"status")!="completed"||
                Field(c,"conclusion")!=target.Conclusion||!c.TryGetProperty("app",out var app)||Field(app,"slug")!="github-actions"||
                !TryJobIdentity(Field(c,"details_url"),out var runId,out var jobId))return null;
            using var job=await ReadAsync(client,token,"/actions/jobs/"+jobId,timeout.Token);
            if(job is null)return null;
            var j=job.RootElement;
            if(Id(j,"id")!=jobId||Id(j,"run_id")!=runId||Field(j,"head_sha")!=target.HeadSha||
                Field(j,"check_run_url")!=Root+"/check-runs/"+target.CheckId||
                Field(j,"status")!="completed"||Field(j,"conclusion")!=target.Conclusion||
                !j.TryGetProperty("steps",out var rows)||rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength()>200)return null;
            var seen=new HashSet<int>();var failed=new List<ZevEngineeringFailedStep>();
            foreach(var row in rows.EnumerateArray())
            {
                if(row.ValueKind!=JsonValueKind.Object||!row.TryGetProperty("number",out var n)||
                    n.ValueKind!=JsonValueKind.Number||!n.TryGetInt32(out var number)||number<=0||!seen.Add(number))return null;
                var conclusion=Field(row,"conclusion");
                if(ZevEngineeringPolicy.FailureConclusion(conclusion))
                {
                    if(Field(row,"status")!="completed")return null;
                    failed.Add(new(number,DiagnosticName(Field(row,"name")),conclusion!));
                }
            }
            IReadOnlyList<string>? codes=null;
            try
            {
                using var optional=CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                optional.CancelAfter(TimeSpan.FromSeconds(2));
                codes=await ReadErrorCodesAsync(client,token,target.CheckId,optional.Token);
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
            catch(Exception){/* Optional structured evidence is unavailable. */}
            var result=new ZevEngineeringDiagnostic(target.HeadSha,target.CheckId,runId,jobId,
                DiagnosticName(Field(j,"name")),target.Conclusion,failed.OrderBy(s=>s.Number).Take(10).ToArray(),failed.Count>10,codes,"local",null);
            return ZevEngineeringPolicy.Valid(result,target)?result:null;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){return null;}
        finally{Interlocked.Decrement(ref inFlight);}
    }

    // Observe only; never invoke publication or mutate GitHub. All identities and
    // the one-file candidate are independently checked against the signed build.
    public async Task<ZevVerifiedPublication?> VerifyPublicationAsync(ZevPublicationTarget target,CancellationToken ct)
    {
        if(!settings.PublicationEvidenceEnabled||settings.Token is not { } token||!ZevEngineeringPublicationPolicy.Valid(target))return null;
        if(Interlocked.Increment(ref inFlight)>1){Interlocked.Decrement(ref inFlight);return null;}
        try
        {
            if(!ReserveSourceRead())return null;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            using var client=clients.CreateClient("zev-engineering");
            return await VerifyPublicationCoreAsync(client,token,target,timeout.Token);
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){return null;}
        finally{Interlocked.Decrement(ref inFlight);}
    }

    internal static async Task<ZevVerifiedPublication?> VerifyPublicationCoreAsync(HttpClient client,string token,ZevPublicationTarget target,CancellationToken ct)
    {
        if(!ZevEngineeringPublicationPolicy.Valid(target))return null;
        var sourcePath="/pulls/"+target.Cycle.PullNumber.ToString(CultureInfo.InvariantCulture);
        var draftPath="/pulls/"+target.DraftPullNumber.ToString(CultureInfo.InvariantCulture);
        using var source=await ReadAsync(client,token,sourcePath,ct);
        if(source is null||!CurrentSource(source.RootElement,target,out var sourceBranch))return null;
        using var draft=await ReadAsync(client,token,draftPath,ct);
        if(draft is null||!CurrentDraft(draft.RootElement,target,sourceBranch,out var candidate))return null;
        using var commit=await ReadAsync(client,token,"/git/commits/"+candidate.DraftHeadSha,ct);
        if(commit is null||Field(commit.RootElement,"sha")!=candidate.DraftHeadSha||
            !commit.RootElement.TryGetProperty("parents",out var parents)||parents.ValueKind!=JsonValueKind.Array||
            parents.GetArrayLength()!=1||Field(parents[0],"sha")!=target.Cycle.HeadSha)return null;
        using var files=await ReadAsync(client,token,draftPath+"/files?per_page=2&page=1",ct);
        if(files is null||files.RootElement.ValueKind!=JsonValueKind.Array||files.RootElement.GetArrayLength()!=1)return null;
        var file=files.RootElement[0];
        if(Field(file,"filename")!=target.Cycle.Location.Path||Field(file,"status")!="modified"||
            Field(file,"sha")!=target.Build.CandidateBlobSha)return null;
        using var finalSource=await ReadAsync(client,token,sourcePath,ct);
        using var finalDraft=await ReadAsync(client,token,draftPath,ct);
        return finalSource is not null&&CurrentSource(finalSource.RootElement,target,out var currentBranch)&&
            currentBranch==sourceBranch&&finalDraft is not null&&CurrentDraft(finalDraft.RootElement,target,sourceBranch,out var current)&&
            current==candidate?candidate:null;
    }

    private static bool PublicationRepoRef(JsonElement pull,string name,out string branch,out string sha)
    {
        branch=sha="";
        if(pull.ValueKind!=JsonValueKind.Object||!pull.TryGetProperty(name,out var r)||r.ValueKind!=JsonValueKind.Object||
            !r.TryGetProperty("repo",out var repo)||!string.Equals(Field(repo,"full_name"),ZevEngineeringPolicy.Repository,StringComparison.OrdinalIgnoreCase)||
            Field(r,"ref") is not {Length:>0 and <=120} b||Field(r,"sha") is not { } h||!ZevEngineeringPolicy.Sha(h))return false;
        branch=b;sha=h;return true;
    }
    private static bool CurrentSource(JsonElement p,ZevPublicationTarget t,out string branch)
    {
        branch="";
        return Id(p,"number")==t.Cycle.PullNumber.ToString(CultureInfo.InvariantCulture)&&Field(p,"state")=="open"&&
            p.TryGetProperty("merged",out var merged)&&merged.ValueKind==JsonValueKind.False&&
            PublicationRepoRef(p,"base",out var baseBranch,out _)&&baseBranch=="main"&&
            PublicationRepoRef(p,"head",out branch,out var sha)&&sha==t.Cycle.HeadSha&&ZevEngineeringPublicationPolicy.Branch(branch);
    }
    private static bool CurrentDraft(JsonElement p,ZevPublicationTarget t,string baseBranch,out ZevVerifiedPublication candidate)
    {
        candidate=null!;
        if(Id(p,"number")!=t.DraftPullNumber.ToString(CultureInfo.InvariantCulture)||Field(p,"state")!="open"||
            !p.TryGetProperty("draft",out var draft)||draft.ValueKind!=JsonValueKind.True||
            !p.TryGetProperty("merged",out var merged)||merged.ValueKind!=JsonValueKind.False||Id(p,"changed_files")!="1"||
            !PublicationRepoRef(p,"base",out var b,out var baseSha)||b!=baseBranch||baseSha!=t.Cycle.HeadSha||
            !PublicationRepoRef(p,"head",out var h,out var headSha)||!ZevEngineeringPublicationPolicy.BodyMatches(Field(p,"body"),t))return false;
        candidate=new(t.DraftPullNumber,headSha,b,h);
        return ZevEngineeringPublicationPolicy.Valid(candidate,t);
    }

    private static string? Id(JsonElement row,string key)=>row.ValueKind==JsonValueKind.Object&&
        row.TryGetProperty(key,out var value)&&value.ValueKind==JsonValueKind.Number&&
        value.TryGetInt64(out var id)&&id>0?id.ToString(CultureInfo.InvariantCulture):null;

    internal static bool TryJobIdentity(string? details,out string runId,out string jobId)
    {
        runId=jobId="";
        if(details is not {Length:<=512}||!Uri.TryCreate(details,UriKind.Absolute,out var uri)||
            uri.Scheme!="https"||uri.Host!="github.com"||!uri.IsDefaultPort||uri.UserInfo.Length!=0||uri.Fragment.Length!=0)return false;
        // Parse identifiers only; never use the supplied URL as a request destination.
        var prefix="/"+ZevEngineeringPolicy.Repository+"/actions/runs/";
        if(!uri.AbsolutePath.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return false;
        var parts=uri.AbsolutePath[prefix.Length..].Split('/');
        if(parts.Length!=3||parts[1]!="job"||!ZevEngineeringPolicy.CheckId(parts[0])||!ZevEngineeringPolicy.CheckId(parts[2]))return false;
        runId=parts[0];jobId=parts[2];return true;
    }

    private static string? DiagnosticName(string? value)
    {
        var name=Clean(value);
        return ZevEngineeringPolicy.DiagnosticName(name)?name:null;
    }

    private static async Task<IReadOnlyList<string>?> ReadErrorCodesAsync(HttpClient client,string token,string checkId,CancellationToken ct)
    {
        using var page=await ReadAsync(client,token,"/check-runs/"+checkId+"/annotations?per_page=5&page=1",ct);
        if(page is null||page.RootElement.ValueKind!=JsonValueKind.Array||page.RootElement.GetArrayLength()>5)return null;
        var codes=new HashSet<string>(StringComparer.Ordinal);
        foreach(var row in page.RootElement.EnumerateArray())
        {
            if(Field(row,"annotation_level")!="failure")continue;
            foreach(var key in new[]{"title","message"})
            {
                var value=Field(row,key);
                if(value is null)continue;
                // Extract only known compiler/build diagnostic identifiers, not raw messages.
                foreach(Match match in Regex.Matches(value[..Math.Min(value.Length,4096)],
                    @"(?<![A-Za-z0-9])(?:CS|TS|MSB|NETSDK|NU)[0-9]{4,5}(?![A-Za-z0-9])",RegexOptions.CultureInvariant))
                {
                    codes.Add(match.Value);
                    if(codes.Count==10)return codes.Order(StringComparer.Ordinal).ToArray();
                }
            }
        }
        return codes.Order(StringComparer.Ordinal).ToArray();
    }

    public async Task<ZevEngineeringSourceExcerpt?> ReadSourceAsync(ZevEngineeringSourceTarget target,CancellationToken ct)
    {
        if(!settings.SourceEnabled||settings.Token is not { } token||!ZevEngineeringPolicy.Sha(target.HeadSha)||
           !ZevEngineeringPolicy.Valid(target.Location)||!ZevEngineeringPolicy.SourceReadable(target.Location.Path))return null;
        if(Interlocked.Increment(ref inFlight)>1){Interlocked.Decrement(ref inFlight);return null;}
        try
        {
            if(!ReserveSourceRead())return null;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            using var client=clients.CreateClient("zev-engineering");
            return await ReadSourceCoreAsync(client,token,target,timeout.Token);
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){return null;} // No raw source, credentials or response body in logs.
        finally{Interlocked.Decrement(ref inFlight);}
    }

    public async Task<ZevEngineeringRepairEvidence?> ReadRepairEvidenceAsync(ZevEngineeringRepairTarget target,int pullNumber,CancellationToken ct)
    {
        if(!settings.SourceEnabled||!settings.DiagnosticsEnabled||settings.Token is not { } token||pullNumber<1||!ZevEngineeringRepairPolicy.Valid(target))return null;
        if(Interlocked.Increment(ref inFlight)>1){Interlocked.Decrement(ref inFlight);return null;}
        try
        {
            if(!ReserveSourceRead())return null;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var client=clients.CreateClient("zev-engineering");
            var pin=await ZevEngineeringFailureEvidence.PinAsync(client,token,target.HeadSha,target.CheckId,pullNumber,timeout.Token);
            if(pin is null||!await CurrentRepairPinAsync(client,token,pin,timeout.Token))return null;
            var evidence=await ReadRepairEvidenceCoreAsync(client,token,target,pin,timeout.Token);
            if(evidence is not null)repairPins.Add(evidence,pin);
            return evidence;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){return null;}
        finally{Interlocked.Decrement(ref inFlight);}
    }

    public async Task<bool> IsRepairEvidenceCurrentAsync(ZevEngineeringRepairTarget target,ZevEngineeringRepairEvidence evidence,int pullNumber,CancellationToken ct)
    {
        if(!settings.SourceEnabled||!settings.DiagnosticsEnabled||settings.Token is not { } token||
            !ZevEngineeringRepairPolicy.Valid(evidence,target)||!repairPins.TryGetValue(evidence,out var pin)||
            pin.HeadSha!=target.HeadSha||pin.CheckId!=target.CheckId||pin.PullNumber!=pullNumber)return false;
        if(Interlocked.Increment(ref inFlight)>1){Interlocked.Decrement(ref inFlight);return false;}
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var client=clients.CreateClient("zev-engineering");
            return await CurrentRepairPinAsync(client,token,pin,timeout.Token);
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){return false;}
        finally{Interlocked.Decrement(ref inFlight);}
    }

    private static async Task<bool> CurrentRepairPinAsync(HttpClient client,string token,ZevCurrentFailure pin,CancellationToken ct)
    {
        // A stored inspection and a run's PR association are historical evidence.
        // Read the live source PR independently before model admission or return.
        using var pull=await ReadAsync(client,token,"/pulls/"+pin.PullNumber.ToString(CultureInfo.InvariantCulture),ct);
        if(pull is null)return false;
        var p=pull.RootElement;
        return Id(p,"number")==pin.PullNumber.ToString(CultureInfo.InvariantCulture)&&Field(p,"state")=="open"&&
            p.TryGetProperty("merged",out var merged)&&merged.ValueKind==JsonValueKind.False&&
            PublicationRepoRef(p,"head",out var branch,out var head)&&branch==pin.HeadBranch&&head==pin.HeadSha&&
            ZevEngineeringPublicationPolicy.Branch(branch)&&PublicationRepoRef(p,"base",out var baseBranch,out _)&&baseBranch=="main"&&
            await ZevEngineeringFailureEvidence.IsCurrentAsync(client,token,pin,ct);
    }

    internal static async Task<ZevEngineeringRepairEvidence?> ReadRepairEvidenceCoreAsync(HttpClient client,string token,
        ZevEngineeringRepairTarget target,ZevCurrentFailure pin,CancellationToken ct)
    {
        if(!ZevEngineeringRepairPolicy.Valid(target)||pin.HeadSha!=target.HeadSha||pin.CheckId!=target.CheckId)return null;
        using var annotations=await ReadAsync(client,token,"/check-runs/"+target.CheckId+"/annotations?per_page=5&page=1",ct);
        if(annotations is null||annotations.RootElement.ValueKind!=JsonValueKind.Array||annotations.RootElement.GetArrayLength()>5)return null;
        var codes=new HashSet<string>(StringComparer.Ordinal);
        foreach(var annotation in annotations.RootElement.EnumerateArray())
        {
            if(Field(annotation,"annotation_level")!="failure"||Field(annotation,"path")!=target.Location.Path||
                !annotation.TryGetProperty("start_line",out var first)||first.ValueKind!=JsonValueKind.Number||
                !first.TryGetInt32(out var from)||from!=target.Location.StartLine||
                !annotation.TryGetProperty("end_line",out var last)||last.ValueKind!=JsonValueKind.Number||
                !last.TryGetInt32(out var to)||to!=target.Location.EndLine)continue;
            foreach(var key in new[]{"title","message"})
            {
                var value=Field(annotation,key);
                if(value is null)continue;
                foreach(Match match in Regex.Matches(value[..Math.Min(value.Length,4096)],
                    @"(?<![A-Za-z0-9])(?:CS|TS)[0-9]{4,5}(?![A-Za-z0-9])",RegexOptions.CultureInvariant))
                    if(ZevEngineeringRepairPolicy.RelevantCode(target.Location.Path,match.Value))codes.Add(match.Value);
            }
        }
        if(codes.Count==0)return null;
        var source=await ReadSourceCoreAsync(client,token,new(target.HeadSha,target.Location),ct);
        if(source is null||!await ZevEngineeringFailureEvidence.IsCurrentAsync(client,token,pin,ct))return null;
        var evidence=new ZevEngineeringRepairEvidence(source,codes.Order(StringComparer.Ordinal).Take(10).ToArray());
        return ZevEngineeringRepairPolicy.Valid(evidence,target)?evidence:null;
    }

    private static async Task<ZevEngineeringSourceExcerpt?> ReadSourceCoreAsync(HttpClient client,string token,
        ZevEngineeringSourceTarget target,CancellationToken ct)
    {
        var path=target.Location.Path;
        var parent=path[..path.LastIndexOf('/')];
        // Directory metadata must identify exactly one regular file. Do not follow
        // provider URLs or read a file whose listing advertises a different type.
        using var directory=await ReadAsync(client,token,"/contents/"+parent+"?ref="+target.HeadSha,ct);
        if(directory is null||directory.RootElement.ValueKind!=JsonValueKind.Array||directory.RootElement.GetArrayLength()>1000)return null;
        var entries=directory.RootElement.EnumerateArray().Where(e=>Field(e,"path")==path).ToArray();
        if(entries.Length!=1||Field(entries[0],"type")!="file"||Field(entries[0],"sha") is not { } blob||
           !ZevEngineeringPolicy.Sha(blob)||!Size(entries[0],out var expectedSize))return null;
        using var file=await ReadAsync(client,token,"/contents/"+path+"?ref="+target.HeadSha,ct);
        if(file is null)return null;
        var root=file.RootElement;
        if(Field(root,"path")!=path||Field(root,"type")!="file"||Field(root,"sha")!=blob||Field(root,"encoding")!="base64"||
           !Size(root,out var size)||size!=expectedSize||Field(root,"content") is not { } encoded||encoded.Length>180000)return null;
        var bytes=Convert.FromBase64String(encoded);
        if(bytes.Length!=size)return null;
        var code=new UTF8Encoding(false,true).GetString(bytes);
        if(code.StartsWith('\uFEFF'))code=code[1..];
        // Reject binary/control text and format controls, not silently rewrite code.
        if(code.Any(c=>char.IsControl(c)&&c is not ('\r' or '\n' or '\t')||
            char.GetUnicodeCategory(c)==UnicodeCategory.Format))return null;
        code=code.Replace("\r\n","\n").Replace('\r','\n');
        var lines=code.Split('\n');
        var count=lines.Length-(code.EndsWith('\n')?1:0);
        if(target.Location.StartLine>count||target.Location.EndLine>count)return null;
        var start=ZevEngineeringPolicy.SourceStart(target.Location.StartLine);
        var length=(int)Math.Min(Math.Min(31L,(long)target.Location.EndLine+10-start+1),count-start+1);
        var result=new ZevEngineeringSourceExcerpt(target.HeadSha,path,start,lines.Skip(start-1).Take(length).ToArray());
        return ZevEngineeringPolicy.Valid(result,target)?result:null;
    }

    private static bool Size(JsonElement row,out int size)
    {
        size=0;
        return row.ValueKind==JsonValueKind.Object&&row.TryGetProperty("size",out var value)&&value.ValueKind==JsonValueKind.Number&&
            value.TryGetInt32(out size)&&size is >0 and <=131072;
    }

    public async Task<ZevEngineeringResult?> InspectAsync(CancellationToken ct)
    {
        if(settings.Token is not { } token)return null;
        if(Interlocked.Increment(ref inFlight)>1){Interlocked.Decrement(ref inFlight);return null;}
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(18));
            using var client=clients.CreateClient("zev-engineering");
            using var reference=await ReadAsync(client,token,"/git/ref/heads/main",timeout.Token);
            if(reference is null)return null;
            var root=reference.RootElement;
            if(Field(root,"ref")!="refs/heads/main")return null;
            var target=root.GetProperty("object");
            var main=Field(target,"sha");
            if(Field(target,"type")!="commit"||main is null||!ZevEngineeringPolicy.Sha(main))return null;

            using var page=await ReadAsync(client,token,"/pulls?state=open&base=main&sort=created&direction=asc&per_page=5&page=1",timeout.Token);
            if(page is null||page.RootElement.ValueKind!=JsonValueKind.Array||page.RootElement.GetArrayLength()>5)return null;
            var pulls=new List<ZevEngineeringPull>();
            foreach(var item in page.RootElement.EnumerateArray())
            {
                if(item.ValueKind!=JsonValueKind.Object||Field(item,"state")!="open"||
                    !item.GetProperty("number").TryGetInt32(out var number)||number<=0||
                    Field(item.GetProperty("base"),"ref")!="main"||
                    !string.Equals(Field(item.GetProperty("base").GetProperty("repo"),"full_name"),
                        ZevEngineeringPolicy.Repository,StringComparison.OrdinalIgnoreCase)||
                    Field(item.GetProperty("head"),"sha") is not { } sha||!ZevEngineeringPolicy.Sha(sha)||
                    Clean(Field(item,"title")) is not { } title||
                    !Timestamp(Field(item,"created_at"),out var created)||!Timestamp(Field(item,"updated_at"),out var updated)||
                    item.GetProperty("draft").ValueKind is not (JsonValueKind.True or JsonValueKind.False))return null;
                pulls.Add(new ZevEngineeringPull(number,title,sha,item.GetProperty("draft").GetBoolean(),created,updated,null));
            }
            // Validate before deriving any further destination. No returned
            // URLs, fork repository names or branch names are ever followed.
            var result=new ZevEngineeringResult(main,pulls);
            if(!ZevEngineeringPolicy.Valid(result))return null;
            var checksBySha=new Dictionary<string,ZevEngineeringChecks?>(StringComparer.Ordinal);
            for(var i=0;i<pulls.Count;i++)
            {
                var sha=pulls[i].HeadSha;
                if(!checksBySha.TryGetValue(sha,out var checks))
                {
                    try{checks=await CheckAsync(client,token,sha,timeout.Token);}
                    catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
                    catch(Exception){checks=null;}
                    checksBySha.Add(sha,checks);
                }
                pulls[i]=pulls[i] with{Checks=checks};
            }
            // Read all count observations before the optional diagnostic budget.
            var remainingAnnotations=2;
            foreach(var pair in checksBySha.ToArray())
            {
                if(remainingAnnotations==0||timeout.IsCancellationRequested)break;
                var checks=pair.Value;
                if(checks?.FailureDetails is not {Count:>0} details)continue;
                var enriched=details.ToArray();
                for(var i=0;i<enriched.Length&&remainingAnnotations>0&&!timeout.IsCancellationRequested;i++)
                {
                    remainingAnnotations--;
                    IReadOnlyList<ZevEngineeringLocation>? locations=null;
                    try
                    {
                        using var diagnosticTimeout=CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                        diagnosticTimeout.CancelAfter(TimeSpan.FromSeconds(2));
                        locations=await ReadAnnotationsAsync(client,token,enriched[i].CheckId,diagnosticTimeout.Token);
                    }
                    catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
                    catch(Exception){/* Optional evidence unavailable; counts remain authoritative. */}
                    enriched[i]=enriched[i] with{Locations=locations};
                }
                checksBySha[pair.Key]=checks with{FailureDetails=enriched};
            }
            for(var i=0;i<pulls.Count;i++)pulls[i]=pulls[i] with{Checks=checksBySha[pulls[i].HeadSha]};
            return ZevEngineeringPolicy.Valid(result)?result:null;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){return null;} // Never log upstream bodies, tokens or private metadata.
        finally{Interlocked.Decrement(ref inFlight);}
    }

    internal static async Task<JsonDocument?> ReadAsync(HttpClient client,string token,string path,CancellationToken ct)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,Root+path);
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.UserAgent.ParseAdd("Lefteria-ZEV/1.0");
        request.Headers.Add("X-GitHub-Api-Version","2022-11-28");
        using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
        if(!response.IsSuccessStatusCode)return null;
        await response.Content.LoadIntoBufferAsync(1024*1024,ct);
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct),StrictJson);
    }

    private static async Task<ZevEngineeringChecks?> CheckAsync(HttpClient client,string token,string sha,CancellationToken ct)
    {
        if(!ZevEngineeringPolicy.Sha(sha))return null;
        using var page=await ReadAsync(client,token,"/commits/"+sha+"/check-runs?filter=latest&per_page=20&page=1",ct);
        if(page is null)return null;
        var root=page.RootElement;
        if(!root.TryGetProperty("total_count",out var count)||!count.TryGetInt32(out var total)||total<0||
            !root.TryGetProperty("check_runs",out var rows)||rows.ValueKind!=JsonValueKind.Array||
            rows.GetArrayLength()!=Math.Min(total,20))return null;
        var ids=new HashSet<long>();int success=0,failure=0,pending=0,other=0;
        var failures=new List<ZevEngineeringFailure>();
        foreach(var row in rows.EnumerateArray())
        {
            if(row.ValueKind!=JsonValueKind.Object||Field(row,"head_sha")!=sha||
                !row.TryGetProperty("id",out var id)||!id.TryGetInt64(out var number)||number<=0||!ids.Add(number))return null;
            var status=Field(row,"status");
            var conclusion=Field(row,"conclusion");
            if(status=="completed")
            {
                if(conclusion=="success")success++;
                else if(ZevEngineeringPolicy.FailureConclusion(conclusion))
                {
                    failure++;
                    if(failures.Count<5)
                    {
                        var name=Clean(Field(row,"name"));
                        failures.Add(new ZevEngineeringFailure(number.ToString(CultureInfo.InvariantCulture),
                            name is {Length:<=120}?name:null,conclusion!,null));
                    }
                }
                else other++;
            }
            else if(status is "queued" or "in_progress" or "waiting" or "pending" or "requested")
            {
                if(conclusion is not null)return null;
                pending++;
            }
            else other++;
        }
        var result=new ZevEngineeringChecks(total,rows.GetArrayLength(),success,failure,pending,other,failures);
        return ZevEngineeringPolicy.Valid(result)?result:null;
    }

    private static async Task<IReadOnlyList<ZevEngineeringLocation>?> ReadAnnotationsAsync(HttpClient client,string token,string id,CancellationToken ct)
    {
        if(!ZevEngineeringPolicy.CheckId(id))return null;
        using var page=await ReadAsync(client,token,"/check-runs/"+id+"/annotations?per_page=5&page=1",ct);
        if(page is null||page.RootElement.ValueKind!=JsonValueKind.Array||page.RootElement.GetArrayLength()>5)return null;
        var locations=new List<ZevEngineeringLocation>();
        foreach(var row in page.RootElement.EnumerateArray())
        {
            // Keep only safe relative repository locations, never annotation messages.
            if(row.ValueKind!=JsonValueKind.Object||Field(row,"path") is not { } path||
                Field(row,"annotation_level") is not { } level||
                !row.TryGetProperty("start_line",out var first)||first.ValueKind!=JsonValueKind.Number||!first.TryGetInt32(out var start)||
                !row.TryGetProperty("end_line",out var last)||last.ValueKind!=JsonValueKind.Number||!last.TryGetInt32(out var end))continue;
            var location=new ZevEngineeringLocation(path,start,end,level);
            if(ZevEngineeringPolicy.Valid(location)&&!locations.Contains(location))locations.Add(location);
        }
        return locations;
    }

    private static string? Field(JsonElement row,string key)=>row.ValueKind==JsonValueKind.Object&&
        row.TryGetProperty(key,out var value)&&value.ValueKind==JsonValueKind.String?value.GetString():null;
    private static string? Clean(string? value)
    {
        if(string.IsNullOrWhiteSpace(value))return null;
        var clean=Regex.Replace(value,@"\s+"," ").Trim();
        return clean.Length is >0 and <=256&&!clean.Any(c=>char.IsControl(c)||char.IsSurrogate(c))?clean:null;
    }
    private static bool Timestamp(string? value,out DateTimeOffset time)=>
        DateTimeOffset.TryParseExact(value,"yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out time);
}
