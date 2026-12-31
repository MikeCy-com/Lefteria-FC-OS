using System;
using System.Collections.Generic;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    static void CheckHumanoidMotion()
    {
        var shapes = new HashSet<(float,float)>();
        bool range = true;
        foreach (bool away in new[] { false, true })
        for (int n = 1; n <= 11; ++n)
        {
            var size = HumanoidMotion.Dimensions(n,away);
            range &= size.height >= .96f && size.height <= 1.04f && size.width >= .96f && size.width <= 1.04f &&
                     size == HumanoidMotion.Dimensions(n,away);
            shapes.Add(size);
        }
        Check(shapes.Count == 22 && range,"22 reproducible, distinct kit builds stay inside the 4% range");
        float last = 1;
        bool unload = true;
        for (int i = -10; i <= 105; ++i)
        {
            float w = HumanoidMotion.Plant(.001f*i);
            unload &= w >= 0 && w <= last && last-w < .03f;
            last = w;
        }
        Check(unload && last == 0 && HumanoidMotion.Plant(.01f) == 1,"boots settle near turf and release on a swing");
        var s = new Session();
        var home = s.Live;
        var start = new HumanoidMotion(home,0);
        Check(start.Feet == 1 && start.Right == 0 && start.Forward == 0 && new HumanoidMotion(home,1).Feet == 0,
            "only the nearby ball requests the measured receiving pose at kickoff");
        var sample = new Frame();
        sample.Headings[0] = new Point(0,1);
        sample.Velocities[0] = new Point(-3,4);
        sample.Duels[0].Lean = -.55f;
        sample.Phases[0] = 4*MathF.PI;
        var pose = new HumanoidMotion(sample,0);
        Check(pose.Forward == 4 && pose.Right == 3 && pose.Cycle == 2 && Math.Abs(pose.Lean + 4.4f) < .001f,
            "Mecanim local velocity, signed lean and normalized stride use the displayed player heading");
        var frames = new List<HumanoidMotion>();
        frames.Add(start);
        for (int i = 0; i < 10; ++i)
        {
            Run(s,1,new Controls(new Point(1,-1),true));
            frames.Add(new HumanoidMotion(s.Live,0));
        }
        Run(s,1,new Controls(default,action:Kick.Pass,receiver:11));
        var release = new HumanoidMotion(s.Live,0);
        Check(s.Live.Flying && release.Feet == 1 && release.Arms == 1,"release follows the measured boot and balancing hand");
        s.ToggleReplay();
        bool replay = true;
        for (int i = 0; i < frames.Count; ++i)
        {
            var display = new HumanoidMotion(s.From,0);
            replay &= display.Equals(frames[i]);
            s.Advance(0,default);
            replay &= display.Equals(new HumanoidMotion(s.From,0));
            s.Advance(2*Pitch.Step,default);
        }
        Check(replay,"Mecanim targets replay identically with a pause on every recorded tick");
    }
}
