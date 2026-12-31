using System;

namespace PlayerX.Practice
{
    // One tile, generated once per practice view. The channels carry cut grass,
    // a low-frequency moisture field and a second fibre direction. All wrap at
    // the boundary. Runtime sampling uses mipmaps, including on the TV camera.
    internal static class TurfPattern
    {
        public const int Size = 512;
        private const int Mask = Size - 1;

        private static int Next(ref uint state)
        {
            state = unchecked(state * 1664525u + 1013904223u);
            return (int)(state >> 16);
        }

        public static byte[] Create()
        {
            uint state = 9725;
            var map = new byte[Size * Size * 4];
            var knots = new byte[32 * 32];
            for (int i = 0; i < knots.Length; i++) knots[i] = (byte)(Next(ref state) & 255);
            int Value(int x, int y) => knots[(x & 31) + 32 * (y & 31)];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int i = (x + y * Size) * 4;
                int a = x >> 4, b = y >> 4, u = x & 15, v = y & 15;
                int p = Value(a, b) * (16 - u) + Value(a + 1, b) * u;
                int q = Value(a, b + 1) * (16 - u) + Value(a + 1, b + 1) * u;
                map[i] = (byte)(63 + (Next(ref state) & 127));
                map[i + 1] = (byte)((p * (16 - v) + q * v) >> 8);
                map[i + 2] = (byte)(Next(ref state) & 255);
                map[i + 3] = 255;
            }
            // Each stroke covers a few millimetres. Offset individual tips
            // rather than using a view-dependent grain/noise overlay.
            for (int n = 0; n < 68000; n++)
            {
                int x = Next(ref state), y = Next(ref state);
                int run = (Next(ref state) & 7) - 3;
                int length = 2 + (Next(ref state) & 7);
                int tone = 22 + Next(ref state) % 158;
                for (int j = 0; j < length; j++)
                {
                    int i = 4 * (((x + j * run / length) & Mask) + Size * ((y + j) & Mask));
                    map[i] = (byte)(tone + j * 7);
                    map[i + 2] = (byte)(tone + (length - j) * 6);
                }
            }
            return map;
        }
    }
}
