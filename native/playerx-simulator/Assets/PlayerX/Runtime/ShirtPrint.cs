using System;

namespace PlayerX.Practice
{
    // Original block numerals for practice and both match squads.
    // Sampled once per kit and anchored to the undeformed jersey coordinates.
    internal static class ShirtPrint
    {
        public const int Size = 96;

        // A signed distance field in the green channel of the existing
        // shirt texture. Each group of four bytes describes a line segment
        // in a glyph, from the top left. The front reads in reverse X.
        private static readonly byte[][] Wordmark = {
            new byte[] {0,12,0,0, 0,0,6,0, 6,0,8,2, 8,2,8,5, 8,5,6,7, 6,7,0,7},
            new byte[] {0,0,0,12, 0,12,7,12},
            new byte[] {0,12,4,0, 4,0,8,12, 2,8,6,8},
            new byte[] {0,0,4,6, 8,0,4,6, 4,6,4,12},
            new byte[] {0,0,0,12, 0,0,8,0, 0,6,6,6, 0,12,8,12},
            new byte[] {0,12,0,0, 0,0,6,0, 6,0,8,2, 8,2,8,5, 8,5,6,7, 6,7,0,7, 4,7,8,12},
            new byte[] {0,0,8,12, 0,12,8,0}
        };

        public static byte Front(int x, int y)
        {
            float v = 53.5f-y, u = 87.5f-x+.18f*(v-6);
            if (v < -4 || v > 16 || u < -4 || u > 84) return 0;
            float distance = 16;
            int first = Math.Clamp((int)(u/12),0,6);
            for (int glyph=first; glyph<=Math.Min(first+1,6); glyph++)
            {
                var strokes = Wordmark[glyph];
                for (int i=0; i<strokes.Length; i+=4)
                {
                    float px=u-12*glyph-strokes[i], py=v-strokes[i+1];
                    float dx=strokes[i+2]-strokes[i], dy=strokes[i+3]-strokes[i+1];
                    float t = Math.Clamp((px*dx+py*dy)/(dx*dx+dy*dy),0,1);
                    px -= t*dx;
                    py -= t*dy;
                    distance = MathF.Min(distance,px*px+py*py);
                }
            }
            return (byte)Math.Clamp(128+88*(1.31f-MathF.Sqrt(distance)),0,255);
        }

        public static bool Ink(int number, int x, int y)
        {
            if (number >= 10)
            {
                if (x < Size / 2) { number /= 10; x += 22; }
                else { number %= 10; x -= 22; }
            }
            x -= 30;
            y = 81 - y;
            if (x < 0 || x >= 36 || y < 0 || y >= 68) return false;
            bool left = x < 10, right = x >= 26;
            bool top = y < 10, mid = y >= 29 && y < 39, bottom = y >= 58;
            int edge = Math.Min(x, 35 - x);
            bool corner = edge + Math.Min(y, 67 - y) < 6;
            return number switch
            {
                0 => !corner && (left || right || top || bottom),
                1 => (x >= 14 && x < 25) || (x >= 5 && x < 14 && y < 17 && x + y >= 14),
                2 => !(corner && (y < 29 || left)) && (top || mid || bottom || (y < 34 ? right : left)),
                3 => !corner && (top || mid || bottom || right),
                4 => (x >= 21 && x < 31) || (left && y < 42) || (y >= 36 && y < 46),
                5 => !(corner && (y > 39 || right)) && (top || mid || bottom || (y < 34 ? left : right)),
                6 => !corner && (top || mid || bottom || left || (right && y >= 34)),
                7 => top || Math.Abs(x - (33 - .35f * y)) < 5.5f,
                8 => !corner && (top || mid || bottom || left || right),
                9 => !corner && (top || mid || bottom || right || (left && y < 34)),
                _ => false
            };
        }
    }
}
