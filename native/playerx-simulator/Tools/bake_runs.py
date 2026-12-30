"""Offline PlayerX run, sidestep and football export. See ThirdParty/CMU-Motion.md."""
import argparse
import hashlib
from pathlib import Path

import numpy as np
from scipy.ndimage import gaussian_filter1d
from scipy.spatial.transform import Rotation


# Source filenames, Git blob IDs, inclusive frames and output intervals.
TAKES = [
    ("Run", "127_07", "d5946f78e3f8877e5bd9a1c74c57647d5afe14e9", 33, 112, 32),
    ("LeftCut", "127_13", "e95bad5935fa49976393048641d95ecf4aeb8818", 39, 111, 24),
    ("RightCut", "127_14", "0b80a0d67547dc3f406b5ec597593dc5aa1d5cfb", 48, 120, 24),
    ("Pass", "10_05", "9bbdf7802f269983db18fe57b1d841988ef3d1a3", 281, 341, 20),
    ("Cross", "11_01", "33b5e4f725cc674f316f88e5d420453f71ec6116", 386, 446, 20),
]
STRIDES_AND_SHOT = [
    ("Walk", "16_15", "0aa1902dd1e803cefc1ca09afaff7164931c43d9", 133, 271, 20),
    ("Jog", "16_35", "0ef9218b736d82d59e402f0fcd0c927fc2526222", 49, 145, 24),
    ("Kick", "10_03", "2fcb456f8ba5f1c54a665370aa8eba9edb87242a", 117, 177, 20),
]
OUTPUT = Path(__file__).resolve().parents[1] / "Assets/PlayerX/Runtime/CapturedMotion.Runs.cs"


# Separate right-foot kicks. Frame markers are lowest ankle positions
# near peak right-foot speed, not measured ball events.
SUPPORT = [
    ("Pass", "10_01", "850b830cc7ecc3077e16fc9efeb6f68334275ec8", 600),
    ("Kick", "10_02", "186f8060e928d712fefa6142e2b78f84d8fd56f7", 353),
    ("Cross", "10_06", "2a4fce887e73aa0ec17b4cc2a36695cc23eba18b", 412),
]


def positions(path, expected):
    raw = path.read_bytes()
    blob = b"blob %d\0" % len(raw) + raw
    if hashlib.sha1(blob, usedforsecurity=False).hexdigest() != expected:
        raise ValueError(f"{path} differs from the documented BVH, preserve original line endings")
    hierarchy, block = raw.decode("ascii").split("MOTION")
    count, interval, *records = block.strip().splitlines()
    values = np.loadtxt(records)
    if int(count.split()[-1]) != len(values) or abs(float(interval.split()[-1]) * 120 - 1) > .0001:
        raise ValueError("Expected complete 120 Hz take")

    # End sites have no channels. The verified files use XYZ root translation
    # followed by intrinsic ZYX rotations in depth-first joint order.
    chain, offsets, world, rot = [], {}, {}, {}
    hands = {}
    cursor = 3
    for line in hierarchy.splitlines():
        words = line.split()
        if not words:
            continue
        op = words[0]
        if op in ("ROOT", "JOINT", "End"):
            name = None if op == "End" else words[1]
        elif op == "{":
            chain.append(name)
        elif op == "}":
            chain.pop()
        elif op == "OFFSET" and chain[-1]:
            offsets[chain[-1]] = np.array(words[1:], dtype=float)
        elif op == "CHANNELS":
            if words[-3:] != ["Zrotation", "Yrotation", "Xrotation"]:
                raise ValueError("Unexpected joint order")
            relative = Rotation.from_euler("ZYX", values[:, cursor:cursor+3], degrees=True)
            if name in ("LeftHand", "RightHand"):
                # The hand's local X is along the BVH forearm. Preserve the
                # twist independently of the elbow and finger-base rotation.
                hands[name] = values[:, cursor+2]
            cursor += 3
            if len(chain) == 1:
                rot[name], world[name] = relative, values[:, :3]
            else:
                parent = chain[-2]
                rot[name] = rot[parent] * relative
                world[name] = world[parent] + rot[parent].apply(offsets[name])
    if cursor != values.shape[1] or chain:
        raise ValueError("Unexpected BVH channels")
    hips = world["Hips"]
    forward = hips[-12] - hips[12]
    forward[1] = 0
    forward /= np.linalg.norm(forward)
    up = np.array([0., 1., 0.])
    basis = np.stack((np.cross(forward, up), up, forward), axis=1)
    scale = .85 / (np.linalg.norm(offsets["RightLeg"]) + np.linalg.norm(offsets["RightFoot"]))
    for side in ("Left", "Right"):
        ray = world[side+"HandIndex1"] - world[side+"Hand"]
        hands[side+"Ray"] = rot[side+"ForeArm"].inv().apply(ray)
    return {key: p @ basis * scale for key, p in world.items()}, hands


def angle(a, b):
    return np.degrees(np.arctan2(a, b))


def targets(joints, first, last, intervals, loop):
    hips = joints["Hips"]
    spine = joints["Neck"] - hips
    shoulders = joints["RightArm"] - joints["LeftArm"]
    lean = angle(spine[:, 2], spine[:, 1])
    roll = angle(-spine[:, 0], spine[:, 1])
    turn = angle(-shoulders[:, 2], shoulders[:, 0])
    chest = Rotation.from_euler("ZYX", np.column_stack((roll, turn, lean)), degrees=True).inv()
    columns = [(1.028 - hips[:, 1])*1000, lean, turn, roll]
    for side in ("Left", "Right"):
        ankle = joints[side + "Foot"]
        toe = joints[side + "ToeBase"] - ankle
        upper = joints[side + "ForeArm"] - joints[side + "Arm"]
        lower = joints[side + "Hand"] - joints[side + "ForeArm"]
        dot = (upper * lower).sum(axis=1) / (np.linalg.norm(upper, axis=1)*np.linalg.norm(lower, axis=1))
        x, y, z = chest.apply(upper).T
        columns.extend([(ankle - hips)[:, 2]*1000, (ankle[:, 1] - .087)*1000,
                        angle(-toe[:, 1], np.hypot(toe[:, 0], toe[:, 2])) - 16,
                        angle(-z, np.hypot(x, y)), angle(x, -y),
                        -np.degrees(np.arccos(np.clip(dot, -1, 1))), (ankle - hips)[:, 0]*1000])

    return reduce_columns(columns, first, last, intervals, loop, loop)


def wrists(joints, hands, first, last, intervals, name):
    spine = joints["Neck"] - joints["Hips"]
    shoulders = joints["RightArm"] - joints["LeftArm"]
    chest = Rotation.from_euler("ZYX", np.column_stack((
        angle(-spine[:, 0], spine[:, 1]), angle(-shoulders[:, 2], shoulders[:, 0]),
        angle(spine[:, 2], spine[:, 1]))), degrees=True).inv()
    columns = []
    for side in ("Left", "Right"):
        upper = chest.apply(joints[side+"ForeArm"] - joints[side+"Arm"])
        lower = chest.apply(joints[side+"Hand"] - joints[side+"ForeArm"])
        x, y, z = upper.T
        # Remove upper arm pitch and spread. Measure lateral deflection
        # without dividing by the sine of a nearly straight elbow.
        arm = Rotation.from_euler("ZX", np.column_stack((
            angle(x, -y), angle(-z, np.hypot(x, y)))), degrees=True)
        a, b, c = arm.inv().apply(lower).T
        x, y, z = hands[side+"Ray"].T
        columns.extend([angle(a, np.hypot(b, c)), hands[side+"Hand"], angle(z, np.hypot(x, y))])
    return reduce_columns(columns, first, last, intervals, name in ("Walk", "Jog", "Run"),
                          name in ("Jog", "Run"))


def reduce_columns(columns, first, last, intervals, loop, shift):
    time = np.linspace(0, 1, intervals+1)
    at = first + (last-first)*time
    rows = np.column_stack([np.interp(at, np.arange(len(c)), gaussian_filter1d(c, 1.35)) for c in columns])
    if loop:
        # The runner accelerates through the lab. Spread seam correction over
        # the cycle, then align the left foot with the jog and walk clocks.
        rows += (.5 - time*time*(3-2*time))[:, None] * (rows[-1]-rows[0])
        rows = np.roll(rows[:-1], -intervals//2 if shift else 0, axis=0)
    return np.rint(rows).astype(int)


def export(folder):
    lines = ["// Generated by Tools/bake_runs.py from the CMU BVH takes in ThirdParty/CMU-Motion.md.",
             "// Hip drop, chest angles, then each ankle forward/lift, toe, arm pitch/spread, elbow and ankle across.",
             "// Distances in millimetres and angles in degrees. No world travel or player identity.",
             "namespace PlayerX.Practice", "{", "    internal static partial class CapturedMotion", "    {"]
    tracks = ["// Generated by Tools/bake_runs.py. Left then right, degrees per frame.",
              "// Lateral forearm deflection, local hand twist and palm ray elevation.",
              "namespace PlayerX.Practice", "{", "    internal static partial class CapturedMotion",
              "    {", "        static CapturedMotion()", "        {"]
    for name, take, blob, start, end, size in TAKES + STRIDES_AND_SHOT:
        data, hands = positions(folder / (take+".bvh"), blob)
        # Impact is 36 frames before the original end, at 120 Hz.
        # Overlap the end of each strike and keep its return to balance.
        if name in ("Pass", "Cross", "Kick"):
            first, last = end - 24, end + 36
            if last >= len(data["Hips"]):
                raise ValueError(f"{take} has no complete follow-through")
            lines.append(f"        private static readonly Pose[] {name}Recovery = {{")
            for row in targets(data, first, last, 20, False):
                torso, left, right = (", ".join(map(str, group)) for group in (row[:4], row[4:11], row[11:]))
                lines.append(f"            new Pose({torso}, new Side({left}), new Side({right})),")
            lines.append("        };")
            tracks.append(f"            ApplyHands({name}Recovery, new sbyte[] {{")
            for row in wrists(data, hands, first, last, 20, name):
                # Across the chest the lab elbow can reach 82 degrees. Keep
                # the onset unchanged and soften the extreme for the rig.
                for side in (0, 3):
                    v = row[side]
                    if abs(v) > 46:
                        row[side] = round(np.sign(v)*(46+16*np.tanh((abs(v)-46)/16)))
                if np.abs(row).max() > 127:
                    raise ValueError(f"{take} recovery hand target exceeds signed byte range")
                tracks.append("                " + ", ".join(map(str, row)) + ",")
            tracks.append("            });")
        tracks.append(f"            ApplyHands({name}Samples, new sbyte[] {{")
        for row in wrists(data, hands, start, end, size, name):
            if np.abs(row).max() > 127:
                raise ValueError(f"{take} hand target exceeds signed byte range")
            tracks.append("                " + ", ".join(map(str, row)) + ",")
        tracks.append("            });")
        if name in ("Walk", "Jog", "Kick"):
            continue  # Keep the original three body tracks byte-identical.
        lines.append(f"        private static readonly Pose[] {name}Samples = {{")
        for row in targets(data, start, end, size, name == "Run"):
            torso, left, right = (", ".join(map(str, group)) for group in (row[:4], row[4:11], row[11:]))
            lines.append(f"            new Pose({torso}, new Side({left}), new Side({right})),")
        lines.append("        };")
    for name, take, blob, hit in SUPPORT:
        data, hands = positions(folder / (take+".bvh"), blob)
        start, end = hit-24, hit+72
        ankle = data["RightFoot"]
        speed = 120*np.linalg.norm(np.gradient(ankle,axis=0),axis=1)
        if abs(np.argmax(speed[15:-15])+15-hit)>4 or speed[hit]<7 or ankle[hit,1]>.145:
            raise ValueError(f"{take} marker is not a low fast strike")
        lines.append(f"        private static readonly Pose[] {name}Balance = {{")
        for row in targets(data,start,end,32,False):
            torso, left, right = (", ".join(map(str, group)) for group in (row[:4],row[4:11],row[11:]))
            lines.append(f"            new Pose({torso}, new Side({left}), new Side({right})),")
        lines.append("        };")
        tracks.append(f"            ApplyHands({name}Balance, new sbyte[] {{")
        for row in wrists(data,hands,start,end,32,name):
            if np.abs(row).max()>90:
                raise ValueError(f"{take} check hand calibration")
            tracks.append("                " + ", ".join(map(str,row)) + ",")
        tracks.append("            });")
    return {OUTPUT: "\n".join(lines + ["    }", "}", ""]),
            OUTPUT.with_name("CapturedMotion.Hands.cs"): "\n".join(tracks + ["        }", "    }", "}", ""])}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    for path, content in export(args.folder).items():
        if args.check:
            if path.read_bytes() != content.encode():
                raise SystemExit(f"Capture export differs in {path.name}")
        else:
            path.write_bytes(content.encode())
    if args.check:
        print("Verified 124 body samples, 189 paired arm targets plus 63 recovery and 99 new balance samples with both arms across eleven CMU takes")
