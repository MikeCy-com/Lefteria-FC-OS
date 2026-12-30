using System;
using System.Numerics;

namespace PlayerX.Simulation
{
    // Metres. Attack runs from left to right. Positive Y is the near touchline.
    public readonly struct Point
    {
        public readonly float X, Y;
        public Point(float x, float y) { X = x; Y = y; }
        public float Length => (float)Math.Sqrt(X * X + Y * Y);
        public static Point operator +(Point a, Point b) => new Point(a.X + b.X, a.Y + b.Y);
        public static Point operator -(Point a, Point b) => new Point(a.X - b.X, a.Y - b.Y);
        public static Point operator *(Point a, float s) => new Point(a.X * s, a.Y * s);
        public static float Dot(Point a, Point b) => a.X * b.X + a.Y * b.Y;
        public Point Limit(float max)
        {
            float length = Length;
            return length > max ? this * (max / length) : this;
        }
        public Point Unit => Length > 0.0001f ? this * (1f / Length) : default;
        public Point OnPitch => new Point(Math.Clamp(X, .45f, Pitch.GoalLine - .55f),
                                          Math.Clamp(Y, .45f, Pitch.Width - .45f));
    }

    public static class Pitch
    {
        public const int Attackers = 4, Count = 7;
        public const float Length = 32, Width = 21, Step = .05f;
        public const float GoalLine = Length - .27f, GoalWidth = 5.2f, Crossbar = 2.05f, Radius = .11f;
        private static readonly int[] Numbers = { 9, 11, 7, 10, 2, 4, 5 };
        private static readonly Point[] Start = {
            new Point(15.5f, 10.5f), new Point(23.7f, 5.8f), new Point(22.6f, 15.8f),
            new Point(9.9f, 12.7f), new Point(19.1f, 3.6f), new Point(26.9f, 13.9f),
            new Point(11.9f, 4.7f)
        };
        public static int Number(int slot) => Numbers[slot];
        public static Point Home(int slot) => Start[slot];
        public static float StrideHz(float speed) => Math.Min(2.72f, .68f + speed * .295f);
    }

    public enum Kick { None, Pass, Cross, Shot }
    public enum Moment { Ready, Running, Pass, Cross, Shot, Received, Goal, Wide, Intercepted, Saved, Parried, Recovered }

    public readonly struct Controls
    {
        public readonly Point Move;
        public readonly bool Sprint, Preparing, Cut;
        public readonly Kick Action;
        public readonly int Receiver;
        public readonly float Aim;
        public readonly float? ShotYaw;
        public readonly float Lift;

        // Receiver is a jersey number. Zero means choose using the movement direction.
        // Aim is a signed lateral offset in metres from the middle of the goal.
        // A first-person shot uses the camera heading at the instant of release.
        public Controls(Point move, bool sprint = false, Kick action = Kick.None, int receiver = 0,
                        float aim = 0, float? shotYaw = null, float lift = 0, bool preparing = false, bool cut = false)
        {
            Move = move.Limit(1);
            Sprint = sprint;
            Preparing = preparing;
            Cut = cut;
            Action = action;
            Receiver = receiver;
            Aim = Math.Clamp(aim, -5f, 5f);
            ShotYaw = shotYaw;
            Lift = Math.Clamp(lift, 0f, 1f);
        }
    }

    // Public readers see snapshots. Only the simulator assembly can write them.
    public sealed class Frame
    {
        internal readonly KitMotion[] Kits = new KitMotion[Pitch.Count + 1];
        public KitMotion KitAt(int slot) => Kits[slot];
        public KeeperLanding Landing { get; internal set; }
        public Reception Reception { get; internal set; }
        public BrakingTurn Pivot { get; internal set; }
        public int ExitSlot { get; internal set; }
        public Point ExitFacing { get; internal set; }
        public Point ReleaseFacing { get; internal set; }
        public bool TurningRelease { get; internal set; }
        public Point TurnTouch { get; internal set; }
        // Signed distance ahead of the hips and height above the turf,
        // in metres, one tick after a cross during a turn.
        public Point CrossExit { get; internal set; }
        public bool FirstTimeRelease => ReleaseFacing.X != 0 || ReleaseFacing.Y != 0;
        public float KeeperVelocity { get; internal set; }
        internal readonly Duel[] Duels = new Duel[Pitch.Count];
        public Duel DuelAt(int slot) => Duels[slot];
        public GoalNet Net { get; internal set; }
        public int Tackler { get; internal set; } = -1;
        internal readonly Point[] Positions = new Point[Pitch.Count];
        internal readonly Point[] Velocities = new Point[Pitch.Count];
        internal readonly float[] Phases = new float[Pitch.Count];
        // Per passer, so two quick returns can unwind independently.
        internal readonly Point[] FollowFacing = new Point[Pitch.Attackers];
        internal readonly Point[] Headings = new Point[Pitch.Count];
        public float Phase(int slot) => Phases[slot];
        public Point Heading(int slot) => Headings[slot];
        public Point FollowHeading(int slot) => slot >= 0 && slot < Pitch.Attackers ? FollowFacing[slot] : default;
        public Keeper Keeper { get; internal set; }
        public Quaternion Orientation { get; internal set; }

        // Rolling without slip on the ground, reduced spin while in flight.
        // Sample the signed arc, since a fast pass can turn more than 180°
        // per tick and shortest-path quaternion interpolation would reverse it.
        public Quaternion SpinFrom(Frame previous, float fraction)
        {
            var travel = Ball - previous.Ball;
            float distance = travel.Length;
            if (distance < .00001f || fraction <= 0) return previous.Orientation;
            float turn = distance * fraction / Pitch.Radius;
            var axis = new Vector3(-travel.Y / distance, 0, -travel.X / distance);
            // Rotate the cover about an inclined axis on flight, not the
            // rolling axis. Crosses have backspin, driven shots topspin.
            // Use the leaving frame, including a save or a receiver's
            // final interval. Spin never steers the underlying trajectory.
            if (previous.Event == Moment.Cross || previous.Event == Moment.Shot)
            {
                bool cross = previous.Event == Moment.Cross;
                float side = Math.Clamp(travel.Y / distance * 1.8f,-.68f,.68f);
                axis = Vector3.Normalize((cross ? -axis : axis) + Vector3.UnitY * side);
                turn *= cross ? .36f : .25f;
            }
            else if (Height > Pitch.Radius || previous.Height > Pitch.Radius) turn *= .43f;
            var step = Quaternion.CreateFromAxisAngle(axis, turn);
            return Quaternion.Normalize(step * previous.Orientation);
        }

        public Point Position(int slot) => Positions[slot];
        public Point Velocity(int slot) => Velocities[slot];
        public int Tick { get; internal set; }
        public int Controlled { get; internal set; }
        public Point Ball { get; internal set; }
        public float Height { get; internal set; }
        public float Backswing { get; internal set; }
        public Moment Event { get; internal set; }
        public int EventTick { get; internal set; }
        internal Point LooseVelocity;
        internal float LooseRise;
        public bool Loose => Event == Moment.Parried;
        public bool CanKick => Controlled >= 0 && !Flying && !Finished;
        public bool Flying => Event == Moment.Pass || Event == Moment.Cross || Event == Moment.Shot;
        public bool Finished => Event == Moment.Goal || Event == Moment.Wide || Event == Moment.Intercepted || Event == Moment.Saved;

        internal void Mark(Moment next)
        {
            Event = next;
            EventTick = Tick;
        }
    }
}
