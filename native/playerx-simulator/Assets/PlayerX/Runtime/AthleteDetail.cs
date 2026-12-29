using System;
using System.Numerics;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // One cached set of displacement fields per close mesh. A renderer owns
    // only its weights, so two players sharing a build can react independently.
    internal readonly struct AthleteDetail
    {
        public const int HandStart = 8, Count = 12;
        public readonly float Breath, Focus, Smile, Gaze;
        private readonly float cross, drag, ripple;
        private readonly float left, right, leftThumb, rightThumb;

        private static float Sat(float value) => Math.Clamp(value,0,1);
        private static float Soft(float value)
        {
            float t = Sat(value);
            return t*t*(3-2*t);
        }
        private static float Bell(float d) => Soft(1 - MathF.Abs(d));

        public AthleteDetail(Frame a, Frame b, float t, int slot)
        {
            float tick = a.Tick + (b.Tick - a.Tick)*t;
            bool keeper = slot == Pitch.Count;
            Point facing = keeper ? new Point(-1,0) : (a.Heading(slot)*(1-t) + b.Heading(slot)*t).Unit;
            Point origin = keeper ? new Point(Keeper.Line,Keeper.Between(a.Keeper,b.Keeper,t).Y) :
                                    a.Position(slot)*(1-t) + b.Position(slot)*t;
            Point sight = (a.Ball*(1-t) + b.Ball*t - origin).Unit;
            Gaze = Math.Clamp(1.6f*Point.Dot(new Point(-facing.Y,facing.X),sight),-1,1) *
                   Soft(.6f + Point.Dot(facing,sight));
            float age = (tick-b.EventTick)*Pitch.Step;
            float effort = keeper ? MathF.Abs(Keeper.Between(a.Keeper,b.Keeper,t).Dive) :
                (a.Velocity(slot)*(1-t) + b.Velocity(slot)*t).Length / 7.5f;
            float tackle = keeper ? 0 : a.DuelAt(slot).Reach*(1-t) + b.DuelAt(slot).Reach*t;
            float feint = keeper ? 0 : MathF.Abs(a.DuelAt(slot).Shift*(1-t) + b.DuelAt(slot).Shift*t);
            bool strike = b.Controlled == slot && b.Flying;
            float hit = strike ? Bell((age-.05f)/.22f) * Soft((age + Pitch.Step)/Pitch.Step) : 0;
            float held = keeper && b.Event == Moment.Saved ? Soft(age/.31f) : 0;
            float attack = slot < Pitch.Attackers ? 1 : 0;
            float goal = b.Event == Moment.Goal ? Soft((age-.08f)/.45f) : 0;
            float breath = .5f + .5f*MathF.Sin(tick*.31f + slot*1.41f);
            Smile = Sat(goal * attack + held*.38f);
            Focus = Sat(.10f + .56f*effort + .61f*feint + .74f*tackle + .56f*hit +
                        goal*(.58f-attack) - .38f*held);
            Breath = Sat(.03f + .12f*breath + effort*(.24f+.42f*breath) + .57f*hit +
                         .29f*tackle + .48f*goal + .11f*held);
            KitMotion start = a.KitAt(slot), end = b.KitAt(slot);
            Vector3 top = Vector3.Lerp(start.Chest,end.Chest,t);
            Vector3 edge = Vector3.Lerp(start.Hem,end.Hem,t);
            cross = Math.Clamp(edge.X/.031f,-1,1);
            drag = Sat(edge.Z/.031f);
            ripple = Math.Clamp((edge.Y - top.Y + .44f*(edge.Z-top.Z))/.021f,-1,1);
            // Fingers are procedural. A forward swing tightens the hand a
            // little before the thumb follows. Release for balance on turns.
            // Keeper glove contact is authored by the separate wrist solve.
            float phase = keeper ? 0 : a.Phase(slot)*(1-t) + b.Phase(slot)*t;
            float grip = .27f + .55f*effort - .32f*feint - .23f*tackle - .17f*hit;
            float swing = .14f*effort*MathF.Sin(phase-.48f);
            float delayed = .11f*effort*MathF.Sin(phase-.88f);
            left = keeper ? 0 : Sat(grip + swing);
            right = keeper ? 0 : Sat(grip - swing);
            leftThumb = keeper ? 0 : Sat(.88f*grip + delayed);
            rightThumb = keeper ? 0 : Sat(.88f*grip - delayed);
        }

        public float Weight(int i) => i switch
        {
            0 => Breath, 1 => Focus, 2 => Smile,
            3 => Sat(cross), 4 => Sat(-cross), 5 => drag,
            6 => Sat(ripple), 7 => Sat(-ripple),
            8 => left, 9 => right, 10 => leftThumb, 11 => rightThumb,
            _ => throw new ArgumentOutOfRangeException(nameof(i))
        };

        // Rotate from the fingertip back to the palm. Smooth the influence
        // over each joint and use its original height for all three masks.
        private static void Hinge(ref Vector3 p, ref Vector3 n, float y, float axis, float joint, float radians)
        {
            float angle = radians * Soft(.5f + (joint-y)/.035f);
            float c = MathF.Cos(angle), s = MathF.Sin(angle);
            float x = p.X-axis, v = p.Y-joint;
            p.X = axis + c*x + s*v;
            p.Y = joint + c*v - s*x;
            n = new Vector3(c*n.X + s*n.Y, c*n.Y - s*n.X, n.Z);
        }

        private static Vector3 Hand(int shape, Build build, Vector3 bind, Vector3 normal, out Vector3 deltaNormal)
        {
            deltaNormal = default;
            int sign = (shape & 1) == 0 ? -1 : 1;
            if (sign*bind.X <= 0 || bind.Y >= .782f) return default;
            Vector3 p = new Vector3(sign*bind.X-build.Shoulder,bind.Y,bind.Z);
            Vector3 n = new Vector3(sign*normal.X,normal.Y,normal.Z);
            float web = Soft((p.Z-.018f)/.010f) * Soft((.193f-p.X)/.022f) * Soft((p.Y-.696f)/.014f);
            if (shape >= HandStart+2)
            {
                if (web <= .5f) return default;
                float angle = .62f*Soft(2*web-1)*Soft((.782f-p.Y)/.045f);
                float c = MathF.Cos(angle), s = MathF.Sin(angle);
                float x = p.X-.191f, z = p.Z-.023f;
                p.X = .191f + c*x - s*z;
                p.Z = .023f + s*x + c*z;
                n = new Vector3(c*n.X-s*n.Z,n.Y,s*n.X+c*n.Z);
            }
            else
            {
                if (web >= .5f || p.Y >= .751f) return default;
                // The four rays have different lengths and knuckle heights.
                // Use a continuous field across the webs to avoid hard seams.
                // Account for the splay. The ring fingertip would otherwise
                // pick up the shorter little finger's joint centres.
                float down = MathF.Max(0,.700f-p.Y);
                float middle = Soft((.001f-.22f*down-p.Z)/.008f);
                float ring = Soft((-.026f-.33f*down-p.Z)/.009f);
                float little = Soft((-.055f-.44f*down-p.Z)/.020f);
                float baseY = .718f + .002f*middle + .001f*ring + .002f*little;
                float baseX = .204f + .012f*middle + .006f*ring;
                float length = .087f + .008f*middle - .016f*ring - .025f*little;
                float bend = (1-Soft(2*web))*(.77f + .14f*middle + .12f*ring + .06f*little);
                Hinge(ref p,ref n,bind.Y,baseX-.024f,baseY-.72f*length,.41f*bend);
                Hinge(ref p,ref n,bind.Y,baseX-.013f,baseY-.43f*length,.76f*bend);
                Hinge(ref p,ref n,bind.Y,baseX,baseY,.59f*bend);
            }
            deltaNormal = new Vector3(sign*n.X,n.Y,n.Z)-normal;
            return new Vector3(sign*(p.X+build.Shoulder),p.Y,p.Z)-bind;
        }

        public static Vector3 Delta(int shape, byte surface, Vector3 p, Vector3 normal, Build build, out Vector3 deltaNormal)
        {
            deltaNormal = default;
            if (shape >= HandStart) return surface == 1 ? Hand(shape,build,p,normal,out deltaNormal) : default;
            return BodyDelta(shape,surface,p);
        }

        // Deltas act in bind space. The same geometry drives both shading
        // and the silhouette pass, including the number on the moving kit.
        private static Vector3 BodyDelta(int shape, byte surface, Vector3 p)
        {
            float x = MathF.Abs(p.X);
            float y = p.Y;
            if (shape <= 2)
            {
                if (surface != 0 || y < 1.515f || p.Z < .088f) return default;
                float front = Soft((p.Z - .088f)/.045f);
                if (shape == 0)
                {
                    float jaw = Soft((1.576f-y)/.015f)*Bell(x/.069f)*front;
                    return new Vector3(0,-.010f*jaw,-.004f*jaw);
                }
                if (shape == 1)
                {
                    float brow = Bell((y-1.653f)/.017f)*Bell((x-.021f)/.035f)*front;
                    return new Vector3(-Math.Sign(p.X)*.0016f*brow,-.0045f*brow,.0022f*brow);
                }
                float cheek = Bell((y-1.59f)/.043f)*Bell((x-.034f)/.034f)*front;
                float corner = Bell((y-1.568f)/.017f)*Bell((x-.023f)/.016f)*front;
                return new Vector3(Math.Sign(p.X)*.0032f*corner,.0034f*corner+.0022f*cheek,.002f*cheek);
            }
            if (surface < 2 || surface > 4 || y < .65f) return default;
            float wave = MathF.Sin(83*y + p.X*22 + p.Z*12);
            float side = Math.Sign(p.X);
            float face = Math.Clamp(p.Z/.06f,-1,1);
            float sign = shape == 4 || shape == 7 ? -1 : 1;
            if (surface == 2)
            {
                // Pin collar, shoulder seams and the tucked waistband.
                float free = Soft((y-.922f)/.073f)*Soft((1.375f-y)/.215f);
                if (shape < 5) return new Vector3(.012f*sign,.005f*side*sign,.004f*sign*wave)*free;
                if (shape == 5) return new Vector3(.003f*side,.006f,-.012f+.006f*face)*free;
                return new Vector3(.003f*side*wave,.006f*wave,.008f*face*wave)*sign*free;
            }
            // Let the sleeve cuffs and shorts hems trail their pinned seams.
            float cuff = surface == 3 ? Soft((1.35f-y)/.127f) : Soft((.865f-y)/.18f);
            if (shape < 5) return new Vector3(.006f*sign,.003f*side*sign,0)*cuff;
            if (shape == 5) return new Vector3(0,.004f,-.008f)*cuff;
            return new Vector3(.004f*side*wave,.004f*wave,.006f*face*wave)*sign*cuff;
        }
    }
}
