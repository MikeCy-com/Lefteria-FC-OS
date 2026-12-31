using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text.RegularExpressions;
using PlayerX.Practice;
using PlayerX.Simulation;
using static PlayerX.Practice.CapturedMotion;

namespace PlayerX.Editor
{
    // Private evaluation only. Reduce a Y-up recording to 0.5 s of joint
    // targets. No world travel, joint names, performer identity or file path.
    [Serializable]
    internal sealed class FootballBvh
    {
        public const int Limit = 16 * 1024 * 1024;
        private const int Count = 21, Impact = 8, Width = 18;
        public Moment action;
        public int impact;
        public bool mirrored;
        public float hz;
        public string id;
        public float[] targets;

        private static void Require(bool ok, string error)
        {
            if (!ok) throw new InvalidDataException(error);
        }

        public static FootballBvh Read(string text, Moment action, int impact, bool left)
        {
            Require(!string.IsNullOrEmpty(text) && text.Length <= Limit, "Expected a BVH up to 16 MiB.");
            var rig = new Rig(text, impact, left);
            var result = new FootballBvh { action = action, impact = impact, mirrored = left, hz = rig.Hz,
                id = Guid.NewGuid().ToString("N"), targets = new float[Width * Count] };
            result.Reduce(rig);
            result.Build(action);
            return result;
        }

        private sealed class Joint
        {
            public int Parent, Start;
            public Vector3 Offset;
            public readonly Vector3[] Axes = new Vector3[3];
        }

        private sealed class Rig
        {
            private readonly Dictionary<string,int> names = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            private readonly List<Joint> bones = new List<Joint>();
            private readonly Vector3[][] frames = new Vector3[Count][];
            private readonly string[] tokens;
            private int cursor, channels;
            public readonly float Hz;
            public readonly float Scale;
            public readonly float SupportDrift;

            private string Next()
            {
                Require(cursor < tokens.Length, "Incomplete BVH hierarchy.");
                return tokens[cursor++];
            }

            private void Expect(string token) => Require(Next() == token, "Expected " + token + " in BVH.");

            private static float Number(string text)
            {
                Require(float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
                    && MathF.Abs(value) <= 1000000, "Invalid BVH number.");
                return value;
            }

            private Vector3 Offset()
            {
                Expect("OFFSET");
                return new Vector3(Number(Next()), Number(Next()), Number(Next()));
            }

            private void Bone(int parent, int depth)
            {
                Require(depth < 40 && bones.Count < 200, "BVH skeleton is too large.");
                string name = Next();
                name = name.Substring(name.LastIndexOf(':') + 1);
                int index = bones.Count;
                Require(name.Length > 0 && !names.ContainsKey(name), "Ambiguous BVH joint names.");
                names.Add(name, index);
                Expect("{");
                var joint = new Joint { Parent = parent, Start = channels, Offset = Offset() };
                bones.Add(joint);
                Expect("CHANNELS");
                if (parent < 0)
                {
                    Expect("6"); Expect("Xposition"); Expect("Yposition"); Expect("Zposition");
                    channels += 3;
                }
                else Expect("3");
                Vector3 used = default;
                for (int i = 0; i < 3; i++)
                {
                    string axis = Next();
                    var v = axis == "Xrotation" ? Vector3.UnitX : axis == "Yrotation" ? Vector3.UnitY :
                            axis == "Zrotation" ? Vector3.UnitZ : Vector3.Zero;
                    Require(v != Vector3.Zero && Vector3.Dot(v, used) == 0, "Expected three different rotation axes.");
                    joint.Axes[i] = v;
                    used += v;
                    channels++;
                }
                while (true)
                {
                    string child = Next();
                    if (child == "}") return;
                    if (child == "JOINT") Bone(index, depth + 1);
                    else
                    {
                        Require(child == "End", "Invalid BVH joint.");
                        Expect("Site"); Expect("{"); Offset(); Expect("}");
                    }
                }
            }

            private int Find(string name)
            {
                Require(names.TryGetValue(name, out int index), "Missing joint " + name);
                return index;
            }

            private float Chain(string parent, string child)
            {
                int end = Find(parent), index = Find(child);
                float length = 0;
                while (index != end)
                {
                    Require(index >= 0, "Wrong parent chain for " + child);
                    length += bones[index].Offset.Length();
                    index = bones[index].Parent;
                }
                Require(length > .0001f, "Zero length limb at " + child);
                return length;
            }

            private Vector3[] Positions(float[] row)
            {
                var world = new Vector3[bones.Count];
                var rotations = new Quaternion[bones.Count];
                for (int i = 0; i < bones.Count; i++)
                {
                    Joint joint = bones[i];
                    int p = joint.Parent;
                    var rotation = p < 0 ? Quaternion.Identity : rotations[p];
                    world[i] = p < 0 ? new Vector3(row[0], row[1], row[2]) :
                        world[p] + Vector3.Transform(joint.Offset, rotation);
                    for (int n = 0; n < 3; n++)
                        rotation *= Quaternion.CreateFromAxisAngle(joint.Axes[n], row[joint.Start + n + (p < 0 ? 3 : 0)] * (MathF.PI / 180));
                    rotations[i] = rotation;
                }
                return world;
            }

            public Rig(string text, int impact, bool left)
            {
                int motion = text.IndexOf("MOTION", StringComparison.Ordinal);
                Require(motion > 0 && motion < 131072, "Missing MOTION or oversized hierarchy.");
                tokens = Regex.Replace(text.Substring(0,motion), @"([{}])", " $1 ").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                Expect("HIERARCHY"); Expect("ROOT"); Bone(-1, 0);
                Require(cursor == tokens.Length && Find("Hips") == 0, "Use a single Hips root.");
                Chain("Hips", "Neck");
                float legs = 0;
                foreach (string side in new[] { "Left", "Right" })
                {
                    Chain(side + "Arm", side + "ForeArm");
                    Chain(side + "ForeArm", side + "Hand");
                    legs += Chain(side + "UpLeg", side + "Leg") + Chain(side + "Leg", side + "Foot");
                    Chain(side + "Foot", side + "ToeBase");
                }
                Scale = 1.70f / legs;
                using var input = new StringReader(text.Substring(motion));
                string Line() => input.ReadLine()?.Trim() ?? "";
                string Header(string key)
                {
                    string line = Line();
                    Require(line.StartsWith(key, StringComparison.Ordinal), "Missing " + key);
                    return line.Substring(key.Length).Trim();
                }
                Require(Line() == "MOTION", "Invalid motion header.");
                Require(int.TryParse(Header("Frames:"), out int count) && count > 0 && count <= 4800, "Expected 1–4800 frames.");
                float interval = Number(Header("Frame Time:"));
                Hz = 1 / interval;
                Require(Hz >= 59.9f && Hz <= 240.1f, "Expected 60–240 Hz capture.");
                Require(impact >= .2f * Hz - .05f && impact + .3f * Hz <= count - 1 + .05f,
                    "Contact needs 200 ms before and 300 ms after it.");
                // Check the planted ankle at the source rate. At 240 Hz a
                // slip and return can fit entirely between retained samples.
                int support = Find(left ? "RightFoot" : "LeftFoot");
                int window = (int)MathF.Floor(.05f * Hz + .001f);
                Vector3 anchor = default;
                var row = new float[channels];
                Vector3[] previous = null;
                int next = 0;
                float At() => Math.Clamp(impact + (next - Impact) * Hz / 40, 0, count - 1);
                for (int n = 0; n < count; n++)
                {
                    string line = Line();
                    Require(line.Length <= 32768, "Oversized BVH row.");
                    string[] parts = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    Require(parts.Length == channels, "Incomplete BVH frame " + n);
                    for (int j = 0; j < channels; j++) row[j] = Number(parts[j]);
                    bool checkSupport = Math.Abs(n-impact) <= window;
                    bool resample = next < Count && n >= At()-1;
                    if (!checkSupport && !resample) continue;
                    var current = Positions(row);
                    if (checkSupport)
                    {
                        if (n == impact-window) anchor = current[support];
                        float drift = Vector3.Distance(anchor,current[support]) * Scale;
                        SupportDrift = MathF.Max(SupportDrift, drift);
                    }
                    if (!resample) continue;
                    if (n >= At())
                    {
                        var sample = frames[next] = new Vector3[bones.Count];
                        for (int b = 0; b < bones.Count; b++)
                            sample[b] = Vector3.Lerp((previous ?? current)[b], current[b], 1 + At() - n) * Scale;
                        next++;
                    }
                    previous = current;
                }
                Require(next == Count && string.IsNullOrWhiteSpace(input.ReadToEnd()), "Unexpected BVH frame count.");
            }

            public Vector3 At(int n, string joint) => frames[n][Find(joint)];
        }

        private static float Degrees(float x, float y) => MathF.Atan2(x, y) * (180 / MathF.PI);
        private static float Length(float x, float y) => MathF.Sqrt(x*x + y*y);

        private void Reduce(Rig rig)
        {
            string strike = mirrored ? "Left" : "Right", support = mirrored ? "Right" : "Left";
            Vector3 Foot(int n, string side) => rig.At(n, side + "Foot");
            Vector3 forward = Foot(Impact+2, strike) - Foot(Impact-2, strike);
            forward.Y = 0;
            float travel = forward.Length();
            float plant = Vector3.Distance(Foot(Impact-2, support), Foot(Impact+2, support));
            Require(travel > .15f && travel < 2.8f && plant < MathF.Min(.16f, travel * .45f),
                "Check the selected foot, support foot and contact frame.");
            Require(rig.SupportDrift < MathF.Min(.16f, travel * .45f),
                "The support foot moved too far near contact. Check for tracking gaps or a sliding plant.");
            forward /= travel;
            var right = Vector3.Cross(forward, Vector3.UnitY);
            if (Vector3.Dot(right, rig.At(Impact, strike + "Arm") - rig.At(Impact, support + "Arm")) < 0) right = -right;
            float floor = Foot(Impact, support).Y;
            Require(MathF.Abs(Foot(Impact, strike).Y - floor) < .24f, "Expected a low ball at contact.");
            for (int i = 0; i < Count; i++)
            {
                Vector3 hips = rig.At(i, "Hips");
                Vector3 Get(string key)
                {
                    var p = rig.At(i, key) - hips;
                    return new Vector3(Vector3.Dot(p, right), p.Y, Vector3.Dot(p, forward));
                }
                var spine = Get("Neck");
                var shoulders = Get(strike + "Arm") - Get(support + "Arm");
                Require(spine.Y > .19f && spine.Y < 1 && shoulders.Length() > .13f && shoulders.Length() < .75f,
                    "Check skeleton scale and Y-up orientation.");
                float lean = Degrees(spine.Z, spine.Y), turn = Degrees(-shoulders.Z, shoulders.X), roll = Degrees(-spine.X, spine.Y);
                const float rad = MathF.PI / 180;
                var inverse = Quaternion.Inverse(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll * rad) *
                    Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn * rad) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, lean * rad));
                int pos = i * Width;
                void Add(float value) => targets[pos++] = value;
                Add((.941f - (hips.Y - floor)) * 1000); Add(lean); Add(turn); Add(roll);
                foreach (var side in new[] { support, strike })
                {
                    var ankle = Get(side + "Foot");
                    var toe = Get(side + "ToeBase") - ankle;
                    var elbow = Get(side + "ForeArm");
                    var upper = elbow - Get(side + "Arm");
                    var lower = Get(side + "Hand") - elbow;
                    var arm = Vector3.Transform(upper, inverse);
                    float dot = Vector3.Dot(Vector3.Normalize(upper), Vector3.Normalize(lower));
                    Require(toe.Length() > .01f && upper.Length() > .07f && lower.Length() > .07f,
                        "Degenerate foot or arm.");
                    Add(ankle.Z * 1000); Add((Foot(i, side).Y - floor) * 1000);
                    Add(Degrees(-toe.Y, Length(toe.X, toe.Z)) - 16);
                    Add(Degrees(-arm.Z, Length(arm.X, arm.Y))); Add(Degrees(arm.X, -arm.Y));
                    Add(-MathF.Acos(Math.Clamp(dot, -1, 1)) / rad); Add(ankle.X * 1000);
                }
            }
        }

        // Clamp retargeting deltas for this rig. Keep the calibrated ankle,
        // support and pelvis track through contact even with a faster source.
        public FootballTakes.Take Build(Moment expected)
        {
            Require(action == expected && (action == Moment.Pass || action == Moment.Cross || action == Moment.Shot) &&
                Guid.TryParseExact(id, "N", out _) && hz >= 59.9f && hz <= 240.1f && impact >= 0 && impact < 4800 &&
                targets?.Length == Count * Width, "Invalid football take.");
            var poses = new Pose[Count];
            for (int i = 0; i < Count; i++)
            {
                int pos = i * Width;
                var basis = Strike((i - Impact) / 40f, action);
                float free = Math.Clamp((Math.Abs(i - Impact) - 2) / 4f, 0, 1);
                free *= free * (3 - 2 * free);
                float Target(float reference, float range)
                {
                    float v = targets[pos++];
                    Require(MathF.Abs(v) < 2000, "Invalid joint data.");
                    return reference + Math.Clamp(v - reference, -range, range);
                }
                Side Limb(Side b) => new Side(Target(b.Forward, 145 * free), Target(b.Lift, 90 * free),
                    Target(b.Toe, 22 * free), Target(b.Arm, 35), Target(b.Spread, 35),
                    Target(b.Elbow, 30), Target(b.Across, 100 * free));
                poses[i] = new Pose(Target(basis.Drop, 65 * free), Target(basis.Lean, 15),
                    Target(basis.Turn, 28), Target(basis.Roll, 18), Limb(basis.Left), Limb(basis.Right));
            }
            string source = FormattableString.Invariant($"Private BVH {id.Substring(0,8)} / {hz:0.##} Hz / frame {impact} / {(mirrored ? "left mirrored" : "right")}");
            return new FootballTakes.Take(source, poses);
        }
    }
}
