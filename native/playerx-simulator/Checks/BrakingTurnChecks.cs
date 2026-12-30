using System;
using System.Numerics;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    static void CheckBrakingTurns(Vector3[] left, Vector3[] right)
    {
        var pose = new PlayerPose();
        var replay = new PlayerPose();
        var probe = new PlayerPose();
        var feet = new Vector3[2];
        float nearest = 10, floor = 10;
        int pivots = 0;
        float drift = 0, gap = 0;
        foreach (int side in new[] { -1, 1 })
        foreach (float lateral in new[] { .01f, .55f, 1f })
        {
            var game = new Session();
            Run(game,12,new Controls(new Point(1,0),true));
            var reverse = new Controls(new Point(-1,lateral*side),true);
            Frame entry = game.Live;
            Frame plant = null;
            Vector3 planted = default;
            for (int step=1; step<=19; ++step)
            {
                Run(game,1,reverse);
                Frame a = game.From, b = game.To;
                if (b.Pivot.Side != side || b.Pivot.Tick != step || b.Controlled != 0)
                    throw new Exception($"Lost turn {side}/{lateral} on step {step}");
                if (step == b.Pivot.PlantTick) plant = b;
                for (int sub=1; sub<=12; ++sub)
                {
                    float t = sub/12f;
                    pose.Outfield(a,b,t,0);
                    Point root = a.Position(0)*(1-t) + b.Position(0)*t;
                    Point xy = a.Ball*(1-t) + b.Ball*t;
                    var ball = new Vector3(xy.X,a.Height*(1-t)+b.Height*t,-xy.Y);
                    // Half a tick either side of the measured weight transfer.
                    int instant = (step-1-b.Pivot.PlantTick)*12+sub;
                    if (Math.Abs(instant) <= 6)
                    {
                        Vector3 stud = Stud(pose,0,side > 0 ? 8 : 11,root);
                        if (instant == -6) planted = stud;
                        drift = Math.Max(drift,Vector3.Distance(stud,planted));
                        gap = Math.Max(gap,Math.Abs(stud.Y));
                    }
                    for (int leg=0; leg<2; ++leg)
                    {
                        var matrix = BootMatrix(pose,0,leg==0 ? 8 : 11,root);
                        foreach (var vertex in leg==0 ? left : right)
                        {
                            var v = Vector3.Transform(vertex,matrix);
                            floor = Math.Min(floor,v.Y);
                            nearest = Math.Min(nearest,Vector3.Distance(v,ball));
                        }
                    }
                }
            }
            if (plant == null || plant.Velocity(0).Length >= entry.Velocity(0).Length*.6f ||
                game.Live.Velocity(0).Length <= plant.Velocity(0).Length)
                throw new Exception("Expected deceleration and a running exit");
            pose.Outfield(plant,plant,0,0);
            var expected = side < 0 ? MatchMotion.Move.PivotLeft : MatchMotion.Move.PivotRight;
            float marker = pose.MatchLayer.Target.Side(-side).Forward*.001f;
            if (pose.MatchLayer.Action != expected || pose.MatchLayer.Weight < .999f ||
                pose.Drop < .04f || marker != MatchMotion.PlantReach(side))
                throw new Exception("Missing measured pivot or loaded stance");
            probe.Outfield(plant,plant,0,1);
            if (probe.MatchLayer.Action != MatchMotion.Move.None) throw new Exception("Turn leaked to teammate");
            game.ToggleReplay();
            for (int i=0; i<plant.Tick; ++i) game.Advance(Pitch.Step*2,default);
            replay.Outfield(game.From,game.To,game.Blend,0);
            if (replay.MatchLayer.Action != expected || replay.Yaw != pose.Yaw || replay.Drop != pose.Drop)
                throw new Exception("Lost recorded turn on replay");
            for (int joint=0; joint<pose.Local.Length; ++joint)
                if (!pose.Local[joint].Equals(replay.Local[joint])) throw new Exception("Turn pose diverged");
            ++pivots;
        }
        Check(pivots == 6 && nearest >= Pitch.Radius-.002f && floor >= -.001f,
              $"six measured braking turns replay both ways, 240 Hz nearest {nearest:F5} m, floor {floor:F5} m");

        Check(drift < .002f && gap < .001f,
              $"outside stud through 50 ms of braking, drift {drift*1000:F3} mm, height {gap*1000:F3} mm");

        // Check real display intervals too. A continuous curve can still
        // put nearly an entire reversal into the fifth post-receipt tick.
        foreach (int hz in new[] { 30,60,120 })
        {
            float peak = 0, slide = 0;
            foreach (var (run, lane, kick, number, delay, move) in new[] {
                (18,1,Kick.Pass,11,0,new Point(0,1)),
                (20,1,Kick.Pass,11,0,new Point(1,1)),
                (12,0,Kick.Cross,7,0,new Point(1,-1)),
                (16,-1,Kick.Pass,7,0,new Point(1,-1)),
                (18,1,Kick.Pass,11,3,new Point(-1,.01f)),
                (18,1,Kick.Pass,11,3,new Point(-1,-.01f)) })
            {
                var game = new Session();
                Run(game,run,new Controls(new Point(1,lane),true));
                Frame landed = KickAndWait(game,kick,number);
                if (landed.Event != Moment.Received) throw new Exception("Missing sharp exit fixture");
                int slot = landed.Controlled;
                float priorYaw = 0;
                for (int step=0; step<10 && !game.Live.Finished; ++step)
                {
                    Run(game,1,step < delay ? default : new Controls(move,true));
                    Frame a = game.From, b = game.To;
                    // In units of 1/120 second a simulation tick is six.
                    for (int sub=step == 0 ? 0 : 1; sub<=6; ++sub)
                    {
                        int instant = step*6+sub;
                        if (instant % (120/hz) != 0) continue;
                        float t = sub/6f;
                        pose.Outfield(a,b,t,slot);
                        float yaw = pose.Yaw;
                        Point root = a.Position(slot)*(1-t) + b.Position(slot)*t;
                        if (instant > 0) peak = Math.Max(peak,MathF.Abs((yaw-priorYaw+540)%360-180));
                        priorYaw = yaw;
                        for (int leg=0; leg<2; ++leg)
                        {
                            Vector3 foot = Stud(pose,slot,leg==0 ? 8 : 11,root);
                            if (instant > 0 && Math.Max(foot.Y,feet[leg].Y) < .01f)
                                slide = Math.Max(slide,Vector3.Distance(foot,feet[leg]));
                            feet[leg] = foot;
                        }
                    }
                }
            }
            float limit = hz == 30 ? .20f : hz == 60 ? .125f : .085f;
            Check(peak <= 720f/hz && slide < limit,
                  $"reception turns at {hz} Hz, peak yaw {peak:F2} degrees, near-ground stud step {slide:F4} m");
        }

        CheckTurnReleases(left,right);
        var feint = new Session();
        Run(feint,12,new Controls(new Point(1,0),true));
        Run(feint,1,new Controls(new Point(-1,.01f),true));
        Run(feint,1,new Controls(new Point(-1,-.01f),true));
        Check(feint.Live.Pivot.Side == 1 && feint.Live.Pivot.Tick == 2,
              "stick noise across the reversal keeps the observed turn side");
        Run(feint,1,new Controls(new Point(1,0),true));
        Check(feint.Live.Pivot.Side == 0,"abandoning a reversal releases the turn");

        foreach (Kick kick in new[] { Kick.Pass,Kick.Cross,Kick.Shot })
        {
            var play = new Session();
            Run(play,12,new Controls(new Point(1,0),true));
            Run(play,5,new Controls(new Point(-1,.55f),true));
            Run(play,1,new Controls(default,action:kick,receiver:7));
            pose.Outfield(play.From,play.To,1,0);
            Check(play.From.Pivot.Side == 1 && play.To.Pivot.Side == 0 && play.To.Flying &&
                  pose.MatchLayer.Action != MatchMotion.Move.PivotRight,
                  $"{kick} cancels the running turn at release");
            play.Reset();
            if (play.Live.ExitSlot != -1 || play.Live.Pivot.Side != 0) throw new Exception("Reset retained turn");
        }
    }

    // Kick after the quarter-second receive window, while the hips
    // are still unwinding. Include an early stop during follow-through.
    static void CheckTurnReleases(Vector3[] left, Vector3[] right)
    {
        var pose = new PlayerPose();
        float peak = 0, nearest = 10, farthest = 0;
        float travel = 0;
        const int parts = 60; // 1,200 samples per second
        int[] spans = { 40,20,10 };
        var peaks = new float[spans.Length];
        var path = new Vector3[2,7*parts+1];
        int releases = 0;
        float floor = 10;
        var game = new Session();
        var recorded = new PlayerPose();
        var boundary = new PlayerPose();
        float seam = 0;
        int stops = 0;
        Kick[] actions = { Kick.Shot,Kick.Pass,Kick.Cross };

        bool Release(int run, int lane, Kick incoming, int number, int delay, int wait, Point direction,
                     bool cut, Kick kick, int target = 9)
        {
            game.Reset();
            if (game.Live.TurningRelease || game.Live.TurnTouch.Length != 0 || game.Live.CrossExit.Length != 0)
                throw new Exception("Reset retained the launch point");
            game.Advance(0,default); // release held controls after reset
            Run(game,run,new Controls(new Point(1,lane),true));
            Frame arrival = KickAndWait(game,incoming,number);
            if (arrival.Event != Moment.Received) return false;
            int slot = arrival.Controlled;
            for (int i=0; i<delay; ++i)
                Run(game,1,new Controls(i<wait ? default : direction,true,cut:cut && i==wait));
            if (game.Live.ExitSlot != slot || !game.Live.CanKick) return false;
            int launch = game.Live.Tick+1;
            pose.Outfield(game.Live,game.Live,0,slot);
            float previous = pose.Yaw, closest = 10, impact = 10;
            for (int leg=0; leg<2; ++leg)
                path[leg,0] = BootMatrix(pose,slot,leg==0 ? 8 : 11,game.Live.Position(slot)).Translation;
            for (int step=0; step<7 && !game.Live.Finished; ++step)
            {
                var a = game.Live;
                Run(game,1,step==0 ? new Controls(default,action:kick,receiver:target) : default);
                var b = game.Live;
                if (step==0 && !b.TurningRelease) throw new Exception("Lost release on turn");
                if (step > 0)
                {
                    boundary.Outfield(a,b,0,slot);
                    for (int leg=0; leg<2; ++leg)
                    {
                        var next = BootMatrix(boundary,slot,leg==0 ? 8 : 11,a.Position(slot)).Translation;
                        seam = Math.Max(seam,Vector3.Distance(path[leg,step*parts],next));
                    }
                }
                for (int sub=1; sub<=parts; ++sub)
                {
                    float t = sub/(float)parts;
                    pose.Outfield(a,b,t,slot);
                    if (step==1 && sub==parts/2) recorded.Outfield(a,b,t,slot);
                    if (sub%(parts/6)==0)
                    {
                        peak = Math.Max(peak,MathF.Abs((pose.Yaw-previous+540)%360-180));
                        previous = pose.Yaw;
                    }
                    Point root = a.Position(slot)*(1-t) + b.Position(slot)*t;
                    Point xy = a.Ball*(1-t) + b.Ball*t;
                    var ball = new Vector3(xy.X,a.Height*(1-t)+b.Height*t,-xy.Y);
                    for (int leg=0; leg<2; ++leg)
                    {
                        var matrix = BootMatrix(pose,slot,leg==0 ? 8 : 11,root);
                        int index = step*parts+sub;
                        travel = Math.Max(travel,Vector3.Distance(path[leg,index-1],matrix.Translation));
                        path[leg,index] = matrix.Translation;
                        // All display phases, starting with the instant of impact.
                        for (int h=0; h<spans.Length; ++h)
                            if (index >= parts+spans[h])
                                peaks[h] = Math.Max(peaks[h],Vector3.Distance(path[leg,index-spans[h]],matrix.Translation));
                        foreach (var vertex in leg==0 ? left : right)
                        {
                            Vector3 world = Vector3.Transform(vertex,matrix);
                            floor = Math.Min(floor,world.Y);
                            float d = Vector3.Distance(world,ball);
                            closest = Math.Min(closest,d);
                            if (step==0 && sub==parts) impact = Math.Min(impact,d);
                        }
                    }
                }
            }
            if (!(closest >= Pitch.Radius-.002f && impact <= Pitch.Radius+.016f))
                throw new Exception($"Run {run},{lane}, {incoming} #{number}, wait {wait}/{delay}, " +
                    $"move {direction.X},{direction.Y}, cut {cut}, {kick} to #{target}, closest {closest}, impact {impact}");

            // Seek back after the outgoing flight. The local ball position
            // at release must survive independently of the current bearing.
            game.ToggleReplay();
            for (int i=0; i<launch; ++i) game.Advance(Pitch.Step*2,default);
            game.Advance(Pitch.Step,default);
            pose.Outfield(game.From,game.To,game.Blend,slot);
            if (game.From.Tick != launch || pose.Yaw != recorded.Yaw || pose.Drop != recorded.Drop ||
                !System.Linq.Enumerable.SequenceEqual(pose.Local,recorded.Local))
                throw new Exception("Delayed release changed when replayed");
            if (game.Live.Event == Moment.Intercepted && game.Live.Tackler < 0)
            {
                // Seek past the final tick, then compare the clamped replay
                // with the entire pose shown when live play stopped.
                for (int i=0; i<4; ++i) game.Advance(.2f,default);
                if (game.Progress != 1 || game.To != game.Live) throw new Exception("Short replay");
                pose.Outfield(game.From,game.To,game.Blend,slot);
                game.ToggleReplay();
                boundary.Outfield(game.From,game.To,game.Blend,slot);
                if (pose.Yaw != boundary.Yaw || pose.Drop != boundary.Drop ||
                    !System.Linq.Enumerable.SequenceEqual(pose.Local,boundary.Local))
                    throw new Exception("Intercepted turn changed at the end of replay");
                ++stops;
            }
            farthest = Math.Max(farthest,impact);
            nearest = Math.Min(nearest,closest);
            ++releases;
            return true;
        }

        foreach (var (run, lane, incoming, number, delay, wait, direction, cut) in new[] {
            (18,1,Kick.Pass,11,5,0,new Point(0,1),false),
            (12,1,Kick.Pass,11,5,0,new Point(1,1),false),
            (18,0,Kick.Pass,10,7,3,new Point(-1,-1),false),
            (12,0,Kick.Cross,7,6,0,new Point(1,-1),false),
            (20,1,Kick.Pass,7,5,0,new Point(0,-1),true),
            (20,1,Kick.Pass,7,6,0,new Point(0,-1),true),
            (20,1,Kick.Pass,11,7,0,new Point(1,1),false),
            (16,1,Kick.Pass,10,6,0,new Point(1,1),false),
            (16,1,Kick.Pass,10,6,0,new Point(-1,0),false),
            (18,-1,Kick.Pass,7,9,0,new Point(1,0),false),
            (20,0,Kick.Pass,10,5,0,new Point(0,-1),false),
            (12,1,Kick.Cross,11,9,0,new Point(0,1),true) })
        foreach (Kick kick in actions)
            if (!Release(run,lane,incoming,number,delay,wait,direction,cut,kick))
                throw new Exception("Missing delayed turn fixture");

        Check(releases==36 && peak<=6, $"36 delayed turn releases, peak yaw {peak:F2} degrees at 120 Hz, " +
              $"1200 Hz nearest {nearest:F5} m, impact up to {farthest:F5} m");
        float[] limits = { .70f,.51f,.31f };
        for (int h=0; h<spans.Length; ++h)
            Check(peaks[h] < limits[h],
                  $"turn follow-through at {1200/spans[h]} Hz, largest ankle step {1000*peaks[h]:F1} mm");
        Check(travel < .035f && floor >= -.001f,
              $"delayed releases at 1200 Hz, largest ankle step {travel*1000:F1} mm, floor {floor:F5} m");

        // Vary the approach, wait and direction independently. Include only
        // real receptions where a turn is still active when the kick starts.
        // Seed 302 also covers a feint after 19 diagonal ticks, return to #7
        // and a one-tick pause before cutting across the planted left leg.
        // Seed 743 includes a right-footed outside pass from behind the hips
        // and a high cross that returns across the standing leg.
        releases = 0;
        nearest = floor = 10;
        farthest = travel = peak = 0;
        foreach (var (seed, attempts) in new[] { (302,2200), (743,1400) })
        {
            var tests = new Random(seed);
            for (int i=0; i<attempts; ++i)
            {
                int run = tests.Next(6,21), lane = tests.Next(-1,2);
                int delay = tests.Next(5,10), wait = tests.Next(3);
                Kick incoming = tests.Next(2)==0 ? Kick.Pass : Kick.Cross;
                int number = Pitch.Number(tests.Next(1,4));
                Point direction = new Point(tests.Next(-1,2),tests.Next(-1,2));
                bool cut = tests.Next(3)==0;
                if (direction.Length == 0) continue;
                if (!Release(run,lane,incoming,number,delay,wait,direction,cut,Kick.Shot)) continue;
                // Each receiver has three legal targets. A ball heading
                // across the body can cross a different part of the boot.
                for (int iTarget=0; iTarget<Pitch.Attackers; ++iTarget)
                {
                    int target = Pitch.Number(iTarget);
                    if (target == number) continue;
                    if (!Release(run,lane,incoming,number,delay,wait,direction,cut,Kick.Pass,target) ||
                        !Release(run,lane,incoming,number,delay,wait,direction,cut,Kick.Cross,target))
                        throw new Exception("Lost a valid passing lane");
                }
            }
        }
        Check(stops == 816 && seam < .00001f,
              $"{stops} intercepted releases hold the exact live pose at replay end, " +
              $"largest ankle difference at shared ticks {seam*1000:F3} mm");
        Check(releases==4781 && peak<=6 && floor>=-.001f && travel<.041f,
              $"{releases} turn releases across all targets replay at 25 ms after launch, 1200 Hz sweep, " +
              $"nearest {nearest:F5} m, impact up to {farthest:F5} m, floor {floor:F5} m, " +
              $"peak yaw {peak:F2} degrees at 120 Hz, largest ankle step {travel*1000:F1} mm");
    }
}
