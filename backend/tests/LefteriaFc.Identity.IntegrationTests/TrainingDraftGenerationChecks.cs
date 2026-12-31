using System.Net;
using System.Text;
using System.Text.Json;
using LefteriaFc.Api.Hub;
using LefteriaFc.Application.TrainingHub;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class TrainingDraftGenerationChecks
{
    private static readonly TrainingDraftScope School=new("school","U8","en","all","passing");
    private static readonly TrainingDraftScope Game=new("simulator","U10","en","all","passing_decisions");
    private const string SchoolJson="""
        {"title":"Reading a passing lane","objective":"Recognize an available teammate before choosing a pass.",
         "body":"A passing lane is the space through which a ball can travel to a teammate. In a hypothetical match, look at the space and the moving opponent before choosing a safe option.",
         "question":{"prompt":"Which route is available?","choices":["Open lane","Closed lane","No ball","Unknown lane"],
         "correct_index":0,"explanation":"An open lane may permit an accurate pass if it remains available."}}
        """;
    private const string GameJson="""
        {"title":"Choose the open passing lane","objective":"Compare a blocked forward pass with an available supporting pass.",
          "definition":{"rule_version":1,"width":2400,"height":1600,"tick_limit":40,"move_speed":50,
            "pressure_speed":10,"ball_speed":400,"contact_radius":40,"initial_carrier":1,
            "actors":[{"id":1,"attacker":true,"start":{"x":300,"y":800}},
              {"id":2,"attacker":true,"start":{"x":1500,"y":800}},
              {"id":3,"attacker":true,"start":{"x":300,"y":1400}},
              {"id":4,"attacker":false,"start":{"x":900,"y":800}}]}}
        """;
    private const string GreekSchoolJson="""
        {"title":"Διαβάζω τη γραμμή πάσας","objective":"Αναγνωρίζω διαθέσιμο συμπαίκτη πριν από την πάσα.",
         "body":"Η γραμμή πάσας είναι ο χώρος από τον κάτοχο προς τον πιθανό παραλήπτη. Σε μια υποθετική φάση, παρατήρησε τον αντίπαλο και τις ανοικτές διαδρομές πριν επιλέξεις.",
         "question":{"prompt":"Ποια διαδρομή είναι διαθέσιμη;","choices":["Ανοικτή γραμμή","Κλειστή γραμμή","Χωρίς μπάλα","Άγνωστη διαδρομή"],
         "correct_index":0,"explanation":"Η ανοικτή γραμμή επιτρέπει ελεγχόμενη πάσα αν παραμένει διαθέσιμη."}}
        """;
    private static readonly string GreekGameJson=GameJson
        .Replace("Choose the open passing lane","Επίλεξε ανοικτή γραμμή πάσας",StringComparison.Ordinal)
        .Replace("Compare a blocked forward pass with an available supporting pass.",
            "Σύγκρινε μια κλειστή προωθημένη πάσα με μια διαθέσιμη πάσα στήριξης.",StringComparison.Ordinal);
    private const string Clean="{\"results\":[{\"flagged\":false}]}";

    public static async Task RunAsync()
    {
        await PlayerXStudioChecks.RunAsync();
        var scopeRows=new TrainingDraftCoverage[]{
            new(School with {AgeBand="U6"},"review_pending"),
            new(School with {AgeBand="U10"},"available"),
            new(School with {AgeBand="U12"},"withdrawn"),
            new(School with {AgeBand="U14"},"unavailable"),
            new(Game with {AgeBand="U8"},"review_pending"),new(Game,"missing"),new(School,"missing"),
            new(Game with {AgeBand="U12"},"missing")
        };
        Require(TrainingDraftInspection.Plan(scopeRows).SequenceEqual([School,Game]),"bounded independent priority");
        Require(TrainingDraftInspection.Plan(scopeRows.Reverse().ToArray()).SequenceEqual([School,Game]),"stable priority");
        Require(TrainingDraftInspection.Plan(scopeRows.Where(r=>r.State!="missing").ToArray()).Count==0,
            "review, withdrawn and unavailable are never gaps");
        Require(TrainingDraftInspection.Plan([]).Count==0,"absence of inventory is not generation authority");
        Reject(()=>TrainingDraftInspection.Plan([new(School,"missing"),new(School,"available")]));
        Reject(()=>TrainingDraftInspection.Plan([new(School with {Topic="private_notes"},"missing")]));
        Reject(()=>TrainingDraftInspection.Plan([new(Game with {Topic="shooting"},"missing")]));
        Reject(()=>TrainingDraftInspection.Plan([new(School,"published_by_model")]));
        Reject(()=>TrainingDraftInspection.Plan(Enumerable.Repeat(new TrainingDraftCoverage(School,"missing"),2049).ToArray()));

        var lesson=TrainingDraftInspection.Decode(School,SchoolJson);
        Require(lesson.Question?.CorrectIndex==0&&lesson.LessonBody is not null&&lesson.PassingDefinition is null&&
            !lesson.DeliveryEnabled&&lesson.ReviewState=="editorial_review_required","private school proposal");
        var game=TrainingDraftInspection.Decode(Game,GameJson);
        Require(game.PassingDefinition is not null&&game.Question is null&&game.LessonBody is null&&
            !game.DeliveryEnabled,"canonical playable game proposal");
        Reject(()=>TrainingDraftInspection.Decode(School,SchoolJson.Replace("\"correct_index\":0","\"correct_index\":4")));
        Reject(()=>TrainingDraftInspection.Decode(School,SchoolJson.Replace("\"correct_index\":0","\"correct_index\":0.0")));
        Reject(()=>TrainingDraftInspection.Decode(School,SchoolJson.Replace("\"Closed lane\"","\"Open lane\"")));
        Reject(()=>TrainingDraftInspection.Decode(School,SchoolJson.Replace("\"title\":","\"approved\":true,\"title\":")));
        Reject(()=>TrainingDraftInspection.Decode(School,SchoolJson.Replace("Reading a passing lane","<script>invalid</script>")));
        Reject(()=>TrainingDraftInspection.Decode(Game,GameJson.Replace("\"rule_version\":1","\"rule_version\":2")));
        Reject(()=>TrainingDraftInspection.Decode(Game,GameJson.Replace("\"x\":900,\"y\":800","\"x\":300,\"y\":800")));
        Reject(()=>TrainingDraftInspection.Decode(Game,GameJson.Replace("\"x\":900,\"y\":800","\"x\":900,\"y\":200")));
        Reject(()=>TrainingDraftInspection.Decode(Game,GameJson.Replace("\"tick_limit\":40","\"tick_limit\":1")));
        Reject(()=>TrainingDraftInspection.Decode(Game,GameJson.Replace("\"definition\":{","\"definition\":{\"script\":\"run\",")));
        Reject(()=>TrainingDraftInspection.Decode(School,new string('x',TrainingDraftInspection.MaxCandidateBytes+1)));
        var greekSchool=School with {Locale="el"};
        var greekGame=Game with {Locale="el"};
        Require(TrainingDraftInspection.Decode(greekSchool,GreekSchoolJson).Question is not null,
            "Greek conceptual draft accepted");
        Require(TrainingDraftInspection.Decode(greekGame,GreekGameJson).PassingDefinition is not null,
            "Greek simulator draft accepted");
        Reject(()=>TrainingDraftInspection.Decode(greekSchool,SchoolJson));
        Reject(()=>TrainingDraftInspection.Decode(School,GreekSchoolJson));
        Reject(()=>TrainingDraftInspection.Decode(greekGame,GameJson));
        Reject(()=>TrainingDraftInspection.Decode(Game,GreekGameJson));
        Reject(()=>TrainingDraftInspection.Decode(greekSchool,GreekSchoolJson.Replace(
            "Ποια διαδρομή είναι διαθέσιμη;","Which route is available?",StringComparison.Ordinal)));
        Reject(()=>TrainingDraftInspection.Decode(greekSchool,GreekSchoolJson.Replace(
            "Κλειστή γραμμή","Closed lane",StringComparison.Ordinal)));
        Require(TrainingDraftInspection.Decode(greekSchool,GreekSchoolJson.Replace(
            "Ανοικτή γραμμή","2v1",StringComparison.Ordinal)).Question is not null,
            "short numerical football notation allowed");


        using(var disabledHandler=new FakeProvider())
        using(var client=new HttpClient(disabledHandler))
        {
            var provider=new HubEducationProvider(client,Settings(false,true));
            var proposals=await provider.GenerateMissingTrainingDraftsAsync(scopeRows,CancellationToken.None);
            Require(proposals.Count==0&&disabledHandler.Requests.Count==0,"disabled base worker is no-call");
        }
        using(var disabledHandler=new FakeProvider())
        using(var client=new HttpClient(disabledHandler))
        {
            var provider=new HubEducationProvider(client,Settings(true,false));
            Require((await provider.GenerateMissingTrainingDraftsAsync(scopeRows,CancellationToken.None)).Count==0&&
                disabledHandler.Requests.Count==0,"separate opt-in disabled is no-call");
        }
        using(var handler=new FakeProvider(Response(SchoolJson),Clean,Response(GameJson),Clean))
        using(var client=new HttpClient(handler))
        {
            var provider=new HubEducationProvider(client,Settings(true,true));
            var results=await provider.GenerateMissingTrainingDraftsAsync(scopeRows,CancellationToken.None);
            Require(results.Count==2&&results.All(x=>x.Status=="draft"&&x.Proposal is {DeliveryEnabled:false}),
                "both independent draft results");
            Require(handler.Requests.Select(x=>x.Path).SequenceEqual(
                ["/v1/responses","/v1/moderations","/v1/responses","/v1/moderations"]),"one generation/moderation pair per scope");
            foreach(var req in handler.Requests.Where(x=>x.Path=="/v1/responses"))
            {
                using var doc=JsonDocument.Parse(req.Body);
                var e=doc.RootElement;
                Require(!e.GetProperty("store").GetBoolean()&&e.GetProperty("tools").GetArrayLength()==0&&
                    e.GetProperty("tool_choice").GetString()=="none","provider receives no tools or store grant");
                var prompt=e.GetProperty("input").GetString()!;
                Require(!prompt.Contains("review_pending",StringComparison.Ordinal)&&
                    !prompt.Contains("withdrawn",StringComparison.Ordinal),"inventory states are not sent to model");
                Require(e.GetProperty("text").GetProperty("format").GetProperty("strict").GetBoolean(),"strict schema requested");
            }
            Require(handler.Requests[0].Body.Contains("not a physical drill",StringComparison.Ordinal),
                "School prompt preserves independent conceptual education");
            Require(handler.Requests[1].Body.Contains("Which route is available?",StringComparison.Ordinal),
                "private proposed question moderated");
        }
        using(var handler=new FakeProvider(Response(GreekSchoolJson),Clean,Response(GreekGameJson),Clean))
        using(var client=new HttpClient(handler))
        {
            var results=await new HubEducationProvider(client,Settings(true,true))
                .GenerateMissingTrainingDraftsAsync([new(greekSchool,"missing"),new(greekGame,"missing")],CancellationToken.None);
            Require(results.Count==2&&results.All(x=>x.Status=="draft"&&x.Scope.Locale=="el"),
                "Greek provider proposals preserve requested scope");
        }
        using(var handler=new FakeProvider(Response(SchoolJson)))
        using(var client=new HttpClient(handler))
        {
            var result=(await new HubEducationProvider(client,Settings(true,true))
                .GenerateMissingTrainingDraftsAsync([new(greekSchool,"missing")],CancellationToken.None)).Single();
            Require(result.Status=="invalid_output"&&result.Proposal is null&&handler.Requests.Count==1,
                "wrong-script proposal rejected before moderation");
        }
        using(var handler=new FakeProvider(Response(SchoolJson),"{\"results\":[{\"flagged\":true}]}"))
        using(var client=new HttpClient(handler))
        {
            var result=(await new HubEducationProvider(client,Settings(true,true))
                .GenerateMissingTrainingDraftsAsync([new(School,"missing")],CancellationToken.None)).Single();
            Require(result.Status=="moderation_blocked"&&result.Proposal is null,"flagged proposal discarded");
        }
        using(var handler=new FakeProvider(Response(GameJson.Replace("\"rule_version\":1","\"rule_version\":2"))))
        using(var client=new HttpClient(handler))
        {
            var result=(await new HubEducationProvider(client,Settings(true,true))
                .GenerateMissingTrainingDraftsAsync([new(Game,"missing")],CancellationToken.None)).Single();
            Require(result.Status=="invalid_output"&&result.Proposal is null&&handler.Requests.Count==1,
                "invalid scenario cannot reach moderation or persistence");
        }
        using(var handler=new FakeProvider(Response(SchoolJson),"{\"results\":[]}"))
        using(var client=new HttpClient(handler))
        {
            var result=(await new HubEducationProvider(client,Settings(true,true))
                .GenerateMissingTrainingDraftsAsync([new(School,"missing")],CancellationToken.None)).Single();
            Require(result.Status=="provider_unavailable"&&result.Proposal is null,"missing moderation fails closed");
        }
        using(var handler=new FakeProvider("{\"status\":\"completed\",\"output\":[{\"type\":\"message\",\"content\":[{\"type\":\"refusal\"}]}]}"))
        using(var client=new HttpClient(handler))
        {
            var result=(await new HubEducationProvider(client,Settings(true,true))
                .GenerateMissingTrainingDraftsAsync([new(School,"missing")],CancellationToken.None)).Single();
            Require(result.Status=="provider_rejected"&&result.Proposal is null,"provider refusal cannot become a draft");
        }
    }

    private static HubAiEducationSettings Settings(bool enabled,bool drafts)=>new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string,string?>
        {
            ["LEFTERIA_AI_ENABLED"]=enabled?"true":"false",
            ["TrainingHub:DraftGenerationEnabled"]=drafts?"true":"false",
            ["LEFTERIA_AI_API_KEY"]=new string('x',32),
            ["LEFTERIA_AI_MODEL"]="fixture-model",
            ["LEFTERIA_AI_WORKER_CONNECTION"]="fixture_only_no_db_connection"
        }).Build());

    private static string Response(string candidate)=>JsonSerializer.Serialize(new
    {
        status="completed",output=new[]{new{type="message",content=new[]{new{type="output_text",text=candidate}}}}
    });

    private sealed class FakeProvider(params string[] responses):HttpMessageHandler
    {
        private readonly Queue<string> remaining=new(responses);
        public List<(string Path,string Body)> Requests {get;}=[];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Require(request.RequestUri?.Host=="api.openai.com"&&request.Method==HttpMethod.Post,"unexpected fixture request");
            var body=await request.Content!.ReadAsStringAsync(token);
            Requests.Add((request.RequestUri!.AbsolutePath,body));
            Require(remaining.Count>0,"unexpected extra provider call");
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content=new StringContent(remaining.Dequeue(),Encoding.UTF8,"application/json")
            };
        }
    }

    private static void Reject(Action action)
    {
        try{action();}catch(ArgumentException){return;}
        throw new InvalidOperationException("Malformed generation input accepted.");
    }

    private static void Require(bool condition,string message)
    {
        if(!condition)throw new InvalidOperationException(message);
    }
}
