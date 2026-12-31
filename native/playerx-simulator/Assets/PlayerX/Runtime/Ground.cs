using PlayerX.Simulation;
using UnityEngine;

namespace PlayerX.Practice
{
    internal static class Ground
    {
        internal const int White = 0xf3f8f2, Lime = 0x3ffc10, Ink = 0x142127;
        private const float Mid = -Pitch.Width / 2;

        public static void Build(Geometry g)
        {
            g.Tile(-72, -78, 162, 146, -.08f, 0x506447);
            g.Tile(-4.2f, -24, 40.4f, 27, 0, White, true);
            End(g, Pitch.GoalLine, 1);
            End(g, Pitch.Length - Pitch.GoalLine, -1);
        }

        public static void Build(Geometry g, FormatPitch field)
        {
            g.Tile(-78,-field.Width-78,field.Length+156,field.Width+156,-.08f,0x506447);
            g.Tile(-5.6f,-field.Width-4.8f,field.Length+11.2f,field.Width+9.6f,0,White,true);
            for (int end = -1; end <= 1; end += 2)
            {
                float x = end < 0 ? 0 : field.Length;
                float back = x + end*field.NetDepth;
                float h = field.BarAxis, half = field.PostAxis, centre = -field.Width*.5f;
                Vector3 At(float depth,float y,float z) => new Vector3(depth,y,centre+z);
                g.Tube(At(x,h,-half),At(x,h,half),FormatPitch.Tube,White,16);
                g.Tube(At(back,0,-half),At(back,0,half),.022f,White);
                g.Tube(At(back,h,-half),At(back,h,half),.018f,White);
                int rows = Mathf.CeilToInt(h/.16f);
                int spans = Mathf.CeilToInt(2*half/.16f);
                int depthSteps = Mathf.CeilToInt(field.NetDepth/.16f);
                for (int i = 0; i <= spans; ++i)
                {
                    float z = half*(2f*i/spans-1);
                    g.Cord(At(back,0,z),At(back,h,z));
                    g.Cord(At(back,h,z),At(x,h,z));
                }
                for (int i = 1; i < rows; ++i)
                    g.Cord(At(back,h*i/rows,-half),At(back,h*i/rows,half));
                for (int i = 1; i < depthSteps; ++i)
                {
                    float u = Mathf.Lerp(x,back,(float)i/depthSteps);
                    g.Cord(At(u,h,-half),At(u,h,half));
                    g.Cord(At(u,0,-half),At(u,h,-half));
                    g.Cord(At(u,0,half),At(u,h,half));
                }
                for (int side = -1; side <= 1; side += 2)
                {
                    var flag = new Vector3(x,0,centre+side*field.Width*.5f);
                    var head = flag+Vector3.up*1.52f;
                    var tip = head+new Vector3(.35f*end,-.02f,.08f*side);
                    g.Tube(flag,head,.017f,White);
                    g.Quad(head,tip,tip-Vector3.up*.235f,head-Vector3.up*.24f,0xffb521);
                    float z = side*half;
                    g.Tube(At(x,0,z),At(x,h,z),FormatPitch.Tube,White,16);
                    g.Tube(At(back,0,z),At(back,h,z),.023f,White);
                    g.Tube(At(back,0,z),At(x,0,z),.024f,White);
                    g.Tube(At(back,h,z),At(x,h,z),.018f,White);
                    for (int i = 1; i < rows; ++i)
                        g.Cord(At(x,h*i/rows,z),At(back,h*i/rows,z));
                }
            }
        }

        private static void End(Geometry g, float x, int sign)
        {
            float half = Pitch.GoalWidth / 2, h = Pitch.Crossbar;
            float back = x + sign * (GoalNet.Back - Pitch.GoalLine);
            for (int edge = -1; edge <= 1; edge += 2)
            {
                float z = Mid + edge * half;
                Vector3 post = new Vector3(x, 0, z), support = new Vector3(back, 0, z);
                g.Tube(post, post + Vector3.up * h, .06f, White, 16);
                g.Tube(support, support + Vector3.up * h, .023f, 0xc3cdd1);
                g.Tube(post + Vector3.up * h, support + Vector3.up * h, .018f, White);
                g.Tube(post, support, .027f, White);
                if (sign > 0) continue;
                for (int i = 0; i <= 12; i++)
                    g.Cord(post + Vector3.up * (h * i / 12), support + Vector3.up * (h * i / 12));
            }
            g.Tube(new Vector3(x,h,Mid-half-.054f), new Vector3(x,h,Mid+half+.054f), .06f, White, 16);
            g.Tube(new Vector3(back,0,Mid-half), new Vector3(back,0,Mid+half), .028f, White);
            if (sign > 0) return;
            for (int i = 0; i <= 32; i++)
            {
                float z = Mid - half + i * Pitch.GoalWidth / 32;
                g.Cord(new Vector3(back, 0, z), new Vector3(back, h, z));
            }
            for (int i = 0; i <= 12; i++)
                g.Cord(new Vector3(back,h*i/12,Mid-half), new Vector3(back,h*i/12,Mid+half));
        }
    }
}
