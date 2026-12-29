using System;
using System.Numerics;

namespace PlayerX.Simulation
{
    // Two coupled masses per player. X is cross-body lag, Y is compression
    // and Z is drag. Displacements are in metres, in the player's frame.
    // Only the renderer consumes these samples. Never feed them back to play.
    public struct KitMotion
    {
        private Vector3 chest, hem, chestSpeed, hemSpeed;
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

        private void StepKit(Vector3 force)
        {
            // Semi-implicit Euler with 10 ms substeps. A stiffer shoulder
            // panel pulls a lighter free hem back towards the body.
            for (int i = 0; i < 5; i++)
            {
                Vector3 seam = (hem - chest) * 112 + (hemSpeed - chestSpeed) * 3;
                Advance(ref chest,ref chestSpeed,force * .55f + seam,625,27,.012f);
                Advance(ref hem,ref hemSpeed,force - seam,272,13,.034f);
            }
        }

        internal static void Record(Frame last, Frame next)
        {
            for (int i = 0; i <= Pitch.Count; i++)
            {
                Vector3 force;
                if (i == Pitch.Count)
                {
                    float speed = (next.Keeper.Y - last.Keeper.Y) / Pitch.Step;
                    float tip = (next.Keeper.Dive - last.Keeper.Dive) / Pitch.Step;
                    float lift = (next.Keeper.Hands - last.Keeper.Hands) / Pitch.Step;
                    force = new Vector3(1.7f * tip + speed, -lift + Math.Abs(tip), .24f * speed * speed);
                }
                else
                {
                    Point v = next.Velocity(i), look = next.Heading(i);
                    Point right = new Point(-look.Y,look.X);
                    Point a = ((v - last.Velocity(i)) * (1 / Pitch.Step)).Limit(24);
                    float strike = next.Flying && next.Controlled == i && next.Tick == next.EventTick ? 1 : 0;
                    float bounce = MathF.Sin(next.Phase(i)*2) * v.Length;
                    force = new Vector3(-.44f * Point.Dot(a,right) - 3 * next.DuelAt(i).Lean + strike * 6,
                                        .42f * bounce + strike * 5, .127f * v.Length * Point.Dot(v,look) +
                                        .27f * Point.Dot(a,look) + strike * 2);
                }
                var motion = last.KitAt(i);
                motion.StepKit(force);
                next.Kits[i] = motion;
            }
        }
    }
}
