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

        // Lift the tracking camera above intervening players, with soft
        // edges on approach. Feet playing the ball are part of the shot.
        public static float Clearance(Point camera, Point ball, float height, Point player)
        {
            Point ray = camera - ball;
            Point relative = player - ball;
            float t = Point.Dot(relative, ray) / Math.Max(.001f, Point.Dot(ray, ray));
            if (t <= .18f || t >= 1.18f) return 0;
            float side = (relative - ray * t).Length;
            float weight = Math.Clamp((.95f - side) / .55f, 0, 1)
                         * Math.Clamp((t - .18f) / .18f, 0, 1)
                         * Math.Clamp((1.18f - t) / .18f, 0, 1);
            float required = height + (2.05f - height) / t;
            return Math.Clamp(required, 0, 4.8f) * weight;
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
