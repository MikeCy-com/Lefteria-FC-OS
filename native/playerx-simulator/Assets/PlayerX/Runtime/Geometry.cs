using System.Collections.Generic;
using PlayerX.Simulation;
using UnityEngine;

namespace PlayerX.Practice
{
    // Shared draw buffers for the pitch, markings, contact shadows and ball.
    internal sealed class Geometry
    {
        private readonly List<Vector3> vertices = new List<Vector3>(12288);
        private readonly List<Color32> colours = new List<Color32>(12288);
        private readonly List<int> indices = new List<int>(18432);
        internal const byte Grass = 0, Sky = 32, Glass = 64, Leather = 96, Lamp = 128;
        private static readonly Vector2[] Ring = Circle(48);

        private static Vector2[] Circle(int count)
        {
            var result = new Vector2[count + 1];
            for (int i = 0; i <= count; i++)
            {
                float a = i * 2 * Mathf.PI / count;
                result[i] = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
            }
            return result;
        }

        public void Clear()
        {
            vertices.Clear();
            colours.Clear();
            indices.Clear();
        }

        public void Write(Mesh mesh)
        {
            if (vertices.Count > ushort.MaxValue) throw new System.InvalidOperationException("PlayerX mesh exceeds the 16-bit index budget.");
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colours);
            mesh.SetTriangles(indices, 0);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int rgb, float light = 1, byte surface = 255)
        {
            Color32 colour = new Color32((byte)((rgb >> 16) * light), (byte)(((rgb >> 8) & 255) * light),
                                          (byte)((rgb & 255) * light), surface);
            int i = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            colours.Add(colour); colours.Add(colour); colours.Add(colour); colours.Add(colour);
            indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
            indices.Add(i); indices.Add(i + 2); indices.Add(i + 3);
        }

        // A radial contact patch encoded in the vertex colour. This separate
        // multiplicative layer keeps chalk and fibre detail under the studs.
        public void Contact(Vector3 point, float width, float depth, float strength)
        {
            if (strength < .001f) return;
            Vector3 x = Vector3.right * width, z = Vector3.forward * depth;
            Patch(point,x,z,0,strength);
        }

        // A rounded segment in the light's ground projection. Encode the
        // straight section in blue. A zero value is an ordinary contact disc.
        public void Penumbra(Vector3 a, Vector3 b, float radius, float strength)
        {
            if (strength < .001f || radius <= 0) return;
            Vector3 half = (b-a)*.5f;
            half.y = 0;
            float length = half.magnitude;
            Vector3 axis = length < .0001f ? Vector3.forward : half/length;
            Vector3 across = new Vector3(axis.z,0,-axis.x);
            byte core = (byte)Mathf.RoundToInt(255*length/(length+radius));
            Patch((a+b)*.5f,across*radius,axis*(length+radius),core,strength);
        }

        private void Patch(Vector3 point, Vector3 x, Vector3 z, byte core, float strength)
        {
            Vector3 c = new Vector3(point.x, .006f, point.z);
            int i = vertices.Count;
            vertices.Add(c - x - z); vertices.Add(c + x - z);
            vertices.Add(c + x + z); vertices.Add(c - x + z);
            byte alpha = (byte)(255 * Mathf.Clamp01(strength));
            colours.Add(new Color32(0, 0, core, alpha)); colours.Add(new Color32(255, 0, core, alpha));
            colours.Add(new Color32(255, 255, core, alpha)); colours.Add(new Color32(0, 255, core, alpha));
            indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
            indices.Add(i); indices.Add(i + 2); indices.Add(i + 3);
        }

        public void Tube(Vector3 a, Vector3 b, float radius, int rgb, int count = 8)
        {
            Vector3 axis = (b - a).normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.right : Vector3.up).normalized;
            Vector3 v = Vector3.Cross(axis, u);
            Vector3 prev = u;
            for (int j = 1; j <= count; j++)
            {
                float angle = j * (2 * Mathf.PI / count);
                Vector3 n = u * Mathf.Cos(angle) + v * Mathf.Sin(angle);
                float light = .71f + .29f * Mathf.Max(0, Vector3.Dot((n + prev).normalized, new Vector3(-.44f, .8f, -.4f)));
                Quad(a + prev * radius, b + prev * radius, b + n * radius, a + n * radius, rgb, light);
                prev = n;
            }
        }

        public void Cord(Vector3 a, Vector3 b)
        {
            Vector3 axis = (b - a).normalized;
            Vector3 reference = Mathf.Abs(axis.y) > .86f ? Vector3.right : Vector3.up;
            Vector3 u = Vector3.Cross(axis, reference).normalized * .005f;
            Vector3 v = Vector3.Cross(axis, u);
            Quad(a - u, a + u, b + u, b - u, Ground.White, .94f);
            Quad(a - v, a + v, b + v, b - v, Ground.White, .86f);
        }

        public void Tile(float x, float z, float w, float d, float y, int tint, bool turf = false)
        {
            Quad(new Vector3(x, y, z), new Vector3(x + w, y, z),
                 new Vector3(x + w, y, z + d), new Vector3(x, y, z + d), tint, 1, turf ? Grass : (byte)255);
        }

        public void Hoop(Vector3 centre, float inner, float outer, int tint, float depth = 1)
        {
            Vector3 Offset(Vector2 p) => new Vector3(p.x, 0, p.y * depth);
            for (int i = 0; i < Ring.Length - 1; i++)
            {
                Vector3 a = Offset(Ring[i]), b = Offset(Ring[i + 1]);
                Quad(centre + a * inner, centre + a * outer, centre + b * outer, centre + b * inner, tint);
            }
        }

        public void Box(float x, float y, float z, float w, float h, float d, int tint)
        {
            Vector3 a = new Vector3(x, y, z), b = a + Vector3.right * w;
            Vector3 c = b + Vector3.forward * d, e = a + Vector3.forward * d, up = Vector3.up * h;
            Quad(a, b, b + up, a + up, tint, .89f);
            Quad(b, c, c + up, b + up, tint, .68f);
            Quad(c, e, e + up, c + up, tint, .74f);
            Quad(e, a, a + up, e + up, tint, .94f);
            Quad(a + up, b + up, c + up, e + up, tint);
        }

        public void Football()
        {
            int offset = vertices.Count;
            MatchBall.Build((p,family,radius,seam) =>
            {
                vertices.Add(new Vector3(p.X,p.Y,p.Z));
                colours.Add(new Color32(family,radius,seam,Leather));
            }, (a,b,c) =>
            {
                indices.Add(offset+a);
                indices.Add(offset+b);
                indices.Add(offset+c);
            });
        }
    }
}
