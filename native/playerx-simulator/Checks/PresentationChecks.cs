using System;
using System.Numerics;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    static void CheckDeliveries()
    {
        Check(CapturedMotion.Strike(0,Moment.Pass).Right.Forward == 307 &&
              CapturedMotion.Strike(0,Moment.Cross).Right.Forward == 304 &&
              CapturedMotion.Strike(0,Moment.Shot).Right.Forward == 342 &&
              CapturedMotion.Strike(.175f,Moment.Cross).Right.Lift >
              CapturedMotion.Strike(.175f,Moment.Pass).Right.Lift + 250,
              "three separate kicks and a higher crossing follow-through");

        void Boundary(Frame a,Frame b,Frame c,int slot,string transition)
        {
            var before = new PlayerPose();
            var after = new PlayerPose();
            before.Outfield(a,b,1,slot);
            after.Outfield(b,c,0,slot);
            float diff = MathF.Abs(before.Drop-after.Drop)+MathF.Abs(before.Yaw-after.Yaw);
            for (int j=0; j<before.Local.Length; j++)
            {
                var u = before.Local[j];
                var v = after.Local[j];
                diff += MathF.Abs(u.X-v.X)+MathF.Abs(u.Y-v.Y)+MathF.Abs(u.Z-v.Z);
            }
            var x = new AthleteDetail(a,b,1,slot);
            var y = new AthleteDetail(b,c,0,slot);
            float detail = MathF.Abs(x.Splay-y.Splay) + MathF.Abs(x.Gaze-y.Gaze);
            for (int j=0; j<AthleteDetail.Count; j++) detail += MathF.Abs(x.Weight(j)-y.Weight(j));
            Check(diff<.002f && detail<.0001f,
                  $"{transition} on slot {slot} stays continuous, pose {diff:F6}, detail {detail:F6}");
        }

        foreach (bool rebound in new[] { false,true })
        foreach (var next in new[] { Kick.Shot,Kick.Pass,Kick.Cross })
        {
            var game = new Session();
            if (rebound)
            {
                KickAndWait(game,Kick.Shot,aim:-2.25f/MathF.Sqrt(2));
                for (int i=0; i<40 && game.Live.Loose; i++) Run(game,1);
            }
            else KickAndWait(game,Kick.Pass,11);
            var prior = game.From;
            var catchFrame = game.Live;
            Run(game,1,new Controls(default,action:next,receiver:7));
            Check(catchFrame.Event == (rebound ? Moment.Recovered : Moment.Received) &&
                  catchFrame.Controlled==1 && game.Live.Flying, $"instant {next} after {catchFrame.Event}");
            Boundary(prior,catchFrame,game.Live,1,catchFrame.Event+" to "+next);
        }

        foreach (var kick in new[] { Kick.Pass, Kick.Cross })
        {
            var stopped = new Session();
            Run(stopped,19,new Controls(new Point(1,-1),true));
            Run(stopped,1,new Controls(default,action:kick,receiver:10));
            var sending = stopped.Live;
            Run(stopped,1);
            Check(sending.Flying && stopped.Live.Event==Moment.Intercepted, $"immediate interception of {kick}");
            Boundary(sending,stopped.Live,stopped.Live,0,kick+" at end of replay");

            var game = new Session();
            Run(game,4,new Controls(default,preparing:true));
            var previous = game.From;
            Run(game,1,new Controls(default,action:kick,receiver:11));
            Check(game.From.Backswing==1 && game.To.Flying, $"replaced a charged shot with {kick}");
            Boundary(previous,game.From,game.To,0,"charge to "+kick);
            var launch = game.To;
            Run(game,1);
            var flight = game.To;
            // Force a catch two ticks into follow-through, before the
            // normal return to gait. Check both players on both seams.
            Run(game,1);
            var received = game.To;
            received.Controlled = 1;
            received.Mark(Moment.Received);
            Run(game,1);
            foreach (int slot in new[] { 0,1 })
            {
                Boundary(launch,flight,received,slot,kick+" before pickup");
                Boundary(flight,received,game.To,slot,kick+" after pickup");
            }
        }
    }

    static void CheckStadiumLight()
    {
        var game = new Session();
        Run(game,28,new Controls(new Point(1,0),true));
        var a = game.From;
        var b = game.To;
        var sun = StadiumLight.Sample(Lighting.Day,a,b,.5f);
        var dusk = StadiumLight.Sample(Lighting.Sunset,a,b,.5f);
        var lamps = StadiumLight.Sample(Lighting.Floodlights,a,b,.5f);
        Check(dusk.Cast.Length()>sun.Cast.Length() && dusk.Air.Y==1 && lamps.Key.W==1 &&
              lamps.Air.Z==0 && sun.Key.W==0 && sun.Air.Z>0, "day, low sun and floodlit night");
        foreach (var l in new[] { sun,dusk,lamps })
        {
            Vector3 key = new Vector3(l.Key.X,l.Key.Y,l.Key.Z);
            Check(MathF.Abs(key.Length()-1)<.00001f && key.Y>.4f &&
                  (l.Cast*key.Y + new Vector2(key.X,key.Z)).Length()<.00001f,
                  "ball projection agrees with the kit light");
        }
        var hands = new AthleteDetail(a,b,.5f,0);
        game.ToggleReplay();
        var start = StadiumLight.Sample(Lighting.Day,game.From,game.To,game.Blend);
        Run(game,55);
        var replay = StadiumLight.Sample(Lighting.Day,game.From,game.To,game.Blend);
        Check(sun.Key!=start.Key && sun.Air.X!=start.Air.X && sun.Key==replay.Key && sun.Air==replay.Air,
              "sun motion, cloud position and shadow direction repeat on half-speed replay");
        var replayHands = new AthleteDetail(game.From,game.To,game.Blend,0);
        bool equal = true;
        for (int j=FingerRig.Start; j<FingerRig.End; j++)
        {
            var x = FingerRig.Angles(j,hands);
            var y = FingerRig.Angles(j,replayHands);
            equal &= x==y;
        }
        Check(equal,"all 28 finger joints replay exactly");
    }
}
