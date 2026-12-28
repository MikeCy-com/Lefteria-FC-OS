"""Check private geometry against three UHD renders of the bundled street.

This is synthetic three-view QA. No photos, network, DB or runtime flags.
The frames never leave memory. Only the aggregate point count is reported.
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


def capture():
    mesh = validate()
    for step in (0., 3.8, 8.5):
        pixels = draw(mesh, 3840, 'street', offset=step, samples=0)
        rgb = np.frombuffer(pixels, np.uint8).reshape((2160, 3840, 3))
        ok, jpeg = cv.imencode('.jpg', rgb[::-1, :, ::-1], [cv.IMWRITE_JPEG_QUALITY, 90])
        if not ok or not 0 < len(jpeg) <= 3 * 1024**2:
            raise ValueError('invalid synthetic frame')
        yield struct.pack('>I', len(jpeg)) + jpeg.tobytes()


def verify(executable):
    geometry = ROOT.parents[2] / 'ops' / 'fan-reconstruction' / 'geometry.py'
    result = subprocess.run([executable, '-I', '-B', str(geometry)], input=b''.join(capture()),
                            capture_output=True, timeout=120, check=True)
    data = json.loads(result.stdout)
    if result.stderr or data.get('status') != 'ready' or not 32 <= len(data.get('points', [])) <= 3200:
        raise ValueError('insufficient three-view structure from district test')
    points = np.asarray(data['points'])
    if (points.shape[1] != 6 or not np.isfinite(points).all() or np.any(points[:, 2] <= 0)
            or np.any(points[:, 3:] < 0) or np.any(points[:, 3:] > 255)):
        raise ValueError('invalid street reconstruction')
    print(f'{len(points)} points recovered from three rendered UHD views')


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--worker-python', type=Path, default=sys.executable)
    verify(parser.parse_args().worker_python)
