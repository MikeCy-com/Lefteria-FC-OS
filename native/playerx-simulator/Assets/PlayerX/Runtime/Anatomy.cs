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
            // Taper the lower lid into the cheek and retain the shallow
            // channel between the nostrils and the upper lip.
            float lowerLid = Band(x,.033f,.021f)*Band(y,1.628f-.1f*x,.0055f);
            float philtrum = Band(y,1.584f,.008f)*(Band(x,.004f,.003f)-.8f*Band(x,0,.003f));
            // A rounded orbital rim above a recessed eye. Vary the cheek
            // plane with the build and separate the lip pad from the chin.
            float arch = Band(x,.033f,.025f)*Band(y,1.654f-.22f*(x-.027f),.011f);
            float trough = Band(x,.029f,.018f)*Band(y,1.620f-.15f*(x-.022f),.008f);
            float malar = Band(x,.051f,.024f)*Band(y,1.602f+.27f*(x-.043f),.027f);
            float hollow = Band(x,.045f,.021f)*Band(y,1.575f,.022f);
            float lipPad = Band(x,0,.022f)*Band(y,1.554f,.006f);
            float ala = Band(x,.014f,.004f)*Band(y,1.59f,.005f);
            float depth = (.00145f+.00054f*shape)*arch-.00075f*trough
                         + (.0018f-.00061f*shape)*malar - .00135f*hollow-.0008f*lipPad-.0006f*ala;
            return depth + .00082f*lowerLid + .00063f*philtrum + (.0031f + .0013f*shape)*bridge + (.0037f-.001f*shape)*nose + .0017f*nostril
                 - .0014f*socket + .0011f*lid + .0027f*cheek - .0011f*fold + .0014f*lip
                 + (.003f + .0015f*shape)*chin;
        }

        // Continuous relief across the two sides of the jersey. Broad
        // folds gather at the waistband. Tension runs diagonally from the
        // armpit and along the arm, tapering to zero at garment boundaries.
        private static float Drape(float x,float y,float z)
        {
            float side = MathF.Abs(x);
            float flank = Band(side,.132f,.096f);
            float slack = Band(y,1.055f,.138f);
            float hem = 1.032f + .024f*MathF.Sin(19*x+9*z) + .11f*x;
            float underarm = 1.202f + .64f*side - .15f*z;
            float pleat = .082f + .37f*(y-1.11f) + .09f*z;
            float fold = Band(y,hem,.032f)-.74f*Band(y,hem+.033f,.027f);
            float pull = Band(y,underarm,.039f)-.76f*Band(y,underarm-.04f,.034f);
            float tuck = Band(side,pleat,.021f)-.63f*Band(side,pleat+.024f,.02f);
            float sleeve = Band(side,.231f,.068f)*Band(y,1.313f,.084f);
            return .0065f*fold*slack + .0053f*pull*flank + .0047f*tuck*Band(y,1.13f,.181f)
                + .0038f*sleeve*MathF.Sin(101*y + 38*z - side*43)
                + .0021f*sleeve*MathF.Sin(173*y - 23*z + side*29)
                + .0027f*flank*Band(y,1.246f,.146f)*MathF.Sin(139*y-81*side+17*z);
        }

        private static void Gather(ref Vector3 p,ref Vector3 n)
        {
            if (p.Y <= .915f || p.Y >= 1.44f) return;
            float x=p.X, y=p.Y, z=p.Z;
            const float h=.001f;
            float height = Drape(x,y,z);
            var slope = new Vector3(Drape(x+h,y,z)-Drape(x-h,y,z),
                Drape(x,y+h,z)-Drape(x,y-h,z),Drape(x,y,z+h)-Drape(x,y,z-h))/(2*h);
            n = Vector3.Normalize(n);
            p += height*n;
            n -= slope-Vector3.Dot(slope,n)*n;
        }

        // Close mesh only. The profile deforms the entire head, including
        // eye surfaces, along a shared curve so lids stay over the eyeballs.
        public static void Refine(int surface, Build build, ref Vector3 p, ref Vector3 n, bool useScan = true)
        {
            float y = p.Y, x = MathF.Abs(p.X);
            float side = Math.Sign(p.X);
            if (y > 1.46f && (surface == 0 || surface == 6 || surface == 9))
            {
                float jaw = Band(y, 1.558f, .061f);
                float cheek = Band(y, 1.615f, .046f);
                // Taper into the chin, keeping the breadth at the jaw hinge.
                float hinge = Smooth((x-.028f)/.042f);
                float width = 1 + (build.Muscle - 1.078f + .043f*hinge)*jaw +
                              (build.Chest - 1)*.52f*cheek;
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
                    p.Y += crown * (.004f + .010f * crest) * (1 + p.X * 4 + .21f * wave);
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
                // Two extensor tendons converge toward the back of the wrist.
                float tendons = dorsal*Band(y,.755f,.027f);
                float alongIndex = p.Z-.01f+.23f*(y-.725f);
                float alongMiddle = p.Z+.015f-.12f*(y-.725f);
                float index = Band(alongIndex,0,.006f), middle = Band(alongMiddle,0,.007f);
                p.X += side*.0014f*tendons*(index+middle);
                n.Z += .12f*tendons*(index*alongIndex/.006f + middle*alongMiddle/.007f);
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
                float muscle = .057f * calf + .048f * quad + .023f * Band(y, .507f, .049f);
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
                // Keep the tibial ridge narrow. A crease behind the knee
                // breaks the straight outline between tendon and calf.
                float hollow = Band(y,.495f,.032f)*(1-front);
                float bevel = Band(y,.537f,.045f)*outer*front;
                float tendon = Band(y,.249f,.084f)*Band(x,.1f,.024f)*(1-front);
                p.Z += .006f*hollow-.004f*bevel-.0038f*tendon;
                p.X -= side*(x-.101f)*(.084f*hollow+.056f*bevel);
                n.Y += .18f*hollow*(y-.495f)/.032f - .13f*bevel*(y-.537f)/.045f;
                // The inner part of the quadriceps ends above the patella.
                // Keep the outside tendon slimmer as it passes the knee.
                float drop = Band(y,.558f,.058f)*Band(x,.073f,.032f)*front;
                float strap = Band(y,.503f,.079f)*Band(x,.148f,.021f);
                p.Z += .0038f*drop;
                p.X += side*(.0021f*strap-.0016f*drop);
                n.X += .13f*side*drop*(x-.073f)/.032f;
                n.Y += .12f*drop*(y-.558f)/.058f+.065f*strap*(y-.503f)/.079f;
                // Separate the two calf heads and narrow the transition
                // into the Achilles while keeping both boot cuffs fixed.
                float twin = Band(y,.377f,.089f)*Band(x,.077f,.033f)*(1-front);
                float belly = Band(y,.399f,.084f)*Band(x,.134f,.032f)*(1-front);
                float cleft = Band(y,.363f,.062f)*Band(x,.105f,.014f)*(1-front);
                p.Z += .002f*cleft-.0044f*twin-.0031f*belly;
                p.X += side*(.0028f*belly-.0024f*twin);
                n.X += .079f*side*(belly-twin);
                n.Y += .087f*(twin+belly)*(y-.387f)/.089f;
                n.Y *= 1 + muscle;
            }
            else if (surface == 0 && y > .83f && y < 1.25f)
            {
                float front = Smooth((p.Z+.028f)/.077f);
                float flexor = Band(y,1.176f,.073f)*front;
                float triceps = Band(y,1.193f,.107f)*(1-front);
                float radius = Band(y,1.027f,.134f);
                float volume = .122f*flexor + .108f*triceps + .088f*radius;
                p.X += side * (x - .216f - build.Shoulder) * volume;
                float outside = Smooth(.5f + (x-.216f-build.Shoulder)/.061f);
                p.X += side * (.005f*radius*outside - .003f*Band(y,.91f,.08f)*(1-outside));
                p.Z += (p.Z - .014f)*volume + .006f*flexor - .005f*triceps + .004f*radius*outside;
                float elbow = Band(y,1.099f,.049f);
                float extensor = Band(y,1.015f,.088f)*outside;
                p.Z += .0031f*extensor*front - .004f*elbow*(1-front) - .0027f*elbow*front;
                n.Y += .073f*extensor*(y-1.015f)/.088f;
                n.Y += .20f*radius*(y-1.027f)/.134f + .16f*flexor*(y-1.176f)/.073f;
                // Offset the elbow point from the flexor hollow. Let the
                // radial ridge spiral towards the wrist instead of bulking
                // the entire forearm equally.
                float crook = Band(y,1.088f,.037f);
                float ridge = Band(y,.986f,.102f)*Band(p.Z,.012f+.29f*(y-.99f),.034f);
                float wrist = Band(y,.889f,.064f);
                p.Z -= crook*(.0045f+.002f*front);
                p.X += side*(.004f*ridge*outside-.0024f*wrist*outside);
                n.Y -= .18f*crook*(y-1.088f)/.037f*(2*front-1);
                n.Z += .14f*ridge*outside;
                float point = Band(y,1.073f,.029f)*(1-front);
                float styloid = Band(y,.862f,.022f)*outside*Band(p.Z,-.006f,.022f);
                p.Z -= .0038f*point;
                p.X += side*.0024f*styloid;
                n.Y += .19f*point*(y-1.073f)/.029f + .16f*styloid*(y-.862f)/.022f;
                n.Y *= 1 + volume;
            }
            else if (surface == 2 || surface == 3)
            {
                float shoulder = Smooth((x - .095f) / .187f) * Smooth((y - 1.298f) / .141f);
                p.Y -= .029f * shoulder;
                n.X += .17f * side * shoulder * n.Y;
                float ribs = Band(y, 1.29f, .152f) * (1 - Smooth((x - .118f) / .057f));
                float front = Smooth((p.Z - .041f) / .056f);
                // Fill the narrow gap between the lower ribs and the waistband.
                // Keep the side seams clear of the arms at full backswing.
                float ease = Band(y,1.087f,.168f)*Smooth((x-.055f)/.09f);
                p.X *= 1 + .027f * ribs + .069f * ease;
                p.Z += front * (.01f * ribs * Band(x, .081f, .088f) - .009f * Band(y, 1.111f, .117f));
                float deltoid = Band(x,.213f+build.Shoulder,.075f)*Band(y,1.353f,.108f);
                float blade = Band(x,.105f,.080f)*Band(y,1.332f,.116f)*(1-front);
                float collar = Band(y,1.412f+.16f*x,.028f)*Band(x,.09f,.084f)*front;
                p.X += side * (.009f*deltoid + .005f*blade);
                p.Z += .008f*deltoid*(2*front-1) - .011f*blade + .006f*collar;
                n.Y += .14f*deltoid*(y-1.353f)/.108f + .12f*collar;
                n.X += .12f*side*blade;
                float slope = Band(x,.161f,.100f)*Band(y,1.442f,.097f);
                float taper = Band(y,1.153f,.16f)*Smooth((x-.075f)/.074f);
                p.Y -= .009f*slope;
                p.X -= side*(.004f*taper+.005f*deltoid);
                n.Y -= .11f*taper*(y-1.153f)/.16f;
                Gather(ref p,ref n);
            }
            if (useScan) ScanRelief.Apply(surface,build,ref p,ref n);
            n = Vector3.Normalize(n);
        }

        // Both halves of the kit overlap at the waist. The source weights
        // pull each half of the back of the shirt down a different thigh.
        // Transfer this load to the pelvis on the same curve on both layers.
        private static void FitWaist(FootballerData.Decoded data, int w, float y)
        {
            float support = Smooth((y-.813f)/.166f);
            int pelvis = -1;
            for (int k = w; k < w+4; k++)
                if (data.Bones[k] == 0 && data.Weights[k] > 0) pelvis = k;
            if (pelvis < 0) return;
            for (int k = w; k < w+4; k++)
            {
                if (data.Bones[k] != 8 && data.Bones[k] != 11) continue;
                byte shift = (byte)MathF.Round(support * data.Weights[k]);
                data.Weights[k] -= shift;
                data.Weights[pelvis] += shift;
            }
            SortWeights(data,w);
        }

        private static void SortWeights(FootballerData.Decoded data, int w)
        {
            for (int k = w+1; k < w+4; k++)
            for (int m = k; m > w && data.Weights[m] > data.Weights[m-1]; m--)
            {
                (data.Weights[m],data.Weights[m-1]) = (data.Weights[m-1],data.Weights[m]);
                (data.Bones[m],data.Bones[m-1]) = (data.Bones[m-1],data.Bones[m]);
            }
        }

        // The source has at most three active influences per vertex. Preserve
        // their exact integer sum and keep strongest-first for skinning LODs.
        public static void SplitSpine(FootballerData.Decoded data, int scale)
        {
            for (int i = 0; i < data.Surface.Length; i++)
            {
                int w = 4 * i;
                float y = data.Positions[3 * i + 1] / (float)scale;
                if ((data.Surface[i] == 2 || data.Surface[i] == 4) && y > .813f && y < 1.12f)
                    FitWaist(data,w,y);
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
                        SortWeights(data,w);
                    }
                    break;
                }
            }
        }

        // Rest-space silhouette shared by both meshes. Keep the studs, boot
        // upper, lace geometry and ankle opening exactly on the contact rig.
        private static void Contour(int surface, Build build, ref Vector3 p, ref Vector3 n)
        {
            float y = p.Y, x = MathF.Abs(p.X), side = Math.Sign(p.X);
            if ((surface == 5 || surface == 0 || surface == 4) && y > .14f && y < .78f)
            {
                float lateral = x - .101f;
                float front = Smooth((p.Z+.048f)/.088f);
                float outside = Smooth(.5f+lateral/.09f);
                // The two heads of the calf meet a narrow Achilles. Let the
                // medial head settle lower and keep the shin ridge off-centre.
                float achilles = Band(y,.197f,.057f)*(1-front);
                float belly = Band(y,.329f+.039f*outside,.115f)*(1-front);
                float tendon = Band(y,.449f,.05f)*Band(lateral,0,.033f)*front;
                float patella = Band(y,.497f,.041f)*Band(lateral,0,.036f)*front;
                float hollow = Band(y,.481f,.042f)*(1-front);
                float thigh = Band(y,.639f,.138f);
                float shape = Math.Clamp((build.Muscle-1)/.12f,0,1);
                float width = -.15f*achilles + (.055f+.046f*shape)*belly
                              - .064f*Band(y,.466f,.047f) + .046f*thigh;
                p.X += side*lateral*width;
                p.Z += .005f*achilles - .007f*belly + .003f*tendon + .005f*patella
                     + .009f*hollow + .006f*thigh*(front-.54f);
                n.X /= 1+width;
                n.Y += .18f*patella*(y-.497f)/.041f + .18f*belly*(y-.329f-.039f*outside)/.115f
                     - .23f*hollow*(y-.481f)/.042f;
            }
            else if (surface == 2 || surface == 3 || surface == 4)
            {
                // A loose jersey bridges the centre of the back. Ease it
                // outward over the shoulder blades and in below the ribs.
                float back = Smooth((.007f-p.Z)/.079f);
                float hem = Band(y,.927f,.142f)*back;
                float bridge = hem*Band(x,0,.079f);
                float flank = Band(y,1.235f,.176f)*Band(x,.136f,.088f);
                float waist = Band(y,1.099f,.129f);
                float cap = Band(y,1.376f,.126f)*Band(x,.225f+build.Shoulder,.088f);
                float chest = Band(y,1.325f,.097f)*Band(x,.081f,.097f);
                p.X += side*(.011f*flank + .006f*cap) - p.X*.033f*waist;
                p.Z += (1-2*back)*(.007f*flank + .007f*chest + .005f*cap)
                     - .005f*waist - (surface == 2 ? .024f : .012f)*bridge;
                // Relax the deep crease normals where the cloth spans it.
                n.X = n.X*(1-.9f*bridge) + side*(.08f*flank+.07f*cap);
                n.Z -= .29f*bridge;
                n.Y += .12f*chest*(y-1.325f)/.097f + .1f*cap*(y-1.376f)/.126f;
            }
            else if (surface == 0 && y > .84f && y < 1.237f)
            {
                float elbow = Band(y,1.094f,.046f);
                float forearm = Band(y,1.003f,.099f);
                float front = Smooth((p.Z+.022f)/.051f);
                float axis = x-.216f-build.Shoulder;
                p.X += side*axis*(.064f*forearm-.049f*elbow);
                p.Z += .004f*forearm*(2*front-1) - .006f*elbow;
                n.Y += .14f*forearm*(y-1.003f)/.099f;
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
            // Signed 16-bit directions need unit length before adding the
            // contour slopes. Otherwise the source scale suppresses them.
            normal = normal.LengthSquared() > 0 ? Vector3.Normalize(normal) : Vector3.UnitY;
            Contour(data.Surface[i],build,ref position,ref normal);
            normal = Vector3.Normalize(normal);
        }
    }
}
