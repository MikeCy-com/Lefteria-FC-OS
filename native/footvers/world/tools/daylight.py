"""Orthographic sun silhouettes baked into the three independent ground surfaces.

The generated mesh is also the occluder. No depth pass, clocks, new textures
or camera state are required on the two phones. Ground, track and pitch have
different UVs, scales and receiver heights. Adjacent practice fields must
never sample the stadium shadows.
"""
import cv2 as cv
import numpy as np
from relief import SUN


def casters(payload):
    vertex = np.dtype([('pos', '<f4', (3,)), ('rgba', 'u1', (4,))])
    xyz = np.frombuffer(payload, dtype=vertex)['pos'].reshape(-1, 3, 3)
    # Reject horizontal paint and surface overlays, including white pitch lines.
    return xyz[xyz[:, :, 2].max(axis=1) > .76]


def silhouette(faces, origin, axis, span, dimensions, receiver, border):
    """Project actual metre-space triangles along the same low light direction."""
    width, height = dimensions
    pixels = np.array((width, height)) - 2*border
    local = faces[:, :, :2].astype('float64') - origin
    local += (faces[:, :, 2:] - receiver) * SUN
    matrix = np.array([axis, (-axis[1], axis[0])])
    xy = local @ matrix.T
    uv = (xy / span + .5) * pixels + border
    overlaps = ((uv.max(axis=1) >= 0) & (uv.min(axis=1) < dimensions)).all(axis=1)
    # Rasterize separately so overlapping objects form a union, never holes
    # from an even-odd polygon fill. Keep subpixel precision in the lattice.
    coverage = np.zeros((height, width), np.uint8)
    for triangle in np.rint(16*uv[overlaps]).astype('int32'):
        cv.fillConvexPoly(coverage, triangle, 255, cv.LINE_AA, shift=4)
    blur = max(.78, min(5., .21*pixels[0]/span[0]))
    return cv.GaussianBlur(coverage, (0, 0), blur).astype('float32') / 255.


def bake(atlas, faces, rect, origin, axis, span, receiver, tint, border):
    x, y, w, h = rect
    coverage = silhouette(faces, origin, axis, span, (w, h), receiver, border)
    region = atlas[y:y+h, x:x+w]
    # Cool ambient sky remains in shade. Leave a small contribution from
    # local electric lighting, especially on the track and concourse.
    for channel, loss in enumerate(tint):
        region[:, :, channel] = np.rint(region[:, :, channel] * (1.-loss*coverage)).astype('uint8')
