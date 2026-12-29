using System;

namespace PlayerX.Simulation
{
    // Positive yaw turns towards the player's right. Keep the same basis for
    // finger drags, keys, shot placement, the live map and the eye camera.
    public static class ControlView
    {
        public static float GoalYaw(Point ball) =>
            (float)Math.Atan2(Pitch.Width / 2 - ball.Y, Pitch.GoalLine + Pitch.Radius - ball.X);

        public static Point Direction(float yaw, float right, float forward)
        {
            float c = (float)Math.Cos(yaw), s = (float)Math.Sin(yaw);
            return new Point(c * forward - s * right, s * forward + c * right);
        }

        // Clip the view ray to its first crossing. A backward shot can leave the
        // far end or be intercepted, but can never count against the attacking goal.
        public static Point ShotEnd(float yaw, Point ball)
        {
            Point dir = Direction(yaw, 0, 1);
            float end = dir.X > 0 ? Pitch.GoalLine + Pitch.Radius : 0;
            float side = dir.Y > 0 ? Pitch.Width : 0;
            float toEnd = Math.Abs(dir.X) < .00001f ? float.PositiveInfinity : (end - ball.X) / dir.X;
            float toSide = Math.Abs(dir.Y) < .00001f ? float.PositiveInfinity : (side - ball.Y) / dir.Y;
            if (toEnd < toSide) return new Point(end, ball.Y + dir.Y * toEnd);
            return new Point(ball.X + dir.X * toSide, side);
        }
    }
}
