using System;
using System.IO;
using System.Numerics;

namespace PlayerX.Practice
{
    public sealed partial class FootballerData
    {
        public sealed partial class Decoded
        {
            internal const int BootVertices = 1201;
            internal const int BootFaces = 1634;
            internal const string BootMap = "Footballer/playerx-boot";
            internal const string BootPath = BootMap + "-mesh";

            // Optional reviewed Humanoids use the same packet and winding in
            // their existing footwear renderer, baked once by the editor.
            internal static Decoded BootPair(byte[] packet) => new Decoded(null,packet,10000);

            // The body export uses the shorts and trim slots for sole studs
            // and lace bars. Strip all three footwear islands before fitting.
            // Keep the original export and its hair indices intact for Scalp.
            private Decoded(Decoded source, byte[] packed, int scale)
            {
                const int header = 8, stride = 16;
                int Read(int offset) => (short)(packed[offset] | packed[offset+1]<<8);
                if (scale != 10000 || packed == null ||
                    packed.Length != header + BootVertices*stride + BootFaces*6 ||
                    packed[0]!='P' || packed[1]!='X' || packed[2]!='B' || packed[3]!='1' ||
                    Read(4)!=BootVertices || Read(6)!=BootFaces)
                    throw new InvalidDataException("PlayerX boot data or bind scale");

                var remap = new int[source?.Surface.Length ?? 0];
                int count = 0;
                for (int i = 0; i < remap.Length; ++i)
                {
                    int slot = source.Surface[i];
                    bool shoe = slot == 7 || ((slot == 4 || slot == 8) && source.Positions[i*3+1] < 1400);
                    remap[i] = shoe ? -1 : count++;
                }
                int n = count + 2*BootVertices;
                Positions = new short[3*n];
                Normals = new short[3*n];
                UV = new short[2*n];
                Bones = new byte[4*n];
                Weights = new byte[4*n];
                Surface = new byte[n];
                for (int i = 0; i < remap.Length; ++i)
                {
                    int j = remap[i];
                    if (j < 0) continue;
                    Surface[j] = source.Surface[i];
                    Array.Copy(source.Positions,3*i,Positions,3*j,3);
                    Array.Copy(source.Normals,3*i,Normals,3*j,3);
                    Array.Copy(source.UV,2*i,UV,2*j,2);
                    Array.Copy(source.Bones,4*i,Bones,4*j,4);
                    Array.Copy(source.Weights,4*i,Weights,4*j,4);
                    if (Surface[j] == 5 && Positions[3*j+1]<1500) TuckSock(j,scale);
                }

                var indices = source?.Triangles ?? Array.Empty<int>();
                int body = 0;
                foreach (int i in indices) if (remap[i]>=0) ++body;
                Triangles = new int[body+2*BootFaces*3];
                int cursor = 0;
                for (int k = 0; k < indices.Length; k+=3)
                {
                    int a = remap[indices[k]], b = remap[indices[k+1]], c = remap[indices[k+2]];
                    if ((a<0)!=(b<0) || (a<0)!=(c<0)) throw new InvalidDataException("Mixed footwear triangle");
                    if (a<0) continue;
                    Triangles[cursor++] = a;
                    Triangles[cursor++] = b;
                    Triangles[cursor++] = c;
                }
                // The input GLB is an exact mirrored pair. Store the right foot
                // once, then reflect position, normal and winding together.
                for (int side = -1; side <= 1; side += 2)
                {
                    int offset = header;
                    for (int k = 0; k < BootVertices; ++k, offset += stride)
                    {
                        int j = count+k;
                        Surface[j] = 7;
                        Bones[4*j] = (byte)(side < 0 ? 10 : 13);
                        Weights[4*j] = 255;
                        Positions[3*j] = checked((short)(side*(1010+Read(offset))));
                        Positions[3*j+1] = checked((short)(800+Read(offset+2)));
                        Positions[3*j+2] = (short)Read(offset+4);
                        Normals[3*j] = checked((short)(side*Read(offset+6)));
                        Normals[3*j+1] = (short)Read(offset+8);
                        Normals[3*j+2] = (short)Read(offset+10);
                        UV[2*j] = (short)Read(offset+12);
                        UV[2*j+1] = (short)Read(offset+14);
                    }
                    int Index(int delta)
                    {
                        int i = Read(offset+delta);
                        if ((uint)i>=BootVertices) throw new InvalidDataException("PlayerX boot triangle");
                        return count+i;
                    }
                    for (int k = 0; k < BootFaces; ++k, offset += 6)
                    {
                        Triangles[cursor++] = Index(0);
                        Triangles[cursor++] = Index(side < 0 ? 4 : 2);
                        Triangles[cursor++] = Index(side < 0 ? 2 : 4);
                    }
                    count += BootVertices;
                }
            }

            // Roll the lower stocking into the opening. The last ring and
            // the studs share an ankle transform through the entire stride.
            private void TuckSock(int i, int scale)
            {
                var point = Point(i)/scale;
                int side = Math.Sign(point.X);
                float lockFoot = Math.Clamp((.15f-point.Y)/.027f,0f,1f);
                float t = Math.Clamp((.15f-point.Y)/.045f,0f,1f);
                t = t*t*(3-2*t);
                point.X = side*.101f + (point.X - side*(.101f+.008f*t))*(1-.39f*t);
                point.Z = point.Z*(1-.29f*t)-.022f*t;
                point.Y -= .036f*t;
                Write(Positions,i,point,scale);
                int foot = side < 0 ? 10 : 13, w = i*4;
                int old = Bones[w] == foot ? Weights[w] : Weights[w+1];
                lockFoot = lockFoot*lockFoot*(3-2*lockFoot);
                int ankle = (int)MathF.Round(old + (255-old)*lockFoot);
                Bones[w] = (byte)(ankle >= 128 ? foot : foot-1);
                Bones[w+1] = (byte)(ankle >= 128 ? foot-1 : foot);
                Weights[w] = (byte)Math.Max(ankle,255-ankle);
                Weights[w+1] = (byte)(255-Weights[w]);
            }
        }
    }
}
