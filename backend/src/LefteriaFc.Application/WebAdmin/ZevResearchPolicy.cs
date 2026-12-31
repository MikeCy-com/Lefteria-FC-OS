using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevResearchCommand([property:JsonRequired] Guid RequestId,[property:JsonRequired] string Topic);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevResearchImportCommand([property:JsonRequired] Guid SearchId,[property:JsonRequired] string Pmid);
public sealed record ZevResearchArticle(string Pmid,string Title,string? Journal,int? Year);
public sealed record ZevResearchResult(int HitCount,IReadOnlyList<ZevResearchArticle> Articles);
public sealed record ZevResearchSearch(Guid Id,string Topic,string State,DateTimeOffset RequestedAt,
    DateTimeOffset? FinishedAt,int? HitCount,IReadOnlyList<ZevResearchArticle> Articles);
public sealed record ZevResearchIntake(bool Claimed,ZevResearchSearch Search);
public sealed record ZevResearchHistory(int Total,IReadOnlyList<ZevResearchSearch> Searches);
public sealed record ZevResearchBoard(bool Enabled,int Total,IReadOnlyList<ZevResearchSearch> Searches);
public sealed record ZevResearchImport(Guid KnowledgeId,string Pmid,bool Created);

public static class ZevResearchPolicy
{
    // Fixed public searches only. Never interpolate user text, IDs, internal
    // knowledge, personal data or URLs into the external request.
    public static string? Query(string? topic)=>topic switch
    {
        "youth_training"=>"SRC:MED AND (soccer OR football) AND (youth OR adolescent) AND (training OR coaching)",
        "decision_making"=>"SRC:MED AND (soccer OR football) AND (decision making OR tactical awareness OR perceptual cognitive)",
        "injury_prevention"=>"SRC:MED AND (soccer OR football) AND youth AND (injury prevention OR neuromuscular training)",
        "motivation"=>"SRC:MED AND (soccer OR football) AND (youth OR adolescent) AND (motivation OR self confidence)",
        "goalkeeping"=>"SRC:MED AND (soccer OR football) AND (goalkeeper OR goalkeeping) AND (training OR performance)",
        _=>null
    };

    public static bool Pmid(string? value)=>value is {Length:>=1 and <=10}&&value[0] is >= '1' and <= '9'&&value.All(char.IsAsciiDigit);
    private static bool Text(string? value,int max)=>value is {Length:>0}&&value.Length<=max&&
        value==value.Trim()&&!value.Any(c=>char.IsControl(c)||char.IsSurrogate(c));
    public static bool Valid(ZevResearchCommand command)=>command.RequestId!=Guid.Empty&&Query(command.Topic)!=null;
    public static bool Valid(ZevResearchImportCommand command)=>command.SearchId!=Guid.Empty&&Pmid(command.Pmid);
    public static bool Valid(ZevResearchArticle item)=>Pmid(item.Pmid)&&Text(item.Title,300)&&
        (item.Journal is null||Text(item.Journal,150))&&(item.Year is null or (>=1900 and <=2100));
    public static bool Valid(ZevResearchResult result)=>result.HitCount>=0&&result.Articles is {Count:<=5}&&
        result.Articles.Count<=result.HitCount&&result.Articles.All(Valid)&&
        result.Articles.Select(a=>a.Pmid).Distinct(StringComparer.Ordinal).Count()==result.Articles.Count;

    public static bool Valid(ZevResearchSearch s)
    {
        if(s.Id==Guid.Empty||Query(s.Topic) is null||s.Articles is null)return false;
        if(s.State=="reserved")return s.FinishedAt is null&&s.HitCount is null&&s.Articles.Count==0;
        if(s.FinishedAt is null||s.FinishedAt<s.RequestedAt)return false;
        return s.State=="failed"?s.HitCount is null&&s.Articles.Count==0:
            s.State=="completed"&&s.HitCount is { } hits&&Valid(new ZevResearchResult(hits,s.Articles));
    }

    public static bool Valid(ZevResearchHistory history)=>history.Total is >=0 and <=2000&&
        history.Searches is not null&&history.Searches.Count==Math.Min(history.Total,20)&&history.Searches.All(Valid)&&
        history.Searches.Select(s=>s.Id).Distinct().Count()==history.Searches.Count;
}
