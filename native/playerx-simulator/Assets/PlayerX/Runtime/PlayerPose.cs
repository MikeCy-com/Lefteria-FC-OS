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

        public readonly Rotation[] Local = new Rotation[14];
        public float Yaw { get; private set; }
        public float Drop { get; private set; }
        private const float Rad = MathF.PI / 180;
        private static float Mix(float a, float b, float t) => a + (b - a) * t;
        private static float Sat(float value) => Math.Clamp(value, 0, 1);
        private static float Ease(float t) => t * t * (3 - 2 * t);

        // Two-segment solve. Positive pitch bends the shin behind the thigh.
        // Set the ankle target relative to the moving hip, keeping the sole
        // down throughout support and lifting the heel on the return stroke.
        private void Leg(int thigh, float forward, float lift, float roll, float toe)
        {
            const float upper = .43f, lower = .42f;
            float down = MathF.Max(.16f, .85f - Drop - lift);
            float length = MathF.Min(upper + lower, MathF.Sqrt(forward * forward + down * down));
            float alpha = MathF.Acos(Math.Clamp((upper * upper + length * length - lower * lower) /
                                              (2 * upper * length), -1, 1));
            float knee = MathF.Acos(Math.Clamp((length * length - upper * upper - lower * lower) /
                                             (2 * upper * lower), -1, 1)) / Rad;
            float hip = -(MathF.Atan2(forward, down) + alpha) / Rad;
            Local[thigh] = new Rotation(hip, 0, roll);
            Local[thigh + 1] = new Rotation(knee);
            Local[thigh + 2] = new Rotation(toe - hip - knee, 0, -roll * .65f);
        }

        public void Outfield(Frame a, Frame b, float t, int slot)
        {
            Point facing = a.Heading(slot) * (1 - t) + b.Heading(slot) * t;
            Yaw = 90 + MathF.Atan2(facing.Y, facing.X) / Rad;
            float speed = Mix(a.Velocity(slot).Length, b.Velocity(slot).Length, t);
            float phase = Mix(a.Phase(slot), b.Phase(slot), t);
            float tick = Mix(a.Tick, b.Tick, t);
            float run = Sat(speed / 7.5f);
            float motion = Ease(Sat(speed / 1.8f));
            float swing = MathF.Sin(phase) * motion;
            float twist = MathF.Cos(phase) * motion;
            float bend = Point.Dot(new Point(-a.Heading(slot).Y, a.Heading(slot).X), b.Heading(slot));
            float age = tick - b.EventTick;
            float strike = b.Flying && b.Controlled == slot ? Ease(Sat(1 + age)) * Ease(Sat(1 - age / 6f)) : 0;
            float follow = strike * MathF.Sin(Sat(age / 4f) * MathF.PI);
            float receive = b.Event == Moment.Received && b.Controlled == slot ? Ease(Sat(1 - age / 5f)) : 0;
            float plant = Math.Clamp(.59f - speed * .039f, .30f, .59f);
            float frequency = Pitch.StrideHz(speed);
            float stride = speed * plant / (2 * frequency);
            Drop = .029f + .065f * run + .019f * twist * twist + .042f * strike + .046f * receive;
            Local[0] = new Rotation(6 + run * 13 + 8 * strike, 12 * swing - 19 * strike,
                                    3 * twist - 22 * bend + 6 * strike);
            Local[1] = new Rotation(-4 - run * 10 + 12 * receive, -10 * swing + 18 * bend, -2 * twist);

            for (int side = -1; side <= 1; side += 2)
            {
                float cycle = phase / (2 * MathF.PI) + (side < 0 ? 0 : .5f);
                cycle -= MathF.Floor(cycle);
                float recovery = Sat((cycle - plant) / (1 - plant));
                float curl = MathF.Sin(recovery * MathF.PI);
                float z = stride * (cycle < plant ? 1 - 2 * cycle / plant : 2 * Ease(recovery) - 1);
                float height = motion * curl * (.115f + .31f * run);
                float toe = curl * (10 + 22 * run);
                if (side > 0)
                {
                    z = Mix(z, .32f, strike) + .28f * follow + .15f * receive;
                    height = Mix(height, .042f, strike) + .29f * follow;
                    toe -= follow * 12;
                }
                else
                {
                    z = Mix(z, -.035f, strike);
                    height *= 1 - strike;
                }
                Leg(side < 0 ? 8 : 11, z, height, side * (2 + 5 * strike), toe);

                int arm = side < 0 ? 2 : 5;
                Local[arm] = new Rotation(9 - side * twist * (15 + 18 * run) + 2 * run,
                                          -side * 8, side * (8 + 7 * run + 29 * strike));
                Local[arm + 1] = new Rotation(-17 - 50 * run - 12 * motion);
                Local[arm + 2] = new Rotation(7 - 12 * run);
            }
        }

        public void InGoal(Keeper keeper)
        {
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
                float across = -.71f * dive + side * (.14f - .05f * extension);
                float up = keeper.Hands - (.925f - Drop);
                float c = MathF.Cos(lean * Rad), s = MathF.Sin(lean * Rad);
                float x = across * c + up * s - side * .216f;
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
