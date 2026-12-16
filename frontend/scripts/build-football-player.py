"""Compile the shared, fully clothed footballer from pinned CC0 graphical data.

Run with Blender 4.3+: blender --background --factory-startup --python-exit-code 1 --python
frontend/scripts/build-football-player.py -- --cache /tmp/lefteria-player-assets

The upstream application is never imported. Only individually hashed graphical
data is read. Source bodies and unused texture areas are not runtime assets.
"""
from __future__ import annotations

import argparse
import base64
import hashlib
import json
import math
from pathlib import Path
import struct
import sys
import urllib.request
import zlib

import bpy
from mathutils import Vector
import numpy as np


COMMIT = "a8bc2d54ff0ac92e78ff71431b1023eda42bf482"
RAW = f"https://raw.githubusercontent.com/makehumancommunity/makehuman/{COMMIT}/"
PACK = "https://files.makehumancommunity.org/asset_packs/makehuman_system_assets/makehuman_system_assets_cc0.zip"
SOURCES = {
    "base.obj": ("makehuman/data/3dobjs/base.obj", "8e761e6624b8f54536409135d1636da63b32486a90d4897f84e121d144f6fb4c"),
    "caucasian-male-young.target": ("makehuman/data/targets/macrodetails/caucasian-male-young.target", "70e228ba7164737dae664454394536fc5935fa48d333c1a97d77e2dc6eacc5f5"),
    "universal-male-young-maxmuscle-averageweight.target": ("makehuman/data/targets/macrodetails/universal-male-young-maxmuscle-averageweight.target", "c171ff9cc95e96273beb3e3b1969a01988c2d4982ebc6fe04bf81cf72ee3b295"),
    "default.mhskel": ("makehuman/data/rigs/default.mhskel", "99f179bce0aa850b45d4191a1d0d234c5851f881c057439470ded3bddf729a24"),
    "default_weights.mhw": ("makehuman/data/rigs/default_weights.mhw", "0f3641d651ae3d00ad6b4ccee43142edb109d3bd909d27d9e4139ef1beed8625"),
    "LICENSE.ASSETS.md": ("LICENSE.ASSETS.md", "f6089cba01cb570a24712b41ab8a586ccd3cc5ef53dc266ca50b95c288956d2c"),
}
# Range offsets identify the 14 April 2024 official asset pack. Each extracted
# file is independently SHA256 verified; a changed upstream archive fails closed.
PACK_SOURCES = {
    "young_darkskinned_male_diffuse.png": ("skins/young_african_male/young_darkskinned_male_diffuse.png", 8832382, 2972845, "e3f0dbb634e4c68561338f0087f7a122444e84ec56df102212f1222aa12e4d50"),
    "young_lightskinned_male_diffuse.png": ("skins/young_caucasian_male/young_lightskinned_male_diffuse.png", 23394852, 3690012, "862a26e335e958b70534cb5f0d7c47ef30ab148a56c42b3e9da969cf76f12963"),
    "short04.obj": ("hair/short04/short04.obj", 265877789, 20042, "676964a133ee35ffcea1195382bf75542da7a298931e4001bc7b0d7b707225de"),
    "short04.mhclo": ("hair/short04/short04.mhclo", 265897913, 20793, "d60640aa4c4ffce1aa269647ba436b6ee0bb21bb948f927b84e27a48d2107157"),
    "short04_diffuse.png": ("hair/short04/short04_diffuse.png", 265918790, 2294596, "0bef7fc0e403db5a40fabb2111ebfa6f7e8158e204c6e56b8da98e9ef527846e"),
}

MATERIALS = ["skin", "hands", "jersey", "sleeves", "shorts", "socks", "hair", "boots", "trim", "eyes"]
BONES = [
    ("body", -1, (0, .925, 0)), ("head", 0, (0, .620, 0)),
    ("left-arm", 0, (-.216, .460, 0)), ("left-elbow", 2, (0, -.290, 0)), ("left-hand", 3, (0, -.270, 0)),
    ("right-arm", 0, (.216, .460, 0)), ("right-elbow", 5, (0, -.290, 0)), ("right-hand", 6, (0, -.270, 0)),
    ("left-leg", -1, (-.101, .930, 0)), ("left-knee", 8, (0, -.430, 0)), ("left-foot", 9, (0, -.420, 0)),
    ("right-leg", -1, (.101, .930, 0)), ("right-knee", 11, (0, -.430, 0)), ("right-foot", 12, (0, -.420, 0)),
]


def sha(data):
    return hashlib.sha256(data).hexdigest()


def source_file(cache, name):
    path = cache / name
    spec = SOURCES.get(name) or PACK_SOURCES[name]
    expected = spec[-1]
    if path.exists():
        data = path.read_bytes()
    elif name in SOURCES:
        data = urllib.request.urlopen(RAW + spec[0], timeout=30).read()
    else:
        entry, offset, length, _ = spec
        end = offset + 30 + len(entry.encode()) + 512 + length
        request = urllib.request.Request(PACK, headers={"Range": f"bytes={offset}-{end - 1}"})
        with urllib.request.urlopen(request, timeout=30) as response:
            if response.status != 206:
                raise RuntimeError("The source server did not honor the bounded byte range")
            packed = response.read(end - offset + 1)
        header = struct.unpack("<4s5H3I2H", packed[:30])
        if header[0] != b"PK\x03\x04":
            raise RuntimeError("Unexpected source archive header")
        start = 30 + header[-2] + header[-1]
        payload = packed[start:start + length]
        data = zlib.decompress(payload, -15) if header[3] == 8 else payload
    if sha(data) != expected:
        raise RuntimeError(f"Pinned source hash mismatch: {name}")
    if not path.exists():
        path.write_bytes(data)
    return path


def read_obj(path):
    vertices, uv, groups = [], [], {}
    group = "body"
    for line in path.read_text().splitlines():
        fields = line.split()
        if not fields:
            continue
        if fields[0] == "v":
            vertices.append(Vector(tuple(map(float, fields[1:4]))))
        elif fields[0] == "vt":
            uv.append(tuple(map(float, fields[1:3])))
        elif fields[0] == "g":
            group = fields[1]
        elif fields[0] == "f":
            face = []
            for value in fields[1:]:
                a = value.split("/")
                face.append((int(a[0]) - 1, int(a[1]) - 1 if len(a) > 1 and a[1] else 0))
            groups.setdefault(group, []).append(face)
    return vertices, uv, groups


def collapse_bone(name):
    # MakeHuman's anatomical left is positive X; the existing presentation rig's
    # left/right fields use screen-relative X. Keep that established contract.
    side = name.endswith(".L")
    if name.startswith("upperarm"):
        return 5 if side else 2
    if name.startswith("lowerarm"):
        return 6 if side else 3
    if name.startswith(("wrist", "finger", "metacarpal")):
        return 7 if side else 4
    if name.startswith("upperleg"):
        return 11 if side else 8
    if name.startswith("lowerleg"):
        return 12 if side else 9
    if name.startswith(("foot", "toe")):
        return 13 if side else 10
    if name in {"head", "jaw", "neck02", "neck03"} or name.startswith(("eye", "levator", "oculi", "orbicularis", "oris", "risorius", "special", "temporalis", "tongue")):
        return 1
    return 0


def normalized_weights(weights):
    items = sorted(weights.items(), key=lambda item: (-item[1], item[0]))[:4]
    total = sum(v for _, v in items)
    return [(k, v / total) for k, v in items] if total > 0 else [(0, 1.)]


def build(cache, out, mesh_path):
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    vertices, uv, groups = read_obj(source_file(cache, "base.obj"))
    for name, amount in [("caucasian-male-young.target", 1.), ("universal-male-young-maxmuscle-averageweight.target", .30)]:
        for line in source_file(cache, name).read_text().splitlines():
            fields = line.split()
            if fields and fields[0].isdigit():
                vertices[int(fields[0])] += Vector(tuple(map(float, fields[1:4]))) * amount
    original = [v.copy() for v in vertices]
    floor = min(vertices[i].y for f in groups["body"] for i, _ in f)
    vertices = [Vector((v.x * .1, (v.y - floor) * .1, v.z * .1)) for v in vertices]
    raw_weights = json.loads(source_file(cache, "default_weights.mhw").read_text())["weights"]
    skeleton = json.loads(source_file(cache, "default.mhskel").read_text())
    weights = [{} for _ in vertices]
    for name, entries in raw_weights.items():
        bone = collapse_bone(name)
        for index, value in entries:
            weights[index][bone] = weights[index].get(bone, 0.) + value
    weights = [normalized_weights(w) for w in weights]

    def joint(bone, key):
        ids = skeleton["joints"][skeleton["bones"][bone][key]]
        return sum((vertices[index] for index in ids), Vector()) / len(ids)

    transforms = {}
    for suffix, sign, arm, leg in [(".R", -1, 2, 8), (".L", 1, 5, 11)]:
        shoulder, elbow = joint("upperarm01" + suffix, "head"), joint("lowerarm01" + suffix, "head")
        wrist, hand = joint("wrist" + suffix, "head"), joint("wrist" + suffix, "tail")
        hip, knee = joint("upperleg01" + suffix, "head"), joint("lowerleg01" + suffix, "head")
        ankle = joint("foot" + suffix, "head")
        for index, a, b, target in [
            (arm, shoulder, elbow, (sign * .216, 1.385, 0)),
            (arm + 1, elbow, wrist, (sign * .216, 1.095, 0)),
            (arm + 2, wrist, hand, (sign * .216, .825, 0)),
            (leg, hip, knee, (sign * .101, .930, 0)),
            (leg + 1, knee, ankle, (sign * .101, .500, 0)),
        ]:
            rotation = (b - a).normalized().rotation_difference(Vector((0, -1, 0)))
            # Match the established limb lengths so existing contact poses and
            # canonical roots stay unchanged. Radius is not artificially scaled.
            target_length = .29 if index == arm else .27 if index == arm + 1 else .43 if index == leg else .42 if index == leg + 1 else (b - a).length
            transforms[index] = (a, Vector(target), rotation, target_length / (b - a).length)
        transforms[leg + 2] = (ankle, Vector((sign * .101, .08, 0)), None, 1.)

    def repose(point, influence):
        total = Vector()
        for bone, weight in influence:
            if bone in transforms:
                source, target, rotation, length_scale = transforms[bone]
                offset = point - source
                if rotation is not None:
                    offset = rotation @ offset
                    offset.y *= length_scale
                value = target + offset
            else:
                value = point
            total += value * weight
        return total

    positions = [repose(v, weights[i]) for i, v in enumerate(vertices)]
    meshes = []
    visible_skin_uv = []

    def mesh_part(name, material, points, faces, source_uv, influences, ratio=1., cloth=False):
        used = sorted({i for face in faces for i, _ in face})
        if not used:
            return None
        remap = {old: new for new, old in enumerate(used)}
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([points[i] for i in used], [], [[remap[i] for i, _ in face] for face in faces])
        mesh.update()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        layer = mesh.uv_layers.new(name="UVMap")
        for polygon, face in zip(mesh.polygons, faces):
            polygon.use_smooth = True
            values = [source_uv[j] for _, j in face]
            # Cylindrical garment UVs need one local wrap to avoid a whole-atlas
            # interpolation triangle across the seam behind the right shoulder.
            if cloth and max(v[0] for v in values) - min(v[0] for v in values) > .5:
                values = [(u + (1 if u < .5 else 0), v) for u, v in values]
            for index, value in zip(polygon.loop_indices, values):
                layer.data[index].uv = value
        for bone in range(len(BONES)):
            group = obj.vertex_groups.new(name=str(bone))
            for old in used:
                value = dict(influences[old]).get(bone, 0.)
                if value > 0:
                    group.add([remap[old]], value, "REPLACE")
        if ratio < 1:
            bpy.context.view_layer.objects.active = obj
            obj.select_set(True)
            modifier = obj.modifiers.new("Bounded game topology", "DECIMATE")
            modifier.ratio = ratio
            modifier.use_collapse_triangulate = True
            bpy.ops.object.modifier_apply(modifier=modifier.name)
            obj.select_set(False)
        meshes.append((obj, MATERIALS.index(material)))
        return obj

    def clipped_garment(name, material, points, faces, influences, low, high, ratio=1., planar=False):
        """Cut true hems through polygons; interpolate the same deformation weights."""
        output_points, output_faces, output_uv, output_weights = [], [], [], []
        welded = {}
        for face in faces:
            polygon = [(points[i].copy(), dict(influences[i])) for i, _ in face]
            for level, sign in [(low, 1), (high, -1)]:
                clipped = []
                if not polygon:
                    break
                for index, current in enumerate(polygon):
                    previous = polygon[index - 1]
                    a, b = (previous[0].y - level) * sign, (current[0].y - level) * sign
                    if (a >= 0) != (b >= 0):
                        amount = a / (a - b)
                        p = previous[0].lerp(current[0], amount)
                        w = {bone: previous[1].get(bone, 0) * (1 - amount) + current[1].get(bone, 0) * amount for bone in previous[1].keys() | current[1].keys()}
                        clipped.append((p, w))
                    if b >= 0:
                        clipped.append(current)
                polygon = clipped
            if len(polygon) < 3:
                continue
            front = sum(p.z for p, _ in polygon) >= 0
            output_face = []
            for point, values in polygon:
                weight = normalized_weights(values)
                key = (*[round(c, 6) for c in point], *[(b, round(w, 6)) for b, w in weight])
                if key not in welded:
                    welded[key] = len(output_points)
                    output_points.append(point)
                    output_weights.append(weight)
                vertex = welded[key]
                u = (.25 + point.x * .72) if front else (.75 - point.x * .72)
                if not planar:
                    u = (math.atan2(point.x, point.z) / (math.pi * 2) + .25) % 1
                v = (point.y - low) / (high - low)
                output_face.append((vertex, len(output_uv)))
                output_uv.append((u, v))
            clean = []
            for corner in output_face:
                if not clean or clean[-1][0] != corner[0]:
                    clean.append(corner)
            if len(clean) > 1 and clean[0][0] == clean[-1][0]:
                clean.pop()
            if len({index for index, _ in clean}) >= 3:
                output_faces.append(clean)
        return mesh_part(name, material, output_points, output_faces, output_uv, output_weights, ratio, not planar)

    skin_faces, hand_faces = [], []
    for face in groups["body"]:
        centre = sum((positions[i] for i, _ in face), Vector()) / len(face)
        w = {}
        for i, _ in face:
            for bone, value in weights[i]:
                w[bone] = w.get(bone, 0.) + value / len(face)
        hand = w.get(4, 0) + w.get(7, 0) > .50
        arm = sum(w.get(i, 0) for i in [2, 3, 4, 5, 6, 7]) > .45
        knee = sum(w.get(i, 0) for i in [8, 9, 11, 12]) > .65 and .405 < centre.y < .705
        head = centre.y > 1.477 and w.get(1, 0) + w.get(0, 0) > .85
        exposed_arm = arm and centre.y < 1.230
        if hand or head or exposed_arm or knee:
            (hand_faces if hand else skin_faces).append(face)
            visible_skin_uv.append([uv[j] for _, j in face])
    mesh_part("anatomical-skin", "skin", positions, skin_faces, uv, weights, .48)
    mesh_part("anatomical-hands", "hands", positions, hand_faces, uv, weights, .60)

    shirt_points = [v.copy() for v in positions]
    short_points = [v.copy() for v in positions]
    sock_points = [v.copy() for v in positions]
    for index, p in enumerate(positions):
        arm_weight = sum(w for bone, w in weights[index] if bone in [2, 3, 5, 6])
        origin_x = math.copysign(.216, p.x) if arm_weight > .5 else 0
        radial = Vector((p.x - origin_x, 0, p.z))
        if radial.length > .001:
            radial.normalize()
            fold = math.sin(p.y * 81 + p.x * 17) * .0014 + math.sin(p.y * 37 - p.z * 31) * .001
            # Keep the untucked hem outside the shorts throughout their overlap.
            # Independent folds must not make their shared source surfaces cross.
            waist_ease = .010 * max(0., min(1., (1.08 - p.y) / .10))
            shirt_points[index] += radial * (.012 + fold + waist_ease)
        leg_x = math.copysign(.101, p.x)
        radial = Vector((p.x - (leg_x if p.y < .84 else 0), 0, p.z))
        if radial.length > .001:
            radial.normalize()
            short_points[index] += radial * (.014 + math.sin(p.y * 96 + p.x * 23) * .0018)
            sock_points[index] += radial * .0025

    shirt_faces, sleeve_faces, short_faces, sock_faces = [], [], [], []
    for face in groups["helper-tights"]:
        centre = sum((positions[i] for i, _ in face), Vector()) / len(face)
        arm = sum(w for i, _ in face for bone, w in weights[i] if bone in [2, 3, 4, 5, 6, 7]) / len(face)
        if arm > .35:
            sleeve_faces.append(face)
        else:
            shirt_faces.append(face)
        if arm < .15 and abs(centre.x) < .24:
            short_faces.append(face)
    for face in groups["body"]:
        centre = sum((positions[i] for i, _ in face), Vector()) / len(face)
        if abs(centre.x) < .24 and centre.y < .55:
            sock_faces.append(face)
    clipped_garment("tailored-shirt", "jersey", shirt_points, shirt_faces, weights, .920, 1.485, planar=True)
    clipped_garment("shirt-sleeves", "sleeves", shirt_points, sleeve_faces, weights, 1.215, 1.485)
    clipped_garment("football-shorts", "shorts", short_points, short_faces, weights, .680, .975)
    clipped_garment("football-socks", "socks", sock_points, sock_faces, weights, .105, .435, .65)

    # The CC0 short haircut follows MakeHuman's own graphical binding triples.
    # These are data, not code imported from the upstream application.
    hair_vertices, hair_uv, hair_groups = read_obj(source_file(cache, "short04.obj"))
    scales = [1., 1., 1.]
    hair_bindings = []
    for line in source_file(cache, "short04.mhclo").read_text().splitlines():
        f = line.split()
        if not f or f[0].startswith("#"):
            continue
        if f[0] in ["x_scale", "y_scale", "z_scale"]:
            axis = {"x_scale": 0, "y_scale": 1, "z_scale": 2}[f[0]]
            scales[axis] = abs(original[int(f[1])][axis] - original[int(f[2])][axis]) / float(f[3])
        elif f[0].isdigit() and len(f) == 9:
            hair_bindings.append(f)
    if len(hair_bindings) != len(hair_vertices):
        raise RuntimeError("Hair binding and geometry do not match")
    for index, values in enumerate(hair_bindings):
        ids = list(map(int, values[:3]))
        factors = list(map(float, values[3:6]))
        offset = Vector([float(values[6 + axis]) * scales[axis] for axis in range(3)])
        p = sum((original[v] * weight for v, weight in zip(ids, factors)), Vector()) + offset
        hair_vertices[index] = Vector((p.x * .1, (p.y - floor) * .1, p.z * .1))
    hair_faces = [face for faces in hair_groups.values() for face in faces]
    mesh_part("short-hair", "hair", hair_vertices, hair_faces, hair_uv, [[(1, 1.)] for _ in hair_vertices], .85)

    def custom(name, material, points, faces, texcoords, bone):
        return mesh_part(name, material, points, [[(i, i) for i in face] for face in faces], texcoords, [[(bone, 1.)] for _ in points])

    def ellipsoid(name, material, centre, scale, bone, width=20, height=12):
        points, texcoords, faces = [], [], []
        for y in range(height + 1):
            theta = math.pi * y / height
            for x in range(width + 1):
                phi = math.pi * 2 * x / width
                p = Vector((math.sin(theta) * math.cos(phi), math.cos(theta), math.sin(theta) * math.sin(phi)))
                points.append(Vector(centre) + Vector((p.x * scale[0], p.y * scale[1], p.z * scale[2])))
                texcoords.append((.5 + p.x * .5, .5 + p.y * .5) if material == "eyes" else (x / width, y / height))
        for y in range(height):
            for x in range(width):
                a = y * (width + 1) + x
                faces.append([a, a + 1, a + width + 2, a + width + 1])
        return custom(name, material, points, faces, texcoords, bone)

    for suffix in ["L", "R"]:
        points = [vertices[i] for face in groups["helper-" + suffix.lower() + "-eye"] for i, _ in face]
        eye = (Vector(tuple(min(p[k] for p in points) for k in range(3))) + Vector(tuple(max(p[k] for p in points) for k in range(3)))) * .5
        ellipsoid("eye-" + suffix, "eyes", eye, (.0156, .0156, .0158), 1)

    # Original football boots: raised ankle, shaped instep, flat sole and studs.
    for sign, bone in [(-1, 10), (1, 13)]:
        rings = [(-.075, .027, -.015, .034), (-.055, .048, -.012, .049), (-.005, .057, -.008, .053), (.055, .057, -.027, .039), (.125, .051, -.039, .030), (.185, .038, -.044, .025), (.207, .008, -.047, .012)]
        points, faces, texcoords = [], [], []
        steps = 20
        for index, (z, radius, cy, ry) in enumerate(rings):
            for n in range(steps):
                angle = math.pi * 2 * n / steps
                points.append(Vector((sign * .101 + math.cos(angle) * radius, .08 + cy + math.sin(angle) * ry, z)))
                texcoords.append((n / steps, index / (len(rings) - 1)))
        for index in range(len(rings) - 1):
            for n in range(steps):
                faces.append([index * steps + n, index * steps + (n + 1) % steps, (index + 1) * steps + (n + 1) % steps, (index + 1) * steps + n])
        faces.extend([list(reversed(list(range(steps)))), list(range((len(rings) - 1) * steps, len(rings) * steps))])
        custom("boot-upper-" + str(sign), "boots", points, faces, texcoords, bone)
        ellipsoid("sole-" + str(sign), "shorts", (sign * .101, .017, .055), (.058, .009, .137), bone, 24, 8)
        for x in [-.034, .034]:
            for z in [-.027, .055, .14]:
                ellipsoid("stud", "shorts", (sign * .101 + x, .006, z), (.009, .006, .011), bone, 8, 6)
        # Laces are raised threads instead of a flat box painted on the foot.
        for row in range(5):
            z = -.006 + row * .017
            y = .112 - row * .006
            ellipsoid("lace", "trim", (sign * .101, y, z), (.027 - row * .001, .0017, .0018), bone, 10, 4)

    # A thin collar follows the actual neck rather than hiding it in a cylinder.
    collar_points, collar_faces, collar_uv = [], [], []
    for row in range(2):
        for n in range(48):
            angle = n * math.pi * 2 / 48
            collar_points.append(Vector((math.sin(angle) * (.059 + row * .004), 1.487 - row * .009, .019 + math.cos(angle) * (.054 + row * .004))))
            collar_uv.append((n / 48, row))
    for n in range(48):
        collar_faces.append([n, 48 + n, 48 + (n + 1) % 48, (n + 1) % 48])
    custom("collar", "trim", collar_points, collar_faces, collar_uv, 0)

    def emit_mesh(mesh_path):
        # Export quantized attributes. UV seams retain independent vertices, while
        # every material shares one small weighted mesh and a 14-bone skeleton.
        position_data, normal_data, uv_data, bone_data, weight_data, indices = [], [], [], [], [], []
        sections = []
        for material in range(len(MATERIALS)):
            first = len(indices)
            for obj, mat in meshes:
                if mat != material:
                    continue
                mesh = obj.data
                mesh.calc_loop_triangles()
                vertex_map = {}
                layer = mesh.uv_layers.active.data
                for triangle in mesh.loop_triangles:
                    for loop, vertex_id in zip(triangle.loops, triangle.vertices):
                        vert = mesh.vertices[vertex_id]
                        u, v = layer[loop].uv
                        # Preserve a garment wrap locally; RepeatWrapping is used
                        # for its material. Other skin maps stay in their source UV.
                        packed_uv = (int(round(u * 16384)), int(round(v * 16384)))
                        key = (vertex_id, *packed_uv)
                        if key not in vertex_map:
                            index = len(position_data) // 3
                            vertex_map[key] = index
                            position_data.extend(int(round(c * 10000)) for c in vert.co)
                            normal_data.extend(int(round(c * 32767)) for c in vert.normal.normalized())
                            uv_data.extend(packed_uv)
                            influence = normalized_weights({int(obj.vertex_groups[g.group].name): g.weight for g in vert.groups})
                            quantized = [int(round(value * 255)) for _, value in influence]
                            quantized[0] += 255 - sum(quantized)
                            bone_data.extend([bone for bone, _ in influence] + [0] * (4 - len(influence)))
                            weight_data.extend(quantized + [0] * (4 - len(influence)))
                        indices.append(vertex_map[key])
            sections.append({"material": MATERIALS[material], "start": first, "count": len(indices) - first})
        if len(position_data) // 3 >= 65536:
            raise RuntimeError("Player mesh exceeded the 16-bit vertex budget")

        def encoded(values, dtype):
            return base64.b64encode(np.array(values, dtype=dtype).tobytes()).decode()

        output = {
            "version": 1, "license": "CC0-1.0", "positionScale": 10000, "uvScale": 16384,
            "vertexCount": len(position_data) // 3, "triangleCount": len(indices) // 3,
            "bones": [{"name": name, "parent": parent, "position": position} for name, parent, position in BONES],
            "groups": sections,
            "position": encoded(position_data, "<i2"), "normal": encoded(normal_data, "<i2"),
            "uv": encoded(uv_data, "<i2"), "skinIndex": encoded(bone_data, "u1"),
            "skinWeight": encoded(weight_data, "u1"), "index": encoded(indices, "<u2"),
        }
        mesh_path.parent.mkdir(parents=True, exist_ok=True)
        mesh_path.write_text(json.dumps(output, separators=(",", ":")) + "\n")

        return output

    output = emit_mesh(mesh_path)
    for obj, material in meshes:
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)
        modifier = obj.modifiers.new("Distant footballer", "DECIMATE")
        modifier.ratio = .22 if material in [0, 1] else .35
        modifier.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=modifier.name)
        obj.select_set(False)
    low_path = mesh_path.with_name(mesh_path.stem + "-low.json")
    low_output = emit_mesh(low_path)

    # Keep photo-based detail only where the compiled footballer exposes skin.
    # This leaves no torso/genital texture data in the shipped skin atlases.
    size = 1024
    mask = np.zeros((size, size), dtype=bool)
    for face in visible_skin_uv:
        for i in range(1, len(face) - 1):
            a, b, c = [np.array(q) * (size - 1) for q in [face[0], face[i], face[i + 1]]]
            low = np.maximum(0, np.floor(np.minimum(np.minimum(a, b), c)).astype(int))
            high = np.minimum(size - 1, np.ceil(np.maximum(np.maximum(a, b), c)).astype(int))
            if np.any(high < low):
                continue
            xx, yy = np.meshgrid(np.arange(low[0], high[0] + 1), np.arange(low[1], high[1] + 1))
            edges = []
            for p, q in [(a, b), (b, c), (c, a)]:
                edges.append((xx - p[0]) * (q[1] - p[1]) - (yy - p[1]) * (q[0] - p[0]))
            inside = ((edges[0] >= -.01) & (edges[1] >= -.01) & (edges[2] >= -.01)) | ((edges[0] <= .01) & (edges[1] <= .01) & (edges[2] <= .01))
            mask[low[1]:high[1] + 1, low[0]:high[0] + 1] |= inside
    for _ in range(5):
        mask |= np.roll(mask, 1, 0) | np.roll(mask, -1, 0) | np.roll(mask, 1, 1) | np.roll(mask, -1, 1)
    for source, target in [("young_lightskinned_male_diffuse.png", "skin-light.jpg"), ("young_darkskinned_male_diffuse.png", "skin-dark.jpg")]:
        image = bpy.data.images.load(str(source_file(cache, source)), check_existing=False)
        image.scale(size, size)
        pixels = np.array(image.pixels[:], dtype=np.float32).reshape(size, size, 4)
        skin = pixels[mask].mean(axis=0)
        skin[3] = 1.
        pixels[~mask] = skin
        pixels[:, :, 3] = 1.
        image.pixels[:] = pixels.reshape(-1)
        image.file_format = "JPEG"
        image.filepath_raw = str(out / target)
        image.save()
        bpy.data.images.remove(image)
    hair_image = bpy.data.images.load(str(source_file(cache, "short04_diffuse.png")), check_existing=False)
    hair_image.scale(256, 256)
    hair_image.file_format = "PNG"
    hair_image.filepath_raw = str(out / "hair-short.png")
    hair_image.save()
    bpy.data.images.remove(hair_image)
    (out / "LICENSE-CC0.txt").write_bytes(source_file(cache, "LICENSE.ASSETS.md").read_bytes())
    manifest = {
        "sourceCommit": COMMIT, "sourcePack": PACK,
        "sourceLicense": "https://www.makehumancommunity.org/about/license.html",
        "sourceData": [{"name": name, "source": RAW + spec[0], "sha256": spec[-1]} for name, spec in SOURCES.items()] + [{"name": name, "source": PACK + "#" + spec[0], "sha256": spec[-1]} for name, spec in PACK_SOURCES.items()],
        "compiler": "Blender " + bpy.app.version_string,
        "vertices": output["vertexCount"], "triangles": output["triangleCount"], "bones": len(BONES),
        "distantVertices": low_output["vertexCount"], "distantTriangles": low_output["triangleCount"],
        "groups": output["groups"],
        "files": [{"name": path.name, "bytes": path.stat().st_size, "sha256": sha(path.read_bytes())} for path in [mesh_path, low_path]] + [{"name": name, "bytes": (out / name).stat().st_size, "sha256": sha((out / name).read_bytes())} for name in ["skin-light.jpg", "skin-dark.jpg", "hair-short.png"]],
    }
    (out / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n")
    print(json.dumps({key: manifest[key] for key in ["vertices", "triangles", "distantVertices", "distantTriangles", "bones", "groups", "files"]}, indent=2))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--cache", type=Path, required=True)
    parser.add_argument("--output", type=Path, default=Path(__file__).resolve().parents[1] / "static/football/players")
    parser.add_argument("--mesh-output", type=Path, default=Path(__file__).resolve().parents[1] / "src/lib/football/player-mesh.json")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    args.cache.mkdir(parents=True, exist_ok=True)
    args.output.mkdir(parents=True, exist_ok=True)
    build(args.cache, args.output, args.mesh_output)
