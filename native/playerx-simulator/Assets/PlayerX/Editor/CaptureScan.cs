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
        public readonly float PitchFraction, Contrast, CentreContrast, WarmFraction;

        public CaptureScan(byte[] rgba, int width, int height, bool portrait = false)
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
            if (Contrast < .28f || (!portrait && PitchFraction < .012f))
                throw new InvalidDataException("Missing pitch or blank render.");
            if (portrait)
            {
                // Sample where the camera frames a face or hand. Reject
                // an empty view of sky, pitch, kit or the source grey backdrop.
                // This is a framing check for these three known materials.
                int warm = 0, count = 0, min = 255, max = 0;
                for (int y = height * 2 / 5; y < height * 7 / 10; y++)
                for (int x = width * 43 / 100; x < width * 57 / 100; x++)
                {
                    int k = (y * width + x) * 4;
                    int r = rgba[k], g = rgba[k + 1], b = rgba[k + 2];
                    if (r > g + 4 && r > b + 5) warm++;
                    int luma = (54 * r + 183 * g + 19 * b) >> 8;
                    min = Math.Min(min, luma);
                    max = Math.Max(max, luma);
                    count++;
                }
                CentreContrast = (max - min) / 255f;
                WarmFraction = warm / (float)count;
                if (CentreContrast < .12f || WarmFraction < .32f)
                    throw new InvalidDataException("Missing or flat portrait subject.");
            }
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

        // Check the existing lime strip against its dark backing at the top
        // left of the safe area. A camera-only render must not pass as Play.
        internal void RequireHud(byte[] rgba, int width, int height, float left, float top, float scale)
        {
            int matches = 0;
            for (int row = 16; row <= 56; row += 8)
            {
                int y = (int)(top - row * scale);
                int x = (int)(left + 12 * scale), background = (int)(left + 16 * scale);
                if (y < 0 || y >= height || x < 0 || background >= width) continue;
                int i = 4 * (y * width + x);
                int j = 4 * (y * width + background);
                if (rgba[i+1] > 180 && rgba[i+1] > rgba[i] + 60 && rgba[i+1] > rgba[i+2] + 80 &&
                    rgba[j+1] < 145) matches++;
            }
            if (matches < 5) throw new InvalidDataException("PlayerX HUD absent from game output.");
        }

        public bool Distinct(byte[] other)
        {
            long difference = 0;
            for (int i = 0; i < Preview.Length; i++) difference += Math.Abs(Preview[i] - other[i]);
            return difference > Preview.Length;
        }
    }
}
