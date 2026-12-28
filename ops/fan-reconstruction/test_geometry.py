"""Synthetic cameras and original geometric targets, with no contributor imagery."""
import io
import json
from pathlib import Path
import struct
import subprocess
import sys
import unittest

import cv2 as cv
import numpy as np

import geometry as geo


def targets():
    # Hundreds of different black/white calibration marks at four depths.
    # At our longest baseline the disparity is f/Z. A flat crop cannot explain all four.
    rng = np.random.default_rng(108)
    for y in range(145, 2070, 105):
        for x in range(335, 3530, 119):
            depth = float(rng.choice((7.5, 9.0, 12.0, 17.0)))
            code = rng.integers(0, 2, (6, 6), dtype=np.uint8)
            yield x, y, depth, code


def samples(flat=False, portrait=False):
    for step in (0., .33, .72):
        scene = np.full((2160, 3840, 3), 159, np.uint8)
        for x, y, depth, code in targets():
            dx = x - round(3840 * .8660254 * step / (11. if flat else depth))
            for row, col in np.argwhere(code):
                u, v = dx + int(col) * 11, y + int(row) * 11
                cv.rectangle(scene, (u, v), (u + 10, v + 10), (34, 64, 101), -1)
        if portrait:
            scene = cv.rotate(scene, cv.ROTATE_90_CLOCKWISE)
        ok, data = cv.imencode(".jpg", scene, [cv.IMWRITE_JPEG_QUALITY, 88])
        assert ok
        yield data.tobytes()


def packet(images):
    return b"".join(struct.pack(">I", len(data)) + data for data in images)


def run(images):
    return subprocess.run([sys.executable, "-I", "-B", str(Path(__file__).with_name("geometry.py"))],
                          input=packet(images), stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=100)


class Reconstruction(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.frames = list(samples())

    def test_worker_end_to_end_and_unit_depth(self):
        process = run(self.frames)
        self.assertEqual(process.returncode, 0)
        self.assertEqual(process.stderr, b"")
        self.assertLess(len(process.stdout), 1024 * 1024)
        result = json.loads(process.stdout)
        self.assertEqual(result["status"], "ready")
        self.assertGreaterEqual(len(result["points"]), 32)
        self.assertLessEqual(len(result["points"]), 3200)
        points = np.array(result["points"])
        self.assertEqual(points.shape[1], 6)
        self.assertTrue(np.isfinite(points).all())
        self.assertTrue((points[:, 2] > 0).all())
        self.assertTrue(((points[:, 3:] >= 0) & (points[:, 3:] <= 255)).all())
        # The selected baseline may be a subset of the full traverse.
        z = points[:, 2]
        errors = [np.median(np.min(abs(z[:, None] * baseline - [7.5, 9, 12, 17]), axis=1))
                  for baseline in (.33, .39, .72)]
        self.assertLess(min(errors), .25)

    def test_repeated_planar_or_mixed_orientation_requires_recapture(self):
        for batch in ([self.frames[0]] * 3, list(samples(flat=True)),
                      [*self.frames[:2], next(samples(portrait=True))]):
            with self.subTest():
                self.assertEqual(json.loads(run(batch).stdout), {"status": "insufficient"})

    def test_independent_third_view_and_motion(self):
        size = np.array([1600, 900])
        k = geo.camera(size)
        rng = np.random.default_rng(94)
        xyz = rng.uniform((-2, -1.4, 6), (2, 1.4, 13), (200, 3))
        views = np.array([geo.project(xyz, k, np.eye(3), np.array([t, 0., 0.]))[0]
                          for t in (0, -.45, -1)])
        colours = np.zeros_like(xyz, dtype=np.uint8)
        for invalid in (np.array([views[0], views[0], views[2]]),
                        np.array([views[0], rng.permutation(views[1]), views[2]]),
                        views * .001 + views[0] * .999):
            with self.assertRaises(geo.Insufficient):
                geo.reconstruct(invalid, colours, size)
        cloud = geo.reconstruct(views, colours, size)
        self.assertGreater(len(cloud), 150)

    def test_untrusted_envelope(self):
        valid = packet(self.frames)
        for bad in (b"", valid[:-1], valid + b"\x00", struct.pack(">I", geo.MAX_FRAME + 1), packet([b"x" * 100] * 3)):
            with self.assertRaises(ValueError):
                list(geo.frames(io.BytesIO(bad)))


if __name__ == "__main__":
    unittest.main()
