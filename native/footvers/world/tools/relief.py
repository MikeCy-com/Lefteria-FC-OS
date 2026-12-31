"""Offline light visibility for the opaque FVW mesh. No runtime depth texture.

Shear each metre-space triangle parallel to a light ray, rasterize its height
and test visibility at each vertex. A vertical wall has area in this frame.
The highest intersection wins, so a canopy can shade seats on the other side
of an aisle without making the whole stand one solid block.
"""
import numpy as np


SUN = (-1.76, .64)


def height_buffer(triangles, width):
    """Rasterize XY pixel centres into a bounded square orthographic depth map."""
    result = np.full((width, width), -np.inf, np.float32)
    a, b, c = triangles.transpose(1, 0, 2)
    u, v = b-a, c-a
    area = u[:, 0]*v[:, 1] - u[:, 1]*v[:, 0]
    starts = np.maximum(0, np.ceil(triangles[:, :, :2].min(axis=1)).astype(int))
    ends = np.minimum(width-1, np.floor(triangles[:, :, :2].max(axis=1)).astype(int))
    valid = (starts <= ends).all(axis=1) & (np.abs(area) > 1e-6)
    # Bucket by bounding box to vectorize the thousands of small repeated
    # seat backs, while keeping large roofs out of those same batches.
    extent = np.maximum(1, ends-starts+1)
    buckets = np.ceil(np.log2(extent)).astype(int)
    key = buckets[:, 0]*32 + buckets[:, 1]
    for group in np.unique(key[valid]):
        indices = np.flatnonzero(valid & (key == group))
        w, h = extent[indices].max(axis=0)
        step = max(1, 196608 // (w*h))
        y, x = np.indices((h, w), dtype=np.int32).reshape(2, 1, -1)
        for start in range(0, len(indices), step):
            ix = indices[start:start+step]
            px = starts[ix, 0:1]+x
            py = starts[ix, 1:]+y
            dx, dy = px.astype('f4')-a[ix, 0:1], py.astype('f4')-a[ix, 1:2]
            s = (dx*v[ix, 1:2]-dy*v[ix, 0:1])/area[ix, None]
            t = (dy*u[ix, 0:1]-dx*u[ix, 1:2])/area[ix, None]
            inside = ((s >= -1e-5) & (t >= -1e-5) & (s+t <= 1.00001)
                      & (px < width) & (py < width))
            z = a[ix, 2:]+s*u[ix, 2:]+t*v[ix, 2:]
            np.maximum.at(result, (py[inside], px[inside]), z[inside])
    return result


def obscured(faces, shear, width, span, local=False):
    """Fraction of neighbouring rays intercepted above each vertex."""
    pixels = faces.copy()
    pixels[:, :, :2] += pixels[:, :, 2:]*np.asarray(shear, dtype='f4')
    pixels[:, :, :2] *= width/span
    pixels[:, :, :2] += width/2
    height = height_buffer(pixels, width)
    xy = np.floor(pixels[:, :, :2]).astype(int)
    amount = np.zeros_like(faces[:, :, 2])
    # Bias above the receiver to suppress self-shadow at a shared edge.
    bias = max(.26, .97*span/width)
    for i, j in ((0,0), (1,0), (0,1), (1,1)):
        x, y = xy[:, :, 0]+i, xy[:, :, 1]+j
        z = height[y.clip(0,width-1), x.clip(0,width-1)]
        diff = z-faces[:, :, 2]
        covered = (diff > bias) & (x >= 0) & (y >= 0) & (x < width) & (y < width)
        # Occlusion from the open sky has a shorter reach than direct sun.
        amount += .25*covered*(np.clip(1.-diff/28., 0., 1.) if local else 1.)
    return amount


def shade(payload):
    vertex = np.dtype([('pos', '<f4', (3,)), ('rgba', 'u1', (4,))])
    data = np.frombuffer(payload, dtype=vertex).reshape(-1, 3)
    # Horizontal ground receivers use high-resolution atlas silhouettes.
    selected = data['pos'][:, :, 2].max(axis=1) > .76
    faces = data['pos'][selected]
    rgba = data['rgba'][selected]
    sun = obscured(faces, SUN, 5120, 1580.)
    sky = np.zeros_like(sun)
    for direction in ((1.2,0), (0,1.2), (-1.2,0), (0,-1.2)):
        sky += .25*obscured(faces, direction, 2816, 1580., local=True)
    # A little sky bounce in the shade, warmer upper surfaces in direct sun.
    contact = np.exp(-np.maximum(faces[:, :, 2], 0.)/1.45)
    light = (np.array([1.105, 1.045, .995]) - sun[:, :, None]*[.31,.22,.11]
             - sky[:, :, None]*[.25,.22,.18] - contact[:, :, None]*[.21,.17,.13])
    rgb = rgba[:, :, :3]
    # Keep neutral light sources, the surveyed-map QA canopy marker and
    # static signage at their authored colour.
    fixed = (rgb.min(axis=2) >= 235) | (rgb == [248,232,191]).all(axis=2)
    rgb[:] = np.where(fixed[:, :, None], rgb, np.clip(np.rint(rgb*light),0,255)).astype('u1')
    data['rgba'][selected] = rgba
