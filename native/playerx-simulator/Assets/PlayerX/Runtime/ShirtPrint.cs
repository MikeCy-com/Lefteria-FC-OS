using System;

namespace PlayerX.Practice
{
    // Original block numerals for the eight shirts in the practice squad.
    // Sampled once per kit and anchored to the undeformed jersey coordinates.
    internal static class ShirtPrint
    {
        public const int Size = 96;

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
                4 => (x >= 21 && x < 31) || (left && y < 42) || (y >= 36 && y < 46),
                5 => !(corner && (y > 39 || right)) && (top || mid || bottom || (y < 34 ? left : right)),
                7 => top || Math.Abs(x - (33 - .35f * y)) < 5.5f,
                9 => !corner && (top || mid || bottom || right || (left && y < 34)),
                _ => false
            };
        }
    }
}
