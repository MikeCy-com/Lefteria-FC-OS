using System;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    private static void CheckPlaySequence()
    {
        var s = new PlaySequence();
        var counts = new int[6];
        int time = 0, contacts = 0, step = 0;
        double previous = -1;
        bool advancing = true, cameras = true, timing = true;
        while (!s.Done && ++step < 300)
        {
            s.Step();
            if (s.Timed) time++;
            if (!s.Capture) continue;
            cameras &= s.Eye == (s.Stage == 1) && s.Game.Watching == (s.Stage >= 2);
            if (s.Game.Watching)
            {
                double position = s.Game.From.Tick + (s.Game.To.Tick - s.Game.From.Tick) * (double)s.Game.Blend;
                if (counts[s.Stage] != 0) advancing &= Math.Abs(position - previous - 1d/3) < .0001;
                previous = position;
                if (s.Index == s.Contact)
                {
                    contacts++;
                    timing &= s.Display.Event == (s.Stage == 5 ? Moment.Saved : s.Action) &&
                              s.Display.Tick == s.Display.EventTick;
                }
            }
            counts[s.Stage]++;
        }
        Check(s.Done && string.Join(",",counts) == "1,1,22,22,34,43", "Play check covers live TV, first person, pass, cross, charged shot and goalkeeper");
        Check(advancing && contacts == 4 && timing, "replays advance at 60 samples per second through the four marked contacts");
        Check(cameras && time == 61, "60 timing intervals separate from replay captures");
    }
}
