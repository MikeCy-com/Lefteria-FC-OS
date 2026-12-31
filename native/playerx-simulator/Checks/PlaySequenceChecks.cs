using System;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    private static void CheckPlaySequence()
    {
        var s = new PlaySequence();
        var counts = new int[PlaySequence.SceneCount];
        var pose = new PlayerPose();
        var takes = new FootballTakes(null,null,null);
        var custom = new PlayerPose();
        bool releases = true;
        int observed = 0;
        bool attribution = true, directions = true;
        int time = 0, contacts = 0, step = 0;
        int receiverFrames = 0, blocks = 0;
        float clear = 10;
        double previous = -1;
        bool advancing = true, cameras = true, timing = true;
        int captures = 0;
        while (!s.Done && ++step < PlaySequence.ImageCount + 128)
        {
            s.Step();
            if (s.Timed) time++;
            if (!s.Capture) continue;
            captures++;
            cameras &= s.Eye == (s.Stage == 1) && s.Game.Watching == (s.Stage >= 2);
            if (s.Game.Watching)
            {
                var game = s.Game;
                if (s.IsKeeper) pose.InGoal(KeeperPose.Sample(game.From,game.To,game.Blend));
                else pose.Outfield(game.From,game.To,game.Blend,s.Actor);
                var motion = pose.MatchLayer;
                if (s.FollowReceiver)
                {
                    // Bound obstruction by the other outfield players in
                    // plan view, also covering the camera end of each ray.
                    Point Position(int i) => game.From.Position(i)*(1-game.Blend)+game.To.Position(i)*game.Blend;
                    Point camera = Position(s.Actor)+s.ReceiverOffset;
                    Point ball = game.From.Ball*(1-game.Blend)+game.To.Ball*game.Blend;
                    foreach (Point focus in new[] { Position(s.Actor),ball })
                    {
                        Point ray = focus-camera;
                        for (int i=0; i<Pitch.Count; i++)
                        {
                            if (i == s.Actor) continue;
                            Point relative = Position(i)-camera;
                            float depth = Point.Dot(relative,ray.Unit);
                            // The defender intercepts at the end of the return.
                            // A nearby root beyond the ball cannot obscure it.
                            if (s.IsTurnPass && s.Index > s.Contact && i >= Pitch.Attackers &&
                                (Position(i)-focus).Length < 1 && depth >= ray.Length)
                            {
                                ++blocks;
                                continue;
                            }
                            Point nearest = ray.Unit*Math.Clamp(depth,0,ray.Length);
                            clear = Math.Min(clear,(relative-nearest).Length);
                        }
                    }
                    receiverFrames++;
                }
                bool measured = s.Source(takes,motion).StartsWith("SkillCorner ",StringComparison.Ordinal);
                attribution &= measured == (motion.Weight > 0);
                if (motion.Action == s.Expected(takes) && motion.Action != MatchMotion.Move.None && motion.Weight >= .5f &&
                    (!s.IsReception || (s.Index == s.Contact && !motion.Preparing)))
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
                    if (s.IsPivot)
                        directions &= s.Display.Pivot.Tick == 8 && s.Display.Pivot.PlantTick == 8 &&
                                      s.Display.Pivot.Side == (s.Stage == 15 ? -1 : 1) &&
                                      motion.Action == s.Expected(takes) && motion.Weight > .99f;
                    if (s.IsReception)
                        directions &= s.Actor == s.Display.Controlled && s.Display.Reception.Confirmed &&
                                      s.Display.Reception.Foot == (s.Stage == 12 ? -1 : 1) &&
                                      motion.Mirrored == (s.Stage == 14) && motion.Weight > .99f;
                    if (s.IsKeeper) attribution &= !measured && s.Source(takes,motion) == "Procedural goalkeeper";
                    if (s.IsTurnPass)
                        directions &= s.Display.TurningRelease && s.Actor == s.Display.Controlled &&
                                      Pitch.Number(s.Actor) == 7 && s.Display.TurnTouch.Length > .55f;
                    if ((s.Stage >= 2 && s.Stage <= 4) || s.IsTurnPass)
                    {
                        // Feed the same base samples through the private path.
                        // Only the stock path should add the match shoulders.
                        var samples = new CapturedMotion.Pose[21];
                        for (int i=0; i<samples.Length; i++)
                            samples[i] = CapturedMotion.Strike((i-8)/40f,s.Action);
                        var clip = new FootballTakes.Take("test override",samples);
                        custom.Takes = new FootballTakes(clip,clip,clip);
                        custom.Outfield(game.From,game.To,game.Blend,s.Actor);
                        releases &= motion.Action == s.Expected(takes) && motion.Weight > .99f &&
                                    s.Source(takes,motion).Contains(takes.Source(s.Action)) &&
                                    custom.MatchLayer.Weight == 0 && s.Expected(custom.Takes) == MatchMotion.Move.None &&
                                    s.Source(custom.Takes,custom.MatchLayer) == clip.Source &&
                                    Math.Abs(custom.Local[14].Y-pose.Local[14].Y) > .1f;
                        for (int i=8; i<14; ++i) releases &= custom.Local[i].Equals(pose.Local[i]);
                    }
                }
            }
            counts[s.Stage]++;
        }
        Check(s.Done && string.Join(",",counts) == "1,1,22,22,34,43,31,31,31,31,43,55,37,37,37,58,58,31" &&
              captures == PlaySequence.ImageCount, "Play check covers eighteen views with 603 captures");
        Check(advancing && contacts == 16 && timing && contacts == PlaySequence.ReplayCount, "replays advance at 60 samples per second through sixteen marked actions");
        Check(receiverFrames == 142 && clear > 1 && blocks > 0,
              $"receiver and ball sightlines clear by {clear:F3} m with the intercepting defender beyond the ball");
        Check(observed == (1 << PlaySequence.SceneCount)-4 && directions, "all sixteen replays mark the correct players, controls, braking turns and return pass");
        Check(attribution, "review sources follow the applied pose and stop crediting match channels at keeper contact");
        Check(releases, "match arms and trunk respect private overrides and preserve all six leg rotations at release");
        Check(cameras && time == 61, "60 timing intervals separate from replay captures");
    }
}
