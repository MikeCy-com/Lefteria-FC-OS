"""Private three-view reconstruction. Read exactly three sanitized JPEGs on stdin.

Each frame has a four-byte network-order length. Only emit a bounded JSON result.
All coordinates are relative to the first camera with a unit baseline. No camera
positions, filenames, input bytes, diagnostics or OS paths leave the process.
"""
import json
import os
import struct
import sys

# Restrict codec allocation before importing OpenCV.
os.environ["OPENCV_IO_MAX_IMAGE_WIDTH"] = "3840"
os.environ["OPENCV_IO_MAX_IMAGE_HEIGHT"] = "3840"
os.environ["OPENCV_IO_MAX_IMAGE_PIXELS"] = "8294400"
os.environ["OPENCV_FOR_THREADS_NUM"] = "1"
os.environ["OPENBLAS_NUM_THREADS"] = "1"
os.environ["OMP_NUM_THREADS"] = "1"

import cv2 as cv
import numpy as np

MAX_FRAME = 3 * 1024 * 1024
MIN_POINTS = 32
MAX_FEATURES = 3200
LONG_SIDE = 1600
REPROJECTION_PX = 2.0
MIN_PARALLAX = 1.5
cv.setNumThreads(1)
cv.ocl.setUseOpenCL(False)


class Insufficient(Exception):
    """The observations cannot support dependable three-view structure."""


def frames(stream):
    for _ in range(3):
        prefix = stream.read(4)
        if len(prefix) != 4:
            raise ValueError()
        size, = struct.unpack(">I", prefix)
        if not 64 <= size <= MAX_FRAME:
            raise ValueError()
        data = stream.read(size)
        if len(data) != size or data[:2] != b"\xff\xd8" or data[-2:] != b"\xff\xd9":
            raise ValueError()
        image = cv.imdecode(np.frombuffer(data, np.uint8), cv.IMREAD_COLOR | cv.IMREAD_IGNORE_ORIENTATION)
        if image is None or image.shape[:2] not in ((2160, 3840), (3840, 2160)):
            raise ValueError()
        yield image
    if stream.read(1):
        raise ValueError()


def detect(image):
    h, w = image.shape[:2]
    # The original 4K samples supply colour. Limit the scale-space working set.
    scale = LONG_SIDE / max(h, w)
    size = (round(scale * w), round(scale * h))
    gray = cv.resize(cv.cvtColor(image, cv.COLOR_BGR2GRAY), size, interpolation=cv.INTER_AREA)
    keys, desc = cv.SIFT_create(nfeatures=MAX_FEATURES, contrastThreshold=.027).detectAndCompute(gray, None)
    if desc is None or len(keys) < MIN_POINTS:
        raise Insufficient()
    pts = np.array([p.pt for p in keys[:MAX_FEATURES]], np.float64)
    xy = np.rint((pts + .5) / scale - .5).astype(int)
    rgb = image[xy[:, 1].clip(0, h - 1), xy[:, 0].clip(0, w - 1), ::-1]
    desc = desc[:MAX_FEATURES]
    # RootSIFT, with exact bidirectional ratio tests below.
    return pts, np.sqrt(desc / np.maximum(desc.sum(axis=1, keepdims=True), 1)), rgb


def matches(a, b):
    def ratio(x, y):
        pairs = cv.BFMatcher(cv.NORM_L2).knnMatch(x, y, k=2)
        return {p.queryIdx: p.trainIdx for p, q in pairs if p.distance < .76 * q.distance}
    forward, reverse = ratio(a, b), ratio(b, a)
    return {i: j for i, j in forward.items() if reverse.get(j) == i}


def tracks(images):
    features = [detect(image) for image in images]
    a, b, c = [view[1] for view in features]
    ab, bc, ac = matches(a, b), matches(b, c), matches(a, c)
    chain = [(i, j, ac[i]) for i, j in ab.items() if i in ac and bc.get(j) == ac[i]]
    if len(chain) < MIN_POINTS:
        raise Insufficient()
    # A keypoint may have several dominant orientations. Only count its location once.
    seen, unique = set(), []
    for track in chain:
        cell = tuple(np.floor(features[0][0][track[0]] / 3).astype(int))
        if cell not in seen:
            seen.add(cell)
            unique.append(track)
    if len(unique) < MIN_POINTS:
        raise Insufficient()
    indices = np.array(unique).T
    points = np.array([f[0][idx] for f, idx in zip(features, indices)])
    colours = np.median([f[2][idx] for f, idx in zip(features, indices)], axis=0).astype(np.uint8)
    return points, colours


def camera(size):
    # Fixed-lens prior only. EXIF and GPS are not needed or retained.
    w, h = size
    f = .8660254 * max(w, h)
    return np.array([[f, 0., (w - 1) / 2], [0., f, (h - 1) / 2], [0., 0., 1.]])


def spread(uv, size):
    cells = np.floor(uv * 4 / size).astype(int)
    return (len(np.unique(cells, axis=0)) >= 5 and
            cv.contourArea(cv.convexHull(uv.astype(np.float32))) > .06 * np.prod(size))


def project(xyz, k, r, t):
    image = xyz @ r.T + t.reshape(1, 3)
    uv = image @ k.T
    return uv[:, :2] / np.maximum(uv[:, 2:], 1e-10), image[:, 2]


def reconstruct(views, rgb, size):
    cv.setRNGSeed(1305)
    k = camera(size)
    # Choose the least planar pair. The third camera must match independently
    # regardless of the order in which the user picked the three photos.
    candidates = []
    for i, j, other in ((0, 2, 1), (0, 1, 2), (1, 2, 0)):
        _, plane = cv.findHomography(views[i], views[j], cv.RANSAC, 2.3, maxIters=1400)
        if plane is not None:
            candidates.append((float(plane.mean()), i, j, other))
    if not candidates or min(candidates)[0] >= .9:
        raise Insufficient()
    _, i, j, other = min(candidates)
    a, b, c = views[[i, j, other]]
    essential, accepted = cv.findEssentialMat(a, b, k, method=cv.RANSAC, prob=.999, threshold=1.1, maxIters=2500)
    if essential is None or essential.shape != (3, 3):
        raise Insufficient()
    _, r, t, mask = cv.recoverPose(essential, a, b, k, mask=accepted)
    index = np.flatnonzero(mask.ravel())
    if len(index) < max(MIN_POINTS, .45 * len(a)):
        raise Insufficient()
    first = np.eye(3, 4)
    second = np.column_stack((r, t))
    cloud = cv.triangulatePoints(k @ first, k @ second, a[index].T, b[index].T).T
    keep = (np.abs(cloud[:, 3]) > 1e-7) & np.isfinite(cloud).all(axis=1)
    index, cloud = index[keep], cloud[keep]
    xyz = cloud[:, :3] / cloud[:, 3:]
    rays = xyz + (r.T @ t).ravel()
    cos_angle = np.sum(xyz * rays, axis=1) / np.maximum(
        np.linalg.norm(xyz, axis=1) * np.linalg.norm(rays, axis=1), 1e-9)
    keep = (cos_angle < np.cos(np.radians(MIN_PARALLAX))) & (xyz[:, 2] > .2)
    index, xyz = index[keep], xyz[keep]
    if len(index) < MIN_POINTS:
        raise Insufficient()

    # Withhold every fourth track from PnP. A spurious pose must also explain
    # observations it did not use for fitting.
    fit = np.arange(len(index)) % 4 != 0
    ok, rv, tv, inliers = cv.solvePnPRansac(xyz[fit], c[index[fit]], k, None,
        iterationsCount=200, reprojectionError=REPROJECTION_PX, confidence=.999, flags=cv.SOLVEPNP_EPNP)
    if not ok or inliers is None or len(inliers) < .55 * fit.sum():
        raise Insufficient()
    idx = np.flatnonzero(fit)[inliers.ravel()]
    rv, tv = cv.solvePnPRefineLM(xyz[idx], c[index[idx]], k, None, rv, tv)
    rot = cv.Rodrigues(rv)[0]
    centre = -rot.T @ tv
    if not (.045 < np.linalg.norm(centre) < 8 and .045 < np.linalg.norm(centre + r.T @ t) < 8):
        raise Insufficient()
    keep = np.isfinite(xyz).all(axis=1) & (np.abs(xyz).max(axis=1) < 100)
    for uv, rotation, shift in ((a, np.eye(3), np.zeros(3)), (b, r, t), (c, rot, tv)):
        reproj, z = project(xyz, k, rotation, shift)
        keep &= (z > .1) & (np.linalg.norm(reproj - uv[index], axis=1) <= REPROJECTION_PX)
    if (keep.sum() < max(MIN_POINTS, .55 * len(xyz)) or keep[~fit].mean() < .55
            or not all(spread(uv[index[keep]], size) for uv in (a, b, c))):
        raise Insufficient()
    xyz, rgb = xyz[keep], rgb[index[keep]]
    # Reject near-flat clouds, including homographies that survived descriptor noise.
    axes = np.linalg.svd(xyz - np.median(xyz, axis=0), compute_uv=False)
    if axes[-1] < .025 * axes[0]:
        raise Insufficient()
    return [point + colour for point, colour in zip(xyz.round(5).tolist(), rgb.tolist())]


def compute(images):
    if len(images) != 3 or len({image.shape for image in images}) != 1:
        raise Insufficient()
    h, w = images[0].shape[:2]
    size = np.rint(np.array([w, h]) * LONG_SIDE / max(w, h)).astype(int)
    views, rgb = tracks(images)
    return reconstruct(views, rgb, size)


def main():
    try:
        images = list(frames(sys.stdin.buffer))
        try:
            result = {"status": "ready", "points": compute(images)}
        except Insufficient:
            result = {"status": "insufficient"}
        sys.stdout.write(json.dumps(result, allow_nan=False, separators=(",", ":")))
        return 0
    except Exception:
        # Never echo decoder diagnostics or inbound data to worker logs.
        return 1


if __name__ == "__main__":
    sys.exit(main())
