using System;
using System.Numerics;

namespace PlayerX.Practice
{
    // Measurements in the source atlas, in pixels from its top left.
    // Keep the eye line and mouth registered across all eight identities.
    internal readonly struct Portrait
    {
        public const int Width = 1774, Height = 887;
        public readonly float Centre, Eyes, HalfSpan, LipDistance;
        public readonly float Tint, Hair;

        private Portrait(int x, int y, int span, int mouth, float tint, float hair)
        {
            Centre = x;
            Eyes = y;
            HalfSpan = span;
            LipDistance = mouth - y;
            Tint = tint;
            Hair = hair;
        }

        private static readonly Portrait[] Players = {
            new Portrait(224, 169, 68, 321, 1.01f, .74f),
            new Portrait(666, 174, 71, 322, 1.02f, .60f),
            new Portrait(1109, 169, 69, 321, 1.16f, 3.85f),
            new Portrait(1553, 167, 66, 314, .98f, .69f),
            new Portrait(224, 610, 74, 766, 1.04f, .62f),
            new Portrait(669, 614, 68, 772, 1.12f, .78f),
            new Portrait(1110, 609, 69, 766, 1.04f, .91f),
            new Portrait(1555, 610, 70, 760, 1.16f, .54f)
        };
        public static Portrait At(int slot) => Players[slot];
        public static bool IsHead(byte surface, float y) => (surface == 0 || surface == 9) && y > 1.40f;

        // Register on the unshaped mesh. Coordinates are stored in the spare
        // panel channel for head vertices only, before skinning and posing.
        // One horizontal unit is half the distance between the eye centres.
        public static Vector2 Register(float x, float y)
        {
            float d = (1.6365f - y) / .067f;
            float span = MathF.Min(1.86f, MathF.Abs(x) / .0305f);
            float wrap = MathF.Max(0, MathF.Abs(x) - .049f);
            return new Vector2(-Math.Sign(x) * (span + 8 * wrap), d);
        }

        public static float Coverage(float y, float z)
        {
            float Ramp(float v) => Math.Clamp(v, 0, 1);
            return Ramp((z - .077f) / .055f) * Ramp((y - 1.518f) / .014f) * Ramp((1.725f - y) / .054f);
        }
    }
}
