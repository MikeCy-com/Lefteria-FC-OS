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

        // Anchor the wide part of the instep to the last touch. The plant
        // advances during the launch tick, particularly in a sprint.
        public float StrikeReach => Math.Clamp(z-.077f,.025f,.401f);

        private static float Smooth(float value)
        {
            float t = Math.Clamp(value,0,1);
            return t*t*(3-2*t);
        }

        // Work in local metres before the two-link leg solve. Both feet can
        // cross the flight path during a diagonal pass or a back pass.
        public void ClearDelivery(int side, ref float offset, ref float forward,
                                  ref float lift, float sole, float weight, bool openOnly = false)
        {
            float across = side*x;
            float lateral = .101f + side*offset;
            float along = z-forward;
            // Fade outside the heel-to-toe range or above the top of the boot.
            float gap = MathF.Max(0,MathF.Max(-along-.096f,along-.21f));
            float vertical = MathF.Max(0, MathF.Max(y-(lift+.19f),lift+.08f-sole-y));
            float close = 1-Smooth((MathF.Max(vertical,gap)-radius-.060f)/.17f);
            float action = close*weight;
            if (action==0 || across<-.125f || across>.58f) return;

            // Open the instep first, keeping the ankle within lateral reach.
            float target = MathF.Min(openOnly ? .414f : .362f,across + radius+.056f+.011f*Smooth(MathF.Abs(x)/.048f));
            float taper = openOnly ? Smooth((across-.265f)/.27f) : Smooth((across-.18f)/.32f);
            float spread = MathF.Max(0,target-lateral)*action*Smooth((across+.12f)/.10f)*(1-taper);
            offset += side*spread;
            if (openOnly) return;

            // As the ball crosses the stance, let the boot pass in front
            // of a backward touch or trail a forward one. Lift at the
            // crossover instead of snapping between the two solutions.
            float arc = Smooth((across-.086f)/.106f) * (1-Smooth((across-.37f)/.20f));
            float front = MathF.Max(forward,z+.232f);
            float back = MathF.Min(forward,z-.356f);
            float blend = Smooth((z-.04f)/.34f);
            float correction = front + (back-front)*blend - forward;
            float step = action*arc;
            forward += step*correction;
            float over = 1-Smooth((MathF.Abs(z-.21f)-.095f)/.076f);
            float above = y+radius+sole-.063f;
            float high = MathF.Max(lift+.37f*MathF.Abs(correction),above*over);
            lift += step*(high-lift);
        }

        public float InsideEdge => Math.Clamp(x + radius + .056f - .101f, -.10f, .156f);

        // A one-touch release starts on a planted reception. Open the
        // instep as the pelvis turns, without lifting the plant over the ball.
        public void OpenForRelease(int side, ref float offset, ref float forward,
                                   float lift, float sin, float cos, float t)
        {
            float aim = MathF.Min(.375f,side*x+radius+.056f);
            float space = aim - (.101f+side*offset);
            offset += side*MathF.Max(0,space)*Smooth(t*2.35f);
            float limit = Cushion(.101f*side+offset,forward,lift,sin,cos);
            forward += (limit-forward)*Smooth(t*6);
        }

        // Cover the rounded toe and forefoot at the current pitch. Restrict
        // only forward reach, so the boot can still lift over a low ball.
        public float Limit(float ankleX, float forward, float lift, float sin, float cos)
        {
            if (z < .20f || z > .84f || y > .48f) return forward;
            float dx = ankleX - x;
            float reach = Edge(dx, lift, sin, cos, .175f, -.041f, .041f, forward);
            return Edge(dx, lift, sin, cos, .125f, -.039f, .055f, reach);
        }

        // A ball from behind can still be between the hips when the
        // receiver starts to turn away. Keep the inside toe behind it.
        public float Cushion(float ankleX, float forward, float lift, float sin, float cos)
        {
            if (z < -.085f || z > .84f || y > .48f) return forward;
            float dx = ankleX-x;
            float reach = Edge(dx,lift,sin,cos,.175f,-.041f,.036f,forward);
            return Edge(dx,lift,sin,cos,.125f,-.039f,.058f,reach);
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
