using System;
using System.Numerics;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // Shape the existing topology once. The eye surfaces travel in the same
    // field as the socket, while the eyebrow, lid and mouth retain their rig.
    internal static partial class ScanRelief
    {
        private static float Smooth(float x)
        {
            x = Math.Clamp(x,0,1);
            return x*x*(3-2*x);
        }

        private static float Read(sbyte[] values, int cols, float u, float v)
        {
            float x = Math.Clamp(u,0,cols-1), y = Math.Clamp(v,0,values.Length/cols-1);
            int i = Math.Min((int)x,cols-2), j = Math.Min((int)y,values.Length/cols-2);
            int k = j*cols+i;
            float a = values[k]+(values[k+1]-values[k])*(x-i);
            float b = values[k+cols]+(values[k+cols+1]-values[k+cols])*(x-i);
            return (a+(b-a)*(y-j))/120f;
        }

        private static float Height(Vector3 p,Build build,bool head)
        {
            float x = MathF.Abs(p.X);
            if (head)
            {
                float front = Smooth((p.Z-.084f)/.043f);
                float edge = Smooth((.067f-x)/.020f)*Smooth((p.Y-1.522f)/.019f)*Smooth((1.714f-p.Y)/.033f);
                float shape = Math.Clamp((build.Muscle-1.08f)/.04f,-1,1);
                float u = x*(1-.038f*shape)/.002f;
                float v = (p.Y-1.522f+.005f*shape*(p.Y-1.636f))/.002f;
                return (.0049f+.00065f*shape)*Read(Face,35,u,v)*front*edge;
            }
            float mask = Smooth((p.Z-.011f)/.068f)*Smooth((.182f-x)/.042f)*
                         Smooth((p.Y-1.285f)/.058f)*Smooth((1.46f-p.Y)/.033f);
            return .0052f*Read(Clavicle,42,x/(.0042f*build.Chest),(p.Y-1.285f)/.006f)*mask;
        }

        // A small fraction of the measured taper preserves each build's
        // existing muscle volume. Distances are relative to the bind axes.
        private static float Scale(short[] data,float u)
        {
            float t = Math.Clamp(u,0,1)*(data.Length-1);
            int i = Math.Min((int)t,data.Length-2);
            float section = data[i]+(data[i+1]-data[i])*(t-i);
            return .000104f*section*Smooth(u*7)*Smooth((1-u)*7);
        }

        private static void Limb(bool arm, Build build, ref Vector3 p, ref Vector3 n)
        {
            float length = arm ? .392f : .60f;
            float u = (p.Y-(arm ? .843f : .150f))/length;
            float x = p.X-Math.Sign(p.X)*(arm ? .216f+build.Shoulder : .101f);
            float z = p.Z-(arm ? .014f : -.024f);
            short[] width = arm ? ArmWidth : LegWidth;
            short[] depth = arm ? ArmDepth : LegDepth;
            float sx = Scale(width,u), sz = Scale(depth,u);
            const float du = .002f;
            float Slope(short[] data) => (Scale(data,u+du)-Scale(data,u-du))/(2*du*length);
            n.X /= 1+sx;
            n.Z /= 1+sz;
            n.Y -= n.X*x*Slope(width)+n.Z*z*Slope(depth);
            p.X += sx*x;
            p.Z += sz*z;
        }

        internal static void Apply(int surface, Build build, ref Vector3 p, ref Vector3 n)
        {
            if ((surface==0 || surface==4 || surface==5) && p.Y>.150f && p.Y<.750f)
            {
                Limb(false,build,ref p,ref n);
                return;
            }
            if ((surface==0 || surface==3) && p.Y>.843f && p.Y<1.235f && MathF.Abs(p.X)>.12f)
            {
                Limb(true,build,ref p,ref n);
                return;
            }
            bool head = surface == 0 || surface == 9;
            if (head ? p.Z <= .084f || p.Y <= 1.522f || p.Y >= 1.714f || MathF.Abs(p.X)>=.067f
                     : surface != 2 || p.Y <= 1.285f || p.Y >= 1.46f || p.Z<=.011f) return;
            const float step = .0011f;
            float dz = Height(p,build,head);
            float Slope(Vector3 point, Vector3 axis) =>
                (Height(point+step*axis,build,head)-Height(point-step*axis,build,head))/(2*step);
            // Inverse transpose of (x,y,z+h). Include depth taper at seams.
            float nz = n.Z/MathF.Max(.5f,1+Slope(p,Vector3.UnitZ));
            n = Vector3.Normalize(new Vector3(n.X-nz*Slope(p,Vector3.UnitX),n.Y-nz*Slope(p,Vector3.UnitY),nz));
            p.Z += dz;
        }
    }
}
