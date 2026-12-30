using System;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    private static void CheckPlaySequence()
    {
        var s = new PlaySequence();
        var counts = new int[11];
        var pose = new PlayerPose();
        var takes = new FootballTakes(null,null,null);
        int observed = 0;
        bool attribution = true, directions = true;
        int time = 0, contacts = 0, step = 0;
        double previous = -1;
        bool advancing = true, cameras = true, timing = true;
        while (!s.Done && ++step < 500)
        {
            s.Step();
            if (s.Timed) time++;
            if (!s.Capture) continue;
            cameras &= s.Eye == (s.Stage == 1) && s.Game.Watching == (s.Stage >= 2);
            if (s.Game.Watching)
            {
                var game = s.Game;
                if (s.IsKeeper) pose.InGoal(KeeperPose.Sample(game.From,game.To,game.Blend));
                else pose.Outfield(game.From,game.To,game.Blend,s.Actor);
                var motion = pose.MatchLayer;
                bool measured = s.Source(takes,motion).StartsWith("SkillCorner ",StringComparison.Ordinal);
                attribution &= measured == (motion.Weight > 0);
                if (motion.Action == s.Expected && motion.Action != MatchMotion.Move.None && motion.Weight >= .5f)
                    observed |= 1 << s.Stage;
                double position = s.Game.From.Tick + (s.Game.To.Tick - s.Game.From.Tick) * (double)s.Game.Blend;
                if (counts[s.Stage] != 0) advancing &= Math.Abs(position - previous - 1d/3) < .0001;
                previous = position;
                if (s.Index == s.Contact)
                {
                    contacts++;
                    timing &= s.Display.Event == (s.IsKeeper ? Moment.Saved : s.Action) &&
                              (s.Action == Moment.Running || s.Display.Tick == s.Display.EventTick);
                    if (s.Stage == 7 || s.Stage == 8)
                        directions &= s.Display.DuelAt(s.Actor).CutTick == 5 &&
                                      s.Display.DuelAt(s.Actor).Side == (s.Stage == 7 ? -1 : 1);
                    if (s.Stage == 9) directions &= s.Display.Tackler == s.Actor;
                    if (s.IsKeeper) attribution &= !measured && s.Source(takes,motion) == "Procedural goalkeeper";
                }
            }
            counts[s.Stage]++;
        }
        Check(s.Done && string.Join(",",counts) == "1,1,22,22,34,43,31,31,31,31,43", "Play check covers eleven views with 290 captures");
        Check(advancing && contacts == 9 && timing, "replays advance at 60 samples per second through nine marked actions");
        Check(observed == (63 << 5) && directions, "both saves, ball carry, both transfers and the actual tackler receive their match movement");
        Check(attribution, "review sources follow the applied pose and stop crediting match channels at keeper contact");
        Check(cameras && time == 61, "60 timing intervals separate from replay captures");
    }
}
