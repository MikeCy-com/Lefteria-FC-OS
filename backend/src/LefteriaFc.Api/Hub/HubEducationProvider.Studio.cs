using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.MobileAuth;

namespace LefteriaFc.Api.Hub;

public sealed record StudioBrief(string Position,int Size,int Unit,string Topic,string Language,int AgeMin,int AgeMax,int Variant)
{
    public bool Valid() => PlayerXStudio.Role(Position) && PlayerXStudio.Format(Size) &&
        PlayerXStudio.Topic(Topic) && Language is "el" or "en" && AgeMin>=6 && AgeMax>=AgeMin && AgeMax<=18 &&
        Unit is >=1 and <=520 && Variant is >=0 and <52;
}

public sealed partial class HubEducationProvider
{
    private sealed record StudioSuggestion(string Title,string Objective,string Lesson,StudioQuestion[] Questions,
        string Shape,string Lane,string Possession);

    private const string StudioSchema="""
        {"type":"object","additionalProperties":false,
          "properties":{
            "title":{"type":"string"},"objective":{"type":"string"},"lesson":{"type":"string"},
            "shape":{"type":"string","enum":["press","build","counter"]},
            "lane":{"type":"string","enum":["left","centre","right"]},
            "possession":{"type":"string","enum":["learner","keeper","teammate","opponent"]},
            "questions":{"type":"array","items":{"type":"object","additionalProperties":false,
              "properties":{"prompt":{"type":"string"},"choices":{"type":"array","items":{"type":"string"}},
                "correct_index":{"type":"integer"},"explanation":{"type":"string"}},
              "required":["prompt","choices","correct_index","explanation"]}}
          },"required":["title","objective","lesson","shape","lane","possession","questions"]}
        """;

    public async Task<(StudioMaterial? Material,string? Error)> GenerateStudioAsync(StudioBrief brief,CancellationToken ct)
    {
        if(!settings.StudioEnabled || !brief.Valid()) return (null,"invalid_output");
        // The entire prompt consists of checked taxonomy and numeric ranges. No school, roster,
        // personal details, previous lesson, user prompt or authentication metadata is sent.
        string[] emphasis=["scanning before receiving","a narrowing passing lane","protecting space",
            "quick support after a turnover","width and depth","a change of tempo","cover for a teammate","first touch"];
        var task=$"Teach {brief.Topic} to a {brief.Position} in {brief.Size}v{brief.Size}. "+
            $"Curriculum unit {brief.Unit}, variation {brief.Variant+1}. Focus on {emphasis[brief.Variant%emphasis.Length]}. "+
            $"Ages {brief.AgeMin} to {brief.AgeMax}. Write in {(brief.Language=="el"?"modern Greek":"English")}. "+
            "Choose a starting shape (press, build or counter), lane and team member with possession that match the lesson. "+
            "The player attacks right. Do not prescribe shirt numbers or a match result. "+
            "Title 5–96 characters, one specific playable objective 5–240 characters, a practical single paragraph lesson "+
            "200–1000 characters with a reflection question. Exactly three distinct questions, each 10–240 characters, "+
            "four different short choices each, zero-based correct_index and a brief explanation. Plain text, no markup or links.";
        var request=new {
            model=settings.Model,store=false,max_output_tokens=2400,tools=Array.Empty<object>(),tool_choice="none",
            instructions="Prepare an original private youth football draft. Supportive, age appropriate, inclusive and safe. "+
                "No personal or identifying details, contact information, medical advice, rankings, real players, fake quotes or endorsements.",
            input=task,text=new {format=new {type="json_schema",name="playerx_weekly_v1",strict=true,
                schema=JsonSerializer.Deserialize<JsonElement>(StudioSchema)}}
        };
        try
        {
            var (raw,error)=await PostJsonAsync(ResponsesUri,request,ct);
            if(error!=null || raw==null)return (null,error??"invalid_output");
            using var doc=JsonDocument.Parse(raw);
            if(doc.RootElement.GetProperty("status").GetString()!="completed")return (null,"provider_rejected");
            var parts=doc.RootElement.GetProperty("output").EnumerateArray()
                .Where(e=>e.GetProperty("type").GetString()=="message")
                .SelectMany(e=>e.GetProperty("content").EnumerateArray()).ToArray();
            if(parts.Length!=1 || parts[0].GetProperty("type").GetString()!="output_text")return (null,"invalid_output");
            var text=parts[0].GetProperty("text").GetString();
            if(string.IsNullOrWhiteSpace(text))return (null,"invalid_output");
            var proposed=JsonSerializer.Deserialize<StudioSuggestion>(text,StudioGeneration.Json);
            if(proposed is not {Shape:"press" or "build" or "counter",Lane:"left" or "centre" or "right",
                Possession:"learner" or "keeper" or "teammate" or "opponent",Questions.Length:3}) return (null,"invalid_output");
            var material=Arrange(brief,proposed);
            if(!PlayerXStudio.Valid(brief.Position,material))return (null,"invalid_output");
            var strings=proposed.Questions.SelectMany(q=>q.Choices.Append(q.Prompt).Append(q.Explanation))
                .Prepend(proposed.Lesson).Prepend(proposed.Objective).Prepend(proposed.Title);
            var plain=string.Join("\n",strings);
            if(plain.Contains('@') || plain.Contains("://") || plain.Contains("www.",StringComparison.OrdinalIgnoreCase))
                return (null,"invalid_output");
            var (check,reason)=await PostJsonAsync(ModerationsUri,new{model="omni-moderation-latest",input=plain},ct);
            if(check==null || reason!=null)return (null,reason??"provider_unavailable");
            using var verdict=JsonDocument.Parse(check);
            var results=verdict.RootElement.GetProperty("results");
            if(results.GetArrayLength()!=1 || results[0].GetProperty("flagged").ValueKind!=JsonValueKind.False)
                return (null,"moderation_blocked");
            return (material,null);
        }
        catch(Exception ex) when(ex is JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException)
        {return (null,"invalid_output");}
    }

    // Constrain the model to tactical decisions. Build a full legal roster and coordinates locally.
    private static StudioMaterial Arrange(StudioBrief b,StudioSuggestion s)
    {
        var (_,_,backs,mids)=PlayerXStudio.Pitch(b.Size);
        int n=b.Size, lane=s.Lane=="left"?-6:s.Lane=="right"?6:0;
        int attackers=n-1-backs-mids;
        bool right=lane>0 || lane==0 && b.Variant%2==1;
        int controlled=b.Position switch {"goalkeeper"=>0,"defender"=>1+(backs-1)/2,"fullback"=>right?backs:1,
            "midfielder"=>backs+1+mids/2,"winger"=>right?n-1:backs+mids+1,_=>backs+mids+1+attackers/2};
        int owner=s.Possession switch {"learner"=>controlled,"keeper"=>0,"opponent"=>2*n-1,_=>controlled==1?backs+1:1};
        var points=new List<StudioPoint>();
        for(int side=0;side<=1;side++)
        {
            points.Add(new(side==0?4:96,50));
            // The defending block, space between lines and support distances change with the phase.
            int[] columns=(s.Shape,side) switch {
                ("press",0)=>[34,58,77], ("press",1)=>[86,64,43],
                ("counter",0)=>[18,38,61], ("counter",1)=>[71,48,25],
                (_,0)=>[22,45,69], _=>[82,57,33]
            };
            int row=0;
            foreach(int count in new[]{backs,mids,n-1-backs-mids})
            {
                for(int j=0;j<count;j++)
                {
                    int y=100*(j+1)/(count+1)+lane+(b.Variant+3*row+side)%7-3;
                    if(points.Count==controlled && b.Position is "winger" or "fullback")
                        y=right ? 86-b.Variant%5 : 14+b.Variant%5;
                    if(points.Count==controlled && b.Position=="striker" && count==2)
                        y=54+lane+b.Variant%5;
                    points.Add(new(columns[row],y));
                }
                row++;
            }
        }
        return new(s.Title,s.Objective,n,controlled,owner,points.ToArray(),
            new(b.Unit,b.Topic,b.AgeMin,b.AgeMax,s.Lesson,s.Questions));
    }
}

