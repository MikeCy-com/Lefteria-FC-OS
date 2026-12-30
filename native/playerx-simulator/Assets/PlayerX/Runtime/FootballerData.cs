using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace PlayerX.Practice
{
    // JsonUtility reads these field names directly from the school's CC0 export.
    [Serializable]
    public sealed class FootballerData
    {
        [Serializable] public sealed class Bone
        {
            public string name;
            public int parent;
            public float[] position;
        }

        [Serializable] public sealed class Group
        {
            public string material;
            public int start, count;
        }

        public int version, positionScale, uvScale, vertexCount, triangleCount;
        public string license, position, normal, uv, skinIndex, skinWeight, index;
        public Bone[] bones;
        public Group[] groups;

        public static readonly string[] Surfaces = {
            "skin", "hands", "jersey", "sleeves", "shorts", "socks", "hair", "boots", "trim", "eyes"
        };
        private static readonly string[] JointNames = {
            "body", "head", "left-arm", "left-elbow", "left-hand", "right-arm", "right-elbow", "right-hand",
            "left-leg", "left-knee", "left-foot", "right-leg", "right-knee", "right-foot"
        };

        // Decode once per level of detail. A vertex belongs to just one surface,
        // so the shader can render the whole athlete in one draw.
        public sealed class Decoded
        {
            public readonly short[] Positions, Normals, UV;
            public readonly byte[] Bones, Weights, Surface;
            public readonly int[] Triangles;

            private static short[] Shorts(string text, int length)
            {
                var bytes = Convert.FromBase64String(text);
                if (bytes.Length != 2 * length) throw new InvalidDataException("Player attribute length");
                var items = new short[length];
                for (int i = 0; i < length; i++)
                    items[i] = unchecked((short)(bytes[2 * i] | bytes[2 * i + 1] << 8));
                return items;
            }

            private Decoded(Decoded src, List<(int a,int b)> extra, int[] triangles, int scale,
                            bool rigidFace, BootLaces laces)
            {
                int n = src.Surface.Length+extra.Count+(laces?.Vertices.Count ?? 0);
                if (n>65535) throw new InvalidDataException("Detailed player exceeds mesh index budget");
                T[] Extend<T>(T[] data,int stride)
                {
                    var copy = new T[n*stride];
                    Array.Copy(data,copy,data.Length);
                    return copy;
                }
                Positions = Extend(src.Positions,3);
                Normals = Extend(src.Normals,3);
                UV = Extend(src.UV,2);
                Surface = Extend(src.Surface,1);
                Bones = Extend(src.Bones,4);
                Weights = Extend(src.Weights,4);
                Triangles = triangles;
                int vertex = src.Surface.Length;
                var totals = new int[Anatomy.Spine+1];
                foreach (var (a,b) in extra)
                {
                    void Mid(short[] values,int stride)
                    {
                        for (int j=0;j<stride;j++)
                            values[vertex*stride+j] = (short)((values[a*stride+j]+values[b*stride+j])/2);
                    }
                    Mid(Positions,3);
                    Mid(Normals,3);
                    Mid(UV,2);
                    Surface[vertex] = Surface[a];
                    if (rigidFace)
                    {
                        Bones[vertex*4] = 1;
                        Weights[vertex*4] = 255;
                    }
                    else
                    {
                        BlendSkin(a,b,vertex,totals);
                        Curve(a,b,vertex,scale);
                    }
                    vertex++;
                }
                if (laces == null) return;
                // Boots never sample a texture. Negative U distinguishes
                // the near upper from projected lacing on the distant mesh.
                for (int i=0; i<vertex; i++)
                    if (Surface[i] == 7) UV[i*2] = short.MinValue;
                foreach (var v in laces.Vertices)
                {
                    Write(Positions,vertex,v.Point,scale);
                    Write(Normals,vertex,v.Normal,32767);
                    Surface[vertex] = 8;
                    UV[vertex*2] = v.Finish switch {
                        BootLaces.Part.Cord => (short)0,
                        BootLaces.Part.Tongue => short.MaxValue,
                        _ => short.MinValue
                    };
                    UV[vertex*2+1] = v.Finish switch {
                        BootLaces.Part.Collar => short.MinValue,
                        BootLaces.Part.Eyelet => short.MaxValue,
                        _ => (short)0
                    };
                    Bones[vertex*4] = v.Point.X < 0 ? (byte)10 : (byte)13;
                    Weights[vertex*4] = 255;
                    vertex++;
                }
            }

            internal Vector3 Point(int i) => new Vector3(Positions[i*3],Positions[i*3+1],Positions[i*3+2]);

            private static void Write(short[] dest,int i,Vector3 v,int scale)
            {
                dest[3*i] = checked((short)MathF.Round(v.X*scale));
                dest[3*i+1] = checked((short)MathF.Round(v.Y*scale));
                dest[3*i+2] = checked((short)MathF.Round(v.Z*scale));
            }

            private void BlendSkin(int a,int b,int vertex,int[] totals)
            {
                Array.Clear(totals,0,totals.Length);
                for (int j=0; j<4; j++)
                {
                    totals[Bones[4*a+j]] += Weights[4*a+j];
                    totals[Bones[4*b+j]] += Weights[4*b+j];
                }
                // Deterministic ties on shared edges. Quantise the four
                // strongest weights with the remainder on the first joint.
                int w = vertex*4, sum = 0, count = 0;
                for (int j=0; j<4; j++)
                {
                    int best = 0;
                    for (int i=1; i<totals.Length; i++)
                        if (totals[i]>totals[best]) best = i;
                    if (totals[best] == 0) break;
                    Bones[w+j] = (byte)best;
                    count++;
                    sum += totals[best];
                    totals[best] = -totals[best];
                }
                int remaining = 255;
                for (int j=1; j<count; j++)
                {
                    int joint = Bones[w+j];
                    int weight = -totals[joint]*255/sum;
                    Weights[w+j] = (byte)weight;
                    remaining -= weight;
                }
                Weights[w] = (byte)remaining;
            }

            // Average the projections onto both endpoint tangent planes.
            // Limit the lift on long edges and leave hard boundaries alone.
            private void Curve(int a,int b,int index,int scale)
            {
                Vector3 Unit(int i) => Vector3.Normalize(new Vector3(Normals[3*i],Normals[3*i+1],Normals[3*i+2]));
                var na = Unit(a);
                var nb = Unit(b);
                if (!(Vector3.Dot(na,nb) > .42f)) return;
                var edge = Point(b)-Point(a);
                var lift = (Vector3.Dot(edge,nb)*nb - Vector3.Dot(edge,na)*na)*.125f;
                float limit = (Surface[index]==7 ? .0015f : .0022f)*scale;
                if (lift.LengthSquared() > limit*limit) lift = Vector3.Normalize(lift)*limit;
                Write(Positions,index,.5f*(Point(a)+Point(b))+lift,1);
                Write(Normals,index,Vector3.Normalize(na+nb),32767);
            }

            // Refine long edges in the rigid facial skin once per team.
            // Split both incident triangles, including at the detail boundary.
            // The original indices and material ranges still drive hair roots.
            internal Decoded DetailedFace(int scale)
            {
                bool Eligible(int i) => Surface[i] == 0 && Bones[i*4] == 1 && Weights[i*4] == 255 &&
                    Positions[i*3+1] > 1.525f*scale && Positions[i*3+1] < 1.70f*scale && Positions[i*3+2] > .072f*scale;
                return Subdivide(scale,(a,b) => Eligible(a) && Eligible(b) && LongEdge(a,b,.007f*scale),rigidFace:true);
            }

            internal Decoded DetailedBody(int scale)
            {
                bool Eligible(int i)
                {
                    int surface = Surface[i];
                    int y = Positions[3*i+1];
                    // Round only the forefoot and heel above the plate.
                    // Leave the instep on the measured lacing surface.
                    int z = Positions[3*i+2];
                    if (surface == 7) return y>.024f*scale && (z>=.124f*scale || z<=-.054f*scale);
                    return y > .15f*scale && y < 1.458f*scale &&
                        (surface == 0 || surface >= 2 && surface <= 5);
                }
                // Keep the first pass stable, especially at the heel and toe.
                var body = Subdivide(scale,(a,b) => Eligible(a) && Eligible(b) && LongEdge(a,b,.017f*scale),
                                     prepareBody:true);
                return body.CloseSurface(scale,new BootLaces(this,scale));
            }

            private bool LongEdge(int a,int b,float threshold) =>
                Vector3.DistanceSquared(Point(a),Point(b)) > threshold*threshold;

            private const int CloseTriangles = 80800;

            // An interior edge adds one midpoint and exactly two triangles.
            // Keep open boundaries, UV islands, the sole and the lace bed intact.
            private Decoded CloseSurface(int scale,BootLaces laces)
            {
                int remaining = CloseTriangles-(Triangles.Length+laces.Triangles.Count)/3;
                var uses = new Dictionary<(int,int),int>(Triangles.Length/2);
                for (int i=0; i<Triangles.Length; i+=3)
                {
                    int a=Triangles[i], b=Triangles[i+1], c=Triangles[i+2];
                    if (!Eligible(a) || !Eligible(b) || !Eligible(c)) continue;
                    // Protect narrow faces and hard creases. A projected
                    // midpoint can fold a thin triangle back on itself.
                    var u=Point(b)-Point(a);
                    var v=Point(c)-Point(a);
                    var area=Vector3.Cross(u,v);
                    float longest=Math.Max(u.LengthSquared(),Math.Max(v.LengthSquared(),(u-v).LengthSquared()));
                    const float minAspect = .19f;
                    if (area.LengthSquared()<minAspect*minAspect*longest*longest) continue;
                    var direction=Vector3.Normalize(area);
                    bool Aligned(int k) => Vector3.Dot(direction,
                        new Vector3(Normals[3*k],Normals[3*k+1],Normals[3*k+2])) > 15000;
                    if (!Aligned(a) || !Aligned(b) || !Aligned(c)) continue;
                    Count(a,b); Count(b,c); Count(c,a);
                }

                void Count(int a,int b)
                {
                    if (a>b) (a,b)=(b,a);
                    uses.TryGetValue((a,b),out int n);
                    uses[(a,b)]=n+1;
                }

                bool Eligible(int i)
                {
                    int s=Surface[i], y=Positions[3*i+1], z=Positions[3*i+2];
                    if (s==7) return y>.024f*scale && (z>=.124f*scale || z<=-.054f*scale);
                    if ((s==2 || s==4) && Math.Abs((int)Positions[3*i])<.018f*scale && y<.975f*scale)
                        return false;
                    return s<=5 && y>.16f*scale;
                }

                // Use shorter target lengths on the hands and face. Sort by
                // integer keys so tied left/right edges are stable on all CPUs.
                var priority = new List<(long score,int a,int b)>(uses.Count);
                foreach (var pair in uses)
                {
                    if (pair.Value!=2) continue;
                    var (a,b)=pair.Key;
                    int surface=Surface[a];
                    int weight = surface switch {
                        1 => 10, // fingers
                        0 when Positions[3*a+1]>1.46f*scale => 7, // face
                        7 => 3, // boot shell
                        0 => 2, // exposed limbs
                        _ => 1
                    };
                    long x=Positions[3*a]-Positions[3*b], y=Positions[3*a+1]-Positions[3*b+1],
                         z=Positions[3*a+2]-Positions[3*b+2];
                    long length=x*x+y*y+z*z;
                    if (length>16) priority.Add((-weight*length,a,b));
                }
                if (remaining<0 || remaining%2!=0 || remaining/2>priority.Count)
                    throw new InvalidDataException("Player close detail budget");
                priority.Sort();
                // Reuse the edge table at load time across all four builds.
                uses.Clear();
                for (int i=0; i<remaining/2; i++) uses.Add((priority[i].a,priority[i].b),0);
                return Subdivide(scale,(a,b) => uses.ContainsKey((a,b)),laces:laces);
            }

            private Decoded Subdivide(int scale,Func<int,int,bool> split,bool rigidFace=false,
                                      bool prepareBody=false,BootLaces laces=null)
            {
                int capacity = laces!=null ? (CloseTriangles-(Triangles.Length+laces.Triangles.Count)/3)/2 : 0;
                var ids = new Dictionary<(int,int),int>(capacity);
                var extra = new List<(int,int)>(capacity);
                var output = new List<int>(laces!=null ? CloseTriangles*3 : Triangles.Length+8400);
                int Split(int a,int b)
                {
                    if (a>b) (a,b)=(b,a);
                    if (!split(a,b)) return -1;
                    var key = (a,b);
                    if (ids.TryGetValue(key,out int index)) return index;
                    index = Surface.Length + extra.Count;
                    ids.Add(key,index);
                    extra.Add(key);
                    return index;
                }
                void Add(int a,int b,int c) { output.Add(a); output.Add(b); output.Add(c); }
                for (int i=0;i<Triangles.Length;i+=3)
                {
                    int a=Triangles[i], b=Triangles[i+1], c=Triangles[i+2];
                    // Replace the five buried bars, retaining the original
                    // vertex indices for the hair roots and bind rig.
                    if (prepareBody)
                    {
                        if (Surface[a]==8 && Positions[3*a+1]<.14f*scale) continue;
                        // The eyes and studs have duplicate pole positions.
                        // Spend their zero-area faces on visible curvature.
                        if (Point(a)==Point(b) || Point(b)==Point(c) || Point(c)==Point(a)) continue;
                    }
                    int ab=Split(a,b), bc=Split(b,c), ca=Split(c,a);
                    if (ab<0 && bc<0 && ca<0) { Add(a,b,c); continue; }
                    if (ab>=0 && bc>=0 && ca>=0)
                    {
                        Add(a,ab,ca); Add(ab,b,bc); Add(bc,c,ca); Add(ab,bc,ca);
                        continue;
                    }
                    // Rotate to put a split edge first and the uncut edge last.
                    while (ab<0 || ca>=0)
                    {
                        (a,b,c) = (b,c,a);
                        (ab,bc,ca) = (bc,ca,ab);
                    }
                    Add(a,ab,c);
                    if (bc<0) Add(ab,b,c);
                    else { Add(ab,b,bc); Add(ab,bc,c); }
                }
                if (laces != null)
                    foreach (int i in laces.Triangles) output.Add(Surface.Length+extra.Count+i);
                return new Decoded(this,extra,output.ToArray(),scale,rigidFace,laces);
            }

            public Decoded(FootballerData data)
            {
                int n = data.vertexCount;
                if (data.version != 1 || data.license != "CC0-1.0" || n < 1 || n > 32767 ||
                    data.triangleCount < 1 || data.triangleCount > 50000 || data.positionScale <= 0 ||
                    data.uvScale <= 0 || data.bones.Length != JointNames.Length || data.groups.Length != Surfaces.Length)
                    throw new InvalidDataException("Player export format");
                for (int i = 0; i < data.bones.Length; i++)
                {
                    Bone b = data.bones[i];
                    if (b.name != JointNames[i] || b.parent >= i || b.parent < -1 || b.position.Length != 3)
                        throw new InvalidDataException("Player rig");
                }
                Positions = Shorts(data.position, n * 3);
                Normals = Shorts(data.normal, n * 3);
                UV = Shorts(data.uv, n * 2);
                Bones = Convert.FromBase64String(data.skinIndex);
                Weights = Convert.FromBase64String(data.skinWeight);
                if (Bones.Length != n * 4 || Weights.Length != n * 4) throw new InvalidDataException("Weight count");
                for (int i = 0; i < n; i++)
                {
                    int total = 0;
                    for (int j = 4 * i; j < 4 * i + 4; j++)
                    {
                        if (Bones[j] >= data.bones.Length) throw new InvalidDataException("Joint index");
                        total += Weights[j];
                    }
                    if (total != 255) throw new InvalidDataException("Unnormalised skin weights");
                }
                var indices = Shorts(data.index, 3 * data.triangleCount);
                Triangles = new int[indices.Length];
                Surface = new byte[n];
                Array.Fill(Surface, byte.MaxValue);
                int offset = 0;
                for (byte slot = 0; slot < data.groups.Length; slot++)
                {
                    Group g = data.groups[slot];
                    if (g.material != Surfaces[slot] || g.start != offset || g.count < 3 || g.count % 3 != 0 ||
                        g.count > indices.Length - offset) throw new InvalidDataException("Material range");
                    for (int j = 0; j < g.count; j++, offset++)
                    {
                        int vertex = indices[offset];
                        if ((uint)vertex >= n || Surface[vertex] != byte.MaxValue && Surface[vertex] != slot)
                            throw new InvalidDataException("Player triangle");
                        Surface[vertex] = slot;
                        Triangles[offset] = vertex;
                    }
                }
                if (offset != indices.Length || Array.IndexOf(Surface, byte.MaxValue) >= 0)
                    throw new InvalidDataException("Incomplete player");
            }
        }
    }
}
