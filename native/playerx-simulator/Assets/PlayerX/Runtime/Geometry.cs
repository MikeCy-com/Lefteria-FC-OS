using System.Collections.Generic;
using UnityEngine;

namespace PlayerX.Practice
{
    // One static ground and one reusable animated mesh. No per-bone objects,
    // physics bodies or per-frame material copies on mobile.
    internal sealed class Geometry
    {
        private readonly List<Vector3> vertices = new List<Vector3>(12288);
        private readonly List<Color32> colours = new List<Color32>(12288);
        private readonly List<int> indices = new List<int>(18432);
        private static readonly Vector3 Sun = new Vector3(-.44f, .8f, -.4f).normalized;
        private static readonly Vector2[] Octagon = Circle(8);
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
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colours);
            mesh.SetTriangles(indices, 0);
        }

        private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int rgb, float light = 1, bool turf = false)
        {
            Color32 colour = new Color32((byte)((rgb >> 16) * light), (byte)(((rgb >> 8) & 255) * light),
                                          (byte)((rgb & 255) * light), turf ? (byte)0 : (byte)255);
            int i = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            colours.Add(colour); colours.Add(colour); colours.Add(colour); colours.Add(colour);
            indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
            indices.Add(i); indices.Add(i + 2); indices.Add(i + 3);
        }

        public void Tile(float x, float z, float w, float d, float y, int tint, bool turf = false)
        {
            Quad(new Vector3(x, y, z), new Vector3(x + w, y, z),
                 new Vector3(x + w, y, z + d), new Vector3(x, y, z + d), tint, 1, turf);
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

        // Tapered, capped sections form the kit, limbs, face and boots.
        public void Section(Vector3 start, Vector3 end, float r0, float r1, int tint)
        {
            Vector3 axis = (end - start).normalized;
            Vector3 right = Vector3.Cross(axis, Mathf.Abs(axis.y) > .93f ? Vector3.forward : Vector3.up).normalized;
            Vector3 normal = Vector3.Cross(axis, right);
            Vector3 previous = normal;
            for (int i = 1; i < Octagon.Length; i++)
            {
                Vector3 next = right * Octagon[i].x + normal * Octagon[i].y;
                float light = .72f + .28f * Vector3.Dot((previous + next) * .5f, Sun);
                Vector3 a = start + previous * r0, b = start + next * r0;
                Vector3 c = end + next * r1, d = end + previous * r1;
                Quad(a, b, c, d, tint, light);
                if (r1 > 0) Quad(d, c, end, end, tint, .95f);
                if (r0 > 0) Quad(b, a, start, start, tint, .60f);
                previous = next;
            }
        }
    }
}
