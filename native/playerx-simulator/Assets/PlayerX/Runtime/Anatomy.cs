using System;
using System.Numerics;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // Shape the bind mesh once. Both levels share joint positions and weights
    // are split at the lower ribs so a feint can twist above the pelvis.
    internal static class Anatomy
    {
        public const int Spine = 14;
        public static int Joint(int order) => order == 0 ? 0 : order == 1 ? Spine : order - 1;

        public static FootballerData.Bone[] Skeleton(FootballerData model, Build build)
        {
            var bones = new FootballerData.Bone[Spine + 1];
            const float pivot = .19f;
            bones[Spine] = new FootballerData.Bone { name = "chest", parent = 0, position = new[] { 0f, pivot, 0f } };
            for (int j = 0; j < Spine; j++)
            {
                var old = model.bones[j];
                var p = (float[])old.position.Clone();
                if (j == 2 || j == 5) p[0] += Math.Sign(p[0]) * build.Shoulder;
                if (old.parent == 0) p[1] -= pivot;
                bones[j] = new FootballerData.Bone {
                    name = old.name, position = p, parent = old.parent == 0 ? Spine : old.parent
                };
            }
            return bones;
        }

        private static float Smooth(float value)
        {
            float t = Math.Clamp(value, 0, 1);
            return t * t * (3 - 2 * t);
        }

        private static float Band(float y, float centre, float width) =>
            Smooth(1 - MathF.Abs(y - centre) / width);

        // The source has at most three active influences per vertex. Preserve
        // their exact integer sum and keep strongest-first for skinning LODs.
        public static void SplitSpine(FootballerData.Decoded data, int scale)
        {
            for (int i = 0; i < data.Surface.Length; i++)
            {
                int w = 4 * i;
                float y = data.Positions[3 * i + 1] / (float)scale;
                float blend = Smooth((y - 1.03f) / .24f);
                if (blend <= 0) continue;
                for (int j = w; j < w + 4; j++)
                {
                    if (data.Bones[j] != 0 || data.Weights[j] == 0) continue;
                    byte amount = (byte)MathF.Round(blend * data.Weights[j]);
                    if (amount == data.Weights[j]) data.Bones[j] = Spine;
                    else if (amount > 0)
                    {
                        if (data.Weights[w + 3] != 0) throw new InvalidOperationException("No free chest weight");
                        data.Weights[j] -= amount;
                        data.Bones[w + 3] = Spine;
                        data.Weights[w + 3] = amount;
                        for (int k = w + 1; k < w + 4; k++)
                        for (int m = k; m > w && data.Weights[m] > data.Weights[m - 1]; m--)
                        {
                            (data.Weights[m], data.Weights[m - 1]) = (data.Weights[m - 1], data.Weights[m]);
                            (data.Bones[m], data.Bones[m - 1]) = (data.Bones[m - 1], data.Bones[m]);
                        }
                    }
                    break;
                }
            }
        }

        public static void Shape(FootballerData.Decoded data, int scale, int i, Build build,
                                 out Vector3 position, out Vector3 normal)
        {
            int v = 3 * i;
            float x = data.Positions[v] / (float)scale, y = data.Positions[v + 1] / (float)scale;
            float z = data.Positions[v + 2] / (float)scale;
            float arm = 0, leg = 0, torso = 0;
            for (int j = 4 * i; j < 4 * i + 4; j++)
            {
                int bone = data.Bones[j];
                float weight = data.Weights[j] / 255f;
                if (bone == Spine || bone == 0) torso += weight;
                else if (bone >= 2 && bone <= 7) arm += weight;
                else if (bone >= 8) leg += weight;
            }
            float upper = Band(y, 1.35f, .20f);
            float width = torso * ((build.Chest - 1) * upper + (build.Waist - 1) * Band(y, 1.085f, .17f));
            float muscle = build.Muscle - 1;
            float arms = arm * muscle * (Band(y, 1.245f, .17f) + .64f * Band(y, .982f, .14f));
            float legs = leg * muscle * (Band(y, .702f, .222f) + .78f * Band(y, .345f, .175f));
            // Taper around the limb axes. Keep boot soles, hands and facial
            // landmarks intact, with no change to UVs or the kit seams.
            float side = Math.Sign(x);
            float dx = x * width + (x - side * .216f) * arms + side * arm * build.Shoulder +
                       (x - side * .101f) * legs;
            float depth = .77f * width + arms + legs;
            float dz = z * depth + torso * upper * .009f - legs * Band(y, .34f, .18f) * .046f;
            position = new Vector3(x + dx, y, z + dz);
            normal = new Vector3(data.Normals[v] / (1 + width + arms + legs), data.Normals[v + 1],
                                 data.Normals[v + 2] / (1 + depth));
            normal = normal.LengthSquared() > 0 ? Vector3.Normalize(normal) : Vector3.UnitY;
        }
    }
}
