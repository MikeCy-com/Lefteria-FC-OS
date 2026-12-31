using System;
using System.Numerics;

namespace PlayerX.Simulation
{
    // Dimensions are measured to the goal lines and the clear inner faces.
    // Pitch remains the immutable practice pitch, including its legacy inset.
    public readonly struct FormatPitch
    {
        public readonly int Size, Defenders, Midfielders;
        public readonly float Length, Width, GoalWidth, Bar;
        public const float Tube = .045f;
        public float PostAxis => GoalWidth*.5f+Tube;
        public float BarAxis => Bar+Tube;
        public float NetDepth => Size==11 ? 2.2f : 1.65f;
        public Point Centre => new Point(Length*.5f,Width*.5f);

        public FormatPitch(int size)
        {
            Size = size;
            (Length,Width,GoalWidth,Bar,Defenders,Midfielders) = size switch
            {
                5 => (40f,20f,3f,2f,1,2),
                7 => (45f,40f,5f,2f,2,3),
                9 => (60f,40f,5f,2f,3,3),
                11 => (105f,65f,7.32f,2.44f,4,3),
                _ => throw new ArgumentOutOfRangeException(nameof(size))
            };
        }

        internal FormatRole Role(int local) => local==0 ? FormatRole.Keeper : local<=Defenders ? FormatRole.Back :
            local<=Defenders+Midfielders ? FormatRole.Midfield : FormatRole.Forward;

        internal Point Limit(Point p, float inset=.35f) =>
            new Point(Math.Clamp(p.X,inset,Length-inset),Math.Clamp(p.Y,inset,Width-inset));
    }

    public enum FormatEvent { KickOff, Play, Pass, Cross, Shot, Post, Save, Goal, Out, FullTime }
    public enum FormatRole { Keeper, Back, Midfield, Forward }

    // X is along the field, Y is the height, Z increases towards the near
    // touchline. The renderer reverses Z exactly once at the world boundary.
    internal sealed class FormatBall
    {
        public Vector3 Position, Velocity;
        public float Curl;
        public Point Plan => new Point(Position.X,Position.Z);
        public void Place(Point position)
        {
            Position = new Vector3(position.X,Pitch.Radius,position.Y);
            Velocity = default;
            Curl = 0;
        }

        // Closest point on the actual upright or bar. Substeps limit travel
        // to under half the combined frame/ball radius at the hardest shot.
        private bool Strike(Vector3 axis)
        {
            var normal = Position-axis;
            const float distance = Pitch.Radius+FormatPitch.Tube;
            float depth = normal.LengthSquared();
            if (depth>=distance*distance || depth<1e-12f) return false;
            normal *= 1/MathF.Sqrt(depth);
            Position = axis + normal*distance;
            float speed = Vector3.Dot(Velocity,normal);
            if (speed>=0) return false;
            Velocity -= normal*(1.68f*speed);
            Curl *= .4f;
            return true;
        }

        internal FormatEvent Step(FormatPitch field)
        {
            const int parts = 20;
            const float dt = Pitch.Step/parts, r = Pitch.Radius;
            bool hit = false;
            for (int i=0; i<parts; ++i)
            {
                var v = Velocity;
                Velocity += dt*(new Vector3(-v.Z*Curl,-9.81f,v.X*Curl)-.009f*v.Length()*v);
                Curl *= 1-.85f*dt;
                Position += Velocity*dt;
                if (Position.Y<r)
                {
                    Position.Y = r;
                    Velocity.Y = Velocity.Y<-.9f ? -.49f*Velocity.Y : 0;
                    Velocity *= 1-1.08f*dt;
                }
                float x = Position.X<field.Length*.5f ? 0 : field.Length;
                float z = Position.Z-field.Width*.5f;
                if (Math.Abs(Position.X-x)<r+FormatPitch.Tube && Math.Abs(z)<field.PostAxis+.2f)
                {
                    float edge = Math.Sign(z)*field.PostAxis;
                    if (Math.Abs(z)>1)
                        hit |= Strike(new Vector3(x,Math.Min(Position.Y,field.BarAxis),field.Width*.5f+edge));
                    hit |= Strike(new Vector3(x,field.BarAxis,field.Width*.5f+
                        Math.Clamp(z,-field.PostAxis,field.PostAxis)));
                }
                if (Position.X < -r || Position.X > field.Length+r)
                    return Math.Abs(Position.Z-field.Width*.5f) <= field.GoalWidth*.5f-r &&
                           Position.Y <= field.Bar-r ? FormatEvent.Goal : FormatEvent.Out;
                if (Position.Z < -r || Position.Z > field.Width+r) return FormatEvent.Out;
            }
            return hit ? FormatEvent.Post : FormatEvent.Play;
        }

        internal void IntoNet(FormatPitch field)
        {
            float sign = Position.X>field.Length*.5f ? 1 : -1;
            float line = sign>0 ? field.Length : 0;
            Velocity.Y -= 9.81f*Pitch.Step;
            Position += Velocity*Pitch.Step;
            float range = field.GoalWidth*.5f-Pitch.Radius;
            if ((Position.X-line)*sign > field.NetDepth-Pitch.Radius)
            {
                Position.X = line+sign*(field.NetDepth-Pitch.Radius);
                Velocity.X *= -.18f;
            }
            Position.X = line+sign*Math.Max(Pitch.Radius,sign*(Position.X-line));
            Position.Z = field.Width*.5f+Math.Clamp(Position.Z-field.Width*.5f,-range,range);
            Position.Y = Math.Clamp(Position.Y,Pitch.Radius,field.Bar-Pitch.Radius);
            Velocity *= .79f;
        }
    }
}
