"""Private three-view reconstruction. Read exactly three sanitized JPEGs on stdin.

Each frame has a four-byte network-order length. Only emit a bounded JSON result.
All coordinates are relative to the first camera with a unit baseline. No camera
positions, filenames, input bytes, diagnostics or OS paths leave the process.
"""
import json
import os
import struct
import sys
from typing import NamedTuple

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
MAX_POINTS = 4096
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


def working_gray(image):
    h, w = image.shape[:2]
    scale = LONG_SIDE / max(h, w)
    size = (round(scale * w), round(scale * h))
    return cv.resize(cv.cvtColor(image, cv.COLOR_BGR2GRAY), size, interpolation=cv.INTER_AREA)


def sample_rgb(image, pts):
    h, w = image.shape[:2]
    scale = LONG_SIDE / max(h, w)
    xy = np.rint((pts + .5) / scale - .5).astype(int)
    return image[xy[:, 1].clip(0, h - 1), xy[:, 0].clip(0, w - 1), ::-1]


def detect(image):
    gray = working_gray(image)
    keys, desc = cv.SIFT_create(nfeatures=MAX_FEATURES, contrastThreshold=.027).detectAndCompute(gray, None)
    if desc is None or len(keys) < MIN_POINTS:
        raise Insufficient()
    pts = np.array([p.pt for p in keys[:MAX_FEATURES]], np.float64)
    rgb = sample_rgb(image, pts)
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


def follow(source, target, points, guess):
    # Nearby *measured* tracks initialize the search. Optical flow must
    # independently locate the corner and return to it in the reverse image.
    def flow(a, b, xy, initial):
        found, status, error = cv.calcOpticalFlowPyrLK(
            a, b, xy, initial.copy(), flags=cv.OPTFLOW_USE_INITIAL_FLOW,
            winSize=(15, 15), maxLevel=1, minEigThreshold=.0005,
            criteria=(cv.TERM_CRITERIA_EPS | cv.TERM_CRITERIA_COUNT, 16, .01))
        valid = ((status.ravel() != 0) & (error.ravel() < 10)
                 & (found >= 8).all(axis=1) & (found < np.array(b.shape[::-1])-8).all(axis=1))
        found[~valid] = initial[~valid]
        return found, valid

    match, forward = flow(source, target, points, guess)
    back, reverse = flow(target, source, match, points)
    return match, forward & reverse & (np.linalg.norm(back - points, axis=1) < .45)


def patches(image, points):
    # A 15-pixel flow window may straddle an occluding edge. Require matching
    # contrast in the inner 5x5 pixels, centred on the actual observation.
    offsets = np.mgrid[-2:3, -2:3].reshape(2, -1).T.astype(np.float32)
    samples = cv.remap(image, points[:, None] + offsets, None, cv.INTER_LINEAR).astype(np.float32)
    samples -= samples.mean(axis=1, keepdims=True)
    # Weak or constant patches cannot reach the correlation threshold.
    return samples / np.maximum(np.linalg.norm(samples, axis=1, keepdims=True), 25.)


def measure(gray, anchors, a, guess_b, guess_c, prediction, tolerance, room, k, r, t, rot, tv):
    """Refine the two predictions and require independent observed pixels."""
    b, valid = follow(gray[0], gray[1], a, guess_b)
    c, seen = follow(gray[0], gray[2], a, guess_c)
    # Close the triangle. Repeated windows can create a locally plausible
    # match in two frames, even when tracking in both directions.
    cross, closed = follow(gray[1], gray[2], b, c)
    valid &= seen & closed & (np.linalg.norm(cross - c, axis=1) < .6)
    reference = patches(gray[0], a)
    valid &= (reference * patches(gray[1], b)).sum(axis=1) >= .82
    valid &= (reference * patches(gray[2], c)).sum(axis=1) >= .82
    if not valid.any():
        return np.empty((3, 0, 2)), np.empty((0, 3))
    uv = np.array([a[valid], b[valid], c[valid]], dtype=np.float64)
    cloud = cv.triangulatePoints(k @ np.eye(3, 4), k @ np.column_stack((r, t)),
                                 uv[0].T, uv[1].T).T
    keep = (np.abs(cloud[:, 3]) > 1e-7) & np.isfinite(cloud).all(axis=1)
    xyz = cloud[:, :3] / np.where(keep[:, None], cloud[:, 3:], 1.)
    keep &= (np.abs(xyz).max(axis=1) < 100) & (xyz[:, 2] > .2)
    # Do not let a seed extrapolate across an occluding edge to a distant surface.
    keep &= np.abs(xyz[:, 2] / prediction[valid] - 1.) < tolerance
    rays = xyz + (r.T @ t).ravel()
    cosine = np.sum(xyz * rays, axis=1) / np.maximum(
        np.linalg.norm(xyz, axis=1) * np.linalg.norm(rays, axis=1), 1e-9)
    keep &= cosine < np.cos(np.radians(MIN_PARALLAX))
    for points, rotation, shift in zip(uv, (np.eye(3), r, rot), (np.zeros(3), t, tv)):
        reproj, z = project(xyz, k, rotation, shift)
        keep &= (z > .1) & (np.linalg.norm(reproj - points, axis=1) <= 1.)
    # Every corner must be a new observation in *each* view.
    occupied = [set(map(tuple, np.floor(frame/3).astype(int))) for frame in anchors]
    chosen = []
    for i in np.flatnonzero(keep):
        cells = [tuple(cell) for cell in np.floor(uv[:, i]/3).astype(int)]
        if any(cell in used for cell, used in zip(cells, occupied)):
            continue
        for cell, used in zip(cells, occupied):
            used.add(cell)
        chosen.append(i)
        if len(chosen) == room:
            break
    if not chosen:
        return np.empty((3, 0, 2)), np.empty((0, 3))
    return uv[:, chosen], xyz[chosen]


def surface_seeds(anchors, depth, width, height):
    """Propose image positions within short, well-supported triangles.

    A triangle is only a local search prior. Never emit a plane, interpolated
    colour or an estimated vertex without an independent three-view match.
    """
    lookup = {}
    for index, (x, y) in enumerate(np.rint(anchors[0]).astype(int)):
        if 8 <= x < width-8 and 8 <= y < height-8:
            lookup.setdefault((int(x), int(y)), index)
    if len(lookup) < 3:
        return None
    subdivision = cv.Subdiv2D((0, 0, width, height))
    subdivision.insert(list(lookup))
    faces = np.asarray(subdivision.getTriangleList()).reshape(-1, 3, 2)
    triangles = np.array([[lookup.get(tuple(xy), -1) for xy in face] for face in faces], dtype=int)
    if not len(triangles):
        return None
    triangles = triangles[(triangles >= 0).all(axis=1)]
    # Reject long spans, nearly collinear supports, reversed projections
    # and triangles crossing a foreground/background discontinuity.
    z = depth[triangles]
    valid = z.max(axis=1) < 1.12*z.min(axis=1)
    uv = anchors[:, triangles]
    edges = np.roll(uv, 1, axis=2) - uv
    area = edges[:,:,0,0]*edges[:,:,1,1] - edges[:,:,0,1]*edges[:,:,1,0]
    longest = np.linalg.norm(edges, axis=3).max(axis=2)
    valid &= ((longest <= 94) & (np.abs(area) >= 8.*longest)
              & (area*area[:1] > 0)).all(axis=0)
    if not valid.any():
        return None
    # Try larger, under-sampled patches first. Inverse depth, not depth,
    # interpolates linearly over a projected planar triangle.
    order = np.argsort(-np.abs(area[0, valid]), kind='stable')[:MAX_FEATURES]
    return uv[0, valid][order].mean(axis=1), 1./(1./z[valid][order]).mean(axis=1)


def surfaces(gray, anchors, depth, k, r, t, rot, tv):
    room = MAX_POINTS - len(depth)
    if room <= 0:
        return None
    seeds = surface_seeds(anchors, depth, *gray[0].shape[::-1])
    if seeds is None:
        return None
    a, prediction = seeds
    ray = np.column_stack((a, np.ones(len(a)))) @ np.linalg.inv(k).T
    xyz = ray * prediction[:, None]
    b, bz = project(xyz, k, r, t)
    c, cz = project(xyz, k, rot, tv)
    bounds = np.asarray(gray[0].shape[::-1])-8
    good = (bz > .1) & (cz > .1)
    for frame in (a, b, c):
        good &= ((frame >= 8) & (frame < bounds)).all(axis=1)
    if not good.any():
        return None
    positions = [np.ascontiguousarray(frame[good], dtype=np.float32) for frame in (a,b,c)]
    return measure(gray, anchors, *positions, prediction[good], .045, room, k, r, t, rot, tv)


def details(images, anchors, seed_depth, k, r, t, rot, tv):
    """Triangulate additional corners only after the independent sparse checks."""
    room = MAX_POINTS - len(seed_depth)
    if room <= 0:
        return []
    gray = [working_gray(image) for image in images]
    mask = np.zeros_like(gray[0])
    for radius, value in ((23, 255), (5, 0)):
        for centre in np.rint(anchors[0]).astype(int):
            cv.circle(mask, tuple(centre), radius, value, -1)
    mask[:8] = mask[-8:] = mask[:, :8] = mask[:, -8:] = 0
    corners = cv.goodFeaturesToTrack(gray[0], MAX_FEATURES, .006, 6, mask=mask, blockSize=5)
    cameras = k, r, t, rot, tv
    uv, xyz = np.empty((3, 0, 2)), np.empty((0, 3))
    if corners is not None and len(seed_depth) < MAX_FEATURES:
        a = corners.reshape(-1, 2)
        _, nearest = cv.batchDistance(a, anchors[0].astype(np.float32), cv.CV_32F,
                                      normType=cv.NORM_L2, K=1)
        near = nearest.ravel()
        guesses = [a + (frame[near]-anchors[0, near]).astype(np.float32) for frame in anchors[1:]]
        uv, xyz = measure(gray, anchors, a, *guesses, seed_depth[near], .12,
                           min(room, MAX_FEATURES - len(seed_depth)), *cameras)
    try:
        extra = surfaces(gray, np.concatenate((anchors, uv), axis=1),
                         np.r_[seed_depth, xyz[:, 2]], *cameras)
        if extra is not None:
            uv = np.concatenate((uv, extra[0]), axis=1)
            xyz = np.vstack((xyz, extra[1]))
    except (cv.error, np.linalg.LinAlgError):
        # A degenerate local subdivision must not discard measured corners.
        pass
    if not len(xyz):
        return []
    colours = np.median([sample_rgb(image, frame) for image, frame in zip(images, uv)],
                        axis=0).astype(np.uint8)
    return [point + colour for point, colour in zip(xyz.round(5).tolist(), colours.tolist())]


class Solution(NamedTuple):
    indices: np.ndarray
    xyz: np.ndarray
    second_r: np.ndarray
    second_t: np.ndarray
    third_r: np.ndarray
    third_t: np.ndarray
    errors: np.ndarray


def solve(ordered, k, size, method):
    a, b, c = ordered
    essential, accepted = cv.findEssentialMat(a, b, k, method=method, prob=.999, threshold=1.1, maxIters=2500)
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
    errors = np.zeros(len(xyz))
    for uv, rotation, shift in ((a, np.eye(3), np.zeros(3)), (b, r, t), (c, rot, tv)):
        reproj, z = project(xyz, k, rotation, shift)
        error = np.linalg.norm(reproj - uv[index], axis=1)
        keep &= (z > .1) & (error <= REPROJECTION_PX)
        errors += error
    if (keep.sum() < max(MIN_POINTS, .55 * len(xyz)) or keep[~fit].mean() < .55
            or not all(spread(uv[index[keep]], size) for uv in (a, b, c))):
        raise Insufficient()
    xyz = xyz[keep]
    # Reject near-flat clouds, including homographies that survived descriptor noise.
    axes = np.linalg.svd(xyz - np.median(xyz, axis=0), compute_uv=False)
    if axes[-1] < .025 * axes[0]:
        raise Insufficient()
    return Solution(index[keep], xyz, r, t, rot, tv, errors[keep])


def camera_centres(solution, order):
    # The chosen pair need not be the first two exposures. Recover the optical
    # centres in the same frame as the cloud, then undo the solver permutation.
    centres = np.empty((3, 3))
    centres[order[0]] = 0
    centres[order[1]] = (-solution.second_r.T @ solution.second_t).ravel()
    centres[order[2]] = (-solution.third_r.T @ solution.third_t).ravel()
    return centres.round(8).ravel().tolist()


def reconstruct(views, rgb, size, images=None, cameras=None):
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
    ordered = views[[i, j, other]]
    solution = solve(ordered, k, size, cv.RANSAC)
    # A small orientation error biases depth on long, repeating façades.
    # Only after the original checks pass, compare a locally optimized pose
    # on shared observations. Reject a lower error achieved by losing support.
    try:
        refined = solve(ordered, k, size, cv.USAC_MAGSAC)
        common, old, new = np.intersect1d(solution.indices, refined.indices, return_indices=True)
        if (len(common) >= .9 * len(solution.indices) and
                np.median(refined.errors[new]) < np.median(solution.errors[old])):
            solution = refined
    except (Insufficient, cv.error, np.linalg.LinAlgError):
        pass
    if cameras is not None:
        cameras.extend(camera_centres(solution, (i, j, other)))
    xyz = solution.xyz
    result = [point + colour for point, colour in
              zip(xyz.round(5).tolist(), rgb[solution.indices].tolist())]
    if images is not None and len(result) < MAX_POINTS:
        anchors = ordered[:, solution.indices]
        try:
            result.extend(details([images[n] for n in (i, j, other)], anchors, xyz[:, 2], k,
                                  solution.second_r, solution.second_t, solution.third_r, solution.third_t))
        except cv.error:
            # Optional tracking must never relax sparse acceptance or turn
            # an already valid reconstruction into a lost contribution.
            pass
    return result


def compute(images, cameras=None):
    if len(images) != 3 or len({image.shape for image in images}) != 1:
        raise Insufficient()
    h, w = images[0].shape[:2]
    size = np.rint(np.array([w, h]) * LONG_SIDE / max(w, h)).astype(int)
    views, rgb = tracks(images)
    return reconstruct(views, rgb, size, images, cameras)


def main():
    try:
        images = list(frames(sys.stdin.buffer))
        try:
            cameras = []
            result = {"status": "ready", "points": compute(images, cameras), "cameras": cameras}
        except Insufficient:
            result = {"status": "insufficient"}
        sys.stdout.write(json.dumps(result, allow_nan=False, separators=(",", ":")))
        return 0
    except Exception:
        # Never echo decoder diagnostics or inbound data to worker logs.
        return 1


if __name__ == "__main__":
    sys.exit(main())
