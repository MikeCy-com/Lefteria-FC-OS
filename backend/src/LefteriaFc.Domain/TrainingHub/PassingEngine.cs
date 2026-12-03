namespace LefteriaFc.Domain.TrainingHub;

// Version 1 is an original guided passing exercise, not a match simulator.
// Integer centimetres and numbered 100ms ticks avoid client-clock, floating
// point and random-provider differences. No identity or club data enters it.
public readonly record struct PitchPoint(int X,int Y);
public sealed record PitchActor(int Id,bool Attacker,PitchPoint Start);
public sealed record PassingScenario(int RuleVersion,int Width,int Height,int TickLimit,
    int MoveSpeed,int PressureSpeed,int BallSpeed,int ContactRadius,
    int InitialCarrier,IReadOnlyList<PitchActor> Actors);
public enum PassingAction { Wait, Move, Pass }
public readonly record struct PassingCommand(int Tick,PassingAction Action,int X=0,int Y=0,int Target=0);
public enum PassingOutcome { Received, Intercepted }
public sealed record PassingEvidence(int StartedTick,int EndedTick,int From,int To,
    PitchPoint Origin,PitchPoint Destination,bool LaneClear,IReadOnlyList<int> OtherClearTargets,
    PassingOutcome Outcome,int DecisionPoints,int ExecutionPoints,string FeedbackCode);
public sealed record PassingActorFrame(int Id,PitchPoint Position);
public sealed record PassingFrame(int Tick,int? Carrier,PitchPoint Ball,
    IReadOnlyList<PassingActorFrame> Actors,bool Finished);
public sealed record PassingReplay(int RuleVersion,IReadOnlyList<PassingFrame> Frames,
    IReadOnlyList<PassingEvidence> Evidence,bool Finished);

public static class PassingEngine
{
    public const int CurrentRuleVersion=1;
    public const int MaxTicks=1200;
    private sealed record Flight(int From,int To,int StartedTick,PitchPoint Origin,PitchPoint Destination,
        int Duration,bool LaneClear,int[] OtherClearTargets,int DecisionPoints);

    public static PassingReplay Replay(PassingScenario scenario,IReadOnlyList<PassingCommand> commands)
    {
        ValidateScenario(scenario);
        ArgumentNullException.ThrowIfNull(commands);
        if(commands.Count>scenario.TickLimit)throw Invalid();
        // Copy caller-owned collections; state is local to this run.
        var actors=scenario.Actors.OrderBy(a=>a.Id).ToArray();
        var input=commands.ToArray();
        if(input.Length>scenario.TickLimit)throw Invalid();
        var positions=actors.ToDictionary(a=>a.Id,a=>a.Start);
        var defenders=actors.Where(a=>!a.Attacker).Select(a=>a.Id).ToArray();
        var attackers=actors.Where(a=>a.Attacker).Select(a=>a.Id).ToArray();
        int? carrier=scenario.InitialCarrier;
        var ball=positions[carrier.Value];
        Flight? flight=null;
        var frames=new List<PassingFrame>(input.Length+1);
        var evidence=new List<PassingEvidence>();
        var finished=false;
        void Frame(int tick)=>frames.Add(new(tick,carrier,ball,
            Array.AsReadOnly(actors.Select(a=>new PassingActorFrame(a.Id,positions[a.Id])).ToArray()),finished));
        Frame(0);

        for(var i=0;i<input.Length;i++)
        {
            var c=input[i];
            if(finished||c.Tick!=i+1)throw Invalid();
            ValidateCommand(c);
            if(flight is not null&&c.Action!=PassingAction.Wait)throw Invalid();
            if(c.Action==PassingAction.Move)
            {
                if(carrier is not int player)throw Invalid();
                var current=positions[player];
                var next=Clamp(new(current.X+c.X*scenario.MoveSpeed,current.Y+c.Y*scenario.MoveSpeed),scenario);
                // Collision-free movement: blocked movement is a valid
                // attempted input, not a fabricated teleport. Legal tangent
                // starts may separate or slide; only true overlap blocks movement.
                if(positions.All(p=>p.Key==player||!NearSegment(p.Value,current,next,scenario.ContactRadius*2,touchCounts:false)))
                    positions[player]=next;
                ball=positions[player];
            }
            else if(c.Action==PassingAction.Pass)
            {
                if(carrier is not int player||c.Target==player||!attackers.Contains(c.Target))throw Invalid();
                var origin=positions[player];var destination=positions[c.Target];
                bool Clear(int target)=>defenders.All(d=>!NearSegment(positions[d],origin,positions[target],scenario.ContactRadius));
                var clear=Clear(c.Target);
                var alternatives=attackers.Where(a=>a!=player&&a!=c.Target&&Clear(a)).ToArray();
                // Both clear forward and supporting/backward passes are valid.
                // A blocked lane is an opportunity to discuss pressure, not a
                // judgment about the learner's real football ability.
                var decision=clear?(destination.X>origin.X+scenario.ContactRadius?2:1):(alternatives.Length==0?1:0);
                var distance=Math.Max(Math.Abs(destination.X-origin.X),Math.Abs(destination.Y-origin.Y));
                var duration=(distance+scenario.BallSpeed-1)/scenario.BallSpeed;
                flight=new(player,c.Target,c.Tick,origin,destination,duration,clear,alternatives,decision);
                carrier=null;
            }

            // Nearest defender presses the ball. Other defenders hold shape.
            // Fixed tie break by actor ID; no hidden difficulty adjustment.
            var press=defenders.OrderBy(d=>DistanceSquared(positions[d],ball)).ThenBy(d=>d).First();
            var defenderStart=positions[press];
            var proposed=StepTowards(defenderStart,ball,scenario.PressureSpeed);
            if(positions.All(p=>p.Key==press||!NearSegment(p.Value,defenderStart,proposed,scenario.ContactRadius*2,touchCounts:false)))
                positions[press]=proposed;

            if(flight is { } pass)
            {
                var elapsed=c.Tick-pass.StartedTick+1;
                var step=Math.Min(elapsed,pass.Duration);
                var next=new PitchPoint(pass.Origin.X+(pass.Destination.X-pass.Origin.X)*step/pass.Duration,
                    pass.Origin.Y+(pass.Destination.Y-pass.Origin.Y)*step/pass.Duration);
                // Swept segment intersection catches interceptions even
                // between ticks. Tie resolution is deterministic.
                var intercept=defenders.Where(d=>NearSegment(positions[d],ball,next,scenario.ContactRadius))
                    .OrderBy(d=>DistanceSquared(positions[d],ball)).ThenBy(d=>d).FirstOrDefault();
                if(intercept!=0)
                {
                    ball=positions[intercept];carrier=intercept;finished=true;flight=null;
                    evidence.Add(new(pass.StartedTick,c.Tick,pass.From,pass.To,pass.Origin,pass.Destination,
                        pass.LaneClear,Array.AsReadOnly(pass.OtherClearTargets),PassingOutcome.Intercepted,
                        pass.DecisionPoints,0,pass.OtherClearTargets.Length>0?"try_clear_passing_lane":"move_to_create_angle"));
                }
                else
                {
                    ball=next;
                    if(step==pass.Duration)
                    {
                        carrier=pass.To;flight=null;
                        evidence.Add(new(pass.StartedTick,c.Tick,pass.From,pass.To,pass.Origin,pass.Destination,
                            pass.LaneClear,Array.AsReadOnly(pass.OtherClearTargets),PassingOutcome.Received,
                            pass.DecisionPoints,2,pass.LaneClear?"keep_supporting_angle":"pass_received_under_pressure"));
                    }
                }
            }
            if(c.Tick==scenario.TickLimit)finished=true;
            Frame(c.Tick);
        }
        // An unfinished pass produces no scored opportunity. No aggregate
        // skill rating: a future evidence layer enforces comparable samples.
        return new(CurrentRuleVersion,frames.AsReadOnly(),evidence.AsReadOnly(),finished);
    }

    private static void ValidateScenario(PassingScenario s)
    {
        ArgumentNullException.ThrowIfNull(s);
        if(s.RuleVersion!=CurrentRuleVersion||s.Width is <1200 or >6000||s.Height is <800 or >4000||
           s.TickLimit is <10 or >MaxTicks||s.MoveSpeed is <20 or >100||
           s.PressureSpeed is <10 or >80||s.BallSpeed is <150 or >500||
           s.ContactRadius is <30 or >100||s.Actors is null||s.Actors.Count is <4 or >8)
            throw Invalid();
        var actors=s.Actors.ToArray();
        if(actors.Any(a=>a is null||a.Id is <1 or >100||a.Start.X<s.ContactRadius||
            a.Start.X>s.Width-s.ContactRadius||a.Start.Y<s.ContactRadius||a.Start.Y>s.Height-s.ContactRadius)||
           actors.Select(a=>a.Id).Distinct().Count()!=actors.Length||
           actors.Count(a=>a.Attacker)<3||actors.All(a=>a.Attacker)||
           !actors.Any(a=>a.Id==s.InitialCarrier&&a.Attacker))throw Invalid();
        for(var i=0;i<actors.Length;i++)
            for(var j=i+1;j<actors.Length;j++)
                if(DistanceSquared(actors[i].Start,actors[j].Start)<Square(s.ContactRadius*2))throw Invalid();
    }
    private static void ValidateCommand(PassingCommand c)
    {
        switch(c.Action)
        {
            case PassingAction.Wait when c.X==0&&c.Y==0&&c.Target==0:return;
            case PassingAction.Move when c.Target==0&&c.X is >=-1 and <=1&&c.Y is >=-1 and <=1&&
                Math.Abs(c.X)+Math.Abs(c.Y)==1:return;
            case PassingAction.Pass when c.Target is >=1 and <=100&&c.X==0&&c.Y==0:return;
            default:throw Invalid();
        }
    }
    private static PitchPoint Clamp(PitchPoint p,PassingScenario s)=>
        new(Math.Clamp(p.X,s.ContactRadius,s.Width-s.ContactRadius),Math.Clamp(p.Y,s.ContactRadius,s.Height-s.ContactRadius));
    private static PitchPoint StepTowards(PitchPoint p,PitchPoint target,int speed)
    {
        var dx=target.X-p.X;var dy=target.Y-p.Y;var distance=Math.Max(Math.Abs(dx),Math.Abs(dy));
        return distance<=speed?target:new(p.X+dx*speed/distance,p.Y+dy*speed/distance);
    }
    private static long Square(long n)=>n*n;
    private static long DistanceSquared(PitchPoint a,PitchPoint b)=>Square(a.X-b.X)+Square(a.Y-b.Y);
    private static bool NearSegment(PitchPoint p,PitchPoint a,PitchPoint b,int radius,bool touchCounts=true)
    {
        // Ball interceptions still count exact contact; body movement only
        // rejects strict overlap so a valid minimum-separation start is usable.
        bool Within(long distanceSquared,long limitSquared)=>
            touchCounts?distanceSquared<=limitSquared:distanceSquared<limitSquared;
        long dx=b.X-a.X,dy=b.Y-a.Y,px=p.X-a.X,py=p.Y-a.Y;
        var length=dx*dx+dy*dy;var projection=px*dx+py*dy;
        if(length==0||projection<=0)return Within(DistanceSquared(p,a),Square(radius));
        if(projection>=length)return Within(DistanceSquared(p,b),Square(radius));
        var cross=px*dy-py*dx;
        return Within(Square(cross),Square(radius)*length);
    }
    private static ArgumentException Invalid()=>new("Invalid passing scenario or command stream.");
}
