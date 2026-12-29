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
            Vector3 c = new Vector3(point.x, .006f, point.z);
            int i = vertices.Count;
            vertices.Add(c - x - z); vertices.Add(c + x - z);
            vertices.Add(c + x + z); vertices.Add(c - x + z);
            byte alpha = (byte)(255 * Mathf.Clamp01(strength));
            colours.Add(new Color32(0, 0, 0, alpha)); colours.Add(new Color32(255, 0, 0, alpha));
            colours.Add(new Color32(255, 255, 0, alpha)); colours.Add(new Color32(0, 255, 0, alpha));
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

        // A truncated icosahedron. Construct panel topology once, then rotate
        // the same 12 pentagons and 20 hexagons with the sampled ball.
        private static readonly Vector3[][] Panels = BuildPanels();
        private static Vector3[][] BuildPanels()
        {
            var points = new List<Vector3>(12);
            const float phi = 1.618034f;
            for (int a = -1; a <= 1; a += 2)
            for (int b = -1; b <= 1; b += 2)
            {
                points.Add(new Vector3(0, a, b * phi));
                points.Add(new Vector3(a, b * phi, 0));
                points.Add(new Vector3(b * phi, 0, a));
            }
            var panels = new List<Vector3[]>(32);
            bool Near(Vector3 a, Vector3 b) => Mathf.Abs((a - b).sqrMagnitude - 4) < .001f;
            Vector3 Cut(Vector3 a, Vector3 b) => (2 * a + b).normalized;
            foreach (var a in points)
            {
                Vector3 x = Vector3.Cross(a, Vector3.up).normalized;
                Vector3 y = Vector3.Cross(a.normalized, x);
                float Angle(Vector3 b) => Mathf.Atan2(Vector3.Dot(y, b), Vector3.Dot(x, b));
                var corners = new List<Vector3>(5);
                foreach (var b in points) if (Near(a, b)) corners.Add(Cut(a, b));
                corners.Sort((first, second) => Angle(first).CompareTo(Angle(second)));
                panels.Add(corners.ToArray());
            }
            for (int i = 0; i < points.Count; i++)
            for (int j = i + 1; j < points.Count; j++)
            for (int k = j + 1; k < points.Count; k++)
            {
                Vector3 a = points[i], b = points[j], c = points[k];
                if (Near(a, b) && Near(a, c) && Near(b, c))
                    panels.Add(new[] { Cut(a,b), Cut(b,a), Cut(b,c), Cut(c,b), Cut(c,a), Cut(a,c) });
            }
            return panels.ToArray();
        }

        // Build once in local space. The two halves of each edge share the
        // same vertices in space and turn inwards along a millimetre-wide seam.
        public void Football()
        {
            for (int i = 0; i < Panels.Length; i++)
            {
                var panel = Panels[i];
                Vector3 normal = Vector3.zero;
                foreach (var v in panel) normal += v;
                Vector3 hub = normal.normalized * Pitch.Radius;
                int tint = i < 12 ? 0x18283a : 0xf7f6ed;
                Vector3 prev = panel[panel.Length - 1] * Pitch.Radius;
                foreach (var v in panel)
                {
                    Vector3 next = v * Pitch.Radius;
                    Vector3 mid = (prev + next).normalized * Pitch.Radius;
                    Sector(hub, prev, mid, tint);
                    Sector(hub, mid, next, tint);
                    prev = next;
                }
            }
        }

        private void Sector(Vector3 hub, Vector3 a, Vector3 b, int tint)
        {
            Vector3 x = (hub + a).normalized * Pitch.Radius, y = (hub + b).normalized * Pitch.Radius;
            Vector3 u = (a + hub * .027f).normalized * Pitch.Radius, v = (b + hub * .027f).normalized * Pitch.Radius;
            Quad(hub, x, y, hub, tint, 1, Leather);
            Quad(x, u, v, y, tint, 1, Leather);
            Quad(u, a * .991f, b * .991f, v, tint, .58f, Leather);
        }
    }
}
