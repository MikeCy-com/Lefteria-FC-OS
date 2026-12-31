using System;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // Baked joint targets only. The simulation owns timing, heading, travel
    // and possession. Sampling a recorded phase cannot move a player or ball.
    internal static partial class CapturedMotion
    {
        private static float Lerp(float a, float b, float t) => a + (b - a) * t;

        internal readonly struct Side
        {
            public readonly float Forward, Lift, Toe, Arm, Spread, Elbow, Across, Forearm, Twist, Palm;

            public Side(float forward, float lift, float toe, float arm, float spread, float elbow, float across = 0,
                        float forearm = 0, float twist = 0, float palm = 0)
            {
                Forward = forward;
                Lift = lift;
                Toe = toe;
                Arm = arm;
                Spread = spread;
                Elbow = elbow;
                Across = across;
                Forearm = forearm;
                Twist = twist;
                Palm = palm;
            }

            internal static Side Between(Side a, Side b, float t) => new Side(
                Lerp(a.Forward, b.Forward, t), Lerp(a.Lift, b.Lift, t), Lerp(a.Toe, b.Toe, t),
                Lerp(a.Arm, b.Arm, t), Lerp(a.Spread, b.Spread, t), Lerp(a.Elbow, b.Elbow, t),
                Lerp(a.Across, b.Across, t), Lerp(a.Forearm, b.Forearm, t),
                Lerp(a.Twist, b.Twist, t), Lerp(a.Palm, b.Palm, t));
        }

        internal readonly struct Pose
        {
            public readonly float Drop, Lean, Turn, Roll;
            public readonly Side Left, Right;

            public Pose(float drop, float lean, float turn, float roll, Side left, Side right)
            {
                Drop = drop;
                Lean = lean;
                Turn = turn;
                Roll = roll;
                Left = left;
                Right = right;
            }

            internal static Pose Between(Pose a, Pose b, float t) => new Pose(
                Lerp(a.Drop, b.Drop, t), Lerp(a.Lean, b.Lean, t), Lerp(a.Turn, b.Turn, t),
                Lerp(a.Roll, b.Roll, t), Side.Between(a.Left, b.Left, t), Side.Between(a.Right, b.Right, t));
        }

        // Run once, after all body arrays have initialized. Imported takes
        // never enter this path. Their absent wrist channels stay neutral.
        private static void ApplyHands(Pose[] poses, sbyte[] targets)
        {
            if (targets.Length != poses.Length * 6) throw new InvalidOperationException("CMU hand track length");
            Side With(Side s, int k) => new Side(s.Forward, s.Lift, s.Toe, s.Arm, s.Spread, s.Elbow,
                s.Across, targets[k], targets[k+1], targets[k+2]);
            for (int i = 0; i < poses.Length; i++)
            {
                Pose p = poses[i];
                poses[i] = new Pose(p.Drop, p.Lean, p.Turn, p.Roll, With(p.Left, 6*i), With(p.Right, 6*i+3));
            }
        }

        // Uniform Catmull-Rom. The incoming and outgoing velocities agree
        // at each measured sample, including the last-to-first interval.
        private static Pose Smooth(Pose prev, Pose a, Pose b, Pose next, float t)
        {
            Pose middle = Pose.Between(a, b, t);
            Pose left = Pose.Between(Pose.Between(prev, a, 1 + t), middle, (1 + t) * .5f);
            Pose right = Pose.Between(middle, Pose.Between(b, next, t - 1), t * .5f);
            return Pose.Between(left, right, t);
        }

        private static Pose Loop(Pose[] poses, float cycle)
        {
            int n = poses.Length;
            float frame = (cycle - MathF.Floor(cycle)) * n;
            int index = (int)frame;
            return Smooth(poses[(index+n-1)%n], poses[index%n], poses[(index+1)%n], poses[(index+2)%n], frame-index);
        }

        internal static Pose Stride(float phase, float jog, float run = 0)
        {
            float cycle = phase / (2 * MathF.PI);
            if (run >= 1) return Loop(RunSamples, cycle);
            if (jog <= 0) return Loop(WalkSamples, cycle);
            Pose gait = Loop(JogSamples, cycle);
            if (run > 0) return Pose.Between(gait, Loop(RunSamples, cycle), run);
            return jog >= 1 ? gait : Pose.Between(Loop(WalkSamples, cycle), gait, jog);
        }

        // A second optical recording for each strike, aligned at the low
        // right-ankle marker. Never use these tracks to displace the ball.
        internal static Pose Balance(Moment action,float seconds)
        {
            var poses = action == Moment.Pass ? PassBalance : action == Moment.Cross ? CrossBalance : KickBalance;
            int last = poses.Length-1;
            float frame = Math.Clamp(8+seconds*40,0,last);
            int i = Math.Min((int)frame,last-1);
            return Smooth(poses[Math.Max(0,i-1)],poses[i],poses[i+1],poses[Math.Min(last,i+2)],frame-i);
        }

        internal static Pose Recovery(Moment action, float seconds)
        {
            var poses = action == Moment.Pass ? PassRecovery : action == Moment.Cross ? CrossRecovery : KickRecovery;
            int last = poses.Length - 1;
            float frame = Math.Clamp((seconds-.10f)*40,0,last);
            int i = Math.Min((int)frame,last-1);
            return Smooth(poses[Math.Max(0,i-1)], poses[i], poses[i+1], poses[Math.Min(last,i+2)], frame-i);
        }

        internal static Pose Sidestep(int direction, float progress)
        {
            var poses = direction < 0 ? LeftCutSamples : RightCutSamples;
            int last = poses.Length - 1;
            float frame = Math.Clamp(progress, 0, 1) * last;
            int i = Math.Min((int)frame, last-1);
            return Smooth(poses[Math.Max(0,i-1)], poses[i], poses[i+1], poses[Math.Min(last,i+2)], frame-i);
        }

        internal static Pose Strike(float seconds, Moment action = Moment.Shot, FootballTakes takes = null)
        {
            // 40 Hz, impact at sample 8. Hold the end rather than looping
            // straight from follow-through back into the backswing.
            Pose[] samples = takes?.For(action)?.Samples ??
                (action == Moment.Pass ? PassSamples : action == Moment.Cross ? CrossSamples : KickSamples);
            float frame = Math.Clamp(8 + seconds * 40, 0, samples.Length - 1);
            int index = Math.Min((int)frame, samples.Length - 2);
            return Pose.Between(samples[index], samples[index + 1], frame - index);
        }
    }
}
