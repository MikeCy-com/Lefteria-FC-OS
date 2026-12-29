using System;
using System.Numerics;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // Short tapered locks in head space. Build once per squad, attach to the
    // animated head and hide with the detailed athlete at distance.
    internal sealed class HairMesh
    {
        private readonly struct Cut
        {
            public readonly float Sweep, Length, Rise, Curl, Temple;
            public readonly int Tint;
            public Cut(float sweep,float length,float rise,float curl,float temple,int tint)
            {
                Sweep = sweep; Length = length; Rise = rise; Curl = curl; Temple = temple; Tint = tint;
            }
        }

        private static readonly Cut[] Cuts = {
            new Cut(.76f,.047f,.016f,.003f,1.42f,0x30231f),
            new Cut(.1f,.009f,.019f,.007f,1.76f,0x201a19),
            new Cut(-.81f,.033f,.013f,.002f,1.46f,0x77543b),
            new Cut(-.45f,.053f,.013f,.003f,1.49f,0x211916),
            new Cut(.08f,.013f,.008f,.0034f,1.41f,0x1d1716),
            new Cut(1.44f,.052f,.023f,.006f,1.55f,0x251d1c),
            new Cut(.64f,.026f,.024f,.009f,1.79f,0x37241a),
            new Cut(.12f,.013f,.014f,.005f,1.51f,0x1e1917)
        };

        // Six rings with a tapered, triangular section. Keep a single
        // material and a fixed 16-bit index budget for each hairstyle.
        private const int Locks = 352, Rings = 6, Sides = 3;
        public readonly Vector3[] Points = new Vector3[Locks*Rings*Sides];
        public readonly Vector3[] Normals = new Vector3[Locks*Rings*Sides];
        public readonly Vector3[] Strand = new Vector3[Locks*Rings*Sides];
        public readonly int[] Triangles = new int[Locks*(Rings-1)*Sides*6];
        public readonly int Tint;

        public HairMesh(int slot)
        {
            Cut cut = Cuts[slot];
            Tint = cut.Tint;
            Build profile = Build.For(slot);
            int point = 0, index = 0;
            uint seed = 9137u + (uint)slot*331u;
            float Random()
            {
                seed = unchecked(seed*1664525u + 1013904223u);
                return (seed >> 8) * (1f/16777216);
            }
            for (int lockId = 0; lockId < Locks; lockId++)
            {
                float longitude = 2.39996323f*lockId + Random()*.073f;
                float front = MathF.Cos(longitude);
                float edge = cut.Temple - (cut.Temple - .978f)*MathF.Max(0,front*front*front);
                float ratio = (lockId + .5f) / Locks;
                float angle = edge * MathF.Sqrt(ratio);
                float radius = MathF.Sin(angle);
                var dir = new Vector3(MathF.Sin(longitude)*radius,MathF.Cos(angle),front*radius);
                var root = new Vector3(dir.X*.0745f,1.637f+dir.Y*.115f,.047f+dir.Z*.106f);
                var normal = Vector3.Normalize(new Vector3(dir.X*1.45f,dir.Y,dir.Z));
                Anatomy.Refine(6,profile,ref root,ref normal);
                root.Y -= 1.545f;
                Vector3 flow = new Vector3(cut.Sweep + (Random()-.5f)*.41f,.12f,-1);
                Vector3 cross = Vector3.Cross(normal,flow);
                Vector3 axis = cross.LengthSquared() < .000001f ? Vector3.UnitX : Vector3.Normalize(cross);
                Vector3 tangent = Vector3.Normalize(Vector3.Cross(axis,normal));
                float size = (.68f + Random()*.48f)*(1 - .52f*ratio*ratio);
                float phase = Random()*MathF.PI*2;
                float shade = .69f + .56f*Random();
                float width = (.0052f+.0044f*Random())*(1 - .27f*ratio);
                for (int step = 0; step < Rings; step++)
                {
                    float t = step/(float)(Rings-1);
                    float wave = MathF.Sin(phase + 6.7f*t);
                    float h = cut.Rise * MathF.Sin(t*2.65f) - .006f*(1-t);
                    Vector3 middle = root + size * (tangent*(cut.Length*t) +
                        normal*(h + cut.Curl*.48f*wave*t) + axis*(cut.Curl*wave*t));
                    float r = width*(1 - .985f*t*t);
                    for (int j = 0; j < Sides; j++)
                    {
                        float a = j*(2*MathF.PI/Sides) + .21f*wave;
                        float lateral = MathF.Sin(a), depth = MathF.Cos(a);
                        Points[point] = middle + r*(axis*lateral + normal*(depth*.65f));
                        Normals[point] = Vector3.Normalize(normal*(1+.37f*depth) + .81f*axis*lateral);
                        Strand[point] = new Vector3(lateral*.5f+.5f,t,shade);
                        if (step > 0)
                        {
                            int other = j == Sides-1 ? point - j : point + 1;
                            Triangles[index++] = point-Sides;
                            Triangles[index++] = point;
                            Triangles[index++] = other;
                            Triangles[index++] = point-Sides;
                            Triangles[index++] = other;
                            Triangles[index++] = other-Sides;
                        }
                        point++;
                    }
                }
            }
        }
    }
}
