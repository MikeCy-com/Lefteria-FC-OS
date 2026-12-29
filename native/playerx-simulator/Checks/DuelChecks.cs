using System;
using System.Linq;
using System.Numerics;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    private static Session PlayDuel(int hz, bool cut, out float bump)
    {
        var s = new Session();
        bump = 0;
        // Hold Shift+W+D for .6 s, then Shift+W. A full-deflection pad
        // produces the same pitch-space commands. Tap for just one input frame.
        for (int k = 0; k < 2 * hz; k++)
        {
            int change = 3 * hz / 5;
            Point direction = k < change ? new Point(1, -1) : new Point(0, -1);
            s.Advance(1f / hz, new Controls(direction, true, cut: cut && k == change));
            Frame f = s.Live;
            bump = Math.Max(bump, f.DuelAt(0).Bump.Length);
            if ((f.Ball - s.From.Ball).Length > .72f && !f.Finished) throw new Exception("Jumping dribble");
            if (f.Velocity(0).Length > 7.501f) throw new Exception("Speed boost");
            CheckSpacing(f);
        }
        return s;
    }

    private static void CheckSpacing(Frame f)
    {
        for (int i = 0; i < Pitch.Count; i++)
        {
            Point a = f.Position(i);
            if (!a.Equals(a.OnPitch) || !float.IsFinite(a.X + a.Y)) throw new Exception("Invalid player location");
            for (int j = i + 1; j <= Pitch.Count; j++)
            {
                Point b = j == Pitch.Count ? new Point(Keeper.Line, f.Keeper.Y) : f.Position(j);
                if ((a - b).Length + .001f < Build.For(i).Radius + Build.For(j).Radius)
                    throw new Exception($"Body penetration {i} {j} at {f.Tick}");
            }
        }
    }

    private static void CheckDuels()
    {
        Session evasion = PlayDuel(30, true, out float push);
        Session lost = PlayDuel(30, false, out _);
        Frame runner = evasion.Live, hit = lost.Live;
        Check(runner.CanKick && runner.Tick == 40 && runner.Controlled == 0 && push > .45f,
              "well-timed change of foot survives shoulder contact");
        Check(hit.Event == Moment.Intercepted && hit.Tackler == 4 && hit.Controlled == -1 &&
              hit.DuelAt(4).Lunging && !hit.CanKick, "same run without the feint loses to number 2");
        Check(lost.To.DuelAt(4).Reach == 0 && !lost.To.Ball.Equals(hit.Ball) && lost.To.EventTick == hit.Tick,
              "tackle pokes the ball and recovers without a second event");
        foreach (int hz in new[] { 60, 90, 120, 240 })
        {
            var escaped = PlayDuel(hz, true, out float force).Live;
            var taken = PlayDuel(hz, false, out _).Live;
            Check(force == push && escaped.Ball.Equals(runner.Ball) && taken.Tackler == hit.Tackler &&
                  taken.Tick == hit.Tick && taken.Ball.Equals(hit.Ball) &&
                  Enumerable.Range(0, Pitch.Count).All(i => escaped.Position(i).Equals(runner.Position(i)) &&
                    escaped.DuelAt(i).Equals(runner.DuelAt(i)) && escaped.Heading(i).Equals(runner.Heading(i))),
                  $"same escape, contact and interception at 30 and {hz} Hz");
        }

        evasion.ToggleReplay();
        Run(evasion, 28);
        Frame dummy = evasion.From;
        Run(evasion, 6);
        Frame exit = evasion.From;
        Check(dummy.DuelAt(0).Shift * exit.DuelAt(0).Shift < 0 && exit.DuelAt(4).Lunging &&
              exit.DuelAt(4).Bearing.Equals(evasion.To.DuelAt(4).Bearing), "weight transfers opposite the dummy against a committed tackle");
        var pose = new PlayerPose();
        pose.Outfield(exit, exit, 1, 0);
        Check(pose.Local[14].Y != 0 && pose.Local[0].Y != pose.Local[14].Y,
              "chest and hips counter-rotate in replay");
        Run(evasion, 50, new Controls(default, cut: true));
        Check(evasion.Progress == 1 && evasion.Live == runner && evasion.To.DuelAt(0).CutTick == 0,
              "cut finishes and replay input leaves the live ball alone");
        lost.ToggleReplay();
        Run(lost, 2 * hit.Tick);
        Check(lost.From == hit && (hit.Ball - Duels.Boot(hit, 4)).Length < .31f, "recorded foot is at the ball on interception");

        var turn = new Session();
        Run(turn, 1, new Controls(default, action: Kick.Pass, receiver: 10));
        Check(Point.Dot(turn.From.Heading(0), turn.Live.Heading(0)) > .84f, "a pass behind the body does not snap the player around");

        var tap = new Session();
        tap.Advance(.009f, new Controls(default, cut: true));
        tap.Interrupt();
        Run(tap, 3, new Controls(default, cut: true));
        Run(tap, 2);
        Check(tap.Live.Tick == 0 && !tap.WaitingForNeutral, "focus loss clears queued feint and requires neutral");
        tap.Advance(.008f, new Controls(new Point(0, 1), cut: true));
        Run(tap, 1);
        Check(tap.Live.DuelAt(0).CutTick == 1 && tap.Live.DuelAt(0).Side == 1, "short right tap starts once");
        Run(tap, 1, new Controls(default, action: Kick.Pass, receiver: 11));
        Check(tap.Live.Flying && tap.Live.DuelAt(0).CutTick == 0, "pass releases from the current foot and cancels the cut");
        tap.Reset();
        Check(tap.Live.DuelAt(0).Equals(default(Duel)) && tap.Live.Tackler == -1, "restart clears duel state");

        Frame previous = new Frame(), next = new Frame();
        var drill = new Practice();
        drill.Place(previous);
        drill.Place(next);
        next.Positions[0] = next.Positions[1] = new Point(.45f, .45f);
        next.Positions[2] = new Point(Pitch.GoalLine - .55f, next.Keeper.Y);
        Duels.Separate(previous, next);
        CheckSpacing(next);
        Check(next.CanKick && next.Tackler < 0, "coincident players at a corner and a pinned attacker separate without stealing");

        // A body near the ball, a missed extension, or a foot behind the
        // ball carrier's planted leg is insufficient. Sweep through both ticks.
        drill.Place(previous);
        drill.Place(next);
        foreach (Frame f in new[] { previous, next })
        {
            f.Positions[4] = new Point(16.12f, 10.5f);
            f.Ball = new Point(15.83f, 10.5f);
        }
        Duels.Challenge(previous, next);
        Check(next.CanKick, "proximity alone gives no tackle");
        foreach (Frame f in new[] { previous, next })
        {
            f.Duels[4] = new Duel { TackleTick = 5, Foot = 1, Bearing = new Point(-1, 0) };
            f.Ball = new Point(15.35f, 10.38f);
        }
        Duels.Challenge(previous, next);
        Check(next.CanKick, "cannot poke through the carrier");
        previous.Positions[0] = next.Positions[0] = new Point(15.46f, 10.92f);
        previous.Ball = new Point(15.55f, 10);
        next.Ball = new Point(15.55f, 10.8f);
        Duels.Challenge(previous, next);
        Check(next.Tackler == 4 && next.Ball.Y < 10.38f, "swept boot detects a between-frame contact");
    }

    private static void CheckNet()
    {
        var s = new Session();
        var goal = KickAndWait(s, Kick.Shot, aim: 2.25f);
        var net = goal.Net;
        Check(goal.Event == Moment.Goal && net.Active && net.Normal == Vector3.UnitX &&
              net.Arrival > 0 && Math.Abs(net.Impact.X - GoalNet.Back) < .001f, "a goal travels on to the rear net");
        float peak = net.Arrival + .062f;
        Vector3 p = net.Impact;
        Vector3 peg = new Vector3(GoalNet.Back, 0, p.Z);
        Vector3 far = new Vector3(GoalNet.Back, p.Y, GoalNet.Left + .5f);
        Check(net.Displace(p, net.Arrival) == p && net.Displace(peg, peak) == peg &&
              net.Displace(far, peak) == far && net.Displace(p, peak).X > p.X + .24f,
              "local impulse reaches the pocket first and leaves pegs fixed");
        Check(net.Displace(p, GoalNet.Duration) == p && net.Ball(peak).X < net.Displace(p, peak).X &&
              net.Ball(GoalNet.Duration).Y == Pitch.Radius, "ball drops inside the net and the net settles");
        Run(s, 3);
        float at = s.NetTime;
        var wave = net.Displace(p, at);
        var ball = net.Ball(at);
        var joint = s.From.Position(4);
        s.ToggleReplay();
        Check(s.NetTime == 0 && s.From.Tick == 0, "no early net reaction in replay");
        Run(s, (goal.Tick + 2) * 2);
        Check(s.NetTime == at && s.From.Position(4).Equals(joint) && net.Displace(p, s.NetTime) == wave &&
              net.Ball(s.NetTime) == ball, "live and replay reproduce the same ball, bodies and cords");
        Run(s, 100);
        Check(s.Progress == 1 && s.NetTime == GoalNet.Duration && s.Live == goal, "half-speed replay includes the settled net");
        s.ToggleReplay();
        Check(s.NetTime == at, "return resumes the frozen live pocket");
        Run(s, 1);
        Run(s, 50, new Controls(default, action: Kick.Shot, cut: true));
        Check(s.Live == goal && s.NetTime == GoalNet.Duration && s.To.EventTick == goal.Tick,
              "a single result survives post-goal inputs");
        s.Reset();
        Check(!s.Live.Net.Active && s.NetTime == 0 && !s.CanWatch, "reset removes the impact and follow-through");
        foreach (float aim in new[] { 0f, 4f, -1.75f, -2.25f / MathF.Sqrt(2) })
        {
            var miss = KickAndWait(new Session(), Kick.Shot, aim: aim);
            Check(!miss.Net.Active && miss.Event != Moment.Goal, $"{miss.Event} leaves the cords still");
        }
        var across = new Session();
        KickAndWait(across, Kick.Pass, receiver: 11);
        var side = KickAndWait(across, Kick.Shot, aim: 2.25f).Net;
        Check(side.Normal == Vector3.UnitZ && MathF.Abs(side.Impact.Z - GoalNet.Right) < .001f &&
              side.Displace(side.Impact, side.Arrival + .06f).Z > GoalNet.Right, "the angled finish hits the side panel first");
        var high = new GoalNet(new Frame { Ball = new Point(31, 10), Height = 1.6f },
                               new Frame { Ball = new Point(31.84f, 10), Height = 1.91f });
        Check(high.Normal == Vector3.UnitY && high.Displace(high.Impact, high.Arrival + .05f).Y > Pitch.Crossbar,
              "rising ball stretches the roof");
        foreach (var panel in new[] { net, side, high })
        {
            float minimum = float.PositiveInfinity;
            for (float time = panel.Arrival; time < GoalNet.Duration; time += .002f)
            {
                Vector3 atBall = panel.Ball(time);
                Vector3 contact = atBall + panel.Normal * Vector3.Dot(panel.Impact - atBall, panel.Normal);
                float gap = Vector3.Dot(panel.Displace(contact, time) - atBall, panel.Normal);
                minimum = Math.Min(minimum, Math.Min(gap, atBall.Y));
            }
            Check(minimum >= Pitch.Radius - .00001f && float.IsFinite(minimum), $"contained on {panel.Normal} through stretch, recoil and bounce");
        }
    }

    private static void CheckBuilds()
    {
        var prints = new System.Collections.Generic.HashSet<string>();
        for (int i = 0; i <= Pitch.Count; i++)
        {
            int number = i == Pitch.Count ? 1 : Pitch.Number(i);
            int size = ShirtPrint.Size;
            string face = new string(Enumerable.Range(0, size * size)
                .Select(p => ShirtPrint.Ink(number, p % size, p / size) ? '1' : '0').ToArray());
            if (!face.Contains('1') || !prints.Add(face)) throw new Exception("Missing or repeated shirt");
        }
        Check(prints.Count == 8, "eight distinct jersey numbers");
        foreach (string name in new[] { "player-mesh", "player-mesh-low" })
        {
            var mesh = ReadMesh(name);
            var data = new FootballerData.Decoded(mesh);
            Anatomy.SplitSpine(data, mesh.positionScale);
            int blended = 0;
            for (int i = 0; i < mesh.vertexCount; i++)
            {
                int sum = 0;
                bool lower = false, upper = false;
                for (int w = 4 * i; w < 4 * i + 4; w++)
                {
                    if (data.Bones[w] > Anatomy.Spine) throw new Exception("Bad skin index");
                    sum += data.Weights[w];
                    if (data.Weights[w] == 0) continue;
                    lower |= data.Bones[w] == 0;
                    upper |= data.Bones[w] == Anatomy.Spine;
                }
                if (sum != 255) throw new Exception("Bad skin weights");
                if (lower && upper) blended++;
            }
            Check(blended > 0, $"spine weights split continuously with all skin weights preserved on {name}");
            float firstWidth = 0;
            float sole = Enumerable.Range(0, mesh.vertexCount).Min(i => data.Positions[3 * i + 1]) / (float)mesh.positionScale;
            for (int m = 0; m < Build.Count; m++)
            {
                Build build = Build.At(m);
                var bones = Anatomy.Skeleton(mesh, build);
                float width = 0, feet = 10;
                for (int i = 0; i < mesh.vertexCount; i++)
                {
                    Anatomy.Shape(data, mesh.positionScale, i, build, out var v, out var n);
                    if (!float.IsFinite(v.X + v.Y + v.Z) || !(Math.Abs(n.Length() - 1) < .001f))
                        throw new Exception("Bad shaped vertex");
                    feet = Math.Min(feet, v.Y);
                    if (data.Surface[i] == 2) width = Math.Max(width, v.X);
                }
                if (m == 0) firstWidth = width;
                Check(bones.Length == 15 && bones[2].parent == Anatomy.Spine && bones[2].position[0] == -bones[5].position[0] &&
                      feet == sole && feet < .001f && (m == 0 || width < firstWidth), $"{name} build {m} shapes the torso, keeps sole height and symmetric shoulders");
            }
        }
    }
}
