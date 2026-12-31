using System;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    private static void CheckMatchMotion()
    {
        var pose = new PlayerPose();
        var run = new Frame { Event = Moment.Running, Controlled = 0 };
        run.Headings[0] = new Point(1,0);
        run.Velocities[0] = new Point(5,0);
        pose.Outfield(run,run,0,0);
        var carry = pose.MatchLayer;
        var valid = new MatchMotion.Limb(0,0,flex:78,confidence:100);
        var uncertain = new MatchMotion.Limb(0,0,flex:50,confidence:0);
        var mixed = MatchMotion.Limb.Blend(valid,default,.5f);
        Check(uncertain.Elbow(-17,1)==-17 && valid.Elbow(-17,0)==-17 &&
              Math.Abs(mixed.Elbow(-44,1)-(.5f*valid.Elbow(-44,1)-22))<.001f &&
              valid.Mirror().Elbow(-44,1)==valid.Elbow(-44,1),
              "wrist occlusion fades to optical flexion and mirroring retains measured elbow bend");
        Check(carry.Target.Left.Confidence>0 && carry.Target.Right.Confidence>0 &&
              Math.Abs(carry.Target.Left.Elbow(-10,1)+10)>2,
              "reliable professional carry wrists actively drive the arm");
        float chest = pose.Local[14].Y, arm = pose.Local[2].X;
        run.Controlled = 1;
        pose.Outfield(run,run,0,0);
        Check(carry.Action == MatchMotion.Move.Dribble && carry.Weight == 1 && pose.MatchLayer.Weight == 0 &&
              Math.Abs(chest-pose.Local[14].Y) > 1 && Math.Abs(arm-pose.Local[2].X) > 1,
              "only the ball carrier takes on the measured chest and arm rhythm");
        run.Controlled = 0;
        run.Phases[0] = 2*MathF.PI - .0001f;
        pose.Outfield(run,run,0,0);
        Check(Math.Abs(pose.MatchLayer.Target.Left.Forward-carry.Target.Left.Forward) < .1 &&
              Math.Abs(pose.Local[2].X-arm) < .05, "carry loop joins the same ankle and upper arm pose");
        var close = new Frame { Event=Moment.Running, Controlled=0 };
        close.Headings[0] = new Point(1,0);
        foreach (float speed in new[] {1.58f,5.5f})
        {
            close.Velocities[0] = new Point(speed,0);
            close.Duels[0] = default;
            close.Positions[Pitch.Attackers] = new Point(0,3);
            pose.Outfield(close,close,0,0);
            var baseline = pose.Local[14];
            var support = pose.Local[8];
            var gait = speed < 2 ? MatchMotion.Move.Walk : MatchMotion.Move.Dribble;
            Check(pose.MatchLayer.Action == gait && pose.MatchLayer.Weight > .99f,
                  $"on-ball speed {speed} selects the {gait} stride");
            foreach (int side in new[] { -1, 1 })
            {
                close.Duels[0] = default;
                close.Positions[Pitch.Attackers] = new Point(0,side*.8f);
                pose.Outfield(close,close,0,0);
                Check(side*(pose.Local[14].Z-baseline.Z) > 4 && pose.Local[8].Equals(support),
                      $"shield toward {side} at {speed} keeps the planted leg unchanged");
                close.Duels[0] = new Duel { CutTick=5, Side=side };
                pose.Outfield(close,close,0,0);
                Check(pose.MatchLayer.Action == (side < 0 ? MatchMotion.Move.Left : MatchMotion.Move.Right),
                      $"change direction {side} from {gait}");
            }
        }
        close.Duels[0] = default;
        close.Velocities[0] = new Point(2.9999f,0);
        pose.Outfield(close,close,0,0);
        float boundary = pose.Local[2].X;
        close.Velocities[0] = new Point(3.0001f,0);
        pose.Outfield(close,close,0,0);
        Check(Math.Abs(pose.Local[2].X-boundary) < .02, "no arm snap when the dominant carry source switches");
        run.Backswing = 1;
        pose.Outfield(run,run,0,0);
        Check(pose.MatchLayer.Weight == 0, "charged strike keeps full priority over an on-ball stride");
        run.Backswing = 0;
        run.Duels[0] = new Duel { CutTick=5, Side=-1 };
        pose.Outfield(run,run,0,0);
        var left = pose.MatchLayer;
        run.Duels[0] = new Duel { CutTick=5, Side=1 };
        pose.Outfield(run,run,0,0);
        var right = pose.MatchLayer;
        Check(left.Action == MatchMotion.Move.Left && right.Action == MatchMotion.Move.Right &&
              Math.Abs(left.Target.Left.Arm-right.Target.Right.Arm) > 5,
              "cut exits use two distinct possession events");
        var lost = new Frame { Controlled = -1, Event = Moment.Intercepted };
        pose.Outfield(run,lost,1,0);
        Check(pose.MatchLayer.Weight == 0, "a turnover releases a live cut on the replay boundary");

        const int defender = Pitch.Attackers;
        run.Headings[defender] = new Point(-1,0);
        MatchMotion.Layer Tackle(int foot, int tick)
        {
            run.Duels[defender] = new Duel { TackleTick=tick, Foot=foot };
            pose.Outfield(run,run,0,defender);
            return pose.MatchLayer;
        }
        var near = Tackle(-1,5);
        var far = Tackle(1,5);
        Check(near.Action == MatchMotion.Move.Tackle && near.Weight == 1 &&
              near.Target.Left.Forward == far.Target.Right.Forward &&
              near.Target.Left.Spread == -far.Target.Right.Spread && near.Target.Roll == -far.Target.Roll &&
              Tackle(1,9).Weight == 0, "regain reflects the whole pose for the selected boot and fades on recovery");

        var shot = new Frame { Event = Moment.Shot, EventTick = 3, Tick = 3 + Keeper.ReactionTicks,
                               Keeper = Keeper.Ready };
        pose.InGoal(KeeperPose.Sample(shot,shot,0));
        Check(pose.MatchLayer.Weight == 0 && pose.Local[14].X == 0, "no early reaction at the keeper delay");
        shot.Tick += 3;
        pose.InGoal(shot.Keeper,shot.Tick);
        float elbow = pose.Local[2].X, thigh = pose.Local[8].Z;
        pose.InGoal(KeeperPose.Sample(shot,shot,0));
        Check(pose.MatchLayer.Action == MatchMotion.Move.Block && pose.Local[14].X > 5 &&
              Math.Abs(pose.Local[2].X-elbow) > 1 && Math.Abs(pose.Local[8].Z-thigh) > 1,
              "central save preparation changes the shoulders, upper arms and stance");
        shot.Keeper = new Keeper(10,-.6f,1);
        var push = KeeperPose.Sample(shot,shot,0).Preparation;
        shot.Keeper = new Keeper(11,.6f,1);
        var opposite = KeeperPose.Sample(shot,shot,0).Preparation;
        Check(push.Action == MatchMotion.Move.Dive && push.Target.Roll == -opposite.Target.Roll &&
              push.Target.Left.Arm == opposite.Target.Right.Arm &&
              push.Target.Left.Open == -opposite.Target.Right.Open,
              "reflected dive swaps the leading shoulder and knee");
        var contact = new Frame { Event = Moment.Saved, Tick = shot.Tick+1, EventTick = shot.Tick+1,
                                  Keeper=shot.Keeper, Ball=new Point(Keeper.ContactPlane,11.3f), Height=1 };
        var catchPose = KeeperPose.Sample(shot,contact,1);
        pose.InGoal(catchPose);
        Check(catchPose.Held && catchPose.Grip == 1 && pose.MatchLayer.Weight == 0 && pose.Local[14].X == 0 &&
              (catchPose.Ball-contact.Ball).Length < .0001f, "keeper catch restores exact shoulder plane and ball centre");
        pose.Outfield(run,run,.25f,0);
        float seek = pose.Local[2].X;
        pose.InGoal(KeeperPose.Sample(shot,contact,.45f));
        pose.Outfield(run,run,.25f,0);
        Check(seek == pose.Local[2].X && pose.MatchLayer.Action == MatchMotion.Move.Right,
              "out-of-order match and keeper seeks do not leak pose state");

        foreach (float aim in new[] {-1.75f,1.75f})
        {
            var save = new Session();
            save.Advance(Pitch.Step,new Controls(default,action:Kick.Shot,aim:aim));
            for (int i=0; i<40 && save.Live.Flying; i++) save.Advance(Pitch.Step,default);
            save.ToggleReplay();
            float lastLeft = 0, lastRight = 0, peak = 0, minimum = 180;
            for (int i=0; i<=12*(save.Live.Tick+5); ++i)
            {
                pose.InGoal(KeeperPose.Sample(save.From,save.To,save.Blend));
                float l = pose.Local[9].X, r = pose.Local[12].X;
                minimum = Math.Min(minimum,Math.Min(l,r));
                if (i > 0) peak = Math.Max(peak,Math.Max(Math.Abs(l-lastLeft),Math.Abs(r-lastRight)));
                lastLeft = l;
                lastRight = r;
                save.Advance(Pitch.Step/6,default); // half speed, 240 samples per simulated second
            }
            Check(save.Live.Event == Moment.Saved && minimum > 10 && peak < 7,
                  $"dive {aim}, no knee lock through contact, largest 240 Hz change {peak:F2} degrees");
        }

        foreach (var delivery in new[] { Kick.Pass, Kick.Cross })
        {
            var play = new Session();
            Run(play,1,new Controls(default,action:delivery,receiver:11));
            Run(play,3);
            float peak = 0, prior = 0, bend = 180;
            for (int i=0; i<=12; ++i)
            {
                pose.Outfield(play.From,play.To,i/12f,0);
                float current = pose.Local[12].X;
                if (i > 0) peak = Math.Max(peak,MathF.Abs(current-prior));
                bend = Math.Min(bend,current);
                prior = current;
            }
            Check(play.From.Tick == play.From.EventTick+2 && peak < 7 && bend > 10,
                  $"{delivery} knee stays flexed 100 to 150 ms after release, largest 240 Hz change {peak:F2} degrees");
        }

        var charged = new Session();
        Run(charged,4,new Controls(default,preparing:true));
        Run(charged,1,new Controls(default,action:Kick.Shot,aim:2.25f));
        float largest = 0, ankle = 0;
        for (int i=0; i<=12; ++i)
        {
            pose.Outfield(charged.From,charged.To,i/12f,0);
            float pitch = pose.Local[13].X;
            if (i > 0) largest = Math.Max(largest,MathF.Abs(pitch-ankle));
            ankle = pitch;
        }
        Check(charged.From.Backswing == 1 && largest < 13 && charged.To.EventTick == 5,
              $"full shot stays on tick five, largest 240 Hz ankle pitch change {largest:F2} degrees");

        // Check the whole upper body at 240 Hz, including the boundary
        // between a held shot and a replacement delivery, then re-seek it.
        foreach (var action in new[] { Kick.Pass, Kick.Cross, Kick.Shot })
        {
            float upper = 0, wrist = 0, lower = 0, joinDelta = 0;
            foreach (int hold in new[] {0,4})
            {
                var clip = new Session();
                Run(clip,hold,new Controls(default,preparing:true));
                pose.Outfield(clip.Live,clip.Live,1,0);
                var previous = (PlayerPose.Rotation[])pose.Local.Clone();
                for (int step=0; step<9; step++)
                {
                    Run(clip,1,step==0 ? new Controls(default,action:action,receiver:11,aim:1.75f) : default);
                    for (int m=0; m<=12; m++)
                    {
                        pose.Outfield(clip.From,clip.To,m/12f,0);
                        for (int joint=0; joint<=14; joint++)
                        {
                            var r = previous[joint];
                            var q = pose.Local[joint];
                            float delta = MathF.Max(MathF.Abs(q.X-r.X),MathF.Max(MathF.Abs(q.Y-r.Y),MathF.Abs(q.Z-r.Z)));
                            if (m==0) joinDelta = MathF.Max(joinDelta,delta);
                            if (joint==4 || joint==7) wrist = MathF.Max(wrist,delta);
                            else if (joint>=8 && joint<14) lower = MathF.Max(lower,delta);
                            else upper = MathF.Max(upper,delta);
                            previous[joint]=q;
                        }
                    }
                    pose.Outfield(run,run,0,0);
                    pose.Outfield(clip.From,clip.To,1,0);
                    if (!System.Linq.Enumerable.SequenceEqual(previous,pose.Local))
                        throw new Exception("Out-of-order seek changed release pose");
                }
            }
            Check(upper<10 && wrist<4 && lower<21 && joinDelta<.001f,
                $"{action} held and tap at 240 Hz, upper {upper:F3}, wrist {wrist:F3}, leg {lower:F3}, tick join {joinDelta:F4} degrees");
        }

        foreach (var delivery in new[] { Kick.Pass, Kick.Cross })
        {
            var play = new Session();
            Run(play,18,new Controls(new Point(1,-1),true));
            Run(play,1,new Controls(default,action:delivery,receiver:7));
            pose.Outfield(play.From,play.To,1,0);
            float last = pose.Yaw, peak = 0;
            for (int step=0; step<8; step++)
            {
                Run(play,1);
                for (int i=1; i<=6; i++)
                {
                    pose.Outfield(play.From,play.To,i/6f,0);
                    float delta = MathF.Abs(MathF.IEEERemainder(pose.Yaw-last,360));
                    peak = MathF.Max(peak,delta);
                    last = pose.Yaw;
                }
            }
            play.ToggleReplay();
            Run(play,54);
            pose.Outfield(play.From,play.To,play.Blend,0);
            Check(peak>1 && peak<4.2f && MathF.Abs(pose.Yaw-last)<.001f,
                $"running {delivery} to #7, peak turn {peak:F2} degrees at 120 Hz, replay matches");
        }

        // A block can end a pass in the first interval. Take the
        // final subframe too, even when the kick is no longer flying.
        int paths = 0, blocks = 0;
        float maxTurn = 0;
        foreach (var delivery in new[] { Kick.Pass, Kick.Cross })
        foreach (int receiver in new[] {7,10,11})
        for (int steps=0; steps<=20; steps++)
        for (int lane=-1; lane<=1; lane++)
        {
            if (steps==0 && lane!=0) continue;
            var play = new Session();
            Run(play,steps,new Controls(new Point(1,lane),true));
            Run(play,1,new Controls(default,action:delivery,receiver:receiver));
            if (!play.Live.Flying) throw new Exception("Lost pass fixture");
            paths++;
            pose.Outfield(play.From,play.To,1,0);
            float priorYaw = pose.Yaw;
            for (int tick=0; tick<8 && play.Live.Flying; tick++)
            {
                Run(play,1);
                if (play.Live.Event==Moment.Intercepted) blocks++;
                for (int i=1; i<=6; i++)
                {
                    pose.Outfield(play.From,play.To,i/6f,0);
                    float delta = MathF.Abs(MathF.IEEERemainder(pose.Yaw-priorYaw,360));
                    if (delta>(tick==0 ? 2.8f : 4.1f))
                        throw new Exception($"Turn jump {delivery} to {receiver}, run {steps}/{lane}, tick {tick}, {delta}");
                    maxTurn = MathF.Max(maxTurn,delta);
                    priorYaw = pose.Yaw;
                }
            }
        }
        Check(paths==366 && blocks>0,
              $"{paths} passing paths with {blocks} blocks, peak post-contact yaw {maxTurn:F2} degrees at 120 Hz");

        void SampleLayers()
        {
            pose.Outfield(run,run,.5f,0);
            pose.InGoal(KeeperPose.Sample(shot,contact,.5f));
        }
        for (int i=0; i<128; ++i) SampleLayers();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<1024; ++i) SampleLayers();
        Check(GC.GetAllocatedBytesForCurrentThread() == before,
              "warm cut and save sampling allocates no managed memory on the check runtime");
    }
}
