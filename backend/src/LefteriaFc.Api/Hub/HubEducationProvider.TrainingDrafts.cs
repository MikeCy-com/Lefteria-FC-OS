using System.Text.Json;
using LefteriaFc.Application.TrainingHub;

namespace LefteriaFc.Api.Hub;

public sealed record TrainingProposalResult(TrainingDraftScope Scope,TrainingContentProposal? Proposal,string Status);

// Extension of the existing private education provider, not a second API
// client, scheduler, curriculum or game. No live caller or persistence
// authority is added in this preparatory slice.
public sealed partial class HubEducationProvider
{
    private const string SchoolProposalSchema="""
        {"type":"object","additionalProperties":false,
          "properties":{
            "title":{"type":"string"},
            "objective":{"type":"string"},
            "body":{"type":"string"},
            "question":{"type":"object","additionalProperties":false,
              "properties":{"prompt":{"type":"string"},"choices":{"type":"array","items":{"type":"string"}},
                "correct_index":{"type":"integer"},"explanation":{"type":"string"}},
              "required":["prompt","choices","correct_index","explanation"]}
          },"required":["title","objective","body","question"]}
        """;
    private const string PassingProposalSchema="""
        {"type":"object","additionalProperties":false,
          "properties":{
            "title":{"type":"string"},"objective":{"type":"string"},
            "definition":{"type":"object","additionalProperties":false,
              "properties":{
                "rule_version":{"type":"integer"},"width":{"type":"integer"},"height":{"type":"integer"},
                "tick_limit":{"type":"integer"},"move_speed":{"type":"integer"},"pressure_speed":{"type":"integer"},
                "ball_speed":{"type":"integer"},"contact_radius":{"type":"integer"},"initial_carrier":{"type":"integer"},
                "actors":{"type":"array","items":{"type":"object","additionalProperties":false,
                  "properties":{"id":{"type":"integer"},"attacker":{"type":"boolean"},
                    "start":{"type":"object","additionalProperties":false,
                      "properties":{"x":{"type":"integer"},"y":{"type":"integer"}},"required":["x","y"]}},
                  "required":["id","attacker","start"]}}
              },"required":["rule_version","width","height","tick_limit","move_speed","pressure_speed","ball_speed",
                "contact_radius","initial_carrier","actors"]}
          },"required":["title","objective","definition"]}
        """;

    /// <summary>
    /// Trusted callers only: consume an explicitly projected, non-personal
    /// inventory, choose at most one missing scope per domain, and return
    /// unapproved proposals. Do not expose this to HTTP or learner code.
    /// The future scheduler must supply a durable lease/quota/idempotency
    /// boundary; invocation by itself is not a daily quota or release grant.
    /// </summary>
    public async Task<IReadOnlyList<TrainingProposalResult>> GenerateMissingTrainingDraftsAsync(
        IReadOnlyList<TrainingDraftCoverage> coverage,CancellationToken token)
    {
        if(!settings.TrainingDraftGenerationEnabled)return Array.Empty<TrainingProposalResult>();
        var plan=TrainingDraftInspection.Plan(coverage);
        var results=new List<TrainingProposalResult>(plan.Count);
        foreach(var scope in plan)
        {
            token.ThrowIfCancellationRequested();
            results.Add(await GenerateTrainingProposalAsync(scope,token));
        }
        return results.AsReadOnly();
    }

    private static string TrainingProposalPrompt(TrainingDraftScope scope)
    {
        if(!TrainingDraftInspection.ValidScope(scope))throw new ArgumentException("Invalid training draft scope.");
        var language=scope.Locale=="el"?"Modern Greek":"English";
        var general=$"Create an original unapproved football education proposal. Domain: {scope.Domain}. "+
            $"Age band: {scope.AgeBand}. Position: {scope.Position}. Topic: {scope.Topic}. Language: {language}. "+
            "Write every prose field and answer choice in the requested language; standard short football notation is allowed. "+
            "Only use these generic curriculum parameters. No real people, personal data, observed learner scores, "+
            "club endorsement, diagnoses, medical or nutrition prescriptions, unsafe instructions, external links "+
            "or invented citations. Do not assert approval, readiness, or completion. ";
        return scope.Domain=="school"
            ?general+"Write one conceptual online lesson, not a physical drill or Academy coaching methodology. "+
                "Explain what, how, when and why with a hypothetical football situation. The learner needs no "+
                "equipment, physical activity, private information or video. Include a plain title (8–120 characters), "+
                "objective (8–500), body (80–6000), and one private draft comprehension question with exactly "+
                "four distinct plausible choices, zero-based correct_index and a reasoned explanation. "+
                "Keep any law-related content conditional on the applicable competition rules. "+
                "The proposed question is an editorial candidate, not an approved weekly examination."
            :general+"Use only the existing deterministic passing engine rule version 1. "+
                "Output a plain title (8–120 characters), objective (8–500) and definition. "+
                "Geometry is integer centimetres: width 1200–6000, height 800–4000; tick_limit 10–1200 "+
                "(100 ms ticks), move_speed 20–100, pressure_speed 10–80, ball_speed 150–500, "+
                "contact_radius 30–100; actor IDs 1–100, unique. Exactly 4–8 actors with at least three "+
                "attackers and one defender; initial_carrier is an attacker ID. Keep all starts inside "+
                "the contact-radius boundaries, with at least two contact radii between any pair. "+
                "Attacking direction is increasing x. The initial ball carrier must have a clear pass "+
                "that can be received within the tick limit despite deterministic nearest-defender pressure. "+
                (scope.Topic=="passing_decisions"?"Also provide a contrasting initially blocked passing lane. ":"")+
                "Do not add shooting, tackling, scoring, scripts, AI policies, assets, commands, "+
                "review fields or new gameplay rules. This is a draft scenario for coaching and technical review.";
    }

    private async Task<TrainingProposalResult> GenerateTrainingProposalAsync(
        TrainingDraftScope scope,CancellationToken token)
    {
        using var schema=JsonDocument.Parse(scope.Domain=="school"?SchoolProposalSchema:PassingProposalSchema);
        var request=new
        {
            model=settings.Model,store=false,max_output_tokens=2200,
            tools=Array.Empty<object>(),tool_choice="none",
            instructions="Return exactly one private editorial draft using the requested JSON schema. "+
                "Never claim review, publish content, or interpret learner performance.",
            input=TrainingProposalPrompt(scope),
            text=new {format=new {type="json_schema",name="training_content_draft",strict=true,schema=schema.RootElement}}
        };
        var (raw,reason)=await PostJsonAsync(ResponsesUri,request,token);
        if(reason is not null)return new(scope,null,reason);
        if(raw is null)return new(scope,null,"invalid_output");
        TrainingContentProposal proposal;
        try
        {
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=20});
            var e=doc.RootElement;
            if(e.GetProperty("status").GetString()!="completed")return new(scope,null,"provider_rejected");
            var messages=e.GetProperty("output");
            if(messages.ValueKind!=JsonValueKind.Array)return new(scope,null,"invalid_output");
            var outputs=new List<string>();
            foreach(var message in messages.EnumerateArray())
            {
                if(!message.TryGetProperty("type",out var mt)||mt.GetString()!="message")continue;
                if(!message.TryGetProperty("content",out var parts)||parts.ValueKind!=JsonValueKind.Array)
                    return new(scope,null,"invalid_output");
                foreach(var part in parts.EnumerateArray())
                {
                    if(!part.TryGetProperty("type",out var pt))return new(scope,null,"invalid_output");
                    if(pt.GetString()=="refusal")return new(scope,null,"provider_rejected");
                    if(pt.GetString()!="output_text"||!part.TryGetProperty("text",out var body)||
                        body.ValueKind!=JsonValueKind.String)return new(scope,null,"invalid_output");
                    outputs.Add(body.GetString()!);
                }
            }
            if(outputs.Count!=1)return new(scope,null,"invalid_output");
            proposal=TrainingDraftInspection.Decode(scope,outputs[0]);
        }
        catch(JsonException){return new(scope,null,"invalid_output");}
        catch(InvalidOperationException){return new(scope,null,"invalid_output");}
        catch(KeyNotFoundException){return new(scope,null,"invalid_output");}
        catch(ArgumentException){return new(scope,null,"invalid_output");}

        // All generated prose, including the private proposed quiz, is
        // moderated. No personal data or scoring history was supplied.
        var moderationInput=string.Join("\n",new[]{proposal.Title,proposal.Objective,proposal.LessonBody??"",
            proposal.Question?.Prompt??"",proposal.Question is {} q?string.Join("\n",q.Choices):"",
            proposal.Question?.Explanation??""});
        var (moderation,moderationError)=await PostJsonAsync(ModerationsUri,
            new {model="omni-moderation-latest",input=moderationInput},token);
        if(moderationError is not null)return new(scope,null,moderationError);
        if(moderation is null)return new(scope,null,"provider_unavailable");
        try
        {
            using var doc=JsonDocument.Parse(moderation);
            var results=doc.RootElement.GetProperty("results");
            if(results.ValueKind!=JsonValueKind.Array||results.GetArrayLength()!=1||
                !results[0].TryGetProperty("flagged",out var flagged)||
                flagged.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return new(scope,null,"provider_unavailable");
            if(flagged.GetBoolean())return new(scope,null,"moderation_blocked");
        }
        catch(JsonException){return new(scope,null,"provider_unavailable");}
        catch(InvalidOperationException){return new(scope,null,"provider_unavailable");}
        catch(KeyNotFoundException){return new(scope,null,"provider_unavailable");}
        return new(scope,proposal,"draft");
    }
}
