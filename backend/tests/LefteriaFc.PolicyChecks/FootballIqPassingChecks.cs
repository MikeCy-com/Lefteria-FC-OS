using System.Text.Json;
using LefteriaFc.Domain.TrainingHub;

namespace LefteriaFc.PolicyChecks;

internal static class FootballIqPassingChecks
{
    public static void Run()
    {
        var scenario=new PassingScenario(1,2400,1600,40,50,10,400,40,1,
            [new(1,true,new(300,800)),new(2,true,new(1500,800)),new(3,true,new(300,1400)),
             new(4,false,new(900,800))]);
        var safe=new PassingCommand[]{new(1,PassingAction.Pass,Target:3),new(2,PassingAction.Wait)};
        var replay=PassingEngine.Replay(scenario,safe);
        Require(replay.Frames.Count==3&&replay.Frames[1].Carrier is null&&replay.Frames[1].Ball==new PitchPoint(300,1100),
            "ball must travel before reception");
        Require(replay.Frames[2].Carrier==3&&replay.Frames[2].Ball==new PitchPoint(300,1400),"support pass reception");
        var e=replay.Evidence.Single();
        Require(e.Outcome==PassingOutcome.Received&&e.DecisionPoints==1&&e.ExecutionPoints==2&&e.LaneClear,
            "a supporting pass is a valid alternative");
        Require(JsonSerializer.Serialize(replay)==JsonSerializer.Serialize(PassingEngine.Replay(scenario,safe)),
            "identical integer replay");
        var blocked=PassingEngine.Replay(scenario,[new(1,PassingAction.Pass,Target:2),new(2,PassingAction.Wait)]);
        Require(blocked.Finished&&blocked.Frames[^1].Carrier==4&&blocked.Evidence.Single().Outcome==PassingOutcome.Intercepted,
            "defender intercepts swept pass");
        Require(blocked.Evidence[0].DecisionPoints==0&&blocked.Evidence[0].OtherClearTargets.SequenceEqual([3])&&
            blocked.Evidence[0].FeedbackCode=="try_clear_passing_lane","specific clear alternative evidence");
        var open=scenario with {Actors=[new(1,true,new(300,800)),new(2,true,new(1500,800)),
            new(3,true,new(300,1400)),new(4,false,new(900,200))]};
        var forward=PassingEngine.Replay(open,[new(1,PassingAction.Pass,Target:2),new(2,PassingAction.Wait),new(3,PassingAction.Wait)]);
        Require(forward.Evidence.Single().DecisionPoints==2&&forward.Frames[^1].Carrier==2,"clear forward pass");
        var move=PassingEngine.Replay(scenario,[new(1,PassingAction.Move,X:1)]);
        Require(move.Frames[^1].Ball==new PitchPoint(350,800)&&move.Frames[^1].Actors.Single(a=>a.Id==4).Position.X==890,
            "actual player movement and deterministic defender pressure");
        var touching=scenario with {Actors=[new(1,true,new(300,800)),new(2,true,new(380,800)),
            new(3,true,new(300,1400)),new(4,false,new(900,800))]};
        Require(PassingEngine.Replay(touching,[new(1,PassingAction.Move,X:-1)]).Frames[^1].Ball==new PitchPoint(250,800),
            "minimum-separation teammates can move directly apart");
        Require(PassingEngine.Replay(touching,[new(1,PassingAction.Move,Y:1)]).Frames[^1].Ball==new PitchPoint(300,850),
            "minimum-separation teammates can slide away along a tangent");
        Require(PassingEngine.Replay(touching,[new(1,PassingAction.Move,X:1)]).Frames[^1].Ball==new PitchPoint(300,800),
            "moving into another player is still blocked");
        var pressing=scenario with {Actors=[new(1,true,new(300,800)),new(2,true,new(980,800)),
            new(3,true,new(300,1400)),new(4,false,new(900,800))]};
        Require(PassingEngine.Replay(pressing,[new(1,PassingAction.Wait)]).Frames[^1].Actors.Single(a=>a.Id==4).Position.X==890,
            "at minimum separation a defender can press away from the adjacent player");

        Require(PassingEngine.Replay(scenario,[new(1,PassingAction.Pass,Target:3)]).Evidence.Count==0,
            "incomplete opportunity not scored");
        Require(PassingEngine.Replay(scenario,Enumerable.Range(1,40).Select(i=>new PassingCommand(i,PassingAction.Wait)).ToArray()).Finished,
            "bounded time");
        Reject(()=>PassingEngine.Replay(scenario,[new(2,PassingAction.Wait)]));
        Reject(()=>PassingEngine.Replay(scenario,[new(1,PassingAction.Move,X:int.MaxValue)]));
        Reject(()=>PassingEngine.Replay(scenario,[new(1,PassingAction.Pass,Target:4)]));
        Reject(()=>PassingEngine.Replay(scenario,[new(1,PassingAction.Pass,Target:1)]));
        Reject(()=>PassingEngine.Replay(scenario,[new(1,PassingAction.Pass,Target:3),new(2,PassingAction.Move,X:1)]));
        Reject(()=>PassingEngine.Replay(scenario,[new(1,(PassingAction)999)]));
        Reject(()=>PassingEngine.Replay(scenario with {RuleVersion=2},safe));
        Reject(()=>PassingEngine.Replay(scenario with {Actors=[..scenario.Actors,new(5,false,new(900,800))]},safe));
        Reject(()=>PassingEngine.Replay(scenario,Enumerable.Range(1,41).Select(i=>new PassingCommand(i,PassingAction.Wait)).ToArray()));
        Reject(()=>PassingEngine.Replay(scenario,[new(1,PassingAction.Pass,Target:2),new(2,PassingAction.Wait),new(3,PassingAction.Wait)]));
    }
    private static void Require(bool condition,string message)
    {
        if(!condition)throw new InvalidOperationException(message);
    }
    private static void Reject(Action action)
    {
        try{action();}catch(ArgumentException){return;}
        throw new InvalidOperationException("Malformed simulation input was accepted.");
    }
}
