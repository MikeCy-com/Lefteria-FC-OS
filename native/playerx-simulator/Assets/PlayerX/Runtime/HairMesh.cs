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
            new Cut(1.05f,.058f,.012f,.004f,1.62f,0x261d1a),
            new Cut(.1f,.009f,.019f,.007f,1.76f,0x201a19),
            new Cut(-1.16f,.046f,.011f,.003f,1.61f,0x63422c),
            new Cut(-.45f,.053f,.013f,.003f,1.49f,0x211916),
            new Cut(.08f,.013f,.008f,.0034f,1.41f,0x1d1716),
            new Cut(1.44f,.052f,.023f,.006f,1.55f,0x251d1c),
            new Cut(.64f,.026f,.024f,.009f,1.79f,0x37241a),
            new Cut(.12f,.013f,.014f,.005f,1.51f,0x1e1917)
        };

        // Six rings with a tapered, triangular section. Keep a single
        // material and a fixed 16-bit index budget for each hairstyle.
        internal const int Locks = 704;
        private const int Rings = 6, Sides = 3;
        public readonly Vector3[] Points = new Vector3[Locks*Rings*Sides];
        public readonly Vector3[] Normals = new Vector3[Locks*Rings*Sides];
        public readonly Vector3[] Strand = new Vector3[Locks*Rings*Sides];
        public readonly int[] Triangles = new int[Locks*(Rings-1)*Sides*6];
        public readonly int Tint;

        // The source cap is common to all eight heads. Build an area table
        // once, then apply the same head refinement as the detailed body.
        internal sealed class Scalp
        {
            private readonly Vector3[] vertices;
            private readonly float[] areas;
            private readonly float total;

            internal Scalp(FootballerData model, FootballerData.Decoded body)
            {
                var cap = model.groups[6];
                vertices = new Vector3[cap.count];
                areas = new float[cap.count/3];
                for (int i = 0; i < cap.count; i++)
                {
                    int k = body.Triangles[cap.start+i]*3;
                    var p = body.Positions;
                    vertices[i] = new Vector3(p[k],p[k+1],p[k+2]) / model.positionScale;
                    if (i%3 != 2) continue;
                    Vector3 a = vertices[i-2], b = vertices[i-1], c = vertices[i];
                    Vector3 centre = (a+b+c)/3;
                    float front = Math.Clamp((centre.Z - .088f)/.044f,0,1);
                    float crown = Math.Clamp((centre.Y - 1.632f - front*.065f)/.053f,0,1);
                    total += crown*Vector3.Cross(b-a,c-a).Length();
                    areas[i/3] = total;
                }
                if (total <= 0) throw new InvalidOperationException("Empty hair surface");
            }

            internal Vector3 Sample(float t,float u,float v)
            {
                int lo = 0, hi = areas.Length - 1;
                float target = Math.Clamp(t,0,.999999f)*total;
                while (lo < hi)
                {
                    int mid = (lo + hi)/2;
                    if (areas[mid] <= target) lo = mid + 1;
                    else hi = mid;
                }
                int i = lo*3;
                if (u + v > 1) { u = 1-u; v = 1-v; }
                return vertices[i]*(1-u-v) + vertices[i+1]*u + vertices[i+2]*v;
            }
        }

        public HairMesh(int slot,Scalp scalp)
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
                // Stratified sampling keeps the density even across large
                // triangles and follows the original hairline at the temples.
                Vector3 root = scalp.Sample((lockId + Random())/Locks,Random(),Random());
                var normal = Vector3.Normalize(new Vector3(1.85f*root.X,root.Y-1.64f,root.Z-.045f));
                float ratio = Math.Clamp((1.734f - root.Y)*cut.Temple/.165f,0,1);
                float front = Math.Clamp((root.Z - .086f)/.040f,0,1);
                float taper = 1 - front*Math.Clamp((1.719f-root.Y)/.018f,0,1);
                Anatomy.Refine(6,profile,ref root,ref normal);
                root.Y -= 1.545f;
                Vector3 flow = new Vector3(cut.Sweep + (Random()-.5f)*.41f,.12f,-1);
                Vector3 cross = Vector3.Cross(normal,flow);
                Vector3 axis = cross.LengthSquared() < .000001f ? Vector3.UnitX : Vector3.Normalize(cross);
                Vector3 tangent = Vector3.Normalize(Vector3.Cross(axis,normal));
                float size = (.64f + Random()*.45f)*(1 - .87f*ratio*ratio)*(.22f + .78f*taper);
                float phase = Random()*MathF.PI*2;
                float shade = .69f + .56f*Random();
                // Finer secondary strands break up the silhouette. Compress
                // the profile where the locks sweep into the temples.
                float wisp = Random();
                // Lay neighbouring locks into the same sweep. Let only the
                // thinnest flyaways lift out of the continuous outer contour.
                float fly = wisp < .16f ? 1 : 0;
                float arch = Math.Clamp((cut.Length-.014f)/.019f,0,1);
                size *= .93f+.20f*fly;
                float sweep = MathF.Sin(37*root.X + 26*root.Z);
                float bend = arch*(.29f*sweep - .24f*ratio);
                float width = (.0026f+.0021f*Random())*(wisp < .18f ? .46f : 1)*(1 - .44f*ratio)*(.16f + .84f*taper);
                for (int step = 0; step < Rings; step++)
                {
                    float t = step/(float)(Rings-1);
                    float wave = MathF.Sin(phase + 6.7f*t);
                    float length = cut.Length*t;
                    float h = cut.Rise * MathF.Sin(t*2.91f) - .004f*(1-t);
                    // Follow the curvature of the scalp in the last third.
                    h -= arch*(1-.41f*fly)*length*length*4.8f;
                    Vector3 middle = root + size * (tangent*length +
                        normal*(h + cut.Curl*.38f*wave*t) + axis*(cut.Curl*wave*t + bend*length*t));
                    float r = width*(1 - .97f*t*t)*(.42f + .58f*MathF.Min(1,4*t));
                    for (int j = 0; j < Sides; j++)
                    {
                        float a = j*(2*MathF.PI/Sides) + .21f*wave;
                        float lateral = MathF.Sin(a), depth = MathF.Cos(a);
                        Points[point] = middle + r*(axis*lateral + normal*(depth*(.53f-.2f*arch)));
                        Normals[point] = Vector3.Normalize(normal*(1+.37f*depth) + .49f*axis*lateral);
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
