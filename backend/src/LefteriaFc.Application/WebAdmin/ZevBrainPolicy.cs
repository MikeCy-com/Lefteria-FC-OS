using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed record ZevKnowledgeCommand(
    [property:JsonRequired] Guid Id,[property:JsonRequired] long ExpectedRevision,
    [property:JsonRequired] string Scope,[property:JsonRequired] string Kind,
    [property:JsonRequired] string Title,[property:JsonRequired] string Body,
    [property:JsonRequired] string? SourceUrl,[property:JsonRequired] string State,
    [property:JsonRequired] DateOnly? ExpiresOn);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevPlanCommand(
    [property:JsonRequired] Guid RequestId,[property:JsonRequired] string Goal,
    [property:JsonRequired] string Priority,[property:JsonRequired] string Mode);

public sealed record ZevKnowledge(Guid Id,long Revision,string Scope,string Kind,string Title,string Body,
    string? SourceUrl,string State,DateOnly? ExpiresOn,DateTimeOffset CreatedAt,DateTimeOffset UpdatedAt);
public sealed record ZevKnowledgeRef(Guid Id,long Revision,bool Current,string? Title);
public sealed record ZevPlanRecord(Guid Id,string Goal,string Priority,string RequestedMode,string Approach,
    string ModelTier,string ModelState,DateTimeOffset CreatedAt,int PolicyVersion,IReadOnlyList<ZevKnowledgeRef> KnowledgeRefs);
public sealed record ZevPlanIntake(bool Claimed,ZevPlanRecord Plan);
public sealed record ZevBrainSnapshot(int KnowledgeTotal,int PlanTotal,IReadOnlyList<ZevKnowledge> Knowledge,
    IReadOnlyList<ZevPlanRecord> Plans);
public sealed record ZevPlanStep(string Code,string Title,string Detail,string Authority,string? Href);
public sealed record ZevPlanView(ZevPlanRecord Plan,IReadOnlyList<ZevPlanStep> Steps);
public sealed record ZevBrainBoard(bool EconomyAvailable,bool AdvancedAvailable,int KnowledgeTotal,int PlanTotal,
    IReadOnlyList<ZevKnowledge> Knowledge,IReadOnlyList<ZevPlanView> Plans);

/// <summary>Versioned, deterministic catalogue. Models only select a
/// bounded approach. Neither model output nor knowledge can authorize a tool.</summary>
public static class ZevBrainPolicy
{
    public static bool Scope(string? value) => value is "general" or "platform" or "club" or "playerx"
        or "footvers" or "engineering" or "football";

    public static string? GoalScope(string? goal) => goal switch
    {
        "platform_health"=>"platform","club_match" or "club_finance"=>"club",
        "playerx_content"=>"playerx","footvers_review"=>"footvers",
        "engineering_review"=>"engineering","football_research"=>"football",_=>null
    };

    private static bool Priority(string? value)=>value is "fast" or "balanced" or "quality";
    private static bool Mode(string? value)=>value is "local" or "assisted";
    public static bool Approach(string? value)=>value is "focused" or "thorough";
    public static bool Valid(ZevPlanCommand input)=>input.RequestId!=Guid.Empty&&GoalScope(input.Goal)!=null&&
        Priority(input.Priority)&&Mode(input.Mode);

    public static string LocalApproach(string goal,string priority) =>
        priority=="quality" || (priority=="balanced" && GoalScope(goal) is "engineering" or "football")
            ?"thorough":"focused";

    public static string SelectTier(ZevPlanCommand input,bool economy,bool advanced)
    {
        if(!Valid(input)||input.Mode!="assisted"||GoalScope(input.Goal) is "platform" or "club")return "none";
        if(input.Priority=="quality" && GoalScope(input.Goal) is "engineering" or "football" && advanced)return "advanced";
        return economy?"economy":"none";
    }

    private static bool Text(string? text,int max,bool multiline)=>text is { Length:>0 }&&text.Length<=max&&
        text==text.Trim()&&!text.Any(c=>char.IsControl(c)&&(!multiline||c is not ('\n' or '\r' or '\t')));

    private static bool Source(string? url)=>url is null || (url.Length is >=9 and <=500 &&
        url.StartsWith("https://",StringComparison.Ordinal) &&
        !url.Any(c=>char.IsWhiteSpace(c)||char.IsControl(c)||c is '@' or '?' or '#') &&
        Uri.TryCreate(url,UriKind.Absolute,out var uri) && uri.Scheme=="https" &&
        uri.Host.Length>0 && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo));

    private static bool KnowledgeFields(string scope,string kind,string title,string body,string? source,string state,DateOnly? expires)=>
        Scope(scope)&&kind is "note" or "research"&&Text(title,100,false)&&Text(body,1200,true)&&
        Source(source)&&(kind!="research"||source!=null)&&state is "draft" or "reviewed" or "archived"&&
        (expires is null || expires.Value>=new DateOnly(2000,1,1)&&expires.Value<=new DateOnly(2100,12,31));

    public static bool Valid(ZevKnowledgeCommand input)=>input.Id!=Guid.Empty&&input.ExpectedRevision is >=0 and <1000&&
        KnowledgeFields(input.Scope,input.Kind,input.Title,input.Body,input.SourceUrl,input.State,input.ExpiresOn);

    public static bool Valid(ZevKnowledge input)=>input.Id!=Guid.Empty&&input.Revision is >=1 and <=1000&&
        input.UpdatedAt>=input.CreatedAt&&KnowledgeFields(input.Scope,input.Kind,input.Title,input.Body,input.SourceUrl,input.State,input.ExpiresOn);

    public static bool Valid(ZevPlanRecord p)
    {
        if(p.Id==Guid.Empty||GoalScope(p.Goal)==null||!Priority(p.Priority)||!Mode(p.RequestedMode)||
            !Approach(p.Approach)||p.PolicyVersion!=1||p.KnowledgeRefs.Count>3||
            p.KnowledgeRefs.Select(r=>r.Id).Distinct().Count()!=p.KnowledgeRefs.Count||
            p.KnowledgeRefs.Any(r=>r.Id==Guid.Empty||r.Revision is <1 or >1000||
              (r.Current?!Text(r.Title,100,false):r.Title!=null)))return false;
        if(p.ModelState=="local")return p.ModelTier=="none"&&p.Approach==LocalApproach(p.Goal,p.Priority);
        var scope=GoalScope(p.Goal);
        if(p.RequestedMode!="assisted"||scope is "platform" or "club"||
           p.ModelTier is not ("economy" or "advanced")||
           (p.ModelTier=="advanced"&&(p.Priority!="quality"||scope is not ("engineering" or "football"))))
            return false;
        return p.ModelState=="completed" ||
            (p.ModelState is "reserved" or "fallback" && p.Approach==LocalApproach(p.Goal,p.Priority));
    }

    public static bool Valid(ZevBrainSnapshot snapshot)=>
        snapshot.KnowledgeTotal is >=0 and <=500 && snapshot.PlanTotal is >=0 and <=5000 &&
        snapshot.Knowledge.Count==Math.Min(snapshot.KnowledgeTotal,50)&&snapshot.Plans.Count==Math.Min(snapshot.PlanTotal,20)&&
        snapshot.Knowledge.Select(k=>k.Id).Distinct().Count()==snapshot.Knowledge.Count&&
        snapshot.Plans.Select(p=>p.Id).Distinct().Count()==snapshot.Plans.Count&&
        snapshot.Knowledge.All(Valid)&&snapshot.Plans.All(Valid);

    private static ZevPlanStep Step(string code,string title,string detail,string authority,string? href=null)=>
        new(code,title,detail,authority,href);

    public static ZevPlanView View(ZevPlanRecord p)
    {
        if(!Valid(p))throw new ArgumentException("Invalid ZEV plan.");
        var steps=new List<ZevPlanStep>();
        // Fixed catalogue. The optional thorough step never replaces mandatory
        // human review, financial authority or deployment controls.
        if(p.Approach=="thorough")steps.Add(Step("review_context","Έλεγξε πλαίσιο και πηγές",
          "Επιβεβαίωσε διαθέσιμα στοιχεία, εκδόσεις, περιορισμούς και τυχόν παρωχημένες αναφορές γνώσης.","review"));
        switch(p.Goal)
        {
            case "platform_health":
                steps.Add(Step("monitor_schema","Έλεγχος υποδομής","Άνοιξε τον μόνιμο έλεγχο schema των τριών projects.","operator","/admin/zev#zev-monitor-title"));
                steps.Add(Step("monitor_results","Αξιολόγηση αποτελεσμάτων","Ξεχώρισε παρατήρηση schema από πραγματική διαθεσιμότητα.","review"));
                break;
            case "club_match":
                steps.Add(Step("match_schedule","Έλεγξε ημερολόγιο","Επιβεβαίωσε τμήμα, αντίπαλο, γήπεδο, ώρα και συγκρούσεις.","operator","/admin/schedule"));
                steps.Add(Step("match_review","Δημιούργησε και επιβεβαίωσε αγώνα","Χρησιμοποίησε την υπάρχουσα ροή αγώνα. Οι ειδοποιήσεις υπακούουν στην πολιτική του συλλόγου.","operator","/admin/zev#zev-conversation"));
                break;
            case "club_finance":
                steps.Add(Step("finance_read","Έλεγξε τις πραγματικές χρεώσεις","Επίλεξε μήνα και τμήμα από την οικονομική διαχείριση.","operator","/admin/finance?organization_id=lefteria_fc_academy#academy-fees"));
                steps.Add(Step("finance_verify","Επαλήθευσε την αναφορά","Συμφωνία οφειλών και πληρωμών, χωρίς μεταβολή χρεώσεων ή έκθεση προσωπικών δεδομένων.","review"));
                break;
            case "playerx_content":
                steps.Add(Step("playerx_draft","Προσχέδιο εκπαιδευτικής ενότητας","Επίλεξε ηλικία, θέση, θέμα και εκπαιδευτικό στόχο στους υπάρχοντες βοηθούς.","operator","/admin/playerx?organization_id=lefteria_fc_academy"));
                steps.Add(Step("playerx_approve","Εκπαιδευτικός έλεγχος","Επαλήθευσε ακρίβεια, ηλικιακή καταλληλότητα, πηγές και σενάριο πριν από δημοσίευση.","review"));
                break;
            case "footvers_review":
                steps.Add(Step("footvers_report","Εκκρεμότητες FootVers","Έλεγξε αναφορές και κανόνες με τα υπάρχοντα δικαιώματα.","operator","/footvers-admin?section=reports"));
                steps.Add(Step("footvers_approve","Ελεγχόμενη απόφαση","Επανέλεγξε πολιτική ασφαλείας και αρμοδιότητα πριν από αλλαγές σε λογαριασμούς.","review"));
                break;
            case "engineering_review":
                steps.Add(Step("engineering_inspect","Επιθεώρηση repository","Παρατήρηση του main commit, των παλαιότερων ανοικτών PRs και των checks του ακριβούς head, μέσω του προαιρετικού read-only GitHub adapter.","operator","/admin/zev#zev-engineering-title"));
                steps.Add(Step("engineering_test","Απομονωμένη αλλαγή και tests","Πρόταση αλλαγής σε branch, χωρίς μυστικά ή πρόσβαση παραγωγής.","planned"));
                steps.Add(Step("engineering_release","Ανεξάρτητος έλεγχος και CI","Εγκεκριμένο PR και πολιτική release πριν από merge ή deployment.","review"));
                break;
            case "football_research":
                steps.Add(Step("research_sources","Συγκέντρωσε τεκμηριωμένες πηγές","Έρευνα αξιόπιστων πηγών και ημερομηνιών. Η αυτόνομη αναζήτηση δεν είναι ενεργή.","planned"));
                steps.Add(Step("research_memory","Καταχώρισε γνώση","Πρόσθεσε περίληψη και δημόσια πηγή στη βιβλιοθήκη του ZEV.","operator","/admin/zev#zev-brain-title"));
                steps.Add(Step("research_review","Επαλήθευσε πριν από χρήση","Ανθρώπινος έλεγχος των πληροφοριών πριν χρησιμοποιηθούν σε μάθημα.","review"));
                break;
        }
        return new(p,steps);
    }
}
