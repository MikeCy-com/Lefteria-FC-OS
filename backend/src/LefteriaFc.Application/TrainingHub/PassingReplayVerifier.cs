using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LefteriaFc.Domain.TrainingHub;

namespace LefteriaFc.Application.TrainingHub;

// All authority fields originate from the trusted game-run lookup, never
// from the player's request body. This service is not an HTTP endpoint.
public sealed record PassingRunAuthority(Guid RunId,Guid ScenarioVersionId,string ScenarioFingerprint,
    string DefinitionJson,DateTimeOffset IssuedAt,DateTimeOffset ExpiresAt);
public sealed record VerifiedPassingReplay(Guid RunId,Guid ScenarioVersionId,string ScenarioFingerprint,
    string CommandDigest,int RuleVersion,int Ticks,int Opportunities,int Received,int Intercepted,
    int DecisionPoints,int ExecutionPoints,PassingReplay Replay);

public static class PassingReplayVerifier
{
    public const int MaxCommandBytes=100000;
    public const int MaxDefinitionBytes=8192;

    public static VerifiedPassingReplay Verify(PassingRunAuthority authority,string commandJson,DateTimeOffset serverNow)
    {
        ArgumentNullException.ThrowIfNull(authority);
        if(authority.RunId==Guid.Empty||authority.ScenarioVersionId==Guid.Empty||
          !IsFingerprint(authority.ScenarioFingerprint)||authority.ExpiresAt<=authority.IssuedAt||
          authority.ExpiresAt-authority.IssuedAt>TimeSpan.FromMinutes(15)||
          serverNow<authority.IssuedAt||serverNow>=authority.ExpiresAt)throw Invalid();
        var scenario=DecodeDefinition(authority.DefinitionJson);
        var commands=DecodeCommands(commandJson);
        if(commands.Length>scenario.TickLimit||serverNow-authority.IssuedAt<TimeSpan.FromMilliseconds(commands.Length*100))
            throw Invalid();
        var replay=PassingEngine.Replay(scenario,commands);
        // No arbitrary early finish or partial opportunity may become a
        // completed run. The deterministic engine determines termination.
        if(!replay.Finished||replay.Frames.Count!=commands.Length+1)throw Invalid();
        return new(authority.RunId,authority.ScenarioVersionId,authority.ScenarioFingerprint,
            Digest(authority,scenario.RuleVersion,commands),scenario.RuleVersion,commands.Length,
            replay.Evidence.Count,replay.Evidence.Count(e=>e.Outcome==PassingOutcome.Received),
            replay.Evidence.Count(e=>e.Outcome==PassingOutcome.Intercepted),
            replay.Evidence.Sum(e=>e.DecisionPoints),replay.Evidence.Sum(e=>e.ExecutionPoints),replay);
    }

    // Public to the future trusted authoring adapter for shared validation.
    // The engine additionally enforces geometry, roles and actor separation.
    public static PassingScenario DecodeDefinition(string json)
    {
        using var doc=Parse(json,MaxDefinitionBytes);
        var e=doc.RootElement;
        RequireShape(e,"rule_version","width","height","tick_limit","move_speed","pressure_speed",
            "ball_speed","contact_radius","initial_carrier","actors");
        var list=e.GetProperty("actors");
        if(list.ValueKind!=JsonValueKind.Array||list.GetArrayLength() is <4 or >8)throw Invalid();
        var actors=new List<PitchActor>();
        foreach(var a in list.EnumerateArray())
        {
            RequireShape(a,"id","attacker","start");
            var attacker=a.GetProperty("attacker");
            if(attacker.ValueKind is not (JsonValueKind.True or JsonValueKind.False))throw Invalid();
            var point=a.GetProperty("start");
            RequireShape(point,"x","y");
            actors.Add(new(Int(a,"id",1,100),attacker.GetBoolean(),
                new(Int(point,"x",0,6000),Int(point,"y",0,4000))));
        }
        var scenario=new PassingScenario(Int(e,"rule_version",1,1),Int(e,"width",1200,6000),
            Int(e,"height",800,4000),Int(e,"tick_limit",10,PassingEngine.MaxTicks),
            Int(e,"move_speed",20,100),Int(e,"pressure_speed",10,80),Int(e,"ball_speed",150,500),
            Int(e,"contact_radius",30,100),Int(e,"initial_carrier",1,100),actors.AsReadOnly());
        // Zero-tick replay validates the definition without inventing play.
        PassingEngine.Replay(scenario,Array.Empty<PassingCommand>());
        return scenario;
    }

    private static PassingCommand[] DecodeCommands(string json)
    {
        using var doc=Parse(json,MaxCommandBytes);
        var e=doc.RootElement;
        if(e.ValueKind!=JsonValueKind.Array||e.GetArrayLength() is <1 or >PassingEngine.MaxTicks)throw Invalid();
        var commands=new PassingCommand[e.GetArrayLength()];
        var index=0;
        foreach(var item in e.EnumerateArray())
        {
            RequireShape(item,"tick","action","x","y","target");
            var action=item.GetProperty("action");
            if(action.ValueKind!=JsonValueKind.String)throw Invalid();
            var kind=action.GetString() switch
            {
                "wait"=>PassingAction.Wait,"move"=>PassingAction.Move,"pass"=>PassingAction.Pass,
                _=>throw Invalid()
            };
            var tick=Int(item,"tick",1,PassingEngine.MaxTicks);
            if(tick!=index+1)throw Invalid();
            commands[index++]=new(tick,kind,Int(item,"x",-1,1),Int(item,"y",-1,1),Int(item,"target",0,100));
        }
        return commands;
    }

    private static JsonDocument Parse(string json,int maximum)
    {
        if(string.IsNullOrEmpty(json)||json.Length>maximum||Encoding.UTF8.GetByteCount(json)>maximum)throw Invalid();
        try{return JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=8});}
        catch(JsonException){throw Invalid();}
    }

    private static void RequireShape(JsonElement e,params string[] fields)
    {
        if(e.ValueKind!=JsonValueKind.Object)throw Invalid();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var p in e.EnumerateObject())
            if(!fields.Contains(p.Name,StringComparer.Ordinal)||!seen.Add(p.Name))throw Invalid();
        if(seen.Count!=fields.Length)throw Invalid();
    }

    private static int Int(JsonElement e,string field,int min,int max)
    {
        var value=e.GetProperty(field);
        if(value.ValueKind!=JsonValueKind.Number||!value.TryGetInt32(out var n)||n<min||n>max)throw Invalid();
        // Keep the accepted integer syntax aligned with the SQL definition
        // validator and avoid alternate exponent/decimal encodings.
        var raw=value.GetRawText();
        if(raw.Length==0||raw=="-0"||raw.Skip(raw[0]=='-'?1:0).Any(c=>c<'0'||c>'9'))throw Invalid();
        return n;
    }

    private static bool IsFingerprint(string? s)=>s is {Length:64}&&
        s.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string Digest(PassingRunAuthority authority,int rule,IReadOnlyList<PassingCommand> commands)
    {
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))
        {
            writer.WriteStartArray();
            writer.WriteStringValue("lefteria-passing-replay-v1");
            writer.WriteStringValue(authority.RunId);
            writer.WriteStringValue(authority.ScenarioVersionId);
            writer.WriteStringValue(authority.ScenarioFingerprint);
            writer.WriteNumberValue(rule);
            writer.WriteStartArray();
            foreach(var c in commands)
            {
                writer.WriteStartArray();
                writer.WriteNumberValue(c.Tick);writer.WriteNumberValue((int)c.Action);
                writer.WriteNumberValue(c.X);writer.WriteNumberValue(c.Y);writer.WriteNumberValue(c.Target);
                writer.WriteEndArray();
            }
            writer.WriteEndArray();writer.WriteEndArray();writer.Flush();
        }
        return Convert.ToHexStringLower(SHA256.HashData(stream.ToArray()));
    }

    private static ArgumentException Invalid()=>new("Invalid or incomplete Football IQ replay.");
}
