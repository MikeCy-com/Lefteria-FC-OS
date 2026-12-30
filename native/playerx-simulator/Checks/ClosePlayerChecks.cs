using System;
using System.Linq;
using System.Numerics;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    // A barycentric point's squared distance is the weighted mean of the
    // three squared vertex distances minus the weighted pairwise variance.
    // The pair weights sum to <= 1/3. With every new edge <= 10 mm in
    // world space, this tighter vertex threshold covers triangle interiors.
    const float MaxTrimEdge = .010f;
    static readonly float TrimClearance = MathF.Sqrt((Pitch.Radius-.002f)*(Pitch.Radius-.002f)
                                                      + MaxTrimEdge*MaxTrimEdge/3);

    // Keep dense 1200 Hz sweeps economical. Group rigid points in bind
    // space and skip a cell only if its enclosing sphere cannot improve
    // either minimum. Measure every surviving vertex in world space.
    sealed class BootSamples
    {
        private readonly (Vector3 centre,float radius,Vector3[] points)[] cells;

        internal BootSamples(Vector3[] points)
        {
            float scale = Enumerable.Range(0,Build.Count).Max(i => Build.At(i).Scale);
            cells = points.GroupBy(p => new Vector3(MathF.Floor(p.X*45),MathF.Floor(p.Y*45),MathF.Floor(p.Z*45))).Select(group =>
            {
                var centre = (group.Key+new Vector3(.5f))/45;
                float radius = scale*group.Max(p => Vector3.Distance(p,centre))+.00002f;
                return (centre,radius,group.ToArray());
            }).ToArray();
        }

        internal float Nearest(Matrix4x4 matrix,Vector3 ball,ref float floor)
        {
            float near = float.PositiveInfinity;
            foreach (var (centre,radius,points) in cells)
            {
                var c = Vector3.Transform(centre,matrix);
                if (c.Y-radius >= floor && Vector3.DistanceSquared(c,ball) >= (near+radius)*(near+radius))
                    continue;
                foreach (var p in points)
                {
                    var v = Vector3.Transform(p,matrix);
                    near = Math.Min(near,Vector3.Distance(v,ball));
                    floor = Math.Min(floor,v.Y);
                }
            }
            return near;
        }

        internal void Compare(Vector3[] all)
        {
            var random = new Random(33);
            for (int i=0; i<128; i++)
            {
                var matrix = Matrix4x4.CreateScale(Build.At(i%Build.Count).Scale) *
                    Matrix4x4.CreateFromYawPitchRoll(6*random.NextSingle(),3*random.NextSingle(),random.NextSingle()) *
                    Matrix4x4.CreateTranslation(24,.08f,-11);
                var ball = matrix.Translation + new Vector3(random.NextSingle()-.5f,.03f,random.NextSingle()-.5f);
                float y = 10;
                float d = Nearest(matrix,ball,ref y);
                var world = all.Select(p => Vector3.Transform(p,matrix)).ToArray();
                if (y != world.Min(p => p.Y) || d != world.Min(p => Vector3.Distance(p,ball)))
                    throw new Exception("Rigid boot cell skipped the nearest vertex");
            }
        }
    }

    static void CheckCloseGeometry(FootballerData model,FootballerData.Decoded face,FootballerData.Decoded data)
    {
        int n = data.Surface.Length;
        int detail = Array.FindIndex(data.Surface,face.Surface.Length,s => s==8);
        int upper = data.Surface.Skip(face.Surface.Length).Count(s => s==7);
        Check(upper>100 && n < 65535 && detail-face.Surface.Length > 5000 && n-detail > 4000 &&
              data.Triangles.All(i => i>=0 && i<n) && face.Positions.SequenceEqual(data.Positions.Take(face.Positions.Length)),
              $"close mesh {n} vertices, {data.Triangles.Length/3} triangles, {detail-face.Surface.Length-upper} new body, {upper} rounded upper and {n-detail} trim points");
        for (int i=face.Surface.Length; i<n; i++)
        {
            int sum = 0;
            for (int k=4*i; k<4*i+4; k++)
            {
                sum += data.Weights[k];
                if (data.Bones[k]>Anatomy.Spine || k>4*i && data.Weights[k]>data.Weights[k-1])
                    throw new Exception($"Invalid skin joint at {i}");
            }
            if (sum!=255) throw new Exception($"Weight sum at {i}");
            if ((i>=detail || data.Surface[i]==7) && (data.Weights[i*4]!=255 ||
                data.Bones[i*4]!=(data.Point(i).X < 0 ? 10 : 13)))
                throw new Exception("Boot lost ankle binding");
        }
        int faces = 0;
        float maxEdge = 0;
        for (int k=0; k<Build.Count; k++)
        {
            var build = Build.At(k);
            var p = new Vector3[n];
            var normal = new Vector3[n];
            int cloth = 0, limbs = 0;
            for (int i=0; i<n; i++)
            {
                Anatomy.Shape(data,model.positionScale,i,build,out p[i],out normal[i]);
                var rest = p[i];
                Anatomy.Refine(data.Surface[i],build,ref p[i],ref normal[i]);
                if (!float.IsFinite(p[i].LengthSquared()) || !(Math.Abs(normal[i].Length()-1)<.0001f))
                    throw new Exception($"Invalid position or normal at {i}");
                if ((i>=detail || data.Surface[i]==7 || data.Surface[i]==4 && p[i].Y<.03f) &&
                    p[i]!=data.Point(i)/model.positionScale) throw new Exception("Rigid boot moved");
                if (i>=face.Surface.Length && i<detail && Vector3.Distance(rest,p[i])>.002f)
                {
                    if (data.Surface[i]==0 || data.Surface[i]==5) limbs++;
                    if (data.Surface[i]==2 || data.Surface[i]==3) cloth++;
                }
            }
            for (int t=0; t<data.Triangles.Length; t+=3)
            {
                int a=data.Triangles[t], b=data.Triangles[t+1], c=data.Triangles[t+2];
                if (data.Surface[a]!=data.Surface[b] || data.Surface[b]!=data.Surface[c])
                    throw new Exception("Crossed material boundary");
                if (Math.Max(a,Math.Max(b,c))<face.Surface.Length) continue;
                var area = Vector3.Cross(p[b]-p[a],p[c]-p[a]);
                if (!(area.LengthSquared()>1e-16f)) throw new Exception($"Collapsed detail triangle {t/3}");
                if (a<detail) continue;
                if (b<detail || c<detail || Vector3.Dot(area,normal[a]+normal[b]+normal[c])<=0 ||
                    data.Bones[4*a]!=data.Bones[4*b] || data.Bones[4*a]!=data.Bones[4*c])
                    throw new Exception($"Inverted or unbound trim at {t/3}");
                maxEdge = Math.Max(maxEdge,build.Scale*Math.Max(Vector3.Distance(p[a],p[b]),
                    Math.Max(Vector3.Distance(p[a],p[c]),Vector3.Distance(p[b],p[c]))));
                if (k==0) faces++;
            }
            Check(limbs>500 && cloth>500,$"build {k} shaped limb and jersey vertices {limbs}/{cloth}, rigid sole, studs and upper");
        }
        Check(faces>8000 && maxEdge<=MaxTrimEdge,
              $"{faces} raised boot triangles, max edge {1000*maxEdge:F3} mm, required vertex clearance {TrimClearance:F6} m");
    }
}
