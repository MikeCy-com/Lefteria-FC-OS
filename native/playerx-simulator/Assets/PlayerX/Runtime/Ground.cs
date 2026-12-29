using PlayerX.Simulation;
using UnityEngine;

namespace PlayerX.Practice
{
    internal static class Ground
    {
        internal const int White = 0xf3f8f2, Lime = 0x3ffc10, Ink = 0x142127;
        private const float Line = .085f, Mid = -Pitch.Width / 2;

        public static void Build(Geometry g)
        {
            g.Tile(-80, -80, 160, 160, -.04f, 0x163f37);
            for (int i = -2; i < 18; i++)
                g.Tile(2 * i, -24, 2, 27, 0, (i & 1) == 0 ? 0x237449 : 0x298152, true);
            g.Tile(.27f, -.31f, 31.46f, Line, .008f, White);
            g.Tile(.27f, -20.77f, 31.46f, Line, .008f, White);
            g.Tile(16 - Line / 2, -20.7f, Line, 20.4f, .008f, White);
            g.Hoop(new Vector3(16, .01f, Mid), 3.42f, 3.5f, White);
            g.Hoop(new Vector3(16, .012f, Mid), 0, .13f, White);
            End(g, Pitch.GoalLine, 1);
            End(g, Pitch.Length - Pitch.GoalLine, -1);

            // Stepped terraces, alternating seat blocks and an uninterrupted perimeter.
            for (int side = -1; side <= 1; side += 2)
            {
                float z = side > 0 ? 2.25f : -23.45f;
                g.Box(-5, 0, z, 42, .88f, .21f, Ink);
                for (int i = 0; i < 10; i++)
                    g.Box(-4.5f + i * 4.1f, .25f, z - .02f, 3.65f, .12f, .25f, i % 3 == 0 ? Lime : White);
                for (int row = 0; row < 7; row++)
                {
                    float step = z + side * (1.7f + row * .86f), y = .74f + row * .56f;
                    g.Box(-6, 0, step, 44, y, .88f, 0x394851);
                    for (int col = 0; col < 58; col++)
                    {
                        if (col % 10 == 0) continue;
                        int seat = (row + col / 10) % 4 == 1 ? 0x8bc441 : (col + row) % 3 == 0 ? 0x234556 : 0x192f3d;
                        g.Box(-5 + col * .73f, y, step + .14f, .56f, .43f, .46f, seat);
                    }
                }
                float wall = side > 0 ? 35 : -3.2f;
                g.Box(wall, 0, -23.5f, .2f, 1.05f, 26, Ink);
                g.Box(wall, 1.05f, -23.5f, .2f, .085f, 26, Lime);
                for (int i = 0; i < 2; i++)
                {
                    float x = i == 0 ? -1 : 33;
                    g.Box(x, 0, z + side * 4, .14f, 10, .14f, Ink);
                    g.Box(x - 1, 10, z + side * 4, 2, .75f, .2f, White);
                }
            }
        }

        private static void End(Geometry g, float x, int sign)
        {
            float half = Pitch.GoalWidth / 2, h = Pitch.Crossbar;
            float back = x + sign * (GoalNet.Back - Pitch.GoalLine);
            g.Tile(x - Line / 2, -20.7f, Line, 20.4f, .008f, White);
            g.Tile(x - sign * 5.2f, Mid - 5, Line, 10, .008f, White);
            g.Hoop(new Vector3(x - sign * 3.9f, .01f, Mid), 0, .105f, White);
            for (int edge = -1; edge <= 1; edge += 2)
            {
                float z = Mid + edge * half;
                g.Tile(x, Mid + 5 * edge, -sign * 5.2f, Line, .008f, White);
                g.Box(x - .06f, 0, z - .06f, .12f, h, .12f, White);
                g.Box(back, 0, z, .045f, h, .045f, White);
                if (sign > 0) continue;
                for (int i = 0; i <= 8; i++) g.Box(x, h * i / 8, z, back - x, .018f, .018f, White);
            }
            g.Box(x - .06f, h - .06f, Mid - half, .12f, .12f, 2 * half, White);
            if (sign > 0) return; // The attacking end uses GoalMesh.
            for (int i = 0; i <= 20; i++)
                g.Box(back, 0, Mid - half + i * Pitch.GoalWidth / 20, .018f, h, .018f, White);
            for (int i = 0; i <= 8; i++) g.Box(back, h * i / 8, Mid - half, .018f, .018f, 2 * half, White);
        }
    }
}
