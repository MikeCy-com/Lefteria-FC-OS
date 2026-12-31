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

    // Test the final, quantized mesh. Rays through each cuff vertex must
    // reach the same shoe at the heel, instep, medial and lateral walls.
    // Once bound to the same ankle, this containment survives any pose.
    static void CheckBootPair(FootballerData.Decoded data, int scale)
    {
        var shoe = Enumerable.Range(0,data.Surface.Length).Where(i => data.Surface[i]==7).ToArray();
        var faces = data.Triangles.Where(i => data.Surface[i]==7).ToArray();
        Check(shoe.Length==2*1201 && faces.Length==2*1634*3 &&
              !Enumerable.Range(0,data.Surface.Length).Any(i => (data.Surface[i]==4 || data.Surface[i]==8) &&
                                                                  data.Point(i).Y < .14f*scale),
              "both PlayerX boots replace the previous upper, studs, plate and lacing");
        var packet = ReadBoots();
        var texture = System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,
            "Footballer","playerx-boot.jpg"));
        string Hash(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        var pair = FootballerData.Decoded.BootPair(packet);
        Check(Hash(packet)=="D3E0E241350039C1CE0F871FA8D5E12A646BD32EBD0D8F0CE49DBDBE9BE92ACA" &&
              Hash(texture)=="EE22CFA9AD083F09A3022951C4068E967D1C9D9407A179A84723DA2C76D3B02B" &&
              pair.Triangles.SequenceEqual(faces.Select(i => i-shoe[0])) &&
              pair.Positions.SequenceEqual(data.Positions.Skip(3*shoe[0]).Take(3*shoe.Length)) &&
              pair.UV.SequenceEqual(data.UV.Skip(2*shoe[0]).Take(2*shoe.Length)),
              "reviewed PlayerX mesh and texture, same pair for academy and Humanoid import");
        for (int i=0; i<1201; ++i)
        {
            int a=shoe[i], b=shoe[i+1201];
            if (data.Bones[4*a]!=10 || data.Bones[4*b]!=13 ||
                data.Point(a)!=data.Point(b)*new Vector3(-1,1,1) ||
                data.Normals[3*a]!=-data.Normals[3*b] || data.Normals[3*a+1]!=data.Normals[3*b+1] ||
                data.Normals[3*a+2]!=data.Normals[3*b+2] ||
                data.UV[2*a]!=data.UV[2*b] || data.UV[2*a+1]!=data.UV[2*b+1] ||
                (uint)data.UV[2*a]>16384 || (uint)data.UV[2*a+1]>16384)
                throw new Exception("Mismatched PlayerX ankle, normal or UV");
        }
        for (int i=0; i<faces.Length/2; i+=3)
        {
            int j=i+faces.Length/2;
            if (faces[i]+1201!=faces[j] || faces[i+1]+1201!=faces[j+2] || faces[i+2]+1201!=faces[j+1])
                throw new Exception("Reflected boot winding");
        }

        foreach (int side in new[] {-1,1})
        {
            int ankle = side<0 ? 10 : 13;
            var indices = faces.Where(i => data.Bones[4*i]==ankle).ToArray();
            Vector3 Vertex(int i) => data.Point(indices[i])/scale;
            float Wall(Vector3 point, Vector3 direction)
            {
                float nearest = float.PositiveInfinity;
                for (int t=0; t<indices.Length; t+=3)
                {
                    var a=Vertex(t);
                    var edge=Vertex(t+1)-a;
                    var other=Vertex(t+2)-a;
                    var n=Vector3.Cross(direction,other);
                    float determinant=Vector3.Dot(n,edge);
                    if (Math.Abs(determinant)<1e-10f) continue;
                    float u=Vector3.Dot(n,point-a)/determinant;
                    var cross=Vector3.Cross(point-a,edge);
                    float v=Vector3.Dot(cross,direction)/determinant;
                    if (u<0 || v<0 || u+v>1) continue;
                    float distance=Vector3.Dot(cross,other)/determinant;
                    if (distance>0) nearest=Math.Min(nearest,distance);
                }
                return nearest;
            }
            int ring=0;
            float gap=1;
            for (int i=0; i<data.Surface.Length; ++i)
            {
                if (data.Surface[i]!=5) continue;
                var point=data.Point(i)/scale;
                if (point.Y>.09f || point.X*side<0) continue;
                if (data.Bones[4*i]!=ankle || data.Weights[4*i]!=255)
                    throw new Exception("Cuff lost its ankle weight");
                if (point.Y>.07f) continue;
                ++ring;
                foreach (var ray in new[] {Vector3.UnitX,-Vector3.UnitX,Vector3.UnitZ,-Vector3.UnitZ})
                {
                    float d=Wall(point,ray);
                    if (!float.IsFinite(d)) throw new Exception($"Open sock seam on ankle {ankle}");
                    gap=Math.Min(gap,d);
                }
            }
            Check(ring==(side<0 ? 22 : 19) && gap>.0015f &&
                  indices.Min(i => data.Point(i).Y)==0 && indices.Max(i => data.Point(i).Y)>1200 &&
                  indices.Min(i => data.Point(i).Z)==-820 && indices.Max(i => data.Point(i).Z)==2070,
                  $"ankle {ankle}, {ring} tucked sock points, minimum wall clearance on axis rays {1000*gap:F2} mm");
        }
    }

    static void CheckCloseGeometry(FootballerData model,FootballerData.Decoded face,FootballerData.Decoded data)
    {
        int n = data.Surface.Length;
        const int firstExtra = 18816; // 12,427 fitted vertices and 6,389 initial body splits.
        Check(data.Triangles.Length==80800*3 && n==42923 && n<65535 &&
              data.Triangles.All(i => i>=0 && i<n) && model.uvScale==16384,
              $"close mesh {n} vertices, {data.Triangles.Length/3} triangles, {n-firstExtra} shared detail splits");
        Check(data.Surface.Count(s => s==2)==5237 && data.Surface.Count(s => s==3)==1688 &&
              data.Surface.Count(s => s==4)==3118,
              "no additional projected cloth vertices on the jersey, sleeves or shorts");
        int retained=0;
        for (int i=0; i<face.Surface.Length; ++i)
        {
            if (face.Surface[i]==7 || ((face.Surface[i]==4 || face.Surface[i]==8) && face.Point(i).Y<1400)) continue;
            if ((face.Surface[i]!=5 || face.Point(i).Y>=1500) && data.Point(retained)!=face.Point(i))
                throw new Exception($"Unexpected change to body vertex {i}");
            ++retained;
        }
        var far=new FootballerData.Decoded(ReadMesh("player-mesh-low"));
        Check(far.Surface.Length==3509 && far.Triangles.Length==5002*3 && retained==10025,
              "unrelated body vertices retained and distance fixture unchanged");
        CheckBootPair(data,model.positionScale);
        var used=new bool[n];
        var edges=new System.Collections.Generic.HashSet<(int,int)>();
        for (int t=0; t<data.Triangles.Length; t+=3)
        for (int j=0; j<3; j++)
        {
            int a=data.Triangles[t+j], b=data.Triangles[t+(j+1)%3];
            used[a]=true;
            if (Math.Max(a,b)<firstExtra) continue;
            if (!edges.Add((a,b))) throw new Exception("Duplicate directed split edge");
        }
        Check(edges.Count>0 && edges.All(e => edges.Contains((e.Item2,e.Item1))),
              "every new body edge has an opposite half-edge");
        for (int i=retained; i<n; i++)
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
            if (data.Surface[i]==7 && (data.Weights[i*4]!=255 ||
                data.Bones[i*4]!=(data.Point(i).X < 0 ? 10 : 13)))
                throw new Exception("Boot lost ankle binding");
        }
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
                if ((data.Surface[i]==7 || data.Surface[i]==5 && p[i].Y<.09f) &&
                    p[i]!=data.Point(i)/model.positionScale) throw new Exception("Rigid boot moved");
                if (i>=retained && Vector3.Distance(rest,p[i])>.002f)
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
                // Check winding of every added body split.
                if (Math.Max(a,Math.Max(b,c))>=firstExtra && Vector3.Dot(area,normal[a]+normal[b]+normal[c])<=0)
                    throw new Exception($"Inverted added face on build {k} at {t/3} surface {data.Surface[a]}");
                if (data.Surface[a]==7 && (data.Bones[4*a]!=data.Bones[4*b] || data.Bones[4*a]!=data.Bones[4*c]))
                    throw new Exception($"Boot crosses ankles at {t/3}");
            }
            Check(limbs>500 && cloth>500,$"build {k} has 80800 non-degenerate triangles, shaped limb and jersey vertices {limbs}/{cloth}, rigid sole, studs and upper");
        }
    }
}
