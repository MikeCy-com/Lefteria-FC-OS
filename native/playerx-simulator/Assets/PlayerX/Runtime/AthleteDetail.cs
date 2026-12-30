using System;
using System.Numerics;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // One cached set of displacement fields per body mesh. A renderer owns
    // only its weights, so two players sharing a build can react independently.
    internal readonly struct AthleteDetail
    {
        public const int HandStart = 8, PanelStart = 12, Count = 16;
        public static bool IsHand(int shape) => shape >= HandStart && shape < PanelStart;
        private readonly float leftLift, rightLift;
        public readonly float Breath, Focus, Smile, Gaze, Splay;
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
            // Preserve the passer's effort through an early pickup, even
            // though the receiving player's event now owns the second frame.
            bool handoff = a.Controlled == slot && a.Flying && !b.Flying;
            float kickTime = handoff ? (tick-a.EventTick)*Pitch.Step : age;
            float hit = handoff || (b.Controlled == slot && b.Flying) ?
                Bell((kickTime-.05f)/.22f) * Soft((kickTime+Pitch.Step)/Pitch.Step) : 0;
            if (handoff) hit *= 1-Soft(t);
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
            float Lift(Vector3 p) => Math.Clamp((p.Y-top.Y+.62f*(p.Z-top.Z))/.019f,-1,1);
            leftLift = Lift(Vector3.Lerp(start.LeftPanel,end.LeftPanel,t));
            rightLift = Lift(Vector3.Lerp(start.RightPanel,end.RightPanel,t));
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
            // Uncurl the outside hand at the plant. Keep the inside hand
            // relaxed around the tucked elbow. Do not straighten every digit.
            int turn = MatchMotion.BrakingWindow(a,b,slot,t,out _,out _,out float load);
            float openLeft = turn > 0 ? load : 0;
            float openRight = turn < 0 ? load : 0;
            Splay = keeper ? 0 : Sat(.15f + .54f*feint + .50f*tackle + .28f*hit - .12f*effort + .30f*load);
            left = keeper ? 0 : Sat(grip + swing - .29f*openLeft + .12f*openRight);
            right = keeper ? 0 : Sat(grip - swing - .29f*openRight + .12f*openLeft);
            leftThumb = keeper ? 0 : Sat(.88f*grip + delayed - .19f*openLeft);
            rightThumb = keeper ? 0 : Sat(.88f*grip - delayed - .19f*openRight);
        }

        public float Weight(int i) => i switch
        {
            0 => Breath, 1 => Focus, 2 => Smile,
            3 => Sat(cross), 4 => Sat(-cross), 5 => drag,
            6 => Sat(ripple), 7 => Sat(-ripple),
            8 => left, 9 => right, 10 => leftThumb, 11 => rightThumb,
            12 => Sat(leftLift), 13 => Sat(-leftLift), 14 => Sat(rightLift), 15 => Sat(-rightLift),
            _ => throw new ArgumentOutOfRangeException(nameof(i))
        };

        // Soft tissue only. FingerRig owns articulation, while these four
        // small shapes compress the palm and lift the knuckles under load.
        private static Vector3 Hand(int shape, Build build, Vector3 bind, Vector3 normal)
        {
            int sign = (shape & 1) == 0 ? -1 : 1;
            if (sign*bind.X <= 0 || bind.Y >= .782f) return default;
            float x = sign*bind.X - build.Shoulder;
            float pad = shape >= HandStart+2 ?
                Bell((bind.Y-.747f)/.033f)*Bell((bind.Z-.024f)/.026f)*Soft((.212f-x)/.037f) :
                Bell((bind.Y-.723f)/.024f)*Soft((.028f-bind.Z)/.024f);
            return normal * (pad * (sign*normal.X > 0 ? .0022f : -.0011f));
        }

        public static Vector3 Delta(int shape, byte surface, Vector3 p, Vector3 normal, Build build)
        {
            if (IsHand(shape)) return surface == 1 ? Hand(shape,build,p,normal) : default;
            return BodyDelta(shape,surface,p);
        }

        // Differentiate the displacement along a tangent frame, in metres.
        // This is a mesh build cost only. Bound the bend per channel so that
        // linear combinations of independently weighted shapes stay stable.
        internal static Vector3 NormalDelta(int shape, byte surface, Vector3 p, Vector3 n)
        {
            if (IsHand(shape) || BodyDelta(shape,surface,p) == Vector3.Zero) return default;
            const float h = .0008f;
            Vector3 axis = MathF.Abs(n.Y) > .85f ? Vector3.UnitX : Vector3.UnitY;
            Vector3 u = Vector3.Normalize(Vector3.Cross(axis,n));
            Vector3 v = Vector3.Cross(n,u);
            Vector3 Slope(Vector3 d) => d + (BodyDelta(shape,surface,p+h*d) -
                                             BodyDelta(shape,surface,p-h*d))/(2*h);
            Vector3 tilted = Vector3.Cross(Slope(u),Slope(v));
            if (tilted.LengthSquared() < 1e-8f || Vector3.Dot(tilted,n) <= 0) return default;
            Vector3 difference = Vector3.Normalize(tilted)-n;
            float limit = shape >= PanelStart ? .14f : .31f;
            return difference * (limit/MathF.Max(limit,difference.Length()));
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
                    float lip = Bell((y-1.558f)/.012f)*Bell(x/.033f)*front;
                    return new Vector3(0,-.011f*jaw,-.004f*jaw+.0022f*lip);
                }
                if (shape == 1)
                {
                    float brow = Bell((y-1.653f)/.017f)*Bell((x-.021f)/.035f)*front;
                    float squint = Bell((y-1.615f)/.014f)*Bell((x-.036f)/.025f)*front;
                    float furrow = Math.Clamp(p.X/.009f,-1,1)*brow;
                    return new Vector3(-.0018f*furrow,-.0052f*brow+.0019f*squint,.0028f*brow+.0013f*squint);
                }
                float cheek = Bell((y-1.59f)/.043f)*Bell((x-.034f)/.034f)*front;
                float corner = Bell((y-1.568f)/.017f)*Bell((x-.023f)/.016f)*front;
                return new Vector3(Math.Sign(p.X)*.0032f*corner,.0034f*corner+.0022f*cheek,.002f*cheek);
            }
            if (surface < 2 || surface > 4 || y < .65f) return default;
            float wave = MathF.Sin(83*y + p.X*22 + p.Z*12);
            float side = Math.Clamp(p.X/.032f,-1,1);
            float face = Math.Clamp(p.Z/.06f,-1,1);
            float sign = shape == 4 || shape == 7 ? -1 : 1;
            if (shape >= PanelStart)
            {
                float wing = shape < PanelStart+2 ? -1 : 1;
                float edge = Soft((wing*p.X-.012f)/.09f);
                float pin = surface == 2 ? Soft((y-.922f)/.075f)*Soft((1.375f-y)/.185f) :
                            surface == 3 ? Soft((1.35f-y)/.16f) : Soft((.865f-y)/.175f);
                float crease = MathF.Sin(59*y-35*x+23*p.Z);
                float lift = edge*pin*((shape&1) == 0 ? 1 : -1);
                return new Vector3(wing*.0025f*crease,.006f+.002f*crease,
                                   -.004f+.0035f*face*crease)*lift;
            }
            if (surface == 2)
            {
                // Pin collar, shoulder seams and the tucked waistband.
                float free = Soft((y-.922f)/.073f)*Soft((1.375f-y)/.215f);
                // Bias folds run from the loaded side seam to the opposite hip.
                // Keep the centre continuous as the pull crosses the ribcage.
                float flank = Math.Clamp(p.X/.128f,-1,1);
                float waist = Bell((y-1.038f)/.13f);
                if (shape < 5)
                {
                    float tension = MathF.Sin(78*y - sign*49*p.X + 11*p.Z);
                    float ridge = (.004f + .004f*waist)*tension*(.8f+.2f*sign*flank);
                    return new Vector3(.012f*sign + .55f*flank*ridge,.006f*flank*sign,face*ridge)*free;
                }
                if (shape == 5)
                {
                    float bunch = waist*MathF.Sin(116*y + 28*x + 5*p.X);
                    return new Vector3(.004f*flank,.006f+.002f*bunch,-.010f+face*(.005f+.003f*bunch))*free;
                }
                return new Vector3(.005f*flank*wave,.006f*wave,.010f*face*wave)*sign*free;
            }
            // Let the sleeve cuffs and shorts hems trail their pinned seams.
            float cuff = surface == 3 ? Soft((1.35f-y)/.127f) : Soft((.865f-y)/.18f);
            float roll = MathF.Sin(101*y - 38*p.Z + 17*x);
            if (shape < 5) return new Vector3(.007f*sign,.004f*side*sign,.003f*sign*roll)*cuff;
            if (shape == 5) return new Vector3(.003f*side*roll,.004f,-.009f+.003f*roll)*cuff;
            return new Vector3(.004f*side*wave,.004f*wave,.006f*face*wave)*sign*cuff;
        }
    }
}
