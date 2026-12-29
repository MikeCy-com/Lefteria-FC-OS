"""Check private geometry against three UHD renders of the bundled street.

This is synthetic three-view QA. No photos, network, DB or runtime flags.
The frames never leave memory. Only aggregate quality metrics are reported.
"""
import argparse
import json
from pathlib import Path
import struct
import subprocess
import sys

import cv2 as cv
import numpy as np

from inspect_scene import ROOT, draw, validate


STEPS = (0., 3.8, 8.5)


def capture(depths):
    mesh = validate()
    for step in STEPS:
        pixels, surface = draw(mesh, 3840, 'street', offset=step, samples=0, read_depth=True)
        depths.append(surface)
        rgb = np.frombuffer(pixels, np.uint8).reshape((2160, 3840, 3))
        ok, jpeg = cv.imencode('.jpg', rgb[::-1, :, ::-1], [cv.IMWRITE_JPEG_QUALITY, 90])
        if not ok or not 0 < len(jpeg) <= 3 * 1024**2:
            raise ValueError('invalid synthetic frame')
        yield struct.pack('>I', len(jpeg)) + jpeg.tobytes()


def depth_errors(points, depths):
    # All three synthetic cameras translate to the right, with no rotation.
    # The worker may pick any ordered pair i < j. Choose one global baseline
    # for the entire result. No per-point scale fitting or discarded outliers.
    uv = points[:, :2] / points[:, 2:3] * (3840 * np.sqrt(3) / 2) + [1919.5, 1079.5]
    x, y = np.rint(uv).astype(int).T
    if np.any(x < 0) or np.any(y < 0) or np.any(x >= 3840) or np.any(y >= 2160):
        raise ValueError('a point does not project inside the reference image')
    candidates = []
    for i, j in ((0, 1), (0, 2), (1, 2)):
        measured = points[:, 2] * (STEPS[j] - STEPS[i])
        expected = depths[i][y, x]
        candidates.append(abs(measured / expected - 1))
    return min(candidates, key=np.median)


def verify(executable):
    geometry = ROOT.parents[2] / 'ops' / 'fan-reconstruction' / 'geometry.py'
    depths = []
    result = subprocess.run([executable, '-I', '-B', str(geometry)], input=b''.join(capture(depths)),
                            capture_output=True, timeout=120, check=True)
    data = json.loads(result.stdout)
    if result.stderr or data.get('status') != 'ready' or not 32 <= len(data.get('points', [])) <= 4096:
        raise ValueError('insufficient three-view structure from district test')
    points = np.asarray(data['points'])
    if (points.shape[1] != 6 or not np.isfinite(points).all() or np.any(points[:, 2] <= 0)
            or np.any(points[:, 3:] < 0) or np.any(points[:, 3:] > 255)):
        raise ValueError('invalid street reconstruction')
    error = depth_errors(points, depths)
    print(f'{len(points)} points from three rendered UHD views, '
          f'median relative depth error {np.median(error):.2%}, '
          f'within 10% of visible depth {(error <= .1).mean():.2%}')
    # Quality thresholds belong to this known camera path. They do not
    # estimate real-world accuracy or relax acceptance for private inputs.
    if len(points) < 1000 or np.median(error) > .05 or (error <= .1).mean() < .9:
        raise ValueError('street coverage or depth accuracy regressed')


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--worker-python', type=Path, default=sys.executable)
    verify(parser.parse_args().worker_python)
