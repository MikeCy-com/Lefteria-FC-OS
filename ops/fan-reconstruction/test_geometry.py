"""Synthetic cameras and original geometric targets, with no contributor imagery."""
import io
import json
from pathlib import Path
import struct
import subprocess
import sys
import unittest
from unittest.mock import patch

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


def arc_views():
    # Project the four known target depths in 4K. The middle viewpoint is
    # closer to the facade, so the three centres determine a horizontal plane.
    for step, forward in ((0., 0.), (.33, .24), (.72, 0.)):
        image = np.full((2160, 3840, 3), 159, np.uint8)
        for x, y, depth, code in targets():
            def pixel(u, v):
                return (round(1920 + ((u - 1920) * depth - 3840 * .8660254 * step) / (depth - forward)),
                        round(1080 + (v - 1080) * depth / (depth - forward)))

            for row, col in np.argwhere(code):
                u, v = x + 11 * int(col), y + 11 * int(row)
                end, bottom = pixel(u + 11, v + 11)
                cv.rectangle(image, pixel(u, v), (end - 1, bottom - 1), (34, 64, 101), -1)
        ok, data = cv.imencode(".jpg", image, [cv.IMWRITE_JPEG_QUALITY, 88])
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

    def test_camera_triangle_recovers_the_offset_middle_view(self):
        process = run(arc_views())
        self.assertEqual(process.returncode, 0)
        data = json.loads(process.stdout)
        self.assertEqual(data["status"], "ready")
        a, b, c = np.array(data["cameras"]).reshape(3, 3)
        # Compare side ratios and orientation independent of the chosen solver pair.
        ac = np.linalg.norm(c - a)
        self.assertAlmostEqual(np.linalg.norm(b - a) / ac, np.hypot(.33, .24) / .72, delta=.025)
        self.assertAlmostEqual(np.linalg.norm(b - c) / ac, np.hypot(.39, .24) / .72, delta=.025)
        self.assertAlmostEqual(np.cross(b - a, c - a)[1] / ac**2, .24 / .72, delta=.025)

    def test_optical_centres_follow_original_exposures(self):
        rotation = np.array([[0, -1, 0], [1, 0, 0], [0, 0, 1]])
        pose = geo.Solution(None, None, rotation, np.array([[1], [2], [3]]),
                            np.eye(3), np.array([[-3], [0], [1]]), None)
        for order in ((0, 2, 1), (0, 1, 2), (1, 2, 0)):
            centres = np.array(geo.camera_centres(pose, order)).reshape(3, 3)
            np.testing.assert_array_equal(centres[list(order)], [[0, 0, 0], [-2, 1, -3], [3, 0, -1]])

    def test_worker_end_to_end_and_unit_depth(self):
        process = run(self.frames)
        self.assertEqual(process.returncode, 0)
        self.assertEqual(process.stderr, b"")
        self.assertLess(len(process.stdout), 1024 * 1024)
        result = json.loads(process.stdout)
        self.assertEqual(result["status"], "ready")
        self.assertEqual(len(result["cameras"]), 9)
        # This fixed four-depth fixture yields 306 sparse tracks with the
        # pinned dependencies. Exercise the optional stage in the real CLI.
        self.assertGreater(len(result["points"]), 500)
        self.assertLessEqual(len(result["points"]), geo.MAX_POINTS)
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

    def test_details_use_corresponding_depth_and_reject_occlusion(self):
        # Check only the additional samples. Assign the expected depth by the
        # physical mark in the first image, never by the closest depth value.
        photos = list(geo.frames(io.BytesIO(packet(self.frames))))
        images = [photos[n] for n in (0, 2, 1)]
        k = geo.camera(np.array([1600, 900]))
        marks = np.array([(x + 32.5, y + 32.5, z) for x, y, z, _ in targets()])
        centres = (marks[:, :2] + .5) / 2.4 - .5
        depths = marks[:, 2] / .72
        r = np.eye(3)
        t = np.array([[-1.], [0.], [0.]])
        tv = t * .33 / .72
        anchors = np.array([centres + offset[:2, 0] * k[0, 0] / depths[:, None]
                            for offset in (0*t, t, tv)])
        for occluded in (False, True):
            if occluded:
                images[2][:, :1920] = 159
            extra = geo.details(images, anchors, depths, k, r, t, r, tv)
            self.assertGreater(len(extra), 300)
            self.assertLessEqual(len(extra) + len(depths), geo.MAX_POINTS)
            xyz = np.asarray(extra)[:, :3]
            uv, _ = geo.project(xyz, k, r, 0*t)
            nearest = np.argmin(((uv[:, None] - centres[None]) ** 2).sum(axis=2), axis=1)
            expected = marks[nearest, 2]
            self.assertEqual(set(expected), {7.5, 9., 12., 17.})
            error = abs(xyz[:, 2] * .72 - expected)
            self.assertLess(np.median(error), .04)
            self.assertLess(np.quantile(error, .99), .15)
            self.assertLess(np.mean(error > .25), .01)
            if occluded:
                third, _ = geo.project(xyz, k, r, tv)
                self.assertTrue((third[:, 0] >= 800).all())
        images[2][:] = 159
        self.assertEqual(geo.details(images, anchors, depths, k, r, t, r, tv), [])

    def test_surface_support_is_local_visible_and_perspective_correct(self):
        triangle = np.array([[222.,200.],[296.,199.],[252.,250.]])
        anchors = np.stack([triangle, triangle-12, triangle-24])
        depth = np.array([10.,10.5,11.])
        a, z = geo.surface_seeds(anchors, depth, 1600, 900)
        np.testing.assert_allclose(a[0], triangle.mean(axis=0))
        self.assertAlmostEqual(z[0], 3./sum(1./depth), places=8)
        # A nearby foreground edge, reversed face, too much unsupported
        # space or a nearly collinear set cannot initialize a depth search.
        self.assertIsNone(geo.surface_seeds(anchors, np.array([10.,10.,15.]), 1600, 900))
        for bad in (triangle[::-1], triangle*2, triangle*[1,.06]):
            broken = anchors.copy()
            broken[1] = bad
            self.assertIsNone(geo.surface_seeds(broken, depth, 1600, 900))
        self.assertIsNone(geo.surface_seeds(anchors*0+25, depth, 1600, 900))

    def test_surface_measurements_need_real_texture_in_all_views_and_obey_cap(self):
        # A 12-pixel baseline shift for a known wall. The independent camera
        # moves only five pixels. The search starts from deliberately biased
        # depth so repeating the prediction could never pass the depth check.
        rng = np.random.default_rng(349)
        wall = cv.GaussianBlur(rng.integers(0,256,(320,480),dtype=np.uint8),(3,3),.65)
        gray = [np.roll(wall,-n,axis=1) for n in (0,12,5)]
        grid = np.mgrid[52:425:44,42:276:44].reshape(2,-1).T
        anchors = np.stack([grid-[n,0] for n in (0,12,5)]).astype(float)
        k = geo.camera(np.array([480,320]))
        depths = np.full(len(grid), k[0,0]/12*1.022)
        t = np.array([[-1.],[0.],[0.]])
        args = anchors,depths,k,np.eye(3),t,np.eye(3),t*5/12
        obs, xyz = geo.surfaces(gray,*args)
        self.assertGreater(len(xyz), 40)
        np.testing.assert_allclose(xyz[:,2], k[0,0]/12, atol=.05)
        for frame, shift in zip(obs,(0,12,5)):
            self.assertEqual(len(set(map(tuple,np.floor(frame/3)))),len(xyz))
            np.testing.assert_allclose(frame,obs[0]-[shift,0],atol=.02)
        with patch.object(geo,'MAX_POINTS',len(grid)+2):
            self.assertEqual(len(geo.surfaces(gray,*args)[1]),2)
        with patch.object(geo,'MAX_POINTS',len(grid)):
            self.assertIsNone(geo.surfaces(gray,*args))
        blank = np.full_like(wall,140)
        for bad in ([wall,gray[1],blank],[blank]*3,[wall,gray[1],np.flipud(gray[2])]):
            self.assertEqual(len(geo.surfaces(bad,*args)[1]),0)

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
        with patch.object(geo, 'details', side_effect=cv.error()) as detail:
            self.assertEqual(geo.reconstruct(views, colours, size, [None]*3), cloud)
            detail.assert_called_once()
            with self.assertRaises(geo.Insufficient):
                geo.reconstruct(np.array([views[0], views[0], views[2]]), colours, size, [None]*3)
            detail.assert_called_once()

    def test_refinement_cannot_rescue_or_replace_a_better_fit(self):
        rng = np.random.default_rng(128)
        views = rng.random((3, 100, 2)) * [1600, 900]
        rgb = np.zeros((100, 3), dtype=np.uint8)
        size = np.array([1600, 900])
        first = geo.Solution(np.arange(100), np.ones((100, 3)), np.eye(3), np.zeros(3),
                             np.eye(3), np.zeros(3), np.ones(100))
        with patch.object(geo, 'solve', side_effect=[geo.Insufficient(), first]) as solve:
            with self.assertRaises(geo.Insufficient):
                geo.reconstruct(views, rgb, size)
            solve.assert_called_once()
        better = first._replace(xyz=first.xyz*2, errors=first.errors*.5)
        for candidate in (geo.Insufficient(), cv.error(), better._replace(errors=first.errors*2),
                          better._replace(indices=better.indices[:70], xyz=better.xyz[:70],
                                          errors=better.errors[:70])):
            with patch.object(geo, 'solve', side_effect=[first, candidate]):
                points = geo.reconstruct(views, rgb, size)
                self.assertEqual(len(points), 100)
                self.assertTrue(all(p[2] == 1 for p in points))
        with patch.object(geo, 'solve', side_effect=[first, better]):
            self.assertTrue(all(p[2] == 2 for p in geo.reconstruct(views, rgb, size)))

    def test_untrusted_envelope(self):
        valid = packet(self.frames)
        for bad in (b"", valid[:-1], valid + b"\x00", struct.pack(">I", geo.MAX_FRAME + 1), packet([b"x" * 100] * 3)):
            with self.assertRaises(ValueError):
                list(geo.frames(io.BytesIO(bad)))


if __name__ == "__main__":
    unittest.main()
