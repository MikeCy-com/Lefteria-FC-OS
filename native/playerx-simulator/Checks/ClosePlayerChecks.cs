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

    // Count connected components in the finished mesh, independently
    // of the boot generator's stations, strip layout or row constants.
    static void CheckLacing(FootballerData.Decoded data,int start,int scale)
    {
        int n=data.Surface.Length;
        var parent=Enumerable.Range(0,n).ToArray();
        int Root(int i)
        {
            while (i!=parent[i])
            {
                parent[i]=parent[parent[i]];
                i=parent[i];
            }
            return i;
        }
        bool Rim(int i) => data.UV[2*i+1]>0;
        bool Cord(int i) => data.UV[2*i]==0;
        for (int i=0; i<data.Triangles.Length; i+=3)
        for (int k=0; k<3; k++)
        {
            int a=data.Triangles[i+k], b=data.Triangles[i+(k+1)%3];
            if (a<start || b<start) continue;
            if (Rim(a) && Rim(b) || Cord(a) && Cord(b)) parent[Root(a)]=Root(b);
        }
        foreach (int ankle in new[] {10,13})
        {
            var foot=Enumerable.Range(start,n-start).Where(i => data.Bones[i*4]==ankle).ToArray();
            float axis=ankle==10 ? -.101f : .101f;
            var runs=foot.Where(Cord).GroupBy(Root).ToArray();
            Check(runs.Length==23 && runs.All(g => g.Min(i => data.Point(i).X)<(axis-.014f)*scale &&
                  g.Max(i => data.Point(i).X)>(axis+.014f)*scale) &&
                  foot.Any(i => data.UV[2*i]>0) && foot.Any(i => data.UV[2*i+1]<0) &&
                  foot.All(i => data.Point(i).Y<.14f*scale),
                  $"ankle {ankle} has 23 spans, a separate tongue and a collar within the boot material");
            float gap=float.MaxValue;
            foreach (int side in new[] {-1,1})
            {
                var rows=foot.Where(i => Rim(i) && side*(data.Point(i).X-axis*scale)>0)
                    .GroupBy(Root).OrderBy(g => g.Min(i => data.Point(i).Z)).ToArray();
                if (rows.Length!=12) throw new Exception($"Missing eyelets on ankle {ankle}, side {side}");
                float end=float.NegativeInfinity;
                foreach (var group in rows)
                {
                    var p=group.Select(i => data.Point(i)/scale).ToArray();
                    float lo=p.Min(v => v.Z), hi=p.Max(v => v.Z);
                    float cx=.5f*(p.Min(v => v.X)+p.Max(v => v.X)), cz=.5f*(lo+hi);
                    float opening=p.Min(v => new Vector2(v.X-cx,v.Z-cz).Length());
                    if (p.Length<36 || hi-lo<.005f || opening<.0014f || opening>.00185f)
                        throw new Exception("Collapsed boot eyelet");
                    gap=Math.Min(gap,lo-end);
                    end=hi;
                }
            }
            Check(gap>.00045f,$"ankle {ankle} has 24 separate eyelets with minimum gap {gap*1000:F2} mm");
        }
    }

    static void CheckCloseGeometry(FootballerData model,FootballerData.Decoded face,FootballerData.Decoded data)
    {
        int n = data.Surface.Length;
        int detail = Array.FindIndex(data.Surface,face.Surface.Length,s => s==8);
        int upper = data.Surface.Skip(face.Surface.Length).Count(s => s==7);
        Check(data.Triangles.Length==80800*3 && upper>=404 && n<65535 &&
              detail-face.Surface.Length-upper>=2*6389 && n-detail>=2*4580 &&
              data.Triangles.All(i => i>=0 && i<n) && face.Positions.SequenceEqual(data.Positions.Take(face.Positions.Length)),
              $"close mesh {n} vertices, {data.Triangles.Length/3} triangles, {detail-face.Surface.Length-upper} new body, {upper} rounded upper and {n-detail} trim points");
        var far=new FootballerData.Decoded(ReadMesh("player-mesh-low"));
        Check(far.Surface.Length==3509 && far.Triangles.Length==5002*3 &&
              Enumerable.Range(0,n).Where(i => data.Surface[i]==7).All(i => data.UV[2*i]<0) &&
              Enumerable.Range(0,far.Surface.Length).Where(i => far.Surface[i]==7).All(i => far.UV[2*i]>=0),
              "close boot hides projected laces, distance mesh keeps 5002 triangles and projected laces");
        CheckLacing(data,detail,model.positionScale);
        const int firstExtra = 18652;
        var used=new bool[n];
        var edges=new System.Collections.Generic.HashSet<(int,int)>();
        for (int t=0; t<data.Triangles.Length; t+=3)
        for (int j=0; j<3; j++)
        {
            int a=data.Triangles[t+j], b=data.Triangles[t+(j+1)%3];
            used[a]=true;
            if (Math.Max(a,b)<firstExtra || Math.Max(a,b)>=detail) continue;
            if (!edges.Add((a,b))) throw new Exception("Duplicate directed split edge");
        }
        Check(edges.Count>0 && edges.All(e => edges.Contains((e.Item2,e.Item1))),
              "every new body edge has an opposite half-edge");
        for (int i=face.Surface.Length; i<n; i++)
        {
            if (!used[i]) throw new Exception("Unreferenced detail vertex");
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
                var area = Vector3.Cross(p[b]-p[a],p[c]-p[a]);
                if (!(area.LengthSquared()>1e-16f)) throw new Exception($"Collapsed detail triangle {t/3}");
                // The first pass preserves the 18,652 body points of the
                // previous close mesh. Check winding on every new face.
                if (Math.Max(a,Math.Max(b,c))>=firstExtra && Vector3.Dot(area,normal[a]+normal[b]+normal[c])<=0)
                    throw new Exception($"Inverted added face on build {k} at {t/3} surface {data.Surface[a]}");
                if (a<detail) continue;
                if (b<detail || c<detail ||
                    data.Bones[4*a]!=data.Bones[4*b] || data.Bones[4*a]!=data.Bones[4*c])
                    throw new Exception($"Inverted or unbound trim at {t/3}");
                maxEdge = Math.Max(maxEdge,build.Scale*Math.Max(Vector3.Distance(p[a],p[b]),
                    Math.Max(Vector3.Distance(p[a],p[c]),Vector3.Distance(p[b],p[c]))));
                if (k==0) faces++;
            }
            Check(limbs>500 && cloth>500,$"build {k} has 80800 non-degenerate triangles, shaped limb and jersey vertices {limbs}/{cloth}, rigid sole, studs and upper");
        }
        Check(faces>=2*8592 && maxEdge<=MaxTrimEdge,
              $"{faces} raised boot triangles, max edge {1000*maxEdge:F3} mm, required vertex clearance {TrimClearance:F6} m");
    }
}
