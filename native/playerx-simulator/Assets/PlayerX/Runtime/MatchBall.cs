using System;
using System.Collections.Generic;
using System.Numerics;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    internal static class MatchBall
    {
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
            bool Near(Vector3 a, Vector3 b) => MathF.Abs((a - b).LengthSquared() - 4) < .001f;
            Vector3 Cut(Vector3 a, Vector3 b) => Vector3.Normalize(2 * a + b);
            foreach (var a in points)
            {
                Vector3 x = Vector3.Normalize(Vector3.Cross(a, Vector3.UnitY));
                Vector3 y = Vector3.Cross(Vector3.Normalize(a), x);
                float Angle(Vector3 b) => MathF.Atan2(Vector3.Dot(y, b), Vector3.Dot(x, b));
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

        // A separate fan per panel keeps the ink boundary sharp. All shared
        // edges use the same integer subdivision in opposite directions.
        // RGB stores panel family, radial coordinate and seam depth.
        internal static void Build(Action<Vector3,byte,byte,byte> vertex, Action<int,int,int> triangle)
        {
            const int segments = 5, rings = 5;
            int start = 0;
            for (int face = 0; face < Panels.Length; face++)
            {
                Vector3[] corners = Panels[face];
                Vector3 sum = default;
                foreach (var corner in corners) sum += corner;
                Vector3 hub = Vector3.Normalize(sum);
                bool outward = Vector3.Dot(hub,Vector3.Cross(corners[0],corners[1])) > 0;
                byte family = face < 12 ? (byte)255 : (byte)0;
                vertex(hub*Pitch.Radius,family,0,0);
                int count = segments*corners.Length;
                for (int ring = 1; ring <= rings; ring++)
                {
                    float t = ring == rings ? 1 : ring == rings-1 ? .967f : .25f*ring;
                    float radius = ring == rings ? Pitch.Radius-.00093f : Pitch.Radius;
                    int first = start+1+(ring-1)*count;
                    for (int j = 0; j < count; j++)
                    {
                        int k = j/segments, u = j%segments;
                        Vector3 edge = Vector3.Normalize(corners[k]*(segments-u)+corners[(k+1)%corners.Length]*u);
                        Vector3 direction = Vector3.Normalize((1-t)*hub+t*edge);
                        vertex(direction*radius,family,(byte)MathF.Round(t*255),ring == rings ? (byte)255 : (byte)0);
                    }
                    for (int j = 0; j < count; j++)
                    {
                        int a = first+j, b = first+(j+1)%count;
                        if (!outward) (a,b) = (b,a);
                        if (ring == 1) triangle(start,a,b);
                        else
                        {
                            triangle(a-count,a,b);
                            triangle(a-count,b,b-count);
                        }
                    }
                }
                start += count*rings+1;
            }
        }
    }
}
