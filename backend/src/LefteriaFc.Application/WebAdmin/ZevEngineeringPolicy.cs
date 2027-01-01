using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevEngineeringCommand([property:JsonRequired] Guid RequestId);
public sealed record ZevEngineeringLocation(string Path,int StartLine,int EndLine,string Level);
public sealed record ZevEngineeringFailure(string CheckId,string? Name,string Conclusion,IReadOnlyList<ZevEngineeringLocation>? Locations);
public sealed record ZevEngineeringChecks(int Total,int Observed,int Success,int Failure,int Pending,int Other,
    IReadOnlyList<ZevEngineeringFailure>? FailureDetails=null);
public sealed record ZevEngineeringPull(int Number,string Title,string HeadSha,bool Draft,
    DateTimeOffset CreatedAt,DateTimeOffset UpdatedAt,ZevEngineeringChecks? Checks);
public sealed record ZevEngineeringResult(string MainSha,IReadOnlyList<ZevEngineeringPull> Pulls);
public sealed record ZevEngineeringInspection(Guid Id,string State,DateTimeOffset RequestedAt,DateTimeOffset? FinishedAt,
    string? MainSha,IReadOnlyList<ZevEngineeringPull> Pulls);
public sealed record ZevEngineeringIntake(bool Claimed,ZevEngineeringInspection Inspection);
public sealed record ZevEngineeringHistory(int Total,IReadOnlyList<ZevEngineeringInspection> Inspections);
public sealed record ZevEngineeringBoard(bool Enabled,int Total,IReadOnlyList<ZevEngineeringInspection> Inspections,bool SourceEnabled,bool DiagnosticsEnabled,bool AiReviewEnabled,bool RepairEnabled,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? RepairProvider=null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevEngineeringSourceCommand([property:JsonRequired] Guid InspectionId,[property:JsonRequired] int PullNumber,
    [property:JsonRequired] string CheckId,[property:JsonRequired] int LocationIndex);
public sealed record ZevEngineeringSourceExcerpt(string HeadSha,string Path,int StartLine,IReadOnlyList<string> Lines);
public sealed record ZevEngineeringSourceTarget(string HeadSha,ZevEngineeringLocation Location);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevEngineeringRepairCommand([property:JsonRequired] Guid InspectionId,[property:JsonRequired] int PullNumber,
    [property:JsonRequired] string CheckId,[property:JsonRequired] int LocationIndex,[property:JsonRequired] bool Consent);
public sealed record ZevEngineeringRepairTarget(string HeadSha,string CheckId,string Conclusion,ZevEngineeringLocation Location);
public sealed record ZevEngineeringRepairEvidence(ZevEngineeringSourceExcerpt Source,IReadOnlyList<string> ErrorCodes);
public sealed record ZevEngineeringRepairDraft(string HeadSha,string CheckId,string Path,int StartLine,
    IReadOnlyList<string> OriginalLines,IReadOnlyList<string> ReplacementLines,IReadOnlyList<string> ErrorCodes,string State,string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevEngineeringDiagnosticCommand([property:JsonRequired] Guid InspectionId,
    [property:JsonRequired] int PullNumber,[property:JsonRequired] string CheckId,bool AiReview=false);
public sealed record ZevEngineeringDiagnosticTarget(string HeadSha,string CheckId,string Conclusion);
public sealed record ZevEngineeringFailedStep(int Number,string? Name,string Conclusion);
public sealed record ZevEngineeringDiagnostic(string HeadSha,string CheckId,string RunId,string JobId,string? JobName,
    string Conclusion,IReadOnlyList<ZevEngineeringFailedStep> FailedSteps,bool StepsTruncated,IReadOnlyList<string>? ErrorCodes,
    string AnalysisMode,string? PriorityCode);

public static class ZevEngineeringPolicy
{
    public const string Repository="MikeCy-com/Lefteria-FC-OS";
    public static bool Sha(string? sha)=>sha is {Length:40}&&sha.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    public static bool Valid(ZevEngineeringCommand command)=>command.RequestId!=Guid.Empty;
    public static bool Valid(ZevEngineeringSourceCommand command)=>command.InspectionId!=Guid.Empty&&
        command.PullNumber>0&&CheckId(command.CheckId)&&command.LocationIndex is >=0 and <5;
    public static bool Valid(ZevEngineeringDiagnosticCommand command)=>command.InspectionId!=Guid.Empty&&
        command.PullNumber>0&&CheckId(command.CheckId);
    public static ZevEngineeringDiagnosticTarget? ResolveDiagnostic(ZevEngineeringHistory history,ZevEngineeringDiagnosticCommand command)
    {
        if(!Valid(command)||!Valid(history))return null;
        var pull=history.Inspections.SingleOrDefault(i=>i.Id==command.InspectionId&&i.State=="completed")
            ?.Pulls.SingleOrDefault(p=>p.Number==command.PullNumber);
        var failure=pull?.Checks?.FailureDetails?.SingleOrDefault(f=>f.CheckId==command.CheckId);
        return pull is not null&&failure is not null?new(pull.HeadSha,failure.CheckId,failure.Conclusion):null;
    }
    public static bool DiagnosticName(string? name)=>name is null||name.Length is >0 and <=120&&name==name.Trim()&&
        !name.Any(c=>char.IsControl(c)||char.IsSurrogate(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format);
    public static bool ErrorCode(string? code)=>code is {Length:>=6 and <=11}&&
        System.Text.RegularExpressions.Regex.IsMatch(code,@"\A(?:CS|TS|MSB|NETSDK|NU)[0-9]{4,5}\z",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    // Only the curated public compiler/build code catalog can enter a model prompt.
    public static IReadOnlyList<string> AnalysisCandidates(IReadOnlyList<string>? codes)=>
        (codes??Array.Empty<string>()).Where(KnownAnalysisCode).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Take(10).ToArray();
    public static bool KnownAnalysisCode(string code)=>code is
        "CS0712" or "CS0103" or "CS0246" or "CS0029" or "CS1503" or "CS0120" or "CS0117" or "CS1061" or "CS8602" or
        "TS2322" or "TS2307" or "TS2339" or "TS2345" or "TS2554" or "TS7006" or
        "NETSDK1045" or "NETSDK1004" or "NU1101" or "NU1107" or "NU1605" or "MSB4019";
    public static bool ValidAnalysis(ZevEngineeringDiagnostic d)=>d.AnalysisMode switch
    {
        "local" or "ai_unavailable" or "ai_inconclusive"=>d.PriorityCode is null,
        "ai_prioritized"=>d.PriorityCode is { } code&&KnownAnalysisCode(code)&&
            AnalysisCandidates(d.ErrorCodes).Count>=2&&AnalysisCandidates(d.ErrorCodes).Contains(code,StringComparer.Ordinal),
        _=>false
    };
    public static bool Valid(ZevEngineeringDiagnostic d,ZevEngineeringDiagnosticTarget target)=>
        d.HeadSha==target.HeadSha&&Sha(d.HeadSha)&&d.CheckId==target.CheckId&&CheckId(d.CheckId)&&
        CheckId(d.RunId)&&CheckId(d.JobId)&&d.Conclusion==target.Conclusion&&FailureConclusion(d.Conclusion)&&
        DiagnosticName(d.JobName)&&d.FailedSteps is {Count:<=10}&&
        (!d.StepsTruncated||d.FailedSteps.Count==10)&&
        d.FailedSteps.All(s=>s is not null&&s.Number>0&&DiagnosticName(s.Name)&&FailureConclusion(s.Conclusion))&&
        d.FailedSteps.Select(s=>s.Number).Distinct().Count()==d.FailedSteps.Count&&
        d.FailedSteps.Select(s=>s.Number).SequenceEqual(d.FailedSteps.Select(s=>s.Number).Order())&&
        (d.ErrorCodes is null||d.ErrorCodes.Count<=10&&d.ErrorCodes.All(ErrorCode)&&
            d.ErrorCodes.Distinct(StringComparer.Ordinal).Count()==d.ErrorCodes.Count)&&ValidAnalysis(d);
    public static bool SourceReadable(string? path)
    {
        if(!SourcePath(path)||path is null)return false;
        // Only application/test source, never arbitrary repo contents or config.
        if(!new[]{"backend/src/","backend/tests/","frontend/src/","frontend/tests/"}.Any(root=>path.StartsWith(root,StringComparison.Ordinal)))return false;
        if(path.Split('/').Any(s=>s.StartsWith('.')||new[]{"secret","credential","password","token","apikey","privatekey","keystore","certificate"}
            .Any(word=>s.Contains(word,StringComparison.OrdinalIgnoreCase))))return false;
        return new[]{".cs",".ts",".tsx",".svelte",".js",".jsx",".mjs",".css"}.Any(ext=>path.EndsWith(ext,StringComparison.OrdinalIgnoreCase));
    }
    public static ZevEngineeringSourceTarget? ResolveSource(ZevEngineeringHistory history,ZevEngineeringSourceCommand command)
    {
        if(!Valid(command)||!Valid(history))return null;
        var inspection=history.Inspections.SingleOrDefault(i=>i.Id==command.InspectionId&&i.State=="completed");
        var pull=inspection?.Pulls.SingleOrDefault(p=>p.Number==command.PullNumber);
        var locations=pull?.Checks?.FailureDetails?.SingleOrDefault(f=>f.CheckId==command.CheckId)?.Locations;
        if(pull is null||locations is null||command.LocationIndex>=locations.Count)return null;
        var location=locations[command.LocationIndex];
        return SourceReadable(location.Path)?new(pull.HeadSha,location):null;
    }
    public static int SourceStart(int targetLine)=>Math.Max(1,targetLine-10);
    public static bool Valid(ZevEngineeringSourceExcerpt excerpt,ZevEngineeringSourceTarget target)=>
        excerpt.HeadSha==target.HeadSha&&Sha(excerpt.HeadSha)&&excerpt.Path==target.Location.Path&&SourceReadable(excerpt.Path)&&
        excerpt.StartLine==SourceStart(target.Location.StartLine)&&excerpt.Lines is {Count:>0 and <=31}&&
        (long)excerpt.StartLine+excerpt.Lines.Count-1>=target.Location.StartLine&&
        excerpt.Lines.All(line=>line is not null&&line.Length<=500&&!line.Any(c=>char.IsControl(c)&&c!='\t'||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format));
    public static bool Valid(ZevEngineeringChecks c)=>c.Total>=0&&c.Observed==Math.Min(c.Total,20)&&
        c.Success>=0&&c.Failure>=0&&c.Pending>=0&&c.Other>=0&&
        (long)c.Success+c.Failure+c.Pending+c.Other==c.Observed&&
        (c.FailureDetails is null||(c.FailureDetails.Count==Math.Min(c.Failure,5)&&
          c.FailureDetails.All(Valid)&&c.FailureDetails.Select(f=>f.CheckId).Distinct(StringComparer.Ordinal).Count()==c.FailureDetails.Count));
    public static bool CheckId(string? id)=>id is {Length:>0 and <=19}&&id[0]!='0'&&
        id.All(char.IsAsciiDigit)&&long.TryParse(id,System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,out var number)&&number>0;
    public static bool FailureConclusion(string? conclusion)=>conclusion is "failure" or "timed_out" or "action_required" or "startup_failure";
    public static bool Valid(ZevEngineeringFailure f)=>f is not null&&CheckId(f.CheckId)&&FailureConclusion(f.Conclusion)&&
        (f.Name is null||(f.Name.Length is >0 and <=120&&f.Name==f.Name.Trim()&&
          !f.Name.Any(c=>char.IsControl(c)||char.IsSurrogate(c))))&&
        (f.Locations is null||(f.Locations.Count<=5&&f.Locations.All(Valid)&&f.Locations.Distinct().Count()==f.Locations.Count));
    public static bool SourcePath(string? path)=>path is {Length:>0 and <=200}&&path.Split('/').All(segment=>
        segment.Length>0&&segment!="."&&segment!=".."&&segment.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '_' or '-'));
    public static bool Valid(ZevEngineeringLocation location)=>location is not null&&SourcePath(location.Path)&&
        location.StartLine>0&&location.EndLine>=location.StartLine&&location.Level is "failure" or "warning" or "notice";
    public static bool Valid(ZevEngineeringPull p)=>p.Number>0&&p.Title is {Length:>0 and <=256}&&
        p.Title==p.Title.Trim()&&!p.Title.Any(c=>char.IsControl(c)||char.IsSurrogate(c))&&Sha(p.HeadSha)&&
        p.UpdatedAt>=p.CreatedAt&&(p.Checks is null||Valid(p.Checks));
    public static bool Valid(ZevEngineeringResult r)=>Sha(r.MainSha)&&r.Pulls is {Count:<=5}&&
        r.Pulls.All(Valid)&&r.Pulls.Select(p=>p.Number).Distinct().Count()==r.Pulls.Count&&
        r.Pulls.Select(p=>p.CreatedAt).SequenceEqual(r.Pulls.Select(p=>p.CreatedAt).Order());
    public static bool Valid(ZevEngineeringInspection i)
    {
        if(i.Id==Guid.Empty||i.Pulls is null)return false;
        if(i.State=="reserved")return i.FinishedAt is null&&i.MainSha is null&&i.Pulls.Count==0;
        if(i.FinishedAt is null||i.FinishedAt<i.RequestedAt)return false;
        return i.State=="failed"?i.MainSha is null&&i.Pulls.Count==0:
            i.State=="completed"&&i.MainSha is { } sha&&Valid(new ZevEngineeringResult(sha,i.Pulls));
    }
    public static bool Valid(ZevEngineeringHistory history)=>history.Total is >=0 and <=1000&&
        history.Inspections is not null&&history.Inspections.Count==Math.Min(history.Total,20)&&
        history.Inspections.All(Valid)&&history.Inspections.Select(i=>i.Id).Distinct().Count()==history.Inspections.Count;
}
