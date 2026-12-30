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
        internal readonly List<(Vector3 Point,Vector3 Normal,bool Trim,bool Cuff)> Vertices =
            new List<(Vector3,Vector3,bool,bool)>();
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

        // Sweep an elliptical section. Closed paths have no duplicate
        // end rings. Open paths terminate inside the upper.
        private void Sweep(Vector3[] path,float width,float depth,bool trim,bool loop = false)
        {
            int start = Vertices.Count;
            const int sides = 6;
            int n = path.Length;
            for (int i=0; i<n; i++)
            {
                int before = i>0 ? i-1 : loop ? n-1 : 0;
                int after = i+1<n ? i+1 : loop ? 0 : n-1;
                Vector3 tangent = Vector3.Normalize(path[after]-path[before]);
                Vector3 across = Vector3.Normalize(Vector3.Cross(Vector3.UnitY,tangent));
                Vector3 up = Vector3.Cross(tangent,across);
                for (int j=0; j<sides; j++)
                {
                    float angle = 2*MathF.PI*j/sides;
                    var vertical = MathF.Cos(angle)*up;
                    var lateral = MathF.Sin(angle)*across;
                    var normal = Vector3.Normalize(vertical*width + lateral*depth);
                    Vertices.Add((path[i]+depth*vertical+width*lateral,normal,trim,false));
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
            const int around = 64, rings = 10;
            int start = Vertices.Count;
            for (int i=0; i<around; i++)
            {
                float angle = 2*MathF.PI*i/around;
                float x = MathF.Sin(angle), z = MathF.Cos(angle);
                var normal = Vector3.Normalize(new Vector3(x/.041f,0,z/.056f));
                var foot = Surface(axis+.043f*x,-.005f+.056f*z,-.002f);
                float top = .123f+.009f*z*z-.002f*z;
                var lip = new Vector3(axis+.040f*x,top,-.005f+.054f*z);
                for (int j=0; j<rings; j++)
                {
                    Vector3 p, n;
                    if (j<=6)
                    {
                        p = Vector3.Lerp(foot,lip,j/6f);
                        n = Vector3.Normalize(normal+.13f*Vector3.UnitY);
                    }
                    else
                    {
                        float a = (j-6)*MathF.PI/3;
                        n = normal*MathF.Cos(a)+Vector3.UnitY*MathF.Sin(a);
                        p = lip+.0037f*(n-normal);
                    }
                    Vertices.Add((p,n,true,true));
                    if (j==0) continue;
                    int a0 = start+i*rings+j, a1 = start+(i+1)%around*rings+j;
                    Triangles.Add(a0-1); Triangles.Add(a1-1); Triangles.Add(a0);
                    Triangles.Add(a0); Triangles.Add(a1-1); Triangles.Add(a1);
                }
            }
        }

        private void MakeBoot(float axis)
        {
            Collar(axis);
            const int rows = 6;
            float Z(float row) => .036f + .014f*row;
            float X(float row,int side) => axis + side*(.0225f-.00095f*row);
            // Bound edges of the tongue, with twelve inset eyelet rims.
            foreach (int side in new[] {-1,1})
            {
                var edge = new Vector3[17];
                for (int j=0; j<edge.Length; j++)
                {
                    float row = -.55f+j*.38f;
                    edge[j] = Surface(X(row,side)+side*.0045f,Z(row),
                                      j==0 || j==edge.Length-1 ? -.0015f : .00055f);
                }
                Sweep(edge,.00155f,.00115f,true);
                for (int i=0; i<rows; i++)
                {
                    var eye = new Vector3[10];
                    for (int j=0; j<eye.Length; j++)
                    {
                        float angle = 2*MathF.PI*j/eye.Length;
                        eye[j] = Surface(X(i,side)+.00315f*MathF.Cos(angle),
                                         Z(i)+.00315f*MathF.Sin(angle),.0008f);
                    }
                    Sweep(eye,.00079f,.00085f,true,true);
                }
            }
            // Alternate which strap passes on top. The central lift lets
            // the crossing clear the lower ribbon, without floating ends.
            for (int i=0; i<rows; i++)
            foreach (int side in new[] {-1,1})
            {
                bool tie = i == rows-1;
                if (tie && side>0) continue;
                int next = tie ? i : i+1;
                var path = new Vector3[11];
                for (int j=0; j<path.Length; j++)
                {
                    float t = j/(float)(path.Length-1);
                    float over = !tie && (i%2==0)==(side>0) ? MathF.Sin(MathF.PI*t) : 0;
                    float lift = j==0 || j==path.Length-1 ? -.00145f : .00155f+.00245f*over*over;
                    path[j] = Surface((1-t)*X(i,side)+t*X(next,-side),Z(i+(next-i)*t),lift);
                }
                Sweep(path,.00213f,.00087f,false);
            }
        }
    }
}
