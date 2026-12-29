using System;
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
