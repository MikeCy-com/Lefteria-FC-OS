using System;
using System.Numerics;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    static void CheckReceptions(Vector3[] left, Vector3[] right)
    {
        var pose = new PlayerPose();
        var other = new PlayerPose();
        int received = 0, blocked = 0;
        float closest = 10, furthest = 0, floor = 10, peakTravel = 0;
        var ankles = new Vector3[2];
        float contact = 10, nearest = 10;

        void Inspect(Frame a, Frame b, float t, int slot, int foot, bool measureTravel)
        {
            Point root = a.Position(slot)*(1-t) + b.Position(slot)*t;
            Point xy = a.Ball*(1-t) + b.Ball*t;
            var ball = new Vector3(xy.X,a.Height*(1-t)+b.Height*t,-xy.Y);
            for (int side=-1; side<=1; side+=2)
            {
                var matrix = BootMatrix(other,slot,side < 0 ? 8 : 11,root);
                int index = side < 0 ? 0 : 1;
                Vector3 ankle = matrix.Translation;
                if (measureTravel) peakTravel = Math.Max(peakTravel,Vector3.Distance(ankles[index],ankle));
                ankles[index] = ankle;
                foreach (Vector3 vertex in side < 0 ? left : right)
                {
                    var p = Vector3.Transform(vertex,matrix);
                    float distance = Vector3.Distance(p,ball);
                    nearest = Math.Min(nearest,distance);
                    floor = Math.Min(floor,p.Y);
                    if (foot == side) contact = Math.Min(contact,distance);
                }
            }
        }

        foreach (Kick kick in new[] { Kick.Pass,Kick.Cross })
        foreach (int number in new[] { 11,7,10 })
        for (int steps=0; steps<=20; steps++)
        for (int dy=-1; dy<=1; dy++)
        {
            if (steps == 0 && dy != 0) continue;
            var game = new Session();
            Run(game,steps,new Controls(new Point(1,dy),true));
            Frame landed = KickAndWait(game,kick,number);
            if (landed.Event == Moment.Intercepted)
            {
                if (landed.Reception.Foot != 0) throw new Exception("Interception retained a receiver");
                blocked++;
                continue;
            }
            int slot = landed.Controlled;
            var take = landed.Reception;
            if (landed.Event != Moment.Received || !take.Confirmed || take.Slot != slot ||
                Pitch.Number(slot) != number || take.Lofted != (kick == Kick.Cross) ||
                take.Seconds != 0 || take.Weight != 1)
                throw new Exception("Receipt does not match the live ownership change");
            received++;
            pose.Outfield(game.From,landed,1,slot);
            Run(game,6);
            if (game.Live.Reception.Foot != 0) throw new Exception("First touch never settled");
            game.ToggleReplay();
            for (int i=0; i<landed.Tick-5; i++) game.Advance(Pitch.Step*2,default);
            contact = nearest = 10;
            // A half-second centred on the recorded transfer. Test the
            // detailed rigid mesh separately from the runtime toe estimates.
            for (int sub=-60; sub<=60; sub++)
            {
                Frame a = game.From, b = game.To;
                float t = game.Blend;
                other.Outfield(a,b,t,slot);
                var layer = other.MatchLayer;
                if (sub == -12 && (!layer.Preparing || a.Reception.Foot != take.Foot || a.Reception.Confirmed))
                    throw new Exception("Preparation missing or credited as completed");
                if (sub == 0)
                {
                    if (layer.Action != pose.MatchLayer.Action || layer.Preparing || layer.Weight < .999f ||
                        layer.Mirrored != (take.Lofted && take.Foot > 0) || Math.Abs(other.Yaw-pose.Yaw) > .001f)
                        throw new Exception("Replay lost the contact pose");
                    for (int i=0; i<pose.Local.Length; i++)
                    {
                        var u = pose.Local[i];
                        var v = other.Local[i];
                        if (Math.Abs(u.X-v.X)+Math.Abs(u.Y-v.Y)+Math.Abs(u.Z-v.Z) > .002f)
                            throw new Exception("Live and replay joint transforms diverged");
                    }
                }
                Inspect(a,b,t,slot,sub == 0 ? take.Foot : 0,sub > -60);
                game.Advance(Pitch.Step/6,default);
            }
            if (!(nearest >= Pitch.Radius-.002f && contact <= Pitch.Radius+.016f && floor >= -.001f))
                throw new Exception($"{kick} #{number} at {steps},{dy}, nearest {nearest}, control {contact}, floor {floor}");
            closest = Math.Min(closest,nearest);
            furthest = Math.Max(furthest,contact);
        }
        Check(received == 362 && blocked == 4,
              $"240 Hz receiver sweep, {received} arrivals and {blocked} interceptions, closest {closest:F5} m, control up to {furthest:F5} m, floor {floor:F5} m");

        Check(peakTravel < .055f,$"largest ankle displacement per 240 Hz sample {peakTravel:F5} m");

        // A shared endpoint alone misses the swing between possession
        // and release. Follow both boots until 350 ms after first touch.
        int exits = 0, standing = 0;
        closest = 10;
        void Exit(int steps, int lane, Kick incoming, int number, Kick next, int to, Point direction, bool cut)
        {
            var game = new Session();
            Run(game,steps,new Controls(new Point(1,lane),true));
            Frame reception = KickAndWait(game,incoming,number);
            if (reception.Event == Moment.Intercepted) return;
            int slot = reception.Controlled;
            contact = nearest = 10;
            for (int tick=0; tick<7 && !game.Live.Finished; tick++)
            {
                Run(game,1,new Controls(direction,next == Kick.None,action:tick == 0 ? next : Kick.None,
                                        cut:tick == 0 && cut,receiver:to));
                // A rising cross can clear a boot at two consecutive
                // 240 Hz samples but clip the instep between them.
                int parts = next == Kick.Cross && tick < 3 ? 60 : 12;
                for (int sub=1; sub<=parts; sub++)
                {
                    float t = sub/(float)parts;
                    other.Outfield(game.From,game.To,t,slot);
                    Inspect(game.From,game.To,t,slot,tick == 0 && sub == parts ? 1 : 0,false);
                }
            }
            if (!(nearest >= Pitch.Radius-.002f && floor >= -.001f &&
                  (next == Kick.None || contact <= Pitch.Radius+.016f)))
                throw new Exception($"run {steps},{lane} {incoming} #{number} into {next} #{to} cut {cut} at {direction.X},{direction.Y}, nearest {nearest}, strike {contact}");
            closest = Math.Min(closest,nearest);
            exits++;
            if (steps == 0) standing++;
        }
        foreach (int steps in new[] { 0,4,6,8,12,16,18,20 })
        for (int lane=-1; lane<=1; lane++)
        foreach (Kick kick in new[] { Kick.Pass,Kick.Cross })
        foreach (int number in new[] { 11,7,10 })
        {
            if (steps == 0 && lane != 0) continue;
            Exit(steps,lane,kick,number,Kick.Shot,0,default,false);
            foreach (int to in new[] { 9,11,7,10 })
            {
                if (to == number) continue;
                Exit(steps,lane,kick,number,Kick.Pass,to,default,false);
                Exit(steps,lane,kick,number,Kick.Cross,to,default,false);
            }
            foreach (int side in new[] { -1,1 })
                Exit(steps,lane,kick,number,Kick.None,0,new Point(0,side),true);
            for (int x=-1; x<=1; x++)
            for (int y=-1; y<=1; y++)
                if (x != 0 || y != 0) Exit(steps,lane,kick,number,Kick.None,0,new Point(x,y).Unit,false);
        }
        Check(standing == 102 && exits == 2210,
              $"240 Hz first-touch exits with 1200 Hz on rising crosses, {standing} standing and {exits-standing} after a run, nearest {closest:F5} m");

        // A ball-clearance check alone can miss an ankle jumping from
        // one valid side of the ball to the other. Resolve both sides
        // of the instep tangent and both crossings of the rising lane.
        float maxStep = 0;
        void CheckExitStride(int steps, int lane, int number, Kick next, int to, Point direction = default, bool cut = false)
        {
            var game = new Session();
            Run(game,steps,new Controls(new Point(1,lane),true));
            Frame landed = KickAndWait(game,Kick.Pass,number);
            if (landed.Event != Moment.Received) throw new Exception("Missing first-touch stride fixture");
            int slot = landed.Controlled;
            const int parts = 1200;
            for (int tick=0; tick<5; ++tick)
            {
                Run(game,1,new Controls(direction,next == Kick.None,action:tick == 0 ? next : Kick.None,
                                        cut:tick == 0 && cut,receiver:to));
                Frame a = game.From, b = game.To;
                if (tick == 0 && next != Kick.None && (!b.Flying || !b.FirstTimeRelease))
                    throw new Exception("Expected a one-touch release");
                for (int sub=0; sub<=parts; ++sub)
                {
                    float t = sub/(float)parts;
                    other.Outfield(a,b,t,slot);
                    Point root = a.Position(slot)*(1-t) + b.Position(slot)*t;
                    for (int leg=0; leg<2; ++leg)
                    {
                        Vector3 ankle = BootMatrix(other,slot,leg == 0 ? 8 : 11,root).Translation;
                        if (tick != 0 || sub != 0)
                            maxStep = Math.Max(maxStep,Vector3.Distance(ankles[leg],ankle));
                        ankles[leg] = ankle;
                    }
                }
            }
        }
        CheckExitStride(20,0,11,Kick.Cross,9);
        CheckExitStride(18,0,11,Kick.Cross,9);
        CheckExitStride(20,0,7,Kick.Pass,11);
        CheckExitStride(0,0,7,Kick.Pass,9);
        CheckExitStride(18,0,7,Kick.None,0,new Point(0,-1),true);
        CheckExitStride(20,-1,11,Kick.None,0,new Point(0,-1),true);
        Check(maxStep < .003f,$"six first-touch exits at 24000 Hz, peak ankle step {maxStep*1000:F3} mm");
        CheckExitStride(20,1,11,Kick.None,0,new Point(1,1).Unit);
        Check(maxStep < .007f,$"including a near reversal at 24000 Hz, peak ankle step {maxStep*1000:F3} mm");

        int releases = 0;
        foreach (Kick kick in new[] { Kick.Pass,Kick.Cross })
        foreach (int number in new[] { 11,7,10 })
        foreach (Kick next in new[] { Kick.Shot,Kick.Pass,Kick.Cross })
        {
            var game = new Session();
            Frame landed = KickAndWait(game,kick,number);
            int slot = landed.Controlled;
            pose.Outfield(game.From,landed,1,slot);
            Run(game,1,new Controls(default,action:next,receiver:9));
            other.Outfield(landed,game.Live,0,slot);
            if (!game.Live.Flying || game.Live.Reception.Foot != 0 || pose.MatchLayer.Action != other.MatchLayer.Action ||
                pose.Yaw != other.Yaw || Math.Abs(pose.Drop-other.Drop) > .00001f)
                throw new Exception("Discontinuous first-time release");
            for (int i=0; i<pose.Local.Length; i++)
            {
                var u = pose.Local[i];
                var v = other.Local[i];
                if (Math.Abs(u.X-v.X)+Math.Abs(u.Y-v.Y)+Math.Abs(u.Z-v.Z) > .002f)
                    throw new Exception($"{kick} #{number} into {next} changed joint {i} on the shared frame");
            }
            releases++;
        }
        Check(releases == 18,"all 18 immediate releases preserve the receiver's pose at the shared boundary");

        // Locate the exact handoff between the two motion sources. Pose
        // samples on either side must converge even as the credit changes.
        float maxJump = 0;
        int cuts = 0;
        foreach (Kick kick in new[] { Kick.Pass,Kick.Cross })
        foreach (int number in new[] { 11,7,10 })
        foreach (int side in new[] { -1,1 })
        {
            var game = new Session();
            int slot = KickAndWait(game,kick,number).Controlled;
            var direction = new Point(0,side);
            Run(game,1,new Controls(direction,true,cut:true));
            Run(game,1,new Controls(direction,true));
            Frame a = game.From, b = game.Live;
            pose.Outfield(a,b,0,slot);
            var initial = pose.MatchLayer.Action;
            float lo = 0, hi = 1;
            for (int i=0; i<16; i++)
            {
                float mid = (lo+hi)*.5f;
                pose.Outfield(a,b,mid,slot);
                if (pose.MatchLayer.Action == initial) lo = mid;
                else hi = mid;
            }
            pose.Outfield(a,b,lo,slot);
            other.Outfield(a,b,hi,slot);
            if (a.DuelAt(slot).CutTick != 1 || b.DuelAt(slot).CutTick != 2 || lo == 0 || hi == 1 ||
                other.MatchLayer.Action != (side < 0 ? MatchMotion.Move.Left : MatchMotion.Move.Right))
                throw new Exception($"Missing {kick} #{number} cut {side} transition");
            for (int i=0; i<pose.Local.Length; i++)
            {
                var u = pose.Local[i];
                var v = other.Local[i];
                maxJump = Math.Max(maxJump,Math.Abs(u.X-v.X)+Math.Abs(u.Y-v.Y)+Math.Abs(u.Z-v.Z));
            }
            cuts++;
        }
        Check(cuts == 12 && maxJump < .01f,$"twelve first-touch cuts, maximum joint jump across the handoff {maxJump:F6} degrees");

        // A small lateral component in the otherwise central lane must
        // not flip the foot. A later deflection can cancel the approach.
        var start = new Frame { Tick=1, EventTick=1, Event=Moment.Pass, Ball=new Point(2,.05f) };
        var seen = new Frame { Tick=2, EventTick=1, Event=Moment.Pass, Ball=new Point(1,0) };
        var nextTick = new Frame { Tick=3, EventTick=1, Event=Moment.Pass, Ball=new Point(.5f,-.5f) };
        Point target = new Point(.32f,0);
        seen.Reception = Reception.Observe(start,seen,1,3,target,default);
        nextTick.Reception = Reception.Observe(seen,nextTick,1,3,target,default);
        var lost = new Frame { Tick=4, EventTick=4, Event=Moment.Intercepted };
        lost.Reception = Reception.Observe(nextTick,lost,1,3,target,default);
        pose.Outfield(nextTick,lost,1,1);
        Check(seen.Reception.Foot == 1 && nextTick.Reception.Foot == 1 && !nextTick.Reception.Confirmed &&
              lost.Reception.Foot == 0 && pose.MatchLayer.Action == MatchMotion.Move.None,
              "central approach holds the preferred foot and a late interception cancels the control");

        var replay = new Session();
        Frame touch = KickAndWait(replay,Kick.Cross,7);
        Frame prior = replay.From;
        for (int i=0; i<128; ++i) pose.Outfield(prior,touch,.5f,2);
        long startBytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<1024; ++i) pose.Outfield(prior,touch,(i%61)/60f,2);
        long allocated = GC.GetAllocatedBytesForCurrentThread()-startBytes;
        replay.Reset();
        Check(allocated == 0 && replay.Live.Reception.Foot == 0,
              $"receiver interpolation allocates {allocated} bytes after warmup and resets with play");
    }
}
