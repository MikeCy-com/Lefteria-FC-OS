"""Measure symmetric, dimensionless limb sections from BodyParts3D. See ThirdParty/Scan.md."""
import argparse
import hashlib
from pathlib import Path
import numpy as np
from scipy.ndimage import gaussian_filter1d

SHA256 = "7d5fa2f0de617feb2616082900d8bc7319591b6ce7c0aba10f074573b9f95f0b"


def sections(path):
    raw = path.read_bytes()
    if hashlib.sha256(raw).hexdigest() != SHA256:
        raise ValueError("Expected BodyParts3D 4.0 part_of 99 FJ2810.obj")
    lines = raw.splitlines()
    points = np.array([list(map(float, s.split()[1:4])) for s in lines if s.startswith(b"v ")])
    faces = np.array([[int(t.split(b"/")[0])-1 for t in s.split()[1:4]]
                      for s in lines if s.startswith(b"f ")])
    edges = np.vstack([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [0, 2]]])
    a, b = points[np.unique(np.sort(edges, axis=1), axis=0)].transpose(1, 0, 2)

    def cut(height, arm):
        crosses = (a[:, 2] > height) != (b[:, 2] > height)
        p, q = a[crosses], b[crosses]
        t = (height-p[:, 2])/(q[:, 2]-p[:, 2])
        xy = p[:, :2]+(q[:, :2]-p[:, :2])*t[:, None]
        sides = []
        for sign in (-1, 1):
            x = sign*xy[:, 0]
            # In this specific scan the arm approaches the ribs above the elbow.
            inner = 166 - .15*max(height-1050, 0) if arm else 0
            samples = xy[(x > inner) & (x < (300 if arm else 180))]
            if len(samples) < 20:
                raise ValueError(f"Missing section at {height} mm")
            low, high = np.percentile(samples, (2, 98), axis=0)
            sides.append(high-low)
        return np.mean(sides, axis=0)

    for name, lo, hi in (("Leg", 60, 660), ("Arm", 850, 1170)):
        values = [cut(h, name == "Arm") for h in range(lo, hi+1, 10)]
        smooth = gaussian_filter1d(values, 1.3, axis=0, mode="nearest")
        relative = np.rint(1000*(smooth/smooth.mean(axis=0)-1)).astype(int)
        for label, series in zip(("Width", "Depth"), relative.T):
            yield name+label, series


def export(path):
    lines = ["// BodyParts3D adapted by Tools/bake_limbs.py. CC BY 4.0, see ThirdParty/Scan.md.",
             "namespace PlayerX.Practice", "{", "    internal static partial class ScanRelief", "    {"]
    for name, field in sections(path):
        lines.append(f"        private static readonly short[] {name} = {{")
        for i in range(0, len(field), 15):
            lines.append("            "+", ".join(map(str, field[i:i+15]))+",")
        lines.append("        };")
    return "\n".join(lines+["    }", "}", ""])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("skin", type=Path)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    out = Path(__file__).resolve().parents[1]/"Assets/PlayerX/Runtime/ScanRelief.Limbs.cs"
    value = export(args.skin)
    if args.check:
        if out.read_text() != value:
            raise SystemExit("Section data differs")
        print("Verified 61 leg and 33 arm cross-sections averaged across both sides")
    else:
        out.write_text(value)
