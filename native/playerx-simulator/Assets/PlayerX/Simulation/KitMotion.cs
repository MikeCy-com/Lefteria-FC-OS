using System;
using System.Numerics;

namespace PlayerX.Simulation
{
    // Four coupled masses per player. X is cross-body lag, Y is compression
    // and Z is drag. Displacements are in metres, in the player's frame.
    // Only the renderer consumes these samples. Never feed them back to play.
    public struct KitMotion
    {
        private Vector3 chest, hem, chestSpeed, hemSpeed;
        private Vector3 left, right, leftSpeed, rightSpeed;
        public Vector3 LeftPanel => left;
        public Vector3 RightPanel => right;
        public Vector3 Chest => chest;
        public Vector3 Hem => hem;
        private const float Step = Pitch.Step / 5;

        private static void Advance(ref Vector3 p, ref Vector3 v, Vector3 force, float k, float damping, float radius)
        {
            v += (force - k * p - damping * v) * Step;
            p += v * Step;
            if (p.LengthSquared() <= radius * radius) return;
            Vector3 axis = Vector3.Normalize(p);
            p = axis * radius;
            v -= axis * MathF.Max(0,Vector3.Dot(axis,v));
        }

        // The panels may drift towards the ribs as the player turns.
        // On contact remove inward velocity and attenuate tangential slip.
        // Limits are in the player's moving frame. There is no render history.
        internal static void RibContact(ref Vector3 p, ref Vector3 v, int side)
        {
            const float gap = .008f;
            if (side*p.X >= -gap) return;
            p.X = -side*gap;
            float pressure = MathF.Max(0,-side*v.X);
            v.X += side*pressure;
            float speed = MathF.Sqrt(v.Y*v.Y + v.Z*v.Z);
            float slip = MathF.Max(0,1-.28f*pressure/MathF.Max(.0001f,speed));
            v.Y *= slip;
            v.Z *= slip;
        }

        private void StepKit(Vector3 force, float pull)
        {
            // Semi-implicit Euler with 10 ms substeps. A stiffer shoulder
            // panel pulls a lighter free hem back towards the body.
            for (int i = 0; i < 5; i++)
            {
                Vector3 seam = (hem - chest) * 112 + (hemSpeed - chestSpeed) * 3;
                // Shoulder and waist stitch lines transmit the two side loads.
                // Compute every reaction from the same substep, before integrating.
                Vector3 anchor = .35f * chest + .65f * hem;
                Vector3 anchorSpeed = .35f * chestSpeed + .65f * hemSpeed;
                Vector3 a = (anchor - left) * 148 + (anchorSpeed - leftSpeed) * 3;
                Vector3 b = (anchor - right) * 148 + (anchorSpeed - rightSpeed) * 3;
                Vector3 twist = (right - left) * 43 + new Vector3(0, .72f * pull, pull);
                Advance(ref chest,ref chestSpeed,force * .55f + seam - .35f*(a+b),625,27,.012f);
                Advance(ref hem,ref hemSpeed,force - seam - .65f*(a+b),272,13,.034f);
                Advance(ref left,ref leftSpeed,force*.67f + a + twist,322,14,.023f);
                Advance(ref right,ref rightSpeed,force*.67f + b - twist,322,14,.023f);
                RibContact(ref left,ref leftSpeed,-1);
                RibContact(ref right,ref rightSpeed,1);
            }
        }

        internal static void Record(Frame last, Frame next)
        {
            for (int i = 0; i <= Pitch.Count; i++) Record(last,next,i);
        }

        // A match actor has its own sample pair. Only that actor's kit
        // belongs to the pair, even when another shirt shares its rig.
        internal static void Record(Frame last, Frame next, int i)
        {
            Vector3 force;
            float pull;
            if (i == Pitch.Count)
            {
                float speed = (next.Keeper.Y - last.Keeper.Y) / Pitch.Step;
                float tip = (next.Keeper.Dive - last.Keeper.Dive) / Pitch.Step;
                float lift = (next.Keeper.Hands - last.Keeper.Hands) / Pitch.Step;
                pull = Math.Clamp(tip + speed,-9,9);
                force = new Vector3(1.7f * tip + speed, -lift + Math.Abs(tip), .24f * speed * speed);
            }
            else
            {
                Point v = next.Velocity(i), look = next.Heading(i);
                Point right = new Point(-look.Y,look.X);
                Point a = ((v - last.Velocity(i)) * (1 / Pitch.Step)).Limit(24);
                float strike = next.Flying && next.Controlled == i && next.Tick == next.EventTick ? 1 : 0;
                float yaw = Point.Dot(right,last.Heading(i))/Pitch.Step;
                pull = Math.Clamp(.94f*yaw + .73f*MathF.Sin(next.Phase(i))*v.Length + strike*9,-12,12);
                float bounce = MathF.Sin(next.Phase(i)*2) * v.Length;
                force = new Vector3(-.44f * Point.Dot(a,right) - 3 * next.DuelAt(i).Lean + strike * 6,
                                    .42f * bounce + strike * 5, .127f * v.Length * Point.Dot(v,look) +
                                    .27f * Point.Dot(a,look) + strike * 2);
            }
            var motion = last.KitAt(i);
            motion.StepKit(force,pull);
            next.Kits[i] = motion;
        }
    }
}
