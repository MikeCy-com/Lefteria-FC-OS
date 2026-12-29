using System;

namespace PlayerX.Simulation
{
    // Positive yaw turns towards the player's right. Keep the same basis for
    // finger drags, keys, shot placement, the live map and the eye camera.
    public static class ControlView
    {
        public static float GoalYaw(Point ball) =>
            (float)Math.Atan2(Pitch.Width / 2 - ball.Y, Pitch.GoalLine - ball.X);

        public static Point Direction(float yaw, float right, float forward)
        {
            float c = (float)Math.Cos(yaw), s = (float)Math.Sin(yaw);
            return new Point(c * forward - s * right, s * forward + c * right);
        }

        public static float ShotOffset(float yaw, Point ball)
        {
            Point facing = Direction(yaw, 0, 1);
            return facing.X > .01f
                ? ball.Y - Pitch.Width / 2 + facing.Y * (Pitch.GoalLine - ball.X) / facing.X
                : 5f;
        }
    }
}
