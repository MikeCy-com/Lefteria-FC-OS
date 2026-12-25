using System.Text;
using System.Text.Json;
using LefteriaFc.Domain.TrainingHub;

namespace LefteriaFc.Application.TrainingHub;

// Non-personal catalogue coverage only. No learner/coach/attendance data,
// free-text prompts, user IDs, scoring history or provider credentials.
public sealed record TrainingDraftScope(string Domain,string AgeBand,string Locale,string Position,string Topic);
public sealed record TrainingDraftCoverage(TrainingDraftScope Scope,string State);
public sealed record SchoolDraftQuestion(string Prompt,IReadOnlyList<string> Choices,int CorrectIndex,string Explanation);
public sealed record TrainingContentProposal(TrainingDraftScope Scope,string Title,string Objective,
    string? LessonBody,SchoolDraftQuestion? Question,string? PassingDefinition)
{
    // Proposals are not curriculum revisions, approved quizzes, scenario
    // versions, assignments, run authorities or completion receipts.
    public string ReviewState => "editorial_review_required";
    public bool DeliveryEnabled => false;
}

public static class TrainingDraftInspection
{
    private static readonly string[] Bands=["U6","U8","U10","U12","U14","U16","U18"];
    private static readonly string[] Locales=["el","en"];
    private static readonly string[] Positions=["all","goalkeeper","defender","fullback","midfielder","winger","striker"];
    private static readonly string[] SchoolTopics=["positioning","defending","attacking","transition","passing",
        "movement","teamwork","rules","decision_making","goalkeeping","general"];
    private static readonly string[] PassingTopics=["passing_decisions","passing_execution"];
    private static readonly string[] States=["missing","review_pending","available","withdrawn","unavailable"];
    public const int MaxCoverageRows=2048;
    public const int MaxCandidateBytes=16384;

    public static bool ValidScope(TrainingDraftScope? scope) =>
        scope is not null && Bands.Contains(scope.AgeBand,StringComparer.Ordinal) &&
        Locales.Contains(scope.Locale,StringComparer.Ordinal) &&
        Positions.Contains(scope.Position,StringComparer.Ordinal) &&
        (scope.Domain=="school"&&SchoolTopics.Contains(scope.Topic,StringComparer.Ordinal) ||
         scope.Domain=="simulator"&&PassingTopics.Contains(scope.Topic,StringComparer.Ordinal));

    // The future trusted catalogue adapter must explicitly distinguish
    // missing content from withdrawn, pending review and unavailable
    // authority. Absence of a row never implies permission to generate.
    // Stable ordering, one proposal per domain per invocation, no LLM
    // judgement of review status, no duplicate scope or implicit fallback.
    public static IReadOnlyList<TrainingDraftScope> Plan(IReadOnlyList<TrainingDraftCoverage> coverage)
    {
        ArgumentNullException.ThrowIfNull(coverage);
        if(coverage.Count>MaxCoverageRows)throw Invalid();
        var rows=coverage.ToArray();
        if(rows.Length>MaxCoverageRows||rows.Any(r=>r is null||!ValidScope(r.Scope)||
            !States.Contains(r.State,StringComparer.Ordinal))||
            rows.Select(r=>r.Scope).Distinct().Count()!=rows.Length)throw Invalid();
        var result=new List<TrainingDraftScope>(2);
        foreach(var domain in new[]{"school","simulator"})
        {
            var next=rows.Where(r=>r.State=="missing"&&r.Scope.Domain==domain)
                .Select(r=>r.Scope)
                .OrderBy(s=>Array.IndexOf(Bands,s.AgeBand))
                .ThenBy(s=>s.Locale,StringComparer.Ordinal)
                .ThenBy(s=>Array.IndexOf(Positions,s.Position))
                .ThenBy(s=>s.Topic,StringComparer.Ordinal)
                .FirstOrDefault();
            if(next is not null)result.Add(next);
        }
        return result.AsReadOnly();
    }

    public static TrainingContentProposal Decode(TrainingDraftScope scope,string json)
    {
        if(!ValidScope(scope)||string.IsNullOrEmpty(json)||json.Length>MaxCandidateBytes||
            Encoding.UTF8.GetByteCount(json)>MaxCandidateBytes)throw Invalid();
        try
        {
            using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=12});
            var e=doc.RootElement;
            if(scope.Domain=="school")
            {
                Shape(e,"title","objective","body","question");
                var title=Plain(e,"title",8,120);
                var objective=Plain(e,"objective",8,500);
                var body=Plain(e,"body",80,6000,true);
                var q=e.GetProperty("question");
                Shape(q,"prompt","choices","correct_index","explanation");
                var choices=q.GetProperty("choices");
                if(choices.ValueKind!=JsonValueKind.Array||choices.GetArrayLength()!=4)throw Invalid();
                var answers=choices.EnumerateArray().Select(x=>PlainValue(x,1,250,false)).ToArray();
                var index=q.GetProperty("correct_index");
                if(answers.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=4||
                    index.ValueKind!=JsonValueKind.Number||!index.TryGetInt32(out var n)||n is <0 or >3||
                    index.GetRawText()!=n.ToString(System.Globalization.CultureInfo.InvariantCulture))throw Invalid();
                var question=new SchoolDraftQuestion(Plain(q,"prompt",8,500),Array.AsReadOnly(answers),n,
                    Plain(q,"explanation",8,1000,true));
                RequireLocale(scope.Locale,title,objective,body,question.Prompt,question.Explanation);
                foreach(var choice in question.Choices)RequireChoiceLocale(scope.Locale,choice);
                return new(scope,title,objective,body,question,null);
            }
            Shape(e,"title","objective","definition");
            var scenarioTitle=Plain(e,"title",8,120);
            var scenarioObjective=Plain(e,"objective",8,500);
            RequireLocale(scope.Locale,scenarioTitle,scenarioObjective);
            var definition=e.GetProperty("definition").GetRawText();
            // The same server decoder and engine used for actual runs reject
            // extra fields, malformed integers, overlaps, unsafe bounds and
            // unsupported executable rules. A synthetic pass probe proves
            // at least one legal completed reception without issuing a run.
            var scenario=PassingReplayVerifier.DecodeDefinition(definition);
            ValidatePlayable(scope,scenario);
            return new(scope,scenarioTitle,scenarioObjective,null,null,definition);
        }
        catch(JsonException){throw Invalid();}
        catch(InvalidOperationException){throw Invalid();}
        catch(KeyNotFoundException){throw Invalid();}
    }

    // Conservative script consistency, not a language classifier or a
    // semantic/age review. Greek prose must predominantly use Greek letters;
    // English prose Latin letters. Common football abbreviations may remain
    // mixed. Every substantive field is checked, not just the overall body.
    private static (int Greek,int Latin,int Other) LetterScripts(string value)
    {
        int greek=0,latin=0,other=0;
        foreach(var c in value.Normalize(NormalizationForm.FormC))
        {
            if(!char.IsLetter(c))continue;
            if(c is >= '\u0370' and <= '\u03ff' or >= '\u1f00' and <= '\u1fff')greek++;
            else if(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or
                >= '\u00c0' and <= '\u024f' or >= '\u1e00' and <= '\u1eff')latin++;
            else other++;
        }
        return(greek,latin,other);
    }

    private static bool ScriptConsistent(string locale,string value,bool shortChoice)
    {
        var (greek,latin,other)=LetterScripts(value);
        var total=greek+latin+other;
        // Pure numbers and common short football notations such as 2v1
        // remain valid answer choices, not prose fields.
        if(shortChoice&&total<3&&other==0)return true;
        var expected=locale=="el"?greek:latin;
        return total>=3&&expected*100>=total*70;
    }

    private static void RequireLocale(string locale,params string[] values)
    {
        if(values.Any(value=>!ScriptConsistent(locale,value,false)))throw Invalid();
    }

    private static void RequireChoiceLocale(string locale,string value)
    {
        if(!ScriptConsistent(locale,value,true))throw Invalid();
    }

    private static void ValidatePlayable(TrainingDraftScope scope,PassingScenario scenario)
    {
        var carrier=scenario.Actors.Single(a=>a.Id==scenario.InitialCarrier);
        var received=false;
        var blocked=false;
        foreach(var target in scenario.Actors.Where(a=>a.Attacker&&a.Id!=carrier.Id))
        {
            var distance=Math.Max(Math.Abs(target.Start.X-carrier.Start.X),Math.Abs(target.Start.Y-carrier.Start.Y));
            var duration=(distance+scenario.BallSpeed-1)/scenario.BallSpeed;
            var commands=new List<PassingCommand>{new(1,PassingAction.Pass,Target:target.Id)};
            // Replay only prefixes until a pass settles or the tick limit;
            // never submit a result, mint a run, or score a real learner.
            for(var tick=1;tick<=Math.Min(duration,scenario.TickLimit);tick++)
            {
                if(tick>1)commands.Add(new(tick,PassingAction.Wait));
                var replay=PassingEngine.Replay(scenario,commands);
                if(replay.Evidence.Count>0)
                {
                    var pass=replay.Evidence.Single();
                    received|=pass.Outcome==PassingOutcome.Received&&pass.LaneClear;
                    blocked|=!pass.LaneClear;
                    break;
                }
                if(replay.Finished)break;
            }
        }
        if(!received||(scope.Topic=="passing_decisions"&&!blocked))throw Invalid();
    }

    private static void Shape(JsonElement e,params string[] fields)
    {
        if(e.ValueKind!=JsonValueKind.Object)throw Invalid();
        var names=new HashSet<string>(StringComparer.Ordinal);
        foreach(var property in e.EnumerateObject())
            if(!fields.Contains(property.Name,StringComparer.Ordinal)||!names.Add(property.Name))throw Invalid();
        if(names.Count!=fields.Length)throw Invalid();
    }

    private static string Plain(JsonElement e,string key,int min,int max,bool multiline=false) =>
        PlainValue(e.GetProperty(key),min,max,multiline);

    private static string PlainValue(JsonElement e,int min,int max,bool multiline)
    {
        if(e.ValueKind!=JsonValueKind.String)throw Invalid();
        var value=e.GetString()!;
        if(value.Length<min||value.Length>max||value!=value.Trim()||
            value.Contains('<')||value.Contains('>')||value.Contains("://",StringComparison.Ordinal)||
            value.Any(c=>char.IsControl(c)&&!(multiline&&c=='\n')))throw Invalid();
        return value;
    }

    private static ArgumentException Invalid()=>new("Invalid training content coverage or draft proposal.");
}
