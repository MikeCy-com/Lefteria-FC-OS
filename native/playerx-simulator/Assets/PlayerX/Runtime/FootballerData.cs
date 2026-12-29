using System;
using System.Collections.Generic;
using System.IO;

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

            private Decoded(Decoded src, List<(int a,int b)> extra, int[] triangles)
            {
                int n = src.Surface.Length+extra.Count;
                if (n>65535) throw new InvalidDataException("Detailed face exceeds mesh index budget");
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
                    Surface[vertex] = 0;
                    Bones[vertex*4] = 1;
                    Weights[vertex*4] = 255;
                    vertex++;
                }
            }

            // Refine long edges in the rigid facial skin once per team.
            // Split both incident triangles, including at the detail boundary.
            // The original indices and material ranges still drive hair roots.
            internal Decoded DetailedFace(int scale)
            {
                var ids = new Dictionary<(int,int),int>();
                var extra = new List<(int,int)>();
                var output = new List<int>(Triangles.Length+8400);
                bool Eligible(int i) => Surface[i] == 0 && Bones[i*4] == 1 && Weights[i*4] == 255 &&
                    Positions[i*3+1] > 1.525f*scale && Positions[i*3+1] < 1.70f*scale && Positions[i*3+2] > .072f*scale;
                int Split(int a,int b)
                {
                    if (!Eligible(a) || !Eligible(b)) return -1;
                    float x=Positions[a*3]-Positions[b*3], y=Positions[a*3+1]-Positions[b*3+1],
                          z=Positions[a*3+2]-Positions[b*3+2];
                    if (x*x+y*y+z*z <= .007f*scale*(.007f*scale)) return -1;
                    var key = (Math.Min(a,b),Math.Max(a,b));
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
                return new Decoded(this,extra,output.ToArray());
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
