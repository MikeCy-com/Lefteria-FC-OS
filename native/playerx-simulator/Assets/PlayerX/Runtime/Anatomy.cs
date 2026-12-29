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
        public static int Joint(int order) => order == 0 || order > Spine ? order : order == 1 ? Spine : order - 1;

        public static FootballerData.Bone[] Skeleton(FootballerData model, Build build, bool fingers = false)
        {
            var bones = new FootballerData.Bone[fingers ? FingerRig.End : Spine + 1];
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
            if (fingers) FingerRig.Extend(bones);
            return bones;
        }

        private static float Smooth(float value)
        {
            float t = Math.Clamp(value, 0, 1);
            return t * t * (3 - 2 * t);
        }

        private static float Band(float y, float centre, float width) =>
            Smooth(1 - MathF.Abs(y - centre) / width);

        private static float Relief(float x,float y,float shape)
        {
            float bridge = Band(x,0,.017f)*Band(y,1.622f,.044f);
            float nose = Band(x,0,.012f)*Band(y,1.602f,.016f);
            float nostril = Band(x,.011f,.008f)*Band(y,1.594f,.009f);
            float socket = Band(x,.030f,.021f)*Band(y,1.636f,.012f);
            float lid = Band(x,.031f,.019f)*Band(y,1.645f,.006f);
            float cheek = Band(x,.043f,.025f)*Band(y,1.612f,.026f);
            float fold = Band(x,.016f+(1.597f-y)*.34f,.006f)*Band(y,1.582f,.020f);
            float lip = Band(x,0,.027f)*(Band(y,1.575f,.006f)+Band(y,1.563f,.006f));
            float chin = Band(x,0,.031f)*Band(y,1.542f,.019f);
            return (.0031f + .0013f*shape)*bridge + (.0037f-.001f*shape)*nose + .0017f*nostril
                 - .0014f*socket + .0011f*lid + .0027f*cheek - .0011f*fold + .0014f*lip
                 + (.003f + .0015f*shape)*chin;
        }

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
                if (front > 0 && y > 1.518f && y < 1.67f && surface != 6)
                {
                    // Offset the lids and eyeballs with the same field.
                    // Transform the normals with the slope of that field,
                    // so the profile and the moving highlights agree.
                    const float h = .0008f;
                    float shape = Math.Clamp((build.Muscle-1.08f)/.04f,-1,1);
                    float dx = Relief(x+h,y,shape)-Relief(x-h,y,shape);
                    float dy = Relief(x,y+h,shape)-Relief(x,y-h,shape);
                    p.Z += front*Relief(x,y,shape);
                    n.X -= n.Z*front*side*dx/(2*h);
                    n.Y -= n.Z*front*dy/(2*h);
                }
                p.X *= width;
                p.Z += front * (brow + .003f * cheek * Band(x, .043f, .023f) + .002f * jaw);
                n.X /= width;
                if (y < 1.521f)
                {
                    // Tuck the flared base of the neck under the shirt.
                    float throat = Smooth((1.521f - y) / .036f);
                    float tendon = Band(x,.033f+(y-1.48f)*.38f,.016f) * Smooth((p.Z-.033f)/.037f);
                    p.X *= 1 - (.46f - .15f*(build.Muscle-1)) * throat;
                    p.Z += throat * (.004f*tendon - (p.Z - .020f) * .125f);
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
                float bend = fingers * .18f;
                float dorsal = build.Scale == Build.For(Pitch.Count).Scale ? 0 : Smooth((side*n.X-.18f)/.72f);
                float ridge = Band(y,.727f,.016f) * dorsal;
                p.X += side*(.0028f*ridge - .0018f*dorsal*Band(y,.683f,.011f));
                n.Y += .18f*ridge*(y-.727f)/.016f;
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
                float outer = Smooth(.5f + (x-.101f)/.065f);
                float front = Smooth((p.Z+.01f)/.06f);
                float inside = Band(y,.559f,.067f)*(1-outer)*front;
                float sweep = Band(y,.625f,.102f)*outer;
                float knee = Band(y,.493f,.037f)*Band(x,.101f,.044f)*front;
                float shin = Band(y,.351f,.128f)*Band(x,.107f,.029f)*front;
                p.X += side*(.009f*sweep - .006f*inside);
                p.Z += .009f*inside + .007f*knee + .004f*shin - .006f*(1-front)*calf;
                n.X += .11f*side*(sweep-inside);
                n.Y += .16f*knee*(y-.493f)/.037f + .12f*inside*(y-.559f)/.067f;
                n.Y *= 1 + muscle;
            }
            else if (surface == 0 && y > .83f && y < 1.25f)
            {
                float front = Smooth((p.Z+.028f)/.077f);
                float flexor = Band(y,1.176f,.073f)*front;
                float triceps = Band(y,1.193f,.107f)*(1-front);
                float radius = Band(y,1.027f,.134f);
                float volume = .19f*flexor + .165f*triceps + .155f*radius;
                p.X += side * (x - .216f - build.Shoulder) * volume;
                float outside = Smooth(.5f + (x-.216f-build.Shoulder)/.061f);
                p.X += side * (.005f*radius*outside - .003f*Band(y,.91f,.08f)*(1-outside));
                p.Z += (p.Z - .014f)*volume + .006f*flexor - .005f*triceps + .004f*radius*outside;
                n.Y += .20f*radius*(y-1.027f)/.134f + .16f*flexor*(y-1.176f)/.073f;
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
                float deltoid = Band(x,.213f+build.Shoulder,.075f)*Band(y,1.353f,.108f);
                float blade = Band(x,.105f,.080f)*Band(y,1.332f,.116f)*(1-front);
                float collar = Band(y,1.412f+.16f*x,.028f)*Band(x,.09f,.084f)*front;
                p.X += side * (.009f*deltoid + .005f*blade);
                p.Z += .008f*deltoid*(2*front-1) - .011f*blade + .006f*collar;
                n.Y += .14f*deltoid*(y-1.353f)/.108f + .12f*collar;
                n.X += .12f*side*blade;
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
