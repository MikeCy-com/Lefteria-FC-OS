using System;
using System.Numerics;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // Body-space endpoints for the animated garment colliders, in metres.
    // The creation cost is paid once per actor. Poses supply the transforms.
    internal static class Garment
    {
        internal readonly struct Anchor
        {
            public readonly int Joint;
            public readonly Vector3 Local;
            public readonly float Radius;

            public Anchor(int joint, float y, float z, float radius)
            {
                Joint = joint;
                Local = new Vector3(0,y,z);
                Radius = radius;
            }
        }

        public const int Count = 13;
        public static Anchor[] Anchors(Build build)
        {
            float arm = build.Muscle*.001f;
            return new[] {
                new Anchor(0,.034f,.019f,.140f*build.Waist),
                new Anchor(14,0,.029f,.110f*build.Waist),
                new Anchor(14,.217f,.033f,.132f*build.Chest),
                new Anchor(2,-.019f,0,66*arm),new Anchor(3,0,0,50*arm),new Anchor(4,0,0,34*arm),
                new Anchor(5,-.019f,0,66*arm),new Anchor(6,0,0,50*arm),new Anchor(7,0,0,34*arm),
                new Anchor(8,-.060f,.026f,91*arm),new Anchor(9,0,.009f,65*arm),
                new Anchor(11,-.060f,.026f,91*arm),new Anchor(12,0,.009f,65*arm)
            };
        }

#if PLAYERX_CHECKS
        // Numerical reference for Garment.cginc. Feed it the fully weighted,
        // posed position, after applying all simultaneous blend shapes.
        private static Vector3 Centre(Vector4 v) => new Vector3(v.X,v.Y,v.Z);

        private static Vector3 Push(Vector3 p, Vector4 a, Vector4 b, Vector3 across)
        {
            Vector3 line = Centre(b)-Centre(a);
            float t = Math.Clamp(Vector3.Dot(p-Centre(a),line)/MathF.Max(.000001f,line.LengthSquared()),0,1);
            Vector3 d = p-(Centre(a)+t*line);
            float x = Vector3.Dot(d,across);
            float dist = MathF.Sqrt(MathF.Max(.0000001f,d.LengthSquared()-.40f*x*x));
            float depth = a.W+(b.W-a.W)*t-dist;
            return d*(MathF.Max(0,depth)/dist);
        }

        private static float Smooth(float value)
        {
            float t = Math.Clamp(value,0,1);
            return t*t*(3-2*t);
        }

        public static Vector3 Body(Vector3 p, int slot, Vector3 bind, Vector4[] v)
        {
            if (slot==2)
            {
                var across = Vector3.Normalize(Centre(v[6])-Centre(v[3]));
                return bind.Y<1.115f ? Push(p,v[0],v[1],across) : Push(p,v[1],v[2],across);
            }
            int first = slot==3 ? (bind.X<0?3:6) : (bind.X<0?9:11);
            return Push(p,v[first],v[first+1],default);
        }

        public static Vector3 Project(Vector3 p,int slot,Vector3 bind,Vector4[] v)
        {
            if (slot<2 || slot>4 || bind.Y<=.65f) return p;
            float w = slot==2 ? Smooth((bind.Y-.922f)/.048f)*Smooth((1.375f-bind.Y)/.047f) :
                      slot==3 ? Smooth((1.35f-bind.Y)/.039f) : Smooth((.865f-bind.Y)/.020f);
            if (w<=0) return p;
            Vector3 moved = p;
            if (slot==2)
            {
                var arms = Push(p,v[4],v[5],default)+Push(p,v[7],v[8],default);
                moved += arms*MathF.Min(1,.008f/MathF.Max(.0001f,arms.Length()));
            }
            Vector3 delta = moved + Body(moved,slot,bind,v)-p;
            return p+delta*(w*MathF.Min(1,.021f/MathF.Max(.0001f,delta.Length())));
        }
#endif
    }
}
