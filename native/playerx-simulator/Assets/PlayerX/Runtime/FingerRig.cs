using System;
using System.Numerics;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // Pronounced arm swing makes even small fingertip errors visible. The
    // detailed outfield body has three links per finger and two per thumb.
    // The wrist stays in the original rig. Coordinates are in bind metres.
    internal static class FingerRig
    {
        public const int Start = Anatomy.Spine + 1, PerHand = 14, End = Start + 2*PerHand;
        private static readonly Vector3[] Knuckles = {
            new Vector3(.204f,.718f,.011f), new Vector3(.216f,.720f,-.015f),
            new Vector3(.222f,.721f,-.041f), new Vector3(.222f,.723f,-.062f),
            new Vector3(.188f,.767f,.024f)
        };
        private static readonly Vector3[] Tips = {
            new Vector3(.164f,.636f,.006f), new Vector3(.182f,.628f,-.036f),
            new Vector3(.196f,.644f,-.066f), new Vector3(.212f,.677f,-.082f),
            new Vector3(.132f,.711f,.036f)
        };
        private static readonly string[] Names = { "index", "middle", "ring", "little", "thumb" };

        private static float Soft(float t)
        {
            t = Math.Clamp(t,0,1);
            return t*t*(3-2*t);
        }

        public static void Extend(FootballerData.Bone[] rig)
        {
            for (int j=Start;j<End;j++)
            {
                bool left = j < Start+PerHand;
                int local = (j-Start)%PerHand, digit = local/3, part = local%3;
                int parent = part == 0 ? (left ? 4 : 7) : j-1;
                Vector3 anchor = Knuckles[digit];
                Vector3 length = Tips[digit]-anchor;
                Vector3 d = part == 0 ? anchor-new Vector3(.216f,.825f,0) :
                    length*(digit == 4 ? .54f : part == 1 ? .43f : .29f);
                rig[j] = new FootballerData.Bone {
                    name = (left ? "left-" : "right-") + Names[digit] + "-" + part, parent = parent,
                    position = new[] { left ? -d.X : d.X,d.Y,d.Z }
                };
            }
        }

        internal struct Skin
        {
            public int A,B,C,D;
            public float Wa,Wb,Wc,Wd;

            public void Add(int joint, float w)
            {
                if (w <= 0) return;
                if (joint == A) Wa += w;
                else if (joint == B) Wb += w;
                else if (joint == C) Wc += w;
                else if (joint == D) Wd += w;
                else if (Wa == 0) { A=joint; Wa=w; }
                else if (Wb == 0) { B=joint; Wb=w; }
                else if (Wc == 0) { C=joint; Wc=w; }
                else if (Wd == 0) { D=joint; Wd=w; }
                else throw new InvalidOperationException("More than four finger weights");
                // Unity expects the largest influence first.
                if (Wd>Wc) { (C,D)=(D,C); (Wc,Wd)=(Wd,Wc); }
                if (Wc>Wb) { (B,C)=(C,B); (Wb,Wc)=(Wc,Wb); }
                if (Wb>Wa) { (A,B)=(B,A); (Wa,Wb)=(Wb,Wa); }
            }
        }

        // Two neighbouring joints along a digit, with a second pair only
        // across a web. Keep duplicated UV seam vertices on the same curve.
        private static void Ray(ref Skin skin,int wrist,int first,int digit,float y,float weight)
        {
            if (weight <= 0) return;
            int baseIndex = first+digit*3;
            float length = Knuckles[digit].Y-Tips[digit].Y;
            float d = (Knuckles[digit].Y-y)/length;
            int prev,next;
            float t;
            if (d < .22f)
            {
                prev = wrist;
                next = baseIndex;
                t = Soft(.5f+d/.44f);
            }
            else if (d < .58f)
            {
                prev = baseIndex;
                next = baseIndex+1;
                t = Soft((d-.22f)/.36f);
            }
            else
            {
                prev = baseIndex+1;
                next = baseIndex+2;
                t = Soft((d-.58f)/.30f);
            }
            skin.Add(prev,weight*(1-t));
            skin.Add(next,weight*t);
        }

        public static Skin Bind(Vector3 p,Build build)
        {
            int wrist = p.X < 0 ? 4 : 7;
            int first = p.X < 0 ? Start : Start+PerHand;
            Skin skin = default;
            float x = MathF.Abs(p.X)-build.Shoulder;
            float thumb = Soft((p.Z-.013f)/.010f)*Soft((.202f-x)/.030f);
            if (p.Y > .701f && (x < .177f || p.Z > .0225f))
            {
                float reach = Soft((.773f-p.Y)/.033f)*thumb;
                float distal = Soft((.746f-p.Y)/.021f);
                skin.Add(wrist,1-reach);
                skin.Add(first+12,reach*(1-distal));
                skin.Add(first+13,reach*distal);
                return skin;
            }
            float down = MathF.Max(0,.700f-p.Y);
            float ray = Soft((.001f-.22f*down-p.Z)/.008f) + Soft((-.026f-.33f*down-p.Z)/.009f) +
                        Soft((-.055f-.44f*down-p.Z)/.020f);
            int i = Math.Min(2,(int)ray);
            float blend = ray-i;
            Ray(ref skin,wrist,first,i,p.Y,1-blend);
            Ray(ref skin,wrist,first,i+1,p.Y,blend);
            return skin;
        }

        // Euler degrees in the same Z * Y * X convention as the player pose.
        // The middle joint closes later than the knuckle. The index leads
        // during release, while the little finger remains slightly more bent.
        public static Vector3 Angles(int joint, float grip, float opposition, float spread)
        {
            int sign = joint < Start+PerHand ? -1 : 1;
            int local = (joint-Start)%PerHand, digit = local/3, part = local%3;
            if (digit == 4)
                return part == 0 ? new Vector3(6*opposition,-sign*24*opposition,sign*6*opposition) :
                    new Vector3(8*opposition,-sign*16*opposition*opposition,-sign*9*opposition);
            float strength = grip*(.78f + .085f*digit);
            float bend = part == 0 ? 30*strength : part == 1 ? 46*strength*(.68f+.32f*grip) :
                         24*strength*grip;
            float fan = part == 0 ? (digit-1.5f)*(2.1f*spread-1.7f*grip) : 0;
            return new Vector3(fan,0,-sign*bend);
        }

        public static Vector3 Angles(int joint, AthleteDetail detail)
        {
            int side = joint < Start+PerHand ? 0 : 1;
            return Angles(joint,detail.Weight(8+side),detail.Weight(10+side),detail.Splay);
        }
    }
}
