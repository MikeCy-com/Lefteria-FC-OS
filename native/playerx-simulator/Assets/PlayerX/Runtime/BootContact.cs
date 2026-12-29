using System;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // Visual constraint in the athlete's local metres. The ball, root and
    // possession stay exactly where the recorded simulation put them.
    internal readonly struct BootContact
    {
        private readonly float x, y, z, radius;

        public BootContact(Point relative, Point facing, float height, float scale)
        {
            x = Point.Dot(relative, new Point(-facing.Y,facing.X)) / scale;
            z = Point.Dot(relative, facing) / scale;
            y = height / scale;
            radius = Pitch.Radius / scale;
        }

        public float InsideEdge => Math.Clamp(x + radius + .056f - .101f, -.10f, .156f);

        // Cover the rounded toe and forefoot at the current pitch. Restrict
        // only forward reach, so the boot can still lift over a low ball.
        public float Limit(float ankleX, float forward, float lift, float sin, float cos)
        {
            if (z < .20f || z > .84f || y > .48f) return forward;
            float dx = ankleX - x;
            float reach = Edge(dx, lift, sin, cos, .175f, -.041f, .041f, forward);
            return Edge(dx, lift, sin, cos, .125f, -.039f, .055f, reach);
        }

        private float Edge(float dx, float lift, float sin, float cos,
                           float along, float up, float width, float forward)
        {
            float dy = .08f + lift + up * cos - along * sin - y;
            float distance = radius + width;
            float room = distance * distance - dx * dx - dy * dy;
            if (room <= 0) return forward;
            float end = z - along * cos - up * sin - MathF.Sqrt(room);
            return MathF.Min(forward,end);
        }
    }
}
