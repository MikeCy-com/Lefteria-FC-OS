using System.Globalization;
using System.Text.RegularExpressions;

namespace LefteriaFc.Application.WebAdmin;

public static class ZevEngineeringRepairPolicy
{
    // Conservative restrictions for external model review, stricter than local preview.
    public static bool PathAllowed(string path)=>ZevEngineeringPolicy.SourceReadable(path)&&
        !path.Split('/').Any(s=>new[]{"auth","identity","security","secret","credential","password","token","apikey","privatekey",
            "keystore","certificate","payment","billing","migration","config","generated","schema","zev"}
            .Any(word=>s.Contains(word,StringComparison.OrdinalIgnoreCase)))&&
        (path.EndsWith(".cs",StringComparison.OrdinalIgnoreCase)||path.EndsWith(".ts",StringComparison.OrdinalIgnoreCase)||
         path.EndsWith(".tsx",StringComparison.OrdinalIgnoreCase)||path.EndsWith(".svelte",StringComparison.OrdinalIgnoreCase));

    public static string Language(string path)=>path.EndsWith(".cs",StringComparison.OrdinalIgnoreCase)?"csharp":"typescript";

    public static bool RelevantCode(string path,string code)=>ZevEngineeringPolicy.KnownAnalysisCode(code)&&
        code.StartsWith(Language(path)=="csharp"?"CS":"TS",StringComparison.Ordinal);

    public static bool Valid(ZevEngineeringRepairTarget t)=>ZevEngineeringPolicy.Sha(t.HeadSha)&&
        ZevEngineeringPolicy.CheckId(t.CheckId)&&t.Conclusion=="failure"&&
        ZevEngineeringPolicy.Valid(t.Location)&&t.Location.Level=="failure"&&
        PathAllowed(t.Location.Path)&&(long)t.Location.EndLine-t.Location.StartLine<5;

    public static ZevEngineeringRepairTarget? Resolve(ZevEngineeringHistory history,ZevEngineeringSourceCommand command)
    {
        var source=ZevEngineeringPolicy.ResolveSource(history,command);
        var diagnostic=ZevEngineeringPolicy.ResolveDiagnostic(history,new(command.InspectionId,command.PullNumber,command.CheckId));
        if(source is null||diagnostic is null||source.HeadSha!=diagnostic.HeadSha)return null;
        var target=new ZevEngineeringRepairTarget(source.HeadSha,diagnostic.CheckId,diagnostic.Conclusion,source.Location);
        return Valid(target)?target:null;
    }

    // Heuristic only: not a comprehensive secret scanner. Never persist or execute text.
    private static readonly Regex Sensitive=new(
        @"(?i)-----BEGIN |github_pat_|gh[pousr]_[A-Za-z0-9]|sk-[A-Za-z0-9_-]{12,}|AKIA[A-Z0-9]{16}|Bearer\s+\S+|https?://[^/\s]+:[^/\s]+@|(?:password|secret|token|api[_-]?key|connection[_-]?string|private[_-]?key)\s*[:=]\s*[""'][^""']+|[A-Za-z0-9+/=_-]{40,}",
        RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));

    public static bool TextAllowed(string? line,int max)=>line is not null&&line.Length<=max&&
        !line.Any(c=>char.IsControl(c)&&c!='\t'||char.GetUnicodeCategory(c)==UnicodeCategory.Format)&&
        !Sensitive.IsMatch(line);

    public static bool Valid(ZevEngineeringRepairEvidence e,ZevEngineeringRepairTarget t)=>
        Valid(t)&&ZevEngineeringPolicy.Valid(e.Source,new(t.HeadSha,t.Location))&&
        (long)e.Source.StartLine+e.Source.Lines.Count-1>=t.Location.EndLine&&
        e.Source.Lines.Sum(s=>s.Length)<=8000&&e.Source.Lines.All(s=>TextAllowed(s,500))&&
        e.ErrorCodes is {Count:>0 and <=10}&&e.ErrorCodes.All(c=>RelevantCode(t.Location.Path,c))&&
        e.ErrorCodes.Distinct(StringComparer.Ordinal).Count()==e.ErrorCodes.Count;

    public static string[] Original(ZevEngineeringRepairEvidence e,ZevEngineeringRepairTarget t)=>
        e.Source.Lines.Skip(t.Location.StartLine-e.Source.StartLine).Take(t.Location.EndLine-t.Location.StartLine+1).ToArray();

    public static bool Valid(ZevEngineeringRepairDraft d,ZevEngineeringRepairTarget t,ZevEngineeringRepairEvidence e)
    {
        if(!Valid(e,t)||d.HeadSha!=t.HeadSha||d.CheckId!=t.CheckId||d.Path!=t.Location.Path||
            d.StartLine!=t.Location.StartLine||d.OriginalLines is null||!d.OriginalLines.SequenceEqual(Original(e,t))||
            d.ErrorCodes is null||!d.ErrorCodes.SequenceEqual(e.ErrorCodes)||
            string.IsNullOrWhiteSpace(d.Reason)||!TextAllowed(d.Reason,400)||d.ReplacementLines is null)return false;
        if(d.State=="inconclusive")return d.ReplacementLines.Count==0;
        return d.State=="proposal"&&d.ReplacementLines.Count is >0 and <=10&&
            d.ReplacementLines.Sum(s=>s?.Length??0)<=3000&&d.ReplacementLines.All(s=>TextAllowed(s,400))&&
            d.ReplacementLines.Any(s=>!string.IsNullOrWhiteSpace(s))&&
            !d.ReplacementLines.SequenceEqual(d.OriginalLines);
    }
}
