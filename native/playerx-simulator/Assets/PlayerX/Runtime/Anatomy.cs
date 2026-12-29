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

        // Close mesh only. The profile deforms the entire head, including
        // eye surfaces, along a shared curve so lids stay over the eyeballs.
        public static void Refine(int surface, Build build, ref Vector3 p, ref Vector3 n)
        {
            float y = p.Y, x = MathF.Abs(p.X);
            float side = Math.Sign(p.X);
            if (y > 1.46f && (surface == 0 || surface == 6 || surface == 9))
            {
                float jaw = Band(y, 1.558f, .061f);
                float cheek = Band(y, 1.615f, .046f);
                float width = 1 + (build.Muscle - .975f) * jaw + (build.Chest - 1) * .66f * cheek;
                float brow = .003f * Band(y, 1.656f, .015f) * Band(x, .031f, .033f);
                float front = Smooth((p.Z - .086f) / .046f);
                p.X *= width;
                p.Z += front * (brow + .003f * cheek * Band(x, .043f, .023f) + .002f * jaw);
                n.X /= width;
                if (y < 1.521f)
                {
                    // Tuck the flared base of the neck under the shirt.
                    float throat = Smooth((1.521f - y) / .036f);
                    p.X *= 1 - .49f * throat;
                    p.Z -= throat * (p.Z - .020f) * .145f;
                }
                if (surface == 6)
                {
                    // Lift the crown and taper to the original hairline.
                    float crown = Smooth((y - 1.657f) / .085f);
                    float crest = Smooth((build.Chest - 1.03f) / .07f);
                    float wave = MathF.Sin(p.X * 157 + p.Z * 95) * MathF.Sin(p.Z * 188);
                    p.Y += crown * (.003f + .017f * crest) * (1 + p.X * 4 + .21f * wave);
                    p.X *= 1 + .08f * crown;
                    p.Z += .007f * crown;
                }
            }
            else if (surface == 8 && y > 1.46f)
            {
                p.X *= 1.31f;
                p.Z += (p.Z - .019f) * .43f;
                p.Y += (y - 1.478f) * 1.14f;
            }
            else if (surface == 1 && y < .78f)
            {
                // Bend from the knuckles towards the palm. Leave the thumb
                // opposed, preserve the wrist and keep keeper gloves open.
                float fingers = Smooth((.776f - y) / .083f) * Smooth((x - .154f) / .033f);
                float bend = fingers * (build.Scale > 1.04f ? .18f : .89f);
                float c = MathF.Cos(bend), s = side * MathF.Sin(bend);
                float u = p.X - side * (.209f + build.Shoulder);
                float v = y - .734f;
                p.X += (c - 1) * u + s * v;
                p.Y += (c - 1) * v - s * u;
                n = new Vector3(c * n.X + s * n.Y, c * n.Y - s * n.X, n.Z);
            }
            else if (y > .21f && y < .729f && (surface == 0 || surface == 5 || surface == 4))
            {
                // The inside of the calf sits lower than the outside. Taper
                // at the Achilles and retain the silhouette of the patella.
                float calf = Band(y, .342f + (x - .101f) * .36f, .136f);
                float quad = Band(y, .648f, .145f);
                float muscle = .103f * calf + .085f * quad + .05f * Band(y, .507f, .049f);
                p.X += side * (x - .101f) * muscle;
                p.Z += (p.Z + .024f) * muscle - .008f * calf + .006f * quad;
                n.Y *= 1 + muscle;
            }
            else if (surface == 0 && y > .83f && y < 1.25f)
            {
                float volume = .17f * Band(y, 1.164f, .079f) + .145f * Band(y, 1.023f, .126f);
                p.X += side * (x - .216f - build.Shoulder) * volume;
                p.Z += (p.Z - .014f) * volume;
                n.Y *= 1 + volume;
            }
            else if (surface == 2 || surface == 3)
            {
                float shoulder = Smooth((x - .095f) / .187f) * Smooth((y - 1.298f) / .141f);
                p.Y -= .029f * shoulder;
                n.X += .17f * side * shoulder * n.Y;
                float ribs = Band(y, 1.29f, .152f) * (1 - Smooth((x - .118f) / .057f));
                float front = Smooth((p.Z - .041f) / .056f);
                p.X *= 1 + .043f * ribs;
                p.Z += front * (.01f * ribs * Band(x, .081f, .088f) - .009f * Band(y, 1.111f, .117f));
            }
            n = Vector3.Normalize(n);
        }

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
