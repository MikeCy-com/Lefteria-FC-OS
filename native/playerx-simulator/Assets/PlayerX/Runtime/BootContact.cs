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
        public float ExtendedReach => Math.Clamp(z-.19f,.025f,.54f);

        // Use the outside edge of the nearer foot if the cut left the
        // ball well to the side. Otherwise close onto the narrower toe.
        public void TurnContact(int side, float age, Point launch, float stretch, ref float offset, ref float reach,
                                ref float lift, ref float toe)
        {
            if (MathF.Abs(launch.X) > .3f)
            {
                if (side*launch.X < 0) return;
                // A contact behind the hips needs time for the heel to
                // clear before the instep opens back into the stride.
                float exitTime = side < 0 ? 1.8f : launch.Y < 0 ? 1.55f : 1f;
                if (age >= exitTime) return;
                float hit = Smooth((age+1)*1.36f)*(1-Smooth((age/exitTime-.44f)/.56f));
                float edge = Math.Clamp(MathF.Min(side*x,side*launch.X+.06f)-radius-.154f,-.08f,.32f);
                offset += hit*(side*edge-offset);
                float exit = side > 0 ? .25f*Smooth(age*1.6f) : 0;
                reach += hit*(launch.Y+exit-reach);
                // Clear a low ball that rolls back across the trailing foot.
                float over = side < 0 && age > 0 ?
                    (1-Smooth((side*x-.15f)/.20f))*Smooth(age*(launch.Y > 0 ? 4f : 2.35f)) : 0;
                lift += hit*(.035f + over*(y+radius+.006f)-lift);
                toe *= 1-hit;
            }
            else if (side > 0)
            {
                float hit = Smooth(1-MathF.Abs(age)*6);
                // At the limit of reach the narrower end of the boot makes contact.
                float target = x+radius-.045f-.018f*stretch+.014f*Smooth(age*16)
                             -.010f*Smooth((launch.Y-.70f)/.06f);
                offset += hit*(target-offset);
            }
        }

        // A sharp release can carry the ball from toe to heel in less
        // than a tick. Preserve the swing in depth instead of swapping
        // from trailing to leading as the ball passes the hips.
        public void TurnExit(int side, ref float offset, ref float reach, ref float lift, float sole,
                             float age, Point launch, bool cross, Point exit, float weight)
        {
            // An outside touch on the left stays inside the ball. TurnContact
            // already carries that boot through the longer, trailing release.
            if (side < 0 && launch.X < -.3f) return;
            float across = side*x;
            if (side < 0)
            {
                float aim = MathF.Min(.375f,across+radius+.056f);
                offset -= (1-Smooth(age*2))*MathF.Max(0,aim-.101f+offset);
            }
            float near = Smooth((z+1.12f)/.83f)*(1-Smooth((z-.57f)/.51f));
            float action = weight*Smooth(age*13)*near*(1-Smooth((y-.32f)/.41f));
            float open = Smooth((across+.12f)/.10f)*(1-Smooth((across-.30f)/.69f));
            float goal = MathF.Min(.455f,across+radius+.076f);
            offset += side*action*open*MathF.Max(0,goal-.101f-side*offset);

            // Leave room ahead of the toe for a rising ball. Release
            // gradually once its centre clears the end of the swing.
            float front = Smooth((z-.205f)/.345f)*(1-Smooth((z-.85f)/.41f));
            float lane = Smooth((across+.13f)/.22f)*(1-Smooth((across-.49f)/.29f));
            float trail = weight*front*lane*Smooth(age*2.35f)*(1-Smooth((y-.47f)/.27f));
            reach += trail*MathF.Min(0,z-.37f-reach);
            if (cross)
            {
                float fall = Smooth((y-.28f)/.20f)*Smooth((across-.20f)/.23f);
                offset -= side*.106f*weight*fall*near*open;
            }
            // The planted boot stays under a rising cross. For a low pass
            // raise the studs over the ball and let them descend gradually.
            if (cross && side < 0)
            {
                float sweep = Smooth((across-.26f)/.19f)*Smooth((y-.15f)/.13f);
                offset += sweep*weight*MathF.Max(0,-.135f-offset);
                return;
            }
            float arc = Smooth((across+.13f)/.41f)*(1-Smooth((across-.46f)/.67f));
            float above = MathF.Min(.46f,y+radius+sole-.026f);
            float liftRate = 2.25f+.94f*Smooth((z-.065f)/.11f);
            lift += arc*action*Smooth(age*liftRate)*MathF.Max(0,above-lift);
            if (cross && launch.X <= .3f)
            {
                // On an instep cross use the first flight sample to keep
                // the toe behind a forward ball or the heel ahead of a
                // backward one. Fade out when the ball clears the shin.
                float up = Smooth((exit.Y-.155f)/.07f);
                bool forward = exit.X > .18f;
                float clear = Smooth((age-.12f)/.76f)*(1-Smooth((age-2.23f)/1.7f));
                float line = Smooth((across+.14f)/.36f)*(1-Smooth((across-.52f)/.42f));
                float rise = 1-Smooth((y-.53f)/.32f);
                float room = MathF.Min(0,MathF.Min(exit.X,z)-.39f-reach);
                float ahead = MathF.Max(0,MathF.Max(exit.X,z)+.245f-reach);
                reach += weight*clear*up*line*rise*(forward ? room : ahead);
            }
        }

        private static float Smooth(float value)
        {
            float t = Math.Clamp(value,0,1);
            return t*t*(3-2*t);
        }

        // Work in local metres before the two-link leg solve. Both feet can
        // cross the flight path during a diagonal pass or a back pass.
        public void ClearDelivery(int side, ref float offset, ref float forward,
                                  ref float lift, float sole, float weight, bool returning = false)
        {
            float across = side*x;
            float lateral = .101f + side*offset;
            float along = z-forward;
            // Fade outside the heel-to-toe range or above the top of the boot.
            float gap = MathF.Max(0,MathF.Max(-along-.096f,along-.21f));
            float vertical = MathF.Max(0, MathF.Max(y-(lift+.19f),lift+.08f-sole-y));
            float fade = returning ? .43f : .17f;
            float close = 1-Smooth((MathF.Max(vertical,gap)-radius-.060f)/fade);
            float action = close*weight;
            if (action==0 || across<-.125f || across>(returning ? .88f : .58f)) return;

            // Open the instep first, keeping the ankle within lateral reach.
            float target = MathF.Min(returning ? .432f : .362f,across + radius+.053f+.011f*Smooth(MathF.Abs(x)/.048f));
            float taper = returning ? Smooth((across-.28f)/.25f) : Smooth((across-.18f)/.32f);
            float spread = MathF.Max(0,target-lateral)*action*Smooth((across+.12f)/.10f)*(1-taper);
            offset += side*spread;

            // As the ball crosses the stance, let the boot pass in front
            // of a backward touch or trail a forward one. Lift at the
            // crossover instead of snapping between the two solutions.
            float arc = Smooth((across-.086f)/.106f) * (1-Smooth((across-.37f)/.20f));
            float front = MathF.Max(forward,z+.232f);
            float back = MathF.Min(forward,z-.356f);
            float blend = Smooth((z-.04f)/.34f);
            float correction = front + (back-front)*blend - forward;
            float sweep = returning ? .28f+.50f*Smooth((.06f-z)/.30f) : 1;
            float step = sweep*action*arc;
            forward += step*correction;
            float over = 1-Smooth((MathF.Abs(z-.21f)-.095f)/.076f);
            float above = y+radius+sole-.063f;
            float high = MathF.Max(lift+.37f*MathF.Abs(correction),above*over);
            lift += step*(high-lift);
            if (returning)
            {
                // Let an outward pass clear the forefoot before the
                // heel rises. Trailing in depth avoids a lateral swap.
                float sweepAcross = Smooth((across-.04f)/.21f)*(1-Smooth((across-.42f)/.46f))*action;
                // Once the cross clears the instep, let the supporting
                // foot trail in depth before bringing it down.
                bool supporting = side < 0;
                float highBall = supporting ? Smooth((y-radius-.13f)/.10f) : 0;
                float behind = Smooth((z+.058f+.11f*highBall)/.18f);
                float lead = MathF.Max(forward,z+.232f);
                float trail = MathF.Min(forward,z-.36f);
                forward += (lead+(trail-lead)*behind-forward)*sweepAcross;
                // Release the height constraint continuously at both
                // edges of the lane, including on a rising back pass.
                float acrossFoot = Smooth((across+.12f)/.22f)*(1-Smooth((across-.4f)/.46f));
                float under = Smooth((y-radius-.025f)/.14f)*action*acrossFoot;
                lift += under*(MathF.Min(lift,MathF.Max(0,y-radius-.21f))-lift);
                float stepOver = Smooth((across-.11f)/.18f)*(1-Smooth((across-.43f)/.28f));
                float recover = Smooth((z+.30f)/.22f);
                stepOver *= recover*(1-Smooth((z-.26f)/.22f));
                // The instep that delivered the ball follows through
                // higher and later than the recovering plant.
                stepOver *= 1-(supporting ? Smooth((y-.27f)/.12f) : Smooth((y-.295f)/.14f));
                lift += stepOver*action*MathF.Max(0,above+.022f-lift);
                lift = MathF.Max(lift,sole-.08f);
            }
        }

        // Project a near boot away from the ball in the ankle plane.
        // The rounded forefoot and heel form a conservative capsule.
        public void KeepOutside(int side, ref float offset, ref float forward,
                                float lift, float sin, float cos, float drop, float strength, bool kicking)
        {
            if (strength <= 0 || y > lift+.37f || z < -.58f || z > .84f) return;
            float dx = .101f*side+offset-x;
            float separation = radius+(kicking ? .076f : .069f);
            if (MathF.Abs(dx) >= separation) return;
            if (!kicking)
            {
                float cross = 1-Smooth((MathF.Abs(dx)-.06f)/(separation-.06f));
                float trail = MathF.Min(0,z-.356f-forward)*Smooth((z+.08f)/.12f);
                float lead = MathF.Max(0,z+.238f-forward)*(1-Smooth((z+.23f)/.13f));
                forward += cross*Smooth(strength*2)*(lead+trail);
            }
            float depth = .85f-drop-lift;
            float span = MathF.Max(0,.85f*.85f-depth*depth);
            float maxZ = MathF.Sqrt(MathF.Max(0,span-offset*offset));
            float ankle = Math.Clamp(forward,-maxZ,maxZ);
            float end = Math.Clamp((z-ankle)*cos-(y-lift-.08f)*sin,-.048f,.166f);
            float dz = ankle+end*cos-.026f*sin-z;
            float dy = lift+.08f-end*sin-.026f*cos-y;
            float room = separation*separation-dy*dy-dz*dz;
            if (room <= dx*dx) return;
            float sign = Math.Clamp(dx/.075f,-1,1);
            float desired = offset+sign*(MathF.Sqrt(room)-MathF.Abs(dx));
            float extent = kicking ? 1 : .018f+.22f*(1-Smooth((z-.18f)/.16f));
            offset += Math.Clamp(desired-offset,-extent,extent)*strength;
        }

        public void ClearTurn(int side, ref float offset, float weight)
        {
            float near = weight * (1-Smooth((z-.17f)/.14f)) * Smooth((z+.32f)/.18f);
            if (near <= 0) return;
            float across = side*x;
            float wide = MathF.Min(.435f,across+radius+.061f);
            float push = MathF.Max(0,wide-.101f-side*offset);
            offset += side*push*near*(1-Smooth((across-.28f)/.22f));
        }

        public float InsideEdge => Math.Clamp(x + radius + .053f - .101f, -.10f, .156f);

        // A one-touch release starts on a planted reception. Open the
        // instep as the pelvis turns, without lifting the plant over the ball.
        public void OpenForRelease(int side, ref float offset, ref float forward,
                                   float lift, float sin, float cos, float t, bool turning)
        {
            // Open a little wider than the toe while rotating through
            // the tangent, then close back onto the contact point.
            float margin = .014f*(1-Smooth((t-.72f)/.28f));
            float aim = MathF.Min(.375f,side*x+radius+.053f+margin);
            float space = aim - (.101f+side*offset);
            offset += side*MathF.Max(0,space)*Smooth(t*2.35f);
            float limit = Cushion(.101f*side+offset,forward,lift,sin,cos);
            if (turning && side < 0)
            {
                // Anticipate the close pass over the toe. Approaching a
                // tangent from the side can change the depth limit abruptly.
                float lane = Smooth((-x-.07f)/.16f)*Smooth((z+.04f)/.20f);
                limit += lane*(MathF.Min(forward,z-.34f)-limit);
                forward += (limit-forward)*Smooth(t*2.7f)*(1-Smooth((t-.68f)/.32f));
            }
            else forward += (limit-forward)*Smooth(t*6)*(1-Smooth((t-.55f)/.36f));
        }

        // Cover the rounded toe and forefoot at the current pitch. Restrict
        // only forward reach, so the boot can still lift over a low ball.
        public float Limit(float ankleX, float forward, float lift, float sin, float cos, bool turning = false)
        {
            if (z < (turning ? .14f : .20f) || z > .84f || y > .48f) return forward;
            float dx = ankleX - x;
            float reach = Edge(dx, lift, sin, cos, .175f, -.041f, .041f, forward,turning);
            reach = Edge(dx, lift, sin, cos, .125f, -.039f, .055f, reach,turning);
            return turning ? forward+(reach-forward)*Smooth((z-.14f)/.06f) : reach;
        }

        // A ball from behind can still be between the hips when the
        // receiver starts to turn away. Keep the inside toe behind it.
        public float Cushion(float ankleX, float forward, float lift, float sin, float cos)
        {
            if (z < -.165f || z > .84f || y > .48f) return forward;
            float dx = ankleX-x;
            float reach = Edge(dx,lift,sin,cos,.175f,-.041f,.036f,forward);
            reach = Edge(dx,lift,sin,cos,.125f,-.039f,.058f,reach);
            return forward+(reach-forward)*Smooth((z+.165f)/.08f);
        }

        private float Edge(float dx, float lift, float sin, float cos,
                           float along, float up, float width, float forward, bool soften = true)
        {
            float dy = .08f + lift + up * cos - along * sin - y;
            float distance = radius + width;
            float room = distance * distance - dx * dx - dy * dy;
            if (room <= 0) return forward;
            float end = z - along * cos - up * sin - MathF.Sqrt(room);
            // At a tangent the squared overlap approaches zero even
            // when the unconstrained ankle is ahead of the contact.
            return soften ? forward+MathF.Min(0,end-forward)*Smooth(room/.0035f) : MathF.Min(forward,end);
        }
    }
}
