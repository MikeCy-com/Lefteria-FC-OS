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
