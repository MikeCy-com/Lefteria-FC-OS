using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace PlayerX.Practice
{
    // Build once in the bind pose, in metres. The stud plane, toe and ankle
    // are still the original mesh. Every new vertex follows one ankle.
    internal sealed class BootLaces
    {
        internal enum Part { Cord, Piping, Collar, Tongue, Eyelet }
        internal readonly List<(Vector3 Point,Vector3 Normal,Part Finish)> Vertices =
            new List<(Vector3,Vector3,Part)>();
        internal readonly List<int> Triangles = new List<int>();
        private readonly List<(Vector3 Origin,Vector3 U,Vector3 V)> upper =
            new List<(Vector3,Vector3,Vector3)>();

        internal BootLaces(FootballerData.Decoded skin,int scale)
        {
            for (int i=0; i<skin.Triangles.Length; i+=3)
            {
                int a = skin.Triangles[i];
                if (skin.Surface[a] != 7) continue;
                var origin = skin.Point(a)/scale;
                var u = skin.Point(skin.Triangles[i+1])/scale - origin;
                var v = skin.Point(skin.Triangles[i+2])/scale - origin;
                if (Vector3.Cross(u,v).Y > 1e-8f) upper.Add((origin,u,v));
            }
            MakeBoot(-.101f);
            MakeBoot(.101f);
        }

        // Vertical projection onto the actual triangulated vamp. A smooth
        // height formula misses the transition between the instep and toe.
        private Vector3 Surface(float x,float z,float lift)
        {
            float y = 0;
            foreach (var (p,u,v) in upper)
            {
                float dx = x-p.X, dz = z-p.Z;
                float det = u.X*v.Z - u.Z*v.X;
                float a = (dx*v.Z-dz*v.X)/det;
                float b = (dz*u.X-dx*u.Z)/det;
                if (a >= -.0001f && b >= -.0001f && a+b <= 1.0001f)
                    y = Math.Max(y,p.Y + a*u.Y + b*v.Y);
            }
            if (y < .045f) throw new InvalidDataException("Player boot upper misses eyestay");
            return new Vector3(x,y+lift,z);
        }

        // Flatten each ribbon against the instep and narrow it as it
        // passes through an eyelet. Ends terminate inside the upper.
        private void Sweep(Vector3[] path,float width,float depth,Part part)
        {
            int start = Vertices.Count;
            const int sides = 6;
            int n = path.Length;
            for (int i=0; i<n; i++)
            {
                int before = Math.Max(0,i-1);
                int after = Math.Min(n-1,i+1);
                Vector3 tangent = Vector3.Normalize(path[after]-path[before]);
                Vector3 across = Vector3.Normalize(Vector3.Cross(Vector3.UnitY,tangent));
                Vector3 up = Vector3.Cross(tangent,across);
                float w = width;
                if (part==Part.Cord && (i<2 || i>=n-2)) w *= .46f;
                for (int j=0; j<sides; j++)
                {
                    float angle = 2*MathF.PI*j/sides;
                    var vertical = MathF.Cos(angle)*up;
                    var lateral = MathF.Sin(angle)*across;
                    var normal = Vector3.Normalize(vertical*w + lateral*depth);
                    Vertices.Add((path[i]+depth*vertical+w*lateral,normal,part));
                    if (after == i) continue;
                    int a = start+i*sides, b = start+after*sides, k = (j+1)%sides;
                    Triangles.Add(a+j); Triangles.Add(b+j); Triangles.Add(a+k);
                    Triangles.Add(a+k); Triangles.Add(b+j); Triangles.Add(b+k);
                }
            }
        }

        // Fit a flexible-looking padded opening to the static boot shell.
        // Each section starts inside the shell and rolls back into the sock.
        // Short spans also keep the collision bound tight at the heel.
        private void Collar(float axis)
        {
            const int around = 128, rings = 10;
            int start = Vertices.Count;
            for (int i=0; i<around; i++)
            {
                float angle = 2*MathF.PI*i/around;
                float x = MathF.Sin(angle), z = MathF.Cos(angle);
                var normal = Vector3.Normalize(new Vector3(x/.041f,0,z/.056f));
                var foot = Surface(axis+.043f*x,-.005f+.056f*z,-.002f);
                // Scoop under the ankle bones and raise the back tab.
                float top = .123f+.009f*z*z-.002f*z + .0017f*MathF.Pow(Math.Max(0,-z),12)
                           - .003f*x*x*(1+.35f*Math.Sign(axis)*x);
                var lip = new Vector3(axis+.040f*x,top,-.005f+.054f*z);
                for (int j=0; j<rings; j++)
                {
                    Vector3 p, n;
                    if (j<=6)
                    {
                        float t = j/6f;
                        float pad = .00135f*MathF.Sin(MathF.PI*t);
                        p = Vector3.Lerp(foot,lip,t)+normal*pad;
                        n = Vector3.Normalize(normal+(.13f-.16f*MathF.Cos(MathF.PI*t))*Vector3.UnitY);
                    }
                    else
                    {
                        float a = (j-6)*MathF.PI/3;
                        n = normal*MathF.Cos(a)+Vector3.UnitY*MathF.Sin(a);
                        p = lip+.0037f*(n-normal);
                    }
                    Vertices.Add((p,n,Part.Collar));
                    if (j==0) continue;
                    int a0 = start+i*rings+j, a1 = start+(i+1)%around*rings+j;
                    Triangles.Add(a0-1); Triangles.Add(a1-1); Triangles.Add(a0);
                    Triangles.Add(a0); Triangles.Add(a1-1); Triangles.Add(a1);
                }
            }
        }

        private const int Rows = 12, Intervals = 32;
        private const float Pitch = .070f/(Rows-1);
        private static float Z(float row) => .049f + Pitch*row;
        private static float X(float axis,float row,int side) => axis + side*(.0225f-.005f*row/(Rows-1));
        private static float Station(int j) => -1.1f+j*(Rows+1.2f)/Intervals;

        private void Tongue(float axis)
        {
            const int across = 8;
            int start = Vertices.Count;
            for (int j=0; j<=Intervals; j++)
            {
                float row = Station(j);
                for (int k=0; k<=across; k++)
                {
                    float t = 2f*k/across-1;
                    float x = axis+t*(X(axis,row,1)-axis+.0045f);
                    float lift = j==0 || j==Intervals ? -.0012f : .00065f-.001f*t*t;
                    var p = Surface(x,Z(row),lift);
                    var lateral = Surface(x+.0005f,p.Z,0)-Surface(x-.0005f,p.Z,0);
                    var along = Surface(x,p.Z+.0005f,0)-Surface(x,p.Z-.0005f,0);
                    Vertices.Add((p,Vector3.Normalize(Vector3.Cross(along,lateral)),Part.Tongue));
                    if (k==0 || j==0) continue;
                    int d=Vertices.Count-1, a=d-across-2;
                    Triangles.Add(a); Triangles.Add(d-1); Triangles.Add(d);
                    Triangles.Add(a); Triangles.Add(d); Triangles.Add(a+1);
                }
            }
        }

        // A perforated strip on each side. Each opening has a recessed
        // inner wall, rolled lip, bevel and flat surround. Adjacent cells
        // share three vertices across the full width of the strip.
        private void Eyelets(float axis,int side)
        {
            const int steps=12, bands=5;
            var ids = new int[steps*bands];
            for (int row=0; row<Rows; row++)
            {
                int right = ids[2*bands+4], middle = ids[3*bands+4], left = ids[4*bands+4];
                for (int j=0; j<steps; j++)
                {
                    float angle = 2*MathF.PI*j/steps;
                    float u = MathF.Cos(angle), v = MathF.Sin(angle);
                    float cx=X(axis,row,side), cz=Z(row);
                    var outward = new Vector3(u,0,v);
                    int id = j*bands;
                    void Ring(int k,float radius,float lift,Vector3 normal)
                    {
                        ids[id+k] = Vertices.Count;
                        var p = Surface(cx+radius*u,cz+radius*v,lift);
                        Vertices.Add((p,Vector3.Normalize(normal),Part.Eyelet));
                    }
                    Ring(0,.00166f,-.00015f,-outward);
                    Ring(1,.00172f,.00117f,Vector3.UnitY-outward);
                    Ring(2,.00212f,.00143f,Vector3.UnitY);
                    Ring(3,.00283f,.00075f,Vector3.UnitY+.85f*outward);
                    if (row>0 && j>=8 && j<=10)
                    {
                        ids[id+4] = j==8 ? left : j==9 ? middle : right;
                        continue;
                    }
                    int dx = j==3 || j==9 ? 0 : j>3 && j<9 ? -1 : 1;
                    float dz = j>=2 && j<=4 ? 1 : j>=8 && j<=10 ? -1 : v;
                    float r=row+.5f*dz;
                    float h=r<0 || r>Rows-1 ? -.0003f : .00072f;
                    var outer = Surface(X(axis,r,side)+dx*.00394f,Z(r),h);
                    ids[id+4] = Vertices.Count;
                    Vertices.Add((outer,Vector3.UnitY,Part.Piping));
                }
                for (int j=0; j<steps; j++)
                for (int k=0; k<bands-1; k++)
                {
                    int a=j*bands+k, b=(j+1)%steps*bands+k;
                    Triangles.Add(ids[a]); Triangles.Add(ids[b]); Triangles.Add(ids[b+1]);
                    Triangles.Add(ids[a]); Triangles.Add(ids[b+1]); Triangles.Add(ids[a+1]);
                }
            }
        }

        private void MakeBoot(float axis)
        {
            Collar(axis);
            Tongue(axis);
            foreach (int side in new[] {-1,1})
            {
                Eyelets(axis,side);
                var edge = new Vector3[Intervals+1];
                for (int j=0; j<=Intervals; j++)
                {
                    float row = Station(j);
                    edge[j] = Surface(X(axis,row,side)+side*.0045f,Z(row),
                                      j==0 || j==Intervals ? -.0015f : .00055f);
                }
                Sweep(edge,.00128f,.00105f,Part.Piping);
            }
            // Eleven crossed pairs plus the straight bar at the toe.
            for (int i=0; i<Rows; i++)
            foreach (int side in new[] {-1,1})
            {
                bool tie = i == Rows-1;
                if (tie && side>0) continue;
                int next = tie ? i : i+1;
                var path = new Vector3[13];
                for (int j=0; j<path.Length; j++)
                {
                    float t = j==1 ? .038f : j==11 ? .962f : j/12f;
                    float over = !tie && (i%2==0)==(side>0) ? MathF.Sin(MathF.PI*t) : 0;
                    float lift = j==0 || j==12 ? -.00064f : .0021f+.0026f*over*over;
                    float offset = j<2 ? .00064f : j>10 ? -.00064f : 0;
                    if (tie) offset = MathF.Abs(offset);
                    float x=(1-t)*X(axis,i,side)+t*X(axis,next,-side);
                    path[j] = Surface(x,Z(i+(next-i)*t)+offset,lift);
                }
                Sweep(path,.00128f,.00063f,Part.Cord);
            }
        }
    }
}
