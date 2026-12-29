using System;

namespace PlayerX.Practice
{
    // Baked joint targets only. The simulation owns timing, heading, travel
    // and possession. Sampling a recorded phase cannot move a player or ball.
    internal static partial class CapturedMotion
    {
        private static float Lerp(float a, float b, float t) => a + (b - a) * t;

        internal readonly struct Side
        {
            public readonly float Forward, Lift, Toe, Arm, Spread, Elbow;

            public Side(float forward, float lift, float toe, float arm, float spread, float elbow)
            {
                Forward = forward;
                Lift = lift;
                Toe = toe;
                Arm = arm;
                Spread = spread;
                Elbow = elbow;
            }

            internal static Side Between(Side a, Side b, float t) => new Side(
                Lerp(a.Forward, b.Forward, t), Lerp(a.Lift, b.Lift, t), Lerp(a.Toe, b.Toe, t),
                Lerp(a.Arm, b.Arm, t), Lerp(a.Spread, b.Spread, t), Lerp(a.Elbow, b.Elbow, t));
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

        private static Pose Loop(Pose[] poses, float cycle)
        {
            float frame = (cycle - MathF.Floor(cycle)) * poses.Length;
            int index = (int)frame;
            return Pose.Between(poses[index % poses.Length], poses[(index + 1) % poses.Length], frame - index);
        }

        internal static Pose Stride(float phase, float jog)
        {
            float cycle = phase / (2 * MathF.PI);
            return Pose.Between(Loop(WalkSamples, cycle), Loop(JogSamples, cycle), jog);
        }

        internal static Pose Strike(float seconds)
        {
            // 40 Hz, impact at sample 8. Hold the end rather than looping
            // straight from follow-through back into the backswing.
            float frame = Math.Clamp(8 + seconds * 40, 0, KickSamples.Length - 1);
            int index = Math.Min((int)frame, KickSamples.Length - 2);
            return Pose.Between(KickSamples[index], KickSamples[index + 1], frame - index);
        }
    }
}
