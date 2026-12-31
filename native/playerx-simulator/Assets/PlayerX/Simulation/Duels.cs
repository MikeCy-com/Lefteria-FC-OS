using System;

namespace PlayerX.Simulation
{
    // One profile drives the silhouette, reach and resistance to contact.
    public readonly struct Build
    {
        public readonly float Scale, Shoulder, Chest, Waist, Muscle, Mass, Radius;
        private Build(float scale, float shoulder, float chest, float waist, float muscle, float mass)
        {
            Scale = scale;
            Shoulder = shoulder;
            Chest = chest;
            Waist = waist;
            Muscle = muscle;
            Mass = mass;
            Radius = (.216f + shoulder + .07f * muscle) * scale;
        }

        private static readonly Build[] Profiles = {
            new Build(1.025f, .018f, 1.10f, .97f, 1.12f, 83),
            new Build(.965f, .002f, 1.03f, .92f, 1.04f, 68),
            new Build(1f, .011f, 1.07f, .94f, 1.09f, 76),
            new Build(1.055f, .014f, 1.08f, .96f, 1.06f, 86)
        };
        private static readonly int[] Index = { 0, 1, 2, 1, 2, 0, 1, 3 };
        public static int Count => Profiles.Length;
        public static Build At(int profile) => Profiles[profile];
        public static int Profile(int slot) => Index[slot];
        public static Build For(int slot) => Profiles[Profile(slot)];
    }

    // Recorded alongside each stride. Signs are relative to the player's right.
    public struct Duel
    {
        public int CutTick { get; internal set; }
        public int Side { get; internal set; }
        public float Lean { get; internal set; }
        public Point Bump { get; internal set; }
        public int TackleTick { get; internal set; }
        public Point Bearing { get; internal set; }
        public int Foot { get; internal set; }
        internal Point Exit;
        public float Shift => CutTick switch {
            1 => -.52f, 2 => -.86f, 3 => -.28f, 4 => .56f, 5 => 1,
            6 => .92f, 7 => .71f, 8 => .42f, 9 => .17f, _ => 0
        } * Side;
        public float Reach => TackleTick switch {
            2 => .18f, 3 => .58f, 4 => .93f, 5 => 1f, 6 => .84f, 7 => .49f, 8 => .16f, _ => 0
        };
        public bool Lunging => TackleTick >= 1 && TackleTick <= 8;
    }

    internal static class Duels
    {
        private static Point Right(Point forward) => new Point(-forward.Y, forward.X);
        internal static Point Turn(Point facing, Point target, float limit)
        {
            float angle = MathF.Atan2(Point.Dot(Right(facing), target), Point.Dot(facing, target));
            float step = Math.Clamp(angle, -limit, limit);
            return facing * MathF.Cos(step) + Right(facing) * MathF.Sin(step);
        }

        internal static Point Steer(Frame last, Frame f, int i, Controls input, Point desired)
        {
            Duel d = last.DuelAt(i);
            Point facing = last.Heading(i), velocity = last.Velocity(i);
            d.Bump *= .68f;
            d.Lean *= .69f;
            if (d.CutTick != 0 && (++d.CutTick > 15 || !f.CanKick || f.Controlled != i))
            {
                d.CutTick = 0;
                d.Exit = default;
            }
            if (d.TackleTick != 0 && ++d.TackleTick > 18)
            {
                d.TackleTick = d.Foot = 0;
                d.Bearing = default;
            }
            if (f.CanKick && i == f.Controlled)
            {
                if (input.Cut && !input.Preparing && d.CutTick == 0)
                {
                    float across = Point.Dot(Right(facing), input.Move);
                    d.Side = MathF.Abs(across) > .18f ? Math.Sign(across) : FreeSide(last, i, facing);
                    d.CutTick = 1;
                    d.Exit = MathF.Abs(across) > .55f ? input.Move.Unit :
                        facing * .60f + Right(facing) * (.80f * d.Side);
                }
                // Load the supporting leg, sell the dummy, then accelerate out.
                if (d.CutTick == 1 || d.CutTick == 2) desired = facing * 1.2f - Right(facing) * d.Side;
                else if (d.CutTick >= 3 && d.CutTick <= 8)
                    desired = d.Exit * (input.Sprint ? 6.7f : 4.5f);
            }
            else if (i >= Pitch.Attackers)
            {
                Point ball = last.Ball - last.Position(i);
                if (d.TackleTick == 0 && last.CanKick && f.CanKick && f.Event != Moment.Ready &&
                    last.Height < .35f && Point.Dot(facing, ball.Unit) > .38f)
                {
                    Point run = last.Velocity(last.Controlled);
                    float closing = Point.Dot(velocity - run, ball.Unit);
                    if (ball.Length <= 1.09f + Math.Clamp(closing * .115f, 0, 1.1f))
                    {
                        // Commit to this line. A cut after the plant can beat the foot.
                        Point aim = ball + run * .07f;
                        d.Foot = Point.Dot(Right(facing), aim) < 0 ? -1 : 1;
                        d.Bearing = Turn(facing, aim, .82f);
                        d.TackleTick = 1;
                    }
                }
                if (d.Lunging) desired = d.Bearing * (d.TackleTick <= 4 ? 3.25f : .45f);
                else if (d.TackleTick > 8 && d.TackleTick <= 13) desired *= .38f;
            }
            float brake = Math.Clamp(-Point.Dot(velocity.Unit, desired.Unit), 0, 1);
            float acceleration = d.CutTick >= 1 && d.CutTick <= 8 ? 23 : d.Lunging ? 19 : 14 + 5 * brake;
            Point change = (desired - velocity).Limit(acceleration * Pitch.Step);
            d.Lean = Math.Clamp(d.Lean + Point.Dot(change, Right(facing)) * .39f, -1, 1);
            f.Duels[i] = d;
            return velocity + change;
        }

        private static int FreeSide(Frame last, int i, Point facing)
        {
            Point right = Right(facing);
            float space = 0;
            for (int j = Pitch.Attackers; j < Pitch.Count; j++)
            {
                Point offset = last.Position(j) - last.Position(i);
                space -= Point.Dot(right, offset.Unit) / Math.Max(.25f, Point.Dot(offset, offset));
            }
            int side = space < 0 ? -1 : 1;
            Point exit = last.Position(i) + right * (side * 1.8f);
            return (exit - exit.OnPitch).Length > .4f ? -side : side;
        }

        // Project only the overlapping normal. A sliding shoulder keeps its
        // tangential speed. Distribute by inverse mass and respect touchlines.
        internal static void Separate(Frame last, Frame f)
        {
            Point keeper = new Point(Keeper.Line, f.Keeper.Y);
            for (int pass = 0; pass < 24; pass++)
            {
                bool moved = false;
                for (int i = 0; i < Pitch.Count; i++)
                for (int j = i + 1; j <= Pitch.Count; j++)
                {
                    bool fixedKeeper = j == Pitch.Count;
                    Point a = f.Position(i), b = fixedKeeper ? keeper : f.Position(j);
                    Build left = Build.For(i), right = Build.For(j);
                    float radius = left.Radius + right.Radius;
                    Point axis = b - a;
                    float length = axis.Length;
                    if (length >= radius - .00001f) continue;
                    Point n = length > .0001f ? axis.Unit : new Point(1, 0);
                    float depth = radius - length;
                    float share = fixedKeeper ? 1 : right.Mass / (left.Mass + right.Mass);
                    Point p = (a - n * (depth * share)).OnPitch;
                    Point q = fixedKeeper ? b : (b + n * (depth - Point.Dot(a - p, n))).OnPitch;
                    float remaining = radius - Point.Dot(q - p, n);
                    f.Positions[i] = (p - n * Math.Max(0, remaining)).OnPitch;
                    if (!fixedKeeper) f.Positions[j] = q;
                    else
                    {
                        // The fixed keeper cannot be pushed through the line.
                        // A runner pinned against the end must slide sideways.
                        Point at = f.Position(i);
                        if ((at - b).Length < radius - .00001f)
                        {
                            float dx = at.X - b.X;
                            float dy = MathF.Sqrt(Math.Max(0, radius * radius - dx * dx));
                            f.Positions[i] = new Point(at.X, b.Y + (a.Y < b.Y ? -dy : dy));
                        }
                    }
                    if (pass == 0)
                    {
                        float shock = Math.Min(1, depth / .24f);
                        f.Duels[i].Bump = (f.Duels[i].Bump - n * (shock * share * 1.8f)).Limit(1);
                        if (!fixedKeeper)
                            f.Duels[j].Bump = (f.Duels[j].Bump + n * (shock * (1 - share) * 1.8f)).Limit(1);
                    }
                    moved = true;
                }
                if (!moved) break;
            }
            for (int i = 0; i < Pitch.Count; i++)
            {
                Point v = ((f.Position(i) - last.Position(i)) * (1 / Pitch.Step)).Limit(7.5f);
                f.Velocities[i] = v;
                float frequency = v.Length < .08f ? 0 : Pitch.StrideHz(v.Length);
                f.Phases[i] = last.Phase(i) + frequency * 6.283185f * Pitch.Step;
                var d = f.DuelAt(i);
                Point look = d.Lunging ? d.Bearing : v;
                f.Headings[i] = look.Length > .1f ? Turn(last.Heading(i), look, d.Lunging ? .43f : .35f) : last.Heading(i);
            }
        }

        internal static Point Touch(Frame last, Frame f)
        {
            int i = f.Controlled;
            Duel d = f.DuelAt(i);
            float pace = Math.Min(1, f.Velocity(i).Length / 6);
            float stride = MathF.Cos(f.Phase(i));
            float shift = d.Shift;
            float lead = .42f + pace * (.13f + .16f * stride) * (1 - MathF.Abs(shift));
            float across = pace * (.09f - .07f * stride) * (1 - MathF.Abs(shift)) + shift * .32f;
            Point forward = f.Heading(i);
            Point wanted = forward * lead + Right(forward) * across;
            // Limit the sweep around the support leg, including a full reversal.
            Point previous = last.Ball - last.Position(i);
            Point axis = previous.Length < .05f ? forward : previous.Unit;
            Point touch = f.Position(i) + Turn(axis, wanted, .54f) * Math.Clamp(wanted.Length,
                Math.Max(.18f, previous.Length - .17f), previous.Length + .18f);
            return new Point(Math.Clamp(touch.X, Pitch.Radius, Pitch.GoalLine - Pitch.Radius),
                             Math.Clamp(touch.Y, Pitch.Radius, Pitch.Width - Pitch.Radius));
        }

        internal static Point Boot(Frame frame, int i)
        {
            var d = frame.DuelAt(i);
            Point head = frame.Heading(i);
            return frame.Position(i) + (head * (.11f + d.Reach * .46f) +
                Right(head) * (d.Foot * .12f)) * Build.For(i).Scale;
        }

        internal static void Challenge(Frame last, Frame f)
        {
            float first = float.PositiveInfinity;
            int tackler = -1;
            for (int i = Pitch.Attackers; i < Pitch.Count; i++)
            {
                Duel d = f.DuelAt(i);
                if (d.TackleTick < 3 || d.TackleTick > 7) continue;
                Point start = last.Ball - Boot(last, i);
                Point delta = f.Ball - Boot(f, i) - start;
                float t = Rebound.Contact(start, delta, last.Height, f.Height, .29f, .235f);
                if (t >= first) continue;
                Point body = last.Position(f.Controlled) * (1 - t) + f.Position(f.Controlled) * t;
                Point defender = last.Position(i) * (1 - t) + f.Position(i) * t;
                Point target = last.Ball * (1 - t) + f.Ball * t;
                // The reaching boot cannot go through the shielding leg.
                Point line = target - defender, centre = body - defender;
                float u = Math.Clamp(Point.Dot(centre, line) / Math.Max(.001f, Point.Dot(line, line)), 0, 1);
                if ((centre - line * u).Length < .25f) continue;
                first = t;
                tackler = i;
            }
            if (tackler < 0) return;
            f.Ball = last.Ball + (f.Ball - last.Ball) * first;
            f.Height = last.Height + first * (f.Height - last.Height);
            f.Controlled = -1;
            f.Tackler = tackler;
            f.Mark(Moment.Intercepted);
        }
    }
}
