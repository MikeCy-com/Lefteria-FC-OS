using System;
using System.Numerics;

namespace PlayerX.Simulation
{
    // Coordinates here are (pitch X, height, pitch Y). The crossing is the
    // official result. Everything after it is a seekable, visual continuation.
    public readonly struct GoalNet
    {
        public const float Back = Pitch.GoalLine + 1.15f;
        public const float Left = (Pitch.Width - Pitch.GoalWidth) * .5f;
        public const float Right = Left + Pitch.GoalWidth;
        public const int Columns = 42, Rows = 17, Layers = 10;
        public const float Duration = 1.6f;
        private const float R = Pitch.Radius, Gravity = 9.81f;
        private readonly Vector3 origin, velocity, centre;
        private readonly float amplitude;
        public readonly Vector3 Normal, Impact;
        public readonly float Arrival;
        public bool Active => amplitude > 0;

        internal GoalNet(Frame before, Frame goal)
        {
            origin = new Vector3(goal.Ball.X, goal.Height, goal.Ball.Y);
            velocity = new Vector3((goal.Ball.X - before.Ball.X) / Pitch.Step,
                (goal.Height - before.Height) / Pitch.Step - Gravity * Pitch.Step * .5f,
                (goal.Ball.Y - before.Ball.Y) / Pitch.Step);
            float time = (Back - R - origin.X) / Math.Max(.001f, velocity.X);
            Normal = Vector3.UnitX;
            if (Math.Abs(velocity.Z) > .001f)
            {
                float side = ((velocity.Z > 0 ? Right - R : Left + R) - origin.Z) / velocity.Z;
                if (side < time) { time = side; Normal = Vector3.UnitZ * Math.Sign(velocity.Z); }
            }
            float disc = velocity.Y * velocity.Y - 2 * Gravity * (Pitch.Crossbar - R - origin.Y);
            if (velocity.Y > 0 && disc > 0)
            {
                float top = (velocity.Y - MathF.Sqrt(disc)) / Gravity;
                if (top < time) { time = top; Normal = Vector3.UnitY; }
            }
            Arrival = Math.Max(0, time);
            centre = origin + velocity * Arrival - Vector3.UnitY * (.5f * Gravity * Arrival * Arrival);
            Impact = centre + Normal * R;
            float normalSpeed = Vector3.Dot(velocity - Vector3.UnitY * (Gravity * Arrival), Normal);
            amplitude = Math.Clamp(normalSpeed * .035f, .12f, .78f);
        }

        private float Wave(float time) => time <= 0 ? 0 :
            amplitude * MathF.Sin(21 * time) * MathF.Exp(-6.3f * time);

        public Vector3 Displace(Vector3 node, float seconds)
        {
            if (!Active || seconds <= Arrival || seconds >= Duration) return node;
            // Pegs on the floor, mouth and rear uprights stay fixed. A wave
            // propagates to neighbouring panels with a finite travel time.
            float edge = Math.Min(node.Z - Left, Right - node.Z);
            float support = Math.Min(Math.Min(node.Y, node.X - Pitch.GoalLine),
                                     Math.Max(Back - node.X, edge));
            float pin = Math.Clamp(support / .24f, 0, 1);
            float distance = Vector3.Distance(node, Impact);
            float age = seconds - Arrival - distance / 15;
            if (pin == 0 || age <= 0) return node;
            float falloff = MathF.Exp(-1.6f * distance * distance);
            return node + Normal * (pin * falloff * Wave(age));
        }

        // Straight edges connecting sampled knots cut across a curved pocket.
        // Leave clearance for their chords, with a smooth fade at fixed pegs.
        public Vector3 CordAt(Vector3 node, Vector3 ball, float seconds)
        {
            Vector3 p = Displace(node, seconds);
            if (!Active || seconds <= Arrival || seconds >= Duration ||
                Math.Abs(Vector3.Dot(node - Impact, Normal)) > .001f) return p;
            Vector3 toNode = p - ball;
            float offset = Vector3.Dot(toNode, Normal);
            Vector3 tangent = toNode - Normal * offset;
            float squared = tangent.LengthSquared();
            if (squared >= .27f * .27f) return p;
            float edge = Math.Min(node.Z - Left, Right - node.Z);
            float peg = Math.Min(Math.Min(node.Y, node.X - Pitch.GoalLine), Math.Max(Back - node.X, edge));
            // The ball advances several centimetres before a wave reaches
            // the next knot. Enforce contact immediately. Only the extra
            // clearance for the straight cord gradually comes into effect.
            float extra = Math.Min(.033f, (seconds - Arrival) * 5);
            float margin = Math.Max(0, R + extra - 2.25f * squared - offset);
            return p + Normal * (margin * Math.Clamp(peg / .10f, 0, 1));
        }

        public Vector3 Ball(float seconds)
        {
            if (!Active) return default;
            float time = Math.Clamp(seconds, 0, Duration);
            if (time <= Arrival)
                return origin + velocity * time - Vector3.UnitY * (.5f * Gravity * time * time);
            float age = time - Arrival;
            // Stretch with the cords, then lose contact as they spring back.
            const float release = .114f;
            Vector3 stretch = Displace(Impact, Arrival + Math.Min(age, release)) - Impact;
            float free = Math.Max(0, age - release);
            float recoil = (1 - MathF.Exp(-10f * free)) * (stretch.Length() + .22f + amplitude * .22f);
            Vector3 at = centre + stretch - Normal * recoil;
            if (Normal.X == 0) at.X = Math.Min(Back - R, at.X + .32f * (1 - MathF.Exp(-6 * age)));
            if (Normal.Z == 0)
                at.Z = Math.Clamp(at.Z + velocity.Z * .012f * (1 - MathF.Exp(-5 * age)), Left + R, Right - R);
            // Drop through the pocket. Each bounce leaves 30% of vertical speed.
            float fall = MathF.Sqrt(2 * Math.Max(0, at.Y - R) / Gravity);
            if (age <= fall) at.Y -= .5f * Gravity * age * age;
            else
            {
                float air = age - fall;
                float hop = fall * .30f;
                if (air > 2 * hop) { air -= 2 * hop; hop *= .30f; }
                at.Y = R + Gravity * air * Math.Max(0, hop - .5f * air);
            }
            // The ball is already falling while the cords return. Use the
            // panel at its current height so the pocket cannot slide through it.
            Vector3 plane = at + Normal * Vector3.Dot(Impact - at, Normal);
            float clearance = Vector3.Dot(Displace(plane, time) - at, Normal);
            return at - Normal * Math.Max(0, R - clearance);
        }

        public Quaternion Spin(Quaternion crossing, float seconds)
        {
            Vector3 axis = new Vector3(-velocity.Z, 0, -velocity.X);
            float speed = axis.Length();
            if (!Active || speed < .001f) return crossing;
            float time = Math.Clamp(seconds, 0, Duration);
            float arc = Math.Min(time, Arrival) + (1 - MathF.Exp(-10 * Math.Max(0, time - Arrival))) * .1f;
            return Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis / speed, speed * arc * .43f / R) * crossing);
        }
    }
}
