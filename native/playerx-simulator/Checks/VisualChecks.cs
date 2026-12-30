using System;
using System.IO;
using System.Linq;
using System.Numerics;
using PlayerX.Editor;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    private static void CheckCover()
    {
        var points = new System.Collections.Generic.List<Vector3>();
        var join = new System.Collections.Generic.Dictionary<Vector3,int>();
        int pentagons = 0, hexagons = 0, triangles = 0;
        MatchBall.Build((p,family,radius,seam) =>
        {
            points.Add(p);
            if (radius == 0)
            {
                if (family == 255) pentagons++;
                else hexagons++;
            }
            if (MathF.Abs(p.Length() - Pitch.Radius + seam/255f*.00093f) > .000001f)
                throw new Exception("Ball radius or seam depth changed");
            if (seam == 0) return;
            join.TryGetValue(p,out int shared);
            join[p] = shared+1;
        },(i,j,k) =>
        {
            Vector3 a = points[i], b = points[j], c = points[k];
            if (Vector3.Dot(a,Vector3.Cross(b-a,c-a)) <= 1e-10f)
                throw new Exception("Collapsed or inverted match panel");
            triangles++;
        });
        Check(pentagons==12 && hexagons==20 && points.Count < ushort.MaxValue && triangles==8100,
            $"match ball has {points.Count} vertices and {triangles} outward triangles on 32 panels");
        Check(join.Values.Count(n=>n==2)==360 && join.Values.Count(n=>n==3)==60 && join.Count==420,
              "90 recessed seams meet neighbouring panels exactly, including all 60 corners");
        int letters = Enumerable.Range(0,96*96).Count(i=>ShirtPrint.Front(i%96,i/96)>=128);
        Check(letters>400 && letters<800 && ShirtPrint.Front(0,44)==0 && ShirtPrint.Front(95,49)==0,
              $"front wordmark stays inside its own channel ({letters} ink pixels)");
        var start = new Frame { Orientation=Quaternion.Identity, Height=.24f, Event=Moment.Cross };
        var finish = new Frame { Ball=new Point(.6f,.12f), Height=.42f, Event=Moment.Received };
        var loft = finish.SpinFrom(start,.5f);
        var end = finish.SpinFrom(start,1);
        start.Event = Moment.Shot;
        var driven = finish.SpinFrom(start,.5f);
        Check(loft.Z>0 && driven.Z<0 && loft.Y>0 && driven.Y>0 && finish.SpinFrom(start,0)==Quaternion.Identity &&
              MathF.Abs(Quaternion.Dot(loft*loft,end)-1)<1e-5f && MathF.Abs(driven.Length()-1)<1e-5f,
              "backspin on the cross, forward rotation on the shot, consistent fractional replay across reception");
    }

    private static void CheckVisuals()
    {
        CheckCover();
        var tile = TurfPattern.Create();
        Check(tile.Length == 4 * TurfPattern.Size * TurfPattern.Size && tile.SequenceEqual(TurfPattern.Create()),
              "one repeatable RGBA grass tile");
        int dark = 0, light = 0;
        for (int i = 0; i < tile.Length; i += 4)
        {
            if (tile[i] < 78) dark++;
            if (tile[i] > 170) light++;
            if (tile[i + 3] != 255) throw new Exception("Invalid tile alpha");
        }
        Check(dark > 14000 && light > 14000, "grass stroke range survives the bake");
        const int width = 320, height = 180;
        var pixels = new byte[width * height * 4];
        bool Reject(byte[] data, bool portrait = false)
        {
            try { _ = new CaptureScan(data, width, height, portrait); return false; }
            catch (InvalidDataException) { return true; }
        }
        Check(Reject(Array.Empty<byte>()) && Reject(pixels), "empty and black captures fail");
        for (int i = 0; i < pixels.Length; i += 4)
        {
            bool pitch = i > pixels.Length / 2;
            pixels[i] = pitch ? (byte)40 : (byte)225;
            pixels[i+1] = pitch ? (byte)111 : (byte)229;
            pixels[i+2] = pitch ? (byte)63 : (byte)235;
            pixels[i+3] = 255;
        }
        var normal = new CaptureScan(pixels,width,height);
        bool HasHud()
        {
            try { normal.RequireHud(pixels,width,height,7,160,1.25f); return true; }
            catch (InvalidDataException) { return false; }
        }
        Check(!HasHud(), "camera pixels alone do not prove Play mode HUD rendering");
        for (int y = 84; y <= 146; y++)
        {
            int i = 4 * (width * y + 22);
            pixels[i] = 63;
            pixels[i+1] = 252;
            pixels[i+2] = 16;
        }
        Check(HasHud(), "HUD stripe is accepted inside a scaled and inset safe area");
        Check(normal.PitchFraction > .49f && normal.Contrast > .4f && !normal.Distinct(normal.Preview),
              "synthetic camera samples measure contrast and reject duplicate frames");
        pixels[0] = pixels[2] = 255;
        pixels[1] = 0;
        Check(Reject(pixels), "error shader pink fails even against a visible pitch");
        pixels[0] = pixels[1] = pixels[2] = 200;
        for (int i = 0; i < pixels.Length / 2; i += 4) pixels[i] = 96;
        Check(normal.Distinct(new CaptureScan(pixels,width,height).Preview), "changed framing passes sample comparison");
        Check(Reject(pixels, true), "a pitch alone cannot pass the portrait check");
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int i = 4 * (width * y + x);
            bool centre = x > 125 && x < 195 && y > 45 && y < 142;
            pixels[i] = centre ? (byte)157 : (byte)235;
            pixels[i+1] = centre ? (byte)(x < 160 ? 46 : 137) : (byte)235;
            pixels[i+2] = centre ? (byte)41 : (byte)235;
        }
        var subject = new CaptureScan(pixels,width,height,true);
        Check(subject.CentreContrast > .2f && subject.WarmFraction > .9f && Reject(pixels),
              "central portrait material passes independently of the turf gate");
        pixels[0] = pixels[2] = 255;
        pixels[1] = 0;
        Check(Reject(pixels,true), "pink shader failure also rejects portraits");

        int Panel(int columns, int rows) => (columns * (rows + 1) + rows * (columns + 1)) * 8;
        int netVertices = Panel(GoalNet.Columns,GoalNet.Rows) + 2 * Panel(GoalNet.Layers,GoalNet.Rows) +
                          Panel(GoalNet.Columns,GoalNet.Layers);
        Check(netVertices < ushort.MaxValue, $"net fits 16-bit indices at {netVertices} vertices");
        var net = KickAndWait(new Session(), Kick.Shot, aim: 2.25f).Net;
        CheckPanel(net, new Vector3(GoalNet.Back,0,GoalNet.Left), Vector3.UnitZ * Pitch.GoalWidth,
                   Vector3.UnitY * Pitch.Crossbar,GoalNet.Columns,GoalNet.Rows,"rear");
        var pass = new Session();
        KickAndWait(pass,Kick.Pass,receiver:11);
        var side = KickAndWait(pass,Kick.Shot,aim:2.25f).Net;
        Vector3 depth = Vector3.UnitX * (GoalNet.Back - Pitch.GoalLine);
        CheckPanel(side, new Vector3(Pitch.GoalLine,0,GoalNet.Right),depth,Vector3.UnitY * Pitch.Crossbar,
                   GoalNet.Layers,GoalNet.Rows,"side");
        var high = new GoalNet(new Frame { Ball = new Point(31, 10), Height = 1.6f },
                               new Frame { Ball = new Point(31.84f, 10), Height = 1.91f });
        CheckPanel(high, new Vector3(Pitch.GoalLine,Pitch.Crossbar,GoalNet.Left),Vector3.UnitZ * Pitch.GoalWidth,depth,
                   GoalNet.Columns,GoalNet.Layers,"roof");
    }

    private static void CheckPanel(GoalNet net, Vector3 start, Vector3 across, Vector3 up, int columns, int rows, string panel)
    {
        float closest = float.PositiveInfinity, when = 0;
        for (float time = net.Arrival; time < net.Arrival + .35f; time += .002f)
        {
            Vector3 ball = net.Ball(time);
            Vector3 Knot(int i, int j)
            {
                Vector3 p = start + across * (i / (float)columns) + up * (j / (float)rows);
                return net.CordAt(p,ball,time);
            }
            void Edge(Vector3 a, Vector3 b)
            {
                Vector3 v = b - a;
                float t = Math.Clamp(Vector3.Dot(ball - a,v) / v.LengthSquared(),0,1);
                float distance = Vector3.Distance(ball,a + t * v);
                if (!float.IsFinite(distance)) throw new Exception("Non-finite knot");
                if (distance < closest) { closest = distance; when = time - net.Arrival; }
            }
            for (int i = 0; i <= columns; i++)
            for (int j = 0; j <= rows; j++)
            {
                Vector3 at = Knot(i,j);
                if (i > 0) Edge(at, Knot(i-1,j));
                if (j > 0) Edge(at, Knot(i,j-1));
            }
        }
        Check(closest >= Pitch.Radius - .001f, $"sampled {panel} cords stay outside the ball, closest {closest:F4} m at {when:F3} s");
    }
}
