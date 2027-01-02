using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevDepartment([property:JsonRequired] Guid Id,[property:JsonRequired] string Name);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevTeamMember([property:JsonRequired] Guid Id,[property:JsonRequired] Guid DepartmentId,
    [property:JsonRequired] string Name,[property:JsonRequired] string Role,[property:JsonRequired] string Appearance,
    [property:JsonRequired] bool Enabled);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record ZevTeamCommand([property:JsonRequired] long ExpectedRevision,
    [property:JsonRequired] IReadOnlyList<ZevDepartment> Departments,[property:JsonRequired] IReadOnlyList<ZevTeamMember> Members);
public sealed record ZevTeamConfiguration(long Revision,IReadOnlyList<ZevDepartment> Departments,IReadOnlyList<ZevTeamMember> Members);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record ZevMeetingCommand([property:JsonRequired] Guid RequestId,[property:JsonRequired] long ExpectedRevision,
    [property:JsonRequired] Guid DepartmentId,[property:JsonRequired] string Topic,[property:JsonRequired] string Language);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevMeetingStage(string Role,string State,string Summary);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevMeetingSource(string Url,string Title,string Version,DateTimeOffset RetrievedAt);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevMeetingResult(string Outcome,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.Never)] string? Draft,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.Never)] string? Evidence,
    IReadOnlyList<ZevMeetingStage> Stages,IReadOnlyList<ZevMeetingSource> Sources,string NextStep);
public sealed record ZevMeeting(Guid Id,Guid DepartmentId,string DepartmentName,long TeamRevision,string Topic,string Language,
    string Status,DateTimeOffset RequestedAt,[property:JsonIgnore(Condition=JsonIgnoreCondition.Never)] DateTimeOffset? FinishedAt,
    IReadOnlyList<ZevTeamMember> Participants,[property:JsonIgnore(Condition=JsonIgnoreCondition.Never)] ZevMeetingResult? Result);
public sealed record ZevTeamSnapshot(ZevTeamConfiguration Team,IReadOnlyList<ZevMeeting> Meetings);
public sealed record ZevTeamBoard(bool ProviderEnabled,ZevTeamConfiguration Team,IReadOnlyList<ZevMeeting> Meetings);
public sealed record ZevMeetingIntake(bool Claimed,ZevMeeting Meeting);

public static class ZevTeamPolicy
{
    public const int HistoryLimit=32;
    public static readonly string[] Roles=["manager","researcher","developer","reviewer"];
    public static bool Topic(string value)=>value is "python_async" or "aspnet_background" or "postgres_queries" or
        "svelte_state" or "sveltekit_loading" or "typescript_types" or "unity_performance" or "greek_grammar";
    public static bool Text(string? value,int max)=>value is {Length:>0}&&value.Length<=max&&value==value.Trim()&&
        SafeCharacters(value,false);
    private static bool SafeCharacters(string value,bool multiline)
    {
        for(var i=0;i<value.Length;i++)
        {
            var c=value[i];
            if(char.IsControl(c)&&!(multiline&&c=='\n'))return false;
            if(char.IsHighSurrogate(c))
            {
                if(i+1>=value.Length||!char.IsLowSurrogate(value[++i]))return false;
            }
            else if(char.IsLowSurrogate(c))return false;
        }
        return true;
    }
    public static bool Valid(ZevTeamMember m)=>m is not null&&m.Id!=Guid.Empty&&m.DepartmentId!=Guid.Empty&&Text(m.Name,60)&&
        Roles.Contains(m.Role)&&m.Appearance is "female" or "male";
    public static bool Valid(ZevTeamCommand c)=>c is not null&&c.ExpectedRevision is >=0 and <ZevMonitorPolicy.MaxRevision&&
        Valid(new ZevTeamConfiguration(c.ExpectedRevision,c.Departments,c.Members));
    public static bool Valid(ZevTeamConfiguration c)=>c is not null&&c.Revision is >=0 and <=ZevMonitorPolicy.MaxRevision&&
        c.Departments is {Count:<=8}&&c.Members is {Count:<=24}&&
        c.Departments.All(d=>d is not null&&d.Id!=Guid.Empty&&Text(d.Name,60))&&
        c.Departments.Select(d=>d.Id).Distinct().Count()==c.Departments.Count&&
        c.Members.All(Valid)&&c.Members.Select(m=>m.Id).Distinct().Count()==c.Members.Count&&
        c.Members.All(m=>c.Departments.Any(d=>d.Id==m.DepartmentId))&&
        c.Members.Where(m=>m.Enabled).GroupBy(m=>(m.DepartmentId,m.Role)).All(g=>g.Count()==1);
    public static bool Valid(ZevMeetingCommand c)=>c is not null&&c.RequestId!=Guid.Empty&&c.DepartmentId!=Guid.Empty&&
        c.ExpectedRevision is >=0 and <ZevMonitorPolicy.MaxRevision&&Topic(c.Topic)&&c.Language is "el-GR" or "en-US";

    public static bool Valid(ZevMeetingResult r)=>r is not null&&r.Outcome is "draft" or "needs_revision" or "failed"&&
        (r.Draft is null||r.Draft.Length<=900&&r.Draft.Length>0&&r.Draft==r.Draft.Trim()&&
            SafeCharacters(r.Draft,true))&&(r.Evidence is null||Text(r.Evidence,100))&&
        r.Stages is {Count:4}&&r.Stages.All(s=>s is not null&&Text(s.Summary,160))&&
        r.Stages.Select(s=>s.Role).SequenceEqual(Roles)&&Stages(r.Stages,r.Outcome)&&
        r.Sources is {Count:<=3}&&
        r.Sources.All(s=>s is not null&&Text(s.Url,500)&&Text(s.Title,120)&&Text(s.Version,120)&&
            s.RetrievedAt.Offset==TimeSpan.Zero&&SourceUrl(s.Url))&&
        r.Sources.Select(s=>s.Url).Distinct().Count()==r.Sources.Count&&
        (r.Outcome switch {
            "draft"=>r.Draft is not null&&r.Evidence is not null&&r.Evidence.Length>=20&&r.Sources.Count>0&&
                r.Stages.All(s=>s.State=="completed")&&r.NextStep=="review_proposal",
            "needs_revision"=>r.NextStep=="collect_evidence"&&r.Stages.Any(s=>s.State=="needs_revision"),
            "failed"=>r.Evidence is null&&r.NextStep=="retry_new_meeting"&&
                r.Stages.Any(s=>s.State=="failed"), _=>false});

    private static bool Stages(IReadOnlyList<ZevMeetingStage> stages,string outcome)
    {
        if(outcome=="draft")return stages.All(s=>s.State=="completed");
        var terminal=outcome=="needs_revision"?"needs_revision":"failed";
        var found=false;
        foreach(var stage in stages)
        {
            if(found){if(stage.State!="skipped")return false;}
            else if(stage.State==terminal)found=true;
            else if(stage.State!="completed")return false;
        }
        return found;
    }

    public static bool SourceMatches(string topic,ZevMeetingSource source)=>(topic switch {
        "python_async"=>source.Url.StartsWith("https://docs.python.org/3.12/",StringComparison.Ordinal)&&source.Version=="3.12",
        "aspnet_background"=>source.Url.StartsWith("https://learn.microsoft.com/en-us/aspnet/core/",StringComparison.Ordinal)&&source.Version=="10.0",
        "postgres_queries"=>source.Url.StartsWith("https://www.postgresql.org/docs/18/",StringComparison.Ordinal)&&source.Version=="18",
        "svelte_state"=>source.Url.StartsWith("https://svelte.dev/docs/svelte/",StringComparison.Ordinal)&&source.Version=="rolling; repository 5.57.2",
        "sveltekit_loading"=>source.Url.StartsWith("https://svelte.dev/docs/kit/",StringComparison.Ordinal)&&source.Version=="rolling; repository 3.7.0",
        "typescript_types"=>source.Url.StartsWith("https://www.typescriptlang.org/docs/",StringComparison.Ordinal)&&source.Version=="rolling; project major 6",
        "unity_performance"=>source.Url.StartsWith("https://docs.unity.com/en-us/engine/6000.3/",StringComparison.Ordinal)&&source.Version=="6000.3",
        "greek_grammar"=>source.Url.StartsWith("https://ebooks.edu.gr/ebooks/v/html/8547/2009/Grammatiki_E-STDimotikou_html-apli/",StringComparison.Ordinal)&&source.Version=="Modern Greek reference",_=>false});

    private static bool SourceUrl(string text)=>Uri.TryCreate(text,UriKind.Absolute,out var u)&&u.Scheme=="https"&&
        u.IsDefaultPort&&u.UserInfo.Length==0&&u.Fragment.Length==0&&!text.Contains('\\')&&
        !text.Any(char.IsWhiteSpace)&&!text.Contains('%')&&!text.Contains("/../",StringComparison.Ordinal)&&
        !text.Contains("/./",StringComparison.Ordinal)&&
        ((text.StartsWith("https://docs.python.org/3.12/",StringComparison.Ordinal)&&u.Query.Length==0)||
        (text.StartsWith("https://learn.microsoft.com/en-us/aspnet/core/",StringComparison.Ordinal)&&u.Query=="?view=aspnetcore-10.0")||
        (text.StartsWith("https://www.postgresql.org/docs/18/",StringComparison.Ordinal)&&u.Query.Length==0)||
        (text.StartsWith("https://svelte.dev/docs/svelte/",StringComparison.Ordinal)&&u.Query.Length==0)||
        (text.StartsWith("https://svelte.dev/docs/kit/",StringComparison.Ordinal)&&u.Query.Length==0)||
        (text.StartsWith("https://www.typescriptlang.org/docs/",StringComparison.Ordinal)&&u.Query.Length==0)||
        (text.StartsWith("https://docs.unity.com/en-us/engine/6000.3/",StringComparison.Ordinal)&&u.Query.Length==0)||
        (text.StartsWith("https://ebooks.edu.gr/ebooks/v/html/8547/2009/Grammatiki_E-STDimotikou_html-apli/",StringComparison.Ordinal)&&u.Query.Length==0));

    public static bool Valid(ZevMeeting m)=>m is not null&&m.Id!=Guid.Empty&&m.DepartmentId!=Guid.Empty&&Text(m.DepartmentName,60)&&
        m.TeamRevision is >=1 and <=ZevMonitorPolicy.MaxRevision&&Topic(m.Topic)&&m.Language is "el-GR" or "en-US"&&
        m.RequestedAt.Offset==TimeSpan.Zero&&m.Participants is {Count:4}&&m.Participants.All(Valid)&&
        m.Participants.All(p=>p.DepartmentId==m.DepartmentId&&p.Enabled)&&
        m.Participants.Select(p=>p.Id).Distinct().Count()==4&&m.Participants.Select(p=>p.Role).SequenceEqual(Roles)&&
        (m.Status=="reserved"?m.FinishedAt is null&&m.Result is null:
            m.FinishedAt is {Offset.Ticks:0}&&m.FinishedAt>=m.RequestedAt&&
            (m.Status=="unconfirmed"?m.Result is null:
                m.Result is not null&&m.Status==m.Result.Outcome&&Valid(m.Result)&&m.Result.Sources.All(s=>SourceMatches(m.Topic,s))));
    public static bool Valid(ZevTeamSnapshot s)=>s is not null&&Valid(s.Team)&&s.Meetings is {Count:<=HistoryLimit}&&
        s.Meetings.All(Valid)&&s.Meetings.Select(m=>m.Id).Distinct().Count()==s.Meetings.Count;
}
