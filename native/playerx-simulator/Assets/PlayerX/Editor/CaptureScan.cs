using System;
using System.IO;

namespace PlayerX.Editor
{
    // Sanity gates for raw, uncompressed RGBA32 camera outputs. Never a
    // quality score. Human review of framing and animation is still needed.
    internal sealed class CaptureScan
    {
        private const int Columns = 80, Rows = 45;
        public readonly byte[] Preview = new byte[Columns * Rows * 3];
        public readonly float PitchFraction, Contrast;

        public CaptureScan(byte[] rgba, int width, int height)
        {
            if (rgba == null || width < Columns || height < Rows || (long)width * height * 4 != rgba.Length)
                throw new InvalidDataException("Invalid camera readback size.");
            int green = 0, magenta = 0, dark = 255, light = 0;
            for (int i = 0; i < rgba.Length; i += 4)
            {
                int r = rgba[i], g = rgba[i+1], b = rgba[i+2];
                if (g > r + 12 && g > b + 12) green++;
                if (r > 223 && b > 223 && g < 32) magenta++;
                int luma = (54 * r + 183 * g + 19 * b) >> 8;
                dark = Math.Min(dark, luma);
                light = Math.Max(light, luma);
            }
            int pixels = width * height;
            PitchFraction = green / (float)pixels;
            Contrast = (light - dark) / 255f;
            if (magenta > 0) throw new InvalidDataException("Possible error shader in camera readback.");
            if (PitchFraction < .012f || Contrast < .28f) throw new InvalidDataException("Missing pitch or blank render.");
            for (int y = 0; y < Rows; y++)
            for (int x = 0; x < Columns; x++)
            {
                int row = (2 * y + 1) * height / (2 * Rows);
                int col = (2 * x + 1) * width / (2 * Columns);
                int start = 4 * (row * width + col);
                int target = 3 * (y * Columns + x);
                for (int i = 0; i < 3; i++) Preview[target + i] = rgba[start + i];
            }
        }

        public bool Distinct(byte[] other)
        {
            long difference = 0;
            for (int i = 0; i < Preview.Length; i++) difference += Math.Abs(Preview[i] - other[i]);
            return difference > Preview.Length;
        }
    }
}
