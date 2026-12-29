using System;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // All pose inputs are recorded samples. The same instant produces the
    // same foot plant and keeper reach in live play and half-speed replay.
    public sealed class PlayerPose
    {
        public readonly struct Rotation
        {
            public readonly float X, Y, Z;
            public Rotation(float x, float y = 0, float z = 0) { X = x; Y = y; Z = z; }
        }

        public readonly Rotation[] Local = new Rotation[15];
        public float Yaw { get; private set; }
        public float Drop { get; private set; }
        public float Blink { get; private set; }
        private const float Rad = MathF.PI / 180;
        private static float Mix(float a, float b, float t) => a + (b - a) * t;
        private static float Sat(float value) => Math.Clamp(value, 0, 1);
        private static float Ease(float t) => t * t * (3 - 2 * t);

        // Two-segment solve. Positive pitch bends the shin behind the thigh.
        // Set the ankle target relative to the moving hip, keeping the sole
        // down throughout support and lifting the heel on the return stroke.
        private void Leg(int thigh, float forward, float lift, float roll, float toe, bool ground = false)
        {
            const float upper = .43f, lower = .42f;
            float down = MathF.Max(.16f, .85f - Drop - lift);
            if (ground)
            {
                // Account for lateral reach before solving in the leg plane.
                // Shorten the stride if the requested ankle is out of reach.
                down /= MathF.Cos(roll * Rad);
                float span = MathF.Sqrt(MathF.Max(0, .85f * .85f - down * down));
                forward = Math.Clamp(forward, -span, span);
            }
            float length = MathF.Min(upper + lower, MathF.Sqrt(forward * forward + down * down));
            float alpha = MathF.Acos(Math.Clamp((upper * upper + length * length - lower * lower) /
                                              (2 * upper * length), -1, 1));
            float knee = MathF.Acos(Math.Clamp((length * length - upper * upper - lower * lower) /
                                             (2 * upper * lower), -1, 1)) / Rad;
            float hip = -(MathF.Atan2(forward, down) + alpha) / Rad;
            Local[thigh] = new Rotation(hip, 0, roll);
            Local[thigh + 1] = new Rotation(knee);
            if (!ground)
            {
                Local[thigh + 2] = new Rotation(toe - hip - knee, 0, -roll * .65f);
                return;
            }
            // Cancel thigh roll in the bent shin's local frame. Negating the
            // roll alone leaves one edge of the sole above the turf.
            float s = MathF.Sin((hip + knee) * Rad), c = MathF.Cos((hip + knee) * Rad);
            float tilt = MathF.Sin(roll * Rad), upright = MathF.Cos(roll * Rad);
            Local[thigh + 2] = new Rotation(toe - MathF.Atan2(s * upright, c) / Rad,
                -MathF.Asin(s * tilt) / Rad, MathF.Atan2(-c * tilt, upright) / Rad);
        }

        private static float EyeClosure(float tick, int slot)
        {
            float period = 62 + slot * 3;
            float time = (tick + slot * 9) % period;
            return Ease(Sat(1 - MathF.Abs(time - 26) / 1.65f));
        }

        public void Outfield(Frame a, Frame b, float t, int slot)
        {
            Point facing = a.Heading(slot) * (1 - t) + b.Heading(slot) * t;
            Yaw = 90 + MathF.Atan2(facing.Y, facing.X) / Rad;
            float speed = Mix(a.Velocity(slot).Length, b.Velocity(slot).Length, t);
            float phase = Mix(a.Phase(slot), b.Phase(slot), t);
            float tick = Mix(a.Tick, b.Tick, t);
            Blink = EyeClosure(tick, slot);
            float jog = Ease(Sat((speed - 1.15f) / 2.1f));
            float sprint = Sat((speed - 3.25f) / 4.25f);
            float motion = Ease(Sat(speed / 1.2f));
            Duel from = a.DuelAt(slot), to = b.DuelAt(slot);
            float bend = Mix(from.Lean, to.Lean, t);
            float cut = Mix(from.Shift, to.Shift, t);
            float load = MathF.Abs(cut);
            float stepOut = Mix(from.Reach, to.Reach, t);
            int foot = to.Foot != 0 ? to.Foot : from.Foot;
            Point impulse = from.Bump * (1 - t) + to.Bump * t;
            float brace = impulse.Length;
            float sideways = Point.Dot(impulse, new Point(-facing.Y, facing.X));
            float back = Point.Dot(impulse, facing);
            float plant = MathF.Max(load, stepOut);
            float age = tick - b.EventTick;
            bool releasing = b.Controlled == slot && b.Flying && age <= 6;
            bool receiving = b.Event == Moment.Received || b.Event == Moment.Recovered;
            float receive = receiving && b.Controlled == slot ? Ease(Sat(1 - age / 5f)) : 0;
            float preparation = Mix(a.Controlled == slot ? a.Backswing : 0, b.Controlled == slot ? b.Backswing : 0, t);
            float strike = preparation;
            float time = -.2f * preparation;
            if (releasing)
            {
                // Short taps strike immediately. Held shots have already
                // recorded part or all of the backswing before release.
                strike = age < 0 ? Mix(a.Backswing, 1, Ease(t)) : 1 - Ease(Sat((age - 2) / 4));
                // The early backswing samples cover little distance. Advance
                // those faster so the last 12 ms don't contain half the kick.
                float swing = t * (1.93f - t * (1.50f - .57f * t));
                time = age < 0 ? (swing - 1) * MathF.Max(.05f, .20f * a.Backswing) : age * Pitch.Step;
                if (b.Event != Moment.Shot) strike *= .78f;
            }
            var gait = CapturedMotion.Stride(phase, jog);
            var shot = CapturedMotion.Strike(time);
            float cadence = Pitch.StrideHz(speed);
            float stature = Build.For(slot).Scale;
            float stride = speed / (cadence * stature);
            float scale = stride / Mix(1.31f, 2.25f, jog);
            Point right = new Point(-facing.Y, facing.X).Unit;
            Point travel = (a.Velocity(slot) * (1 - t) + b.Velocity(slot) * t).Unit;
            Point ball = (a.Ball - a.Position(slot)) * (1 - t) + (b.Ball - b.Position(slot)) * t;
            var contact = new BootContact(ball, facing.Unit, Mix(a.Height,b.Height,t), stature);
            float carrying = Mix(a.Controlled == slot && a.CanKick ? 1 : 0,
                                 b.Controlled == slot && b.CanKick ? 1 : 0, t);
            float attention = Point.Dot(right, ball.Unit) * Sat(.58f + .78f * Point.Dot(facing, ball.Unit));
            float breath = MathF.Sin(.119f * tick + 1.67f * slot) * (1 - motion);
            float drop = Mix(.029f, Math.Clamp(.001f * gait.Drop + .026f * sprint, .01f, .125f), motion);
            Drop = Mix(drop, Math.Clamp(shot.Drop * .00048f, .045f, .135f), strike) + .038f * receive;
            Drop = Mix(Drop + .052f * load + .03f * brace, .205f, stepOut);

            float lean = Mix(Mix(5, gait.Lean + 5 * sprint, motion), shot.Lean + 4, strike);
            float turn = Mix(gait.Turn * motion, shot.Turn * .74f, strike);
            float roll = Mix(gait.Roll * motion, shot.Roll, strike) - 9 * bend;
            // Keep the hips over the planted foot while the chest sells the
            // dummy or absorbs the shoulder. The eyes lead the exit.
            lean += 6 * load + 12 * stepOut + 10 * back + .91f * breath;
            turn += 12 * cut - 17 * stepOut * foot + 9 * sideways;
            roll += -11 * cut - 14 * sideways + 6 * stepOut * foot;
            float pelvis = 4 * MathF.Sin(phase) * motion * (1 - strike) - 5 * cut;
            Local[0] = new Rotation(.48f * lean, pelvis, .34f * roll);
            Local[14] = new Rotation(.52f * lean, turn - pelvis, .66f * roll);
            float glance = (1 - Sat((ball.Length - .55f) / 2.1f)) * (4 + 3 * motion) + 10 * receive;
            Local[1] = new Rotation(-lean * .79f + glance - .45f * breath,
                -turn * .78f + 13 * bend + 36 * attention, -.73f * roll);

            for (int side = -1; side <= 1; side += 2)
            {
                var step = side < 0 ? gait.Left : gait.Right;
                var kick = side < 0 ? shot.Left : shot.Right;
                float z = Mix(.001f * scale * step.Forward, .001f * kick.Forward, strike);
                float height = Mix(step.Lift * .001f * motion * (1 + .21f * sprint), kick.Lift * .001f, strike);
                float toe = Math.Clamp(Mix(step.Toe * motion, kick.Toe, strike), -32, 63);
                // Contact windows are measured in the two source cycles.
                // Move opposite to the recorded ground travel in metres, not
                // the actor's original stride. This also survives replay seeks.
                float cycle = phase / (2 * MathF.PI) - (side > 0 ? .5f : 0) - Mix(.27f,.14f,jog);
                cycle -= MathF.Floor(cycle + .5f);
                float hold = Mix(.165f,.083f,jog);
                float support = 1 - Ease(Sat((MathF.Abs(cycle) - hold) / Mix(.117f,.084f,jog)));
                support *= (1 - strike) * motion;
                float across = 0;
                if (support > 0)
                {
                    // Integrate the short arc to mid-stance. Recorded lean
                    // estimates turn rate even at the edge of a replay seek.
                    // Include the changing offset from the pelvis to the stud.
                    float rate = .30f * bend * jog;
                    float pivot = -cycle * rate / (cadence * Pitch.Step);
                    float arc = .5f * (rate + pivot);
                    float reach = -cycle * stride;
                    float dx = Point.Dot(right, travel) * reach;
                    float dz = Point.Dot(facing.Unit, travel) * reach;
                    float behind = .04f * jog * carrying;
                    float shift = side * .132f, stud = .046f - behind;
                    float s = MathF.Sin(pivot), c = MathF.Cos(pivot) - 1;
                    float lateral = dx * MathF.Cos(arc) + dz * MathF.Sin(arc);
                    float along = dz * MathF.Cos(arc) - dx * MathF.Sin(arc);
                    across = support * (lateral + shift * c + stud * s);
                    z = Mix(z, along - shift * s + stud * c - behind, support);
                }
                float flat = support;
                // The standing leg stays beside the ball through the strike.
                // Leave room for forward travel if the player is still moving.
                if (side < 0)
                {
                    float standing = strike * (1 - Sat(speed / 3.2f));
                    z = Mix(z, .118f, standing);
                    flat = MathF.Max(flat, standing);
                }
                height *= 1 - flat;
                toe *= 1 - flat;
                // The outside boot opens to receive the lateral touch. During
                // a challenge the far foot supports the extended tackling leg.
                float touch = Math.Max(0, cut * side) * (1 - support);
                z = Mix(z, .27f, touch);
                height = Mix(height, .024f, touch);
                toe = Mix(toe, -7, touch);
                bool reaching = side == foot;
                z = Mix(z, reaching ? .46f : -.21f, stepOut);
                height = Mix(height, reaching ? .026f : 0, stepOut);
                toe = Mix(toe, reaching ? -8 : 0, stepOut);
                // Raise the ankle as the heel comes up so the toe stays on
                // the surface even on a shorter leg than the recorded actor's.
                float sin = MathF.Sin(toe * Rad), cos = MathF.Cos(toe * Rad);
                float sole = MathF.Max(.08f * cos + (toe > 0 ? .148f : -.034f) * sin,
                             MathF.Max(.063f * cos - .082f * sin, MathF.Max(.069f * cos + .185f * sin,
                                                                            .059f * cos + .207f * sin)));
                height = MathF.Max(height, MathF.Max(0,sole - .08f));
                if (side > 0) z += .13f * receive;
                float width = side * (.031f + .054f * strike + .097f * touch + .054f * load * (1 - support));
                float offset = Math.Clamp(across + width, -.16f, .16f);
                if (carrying > 0) z = Mix(z, contact.Limit(.101f * side + offset, z, height, sin, cos),carrying);
                if (releasing && side > 0)
                {
                    // The contact is on the recorded launch frame. Open the
                    // instep for the swing, then let it follow through.
                    float reach = Ease(Sat(1 - MathF.Abs(age) / (age < 0 ? 1 : 2)));
                    offset = Mix(offset,contact.InsideEdge,reach);
                }
                float rollAngle = MathF.Atan2(offset, MathF.Max(.18f, .85f - Drop - height)) / Rad;
                Leg(side < 0 ? 8 : 11, z, height, rollAngle, toe, true);

                int arm = side < 0 ? 2 : 5;
                float forward = Mix(Mix(9, step.Arm, motion), kick.Arm, strike);
                float spread = Mix(step.Spread * motion, kick.Spread, strike);
                float elbow = Mix(Mix(-17, step.Elbow * .86f, motion), kick.Elbow, strike);
                forward = Mix(forward, reaching ? 27 : -35, stepOut) - side * 16 * cut;
                float balance = 21 * plant + 13 * brace + 10 * MathF.Abs(bend);
                Local[arm] = new Rotation(forward, -side * 8, side * (7 + 4 * sprint + balance) + .7f * spread);
                Local[arm + 1] = new Rotation(elbow - 12 * brace);
                Local[arm + 2] = new Rotation(7 - 12 * jog + .10f * forward,
                    side * (9 + 12 * jog), side * (4 * stepOut - 7 * strike));
            }
        }

        public void InGoal(Keeper keeper, float tick = 0)
        {
            Blink = EyeClosure(tick, Pitch.Count);
            Local[14] = default;
            Build build = Build.For(Pitch.Count);
            float dive = keeper.Dive;
            float extension = MathF.Abs(dive);
            float high = Sat((keeper.Hands - .95f) / .86f);
            float low = Sat((.9f - keeper.Hands) / .62f);
            Yaw = -90;
            Drop = .146f - .11f * high + .20f * low + .155f * extension;
            float lean = 49 * dive;
            Local[0] = new Rotation(0, 0, lean);
            Local[1] = new Rotation(6, 0, -.62f * lean);
            for (int side = -1; side <= 1; side += 2)
            {
                Leg(side < 0 ? 8 : 11, -.075f - .12f * extension, .02f * extension,
                    14 * side + 24 * dive, 3 * extension);
                int arm = side < 0 ? 2 : 5;
                // Rotate the observed catch point back into the leaning torso.
                float across = (-.71f * dive + side * (.14f - .05f * extension)) / build.Scale;
                float up = keeper.Hands / build.Scale - (.925f - Drop);
                float c = MathF.Cos(lean * Rad), s = MathF.Sin(lean * Rad);
                float x = across * c + up * s - side * (.216f + build.Shoulder);
                float y = up * c - across * s - .46f;
                // Yaw the arm toward the contact point, then bend in that
                // vertical plane. The glove extends 8 cm beyond the wrist.
                const float reach = .26f, upper = .29f, lower = .35f;
                float ahead = MathF.Sqrt(x * x + reach * reach);
                float distance = Math.Clamp(MathF.Sqrt(ahead * ahead + y * y), .10f, upper + lower);
                float elbow = MathF.Acos(Math.Clamp((distance * distance - upper * upper - lower * lower) /
                                                  (2 * upper * lower), -1, 1));
                float shoulder = MathF.Atan2(lower * MathF.Sin(elbow), upper + lower * MathF.Cos(elbow));
                float pitch = shoulder - MathF.Atan2(ahead, -y);
                Local[arm] = new Rotation(pitch / Rad, MathF.Atan2(x, reach) / Rad);
                Local[arm + 1] = new Rotation(-elbow / Rad);
                Local[arm + 2] = new Rotation(5, 0, -side * 9);
            }
        }
    }
}
