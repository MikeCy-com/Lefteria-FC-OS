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
            Venue.Perimeter(g);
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
