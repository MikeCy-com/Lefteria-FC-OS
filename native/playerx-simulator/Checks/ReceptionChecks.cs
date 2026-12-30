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
            float contact = 10, nearest = 10;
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
                Point root = a.Position(slot)*(1-t) + b.Position(slot)*t;
                Point xy = a.Ball*(1-t) + b.Ball*t;
                var ball = new Vector3(xy.X,a.Height*(1-t)+b.Height*t,-xy.Y);
                for (int side=-1; side<=1; side+=2)
                {
                    var matrix = BootMatrix(other,slot,side < 0 ? 8 : 11,root);
                    int index = side < 0 ? 0 : 1;
                    Vector3 ankle = matrix.Translation;
                    if (sub > -60) peakTravel = Math.Max(peakTravel,Vector3.Distance(ankles[index],ankle));
                    ankles[index] = ankle;
                    foreach (Vector3 vertex in side < 0 ? left : right)
                    {
                        var p = Vector3.Transform(vertex,matrix);
                        float distance = Vector3.Distance(p,ball);
                        nearest = Math.Min(nearest,distance);
                        floor = Math.Min(floor,p.Y);
                        if (sub == 0 && take.Foot == side) contact = Math.Min(contact,distance);
                    }
                }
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
