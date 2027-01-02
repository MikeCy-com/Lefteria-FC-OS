#!/usr/bin/env python3
"""Import the exact Catreen inputs into independent, non-destructive Blender review scenes.

Use Blender's --python-exit-code 1 so an import/script failure is not reported as
successful by the shell. This operation does not align or join the source assets.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import struct
import sys
from pathlib import Path

import bpy
from mathutils import Vector


EXPECTED_INPUTS = {
    "body": "a8179e2c23d579c718ef49e220a4be29ae3e9062f2328a1d1e79d2fc6358822b",
    "head": "83c31aaa7929e73e95a0d8851ef3c0f07d7458eccf65a688d63ec519ae13a308",
}


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def asset_metadata(path: Path) -> dict:
    with path.open("rb") as stream:
        magic, version, length = struct.unpack("<III", stream.read(12))
        chunk_size, chunk_type = struct.unpack("<II", stream.read(8))
        if magic != 0x46546C67 or version != 2 or chunk_type != 0x4E4F534A:
            raise ValueError(f"Expected a GLB 2.0 JSON first chunk: {path.name}")
        if length != path.stat().st_size or chunk_size > length - 20:
            raise ValueError(f"Invalid GLB length: {path.name}")
        document = json.loads(stream.read(chunk_size))
    return document.get("asset", {})


def bounds_for(objects):
    points = []
    for obj in objects:
        if obj.type == "MESH":
            points.extend(obj.matrix_world @ Vector(corner) for corner in obj.bound_box)
    if not points:
        raise RuntimeError("Imported GLB contains no mesh geometry.")
    low = [min(p[i] for p in points) for i in range(3)]
    high = [max(p[i] for p in points) for i in range(3)]
    return {"min": low, "max": high, "size": [high[i] - low[i] for i in range(3)]}


def triangles(objects):
    return sum(max(0, len(poly.vertices) - 2)
               for obj in objects if obj.type == "MESH" for poly in obj.data.polygons)


def import_glb(path: Path, collection_name: str):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=str(path))
    imported = sorted(set(bpy.data.objects) - before, key=lambda obj: obj.name)
    # The glTF importer creates viewport-only bone shapes. Moving them out of
    # its hidden collection would expose giant helper spheres in review renders.
    helpers = {bone.custom_shape for obj in imported if obj.type == "ARMATURE"
               for bone in obj.pose.bones if bone.custom_shape}
    imported = [obj for obj in imported if obj not in helpers]
    collection = bpy.data.collections.new(collection_name)
    bpy.context.scene.collection.children.link(collection)
    for obj in imported:
        for parent in list(obj.users_collection):
            parent.objects.unlink(obj)
        collection.objects.link(obj)
    bpy.context.view_layer.update()
    return collection, imported


def point_camera(camera, center, distance, side=False, front_sign=-1):
    camera.location = center + Vector((distance, 0, 0) if side else (0, front_sign * distance, 0))
    camera.rotation_euler = (center - camera.location).to_track_quat("-Z", "Y").to_euler()


def review_scene(collection, objects, role):
    """One original per scene: framing uses its bounds; source transforms stay untouched."""
    scene = bpy.data.scenes.new(f"Catreen_{role}_Review")
    scene.collection.children.link(collection)
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = False
    scene.render.resolution_x = 800
    scene.render.resolution_y = 1000
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False
    scene.world = bpy.data.worlds.new(f"Catreen_{role}_World")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes["Background"].inputs["Color"].default_value = (.14, .14, .14, 1)
    scene.world.node_tree.nodes["Background"].inputs["Strength"].default_value = .35
    scene.view_settings.view_transform = "AgX"

    bounds = bounds_for(objects)
    center = (Vector(bounds["min"]) + Vector(bounds["max"])) / 2
    span = max(bounds["size"])
    camera_data = bpy.data.cameras.new(f"Catreen_{role}_Camera")
    camera_data.type = "ORTHO"
    # The width of a T-pose can exceed its height. Orthographic scale is height.
    camera_data.ortho_scale = max(bounds["size"][2], bounds["size"][0] / .8) * 1.16
    camera_data.clip_start = max(.0001, span / 10000)
    camera_data.clip_end = span * 30
    camera = bpy.data.objects.new(camera_data.name, camera_data)
    scene.collection.objects.link(camera)
    front_sign = 1 if role == "Body" else -1
    point_camera(camera, center, span * 3, front_sign=front_sign)
    scene.camera = camera
    for name, offset, energy, size in (
        ("Key", (1.3, -1.6, 1.8), 500, 1.2),
        ("Fill", (-1.6, -1, .6), 220, 1.4),
        ("Rim", (.3, 1.5, 1.2), 650, .8),
    ):
        light_data = bpy.data.lights.new(f"Catreen_{role}_{name}", "AREA")
        light_data.energy = energy * span * span
        light_data.shape = "DISK"
        light_data.size = size * span
        light = bpy.data.objects.new(light_data.name, light_data)
        scene.collection.objects.link(light)
        light.location = center + Vector((offset[0], offset[1] * -front_sign, offset[2])) * span
        light.rotation_euler = (center - light.location).to_track_quat("-Z", "Y").to_euler()
    return scene, center, span


def source_report(path, objects, fingerprint):
    meshes = [obj for obj in objects if obj.type == "MESH"]
    armatures = [obj for obj in objects if obj.type == "ARMATURE"]
    return {
        "name": path.name, "bytes": path.stat().st_size, "sha256": fingerprint,
        "embedded_asset_metadata": asset_metadata(path),
        "mesh_objects": len(meshes), "armatures": len(armatures),
        "triangles": triangles(objects), "bounds": bounds_for(objects),
        "meshes": [{"name": obj.name, "triangles": triangles([obj]), "bounds": bounds_for([obj]),
                    "materials": [mat.name if mat else None for mat in obj.data.materials],
                    "shape_keys": [key.name for key in obj.data.shape_keys.key_blocks]
                    if obj.data.shape_keys else [],
                    "vertex_groups": len(obj.vertex_groups)} for obj in meshes],
        "skeletons": [{"name": obj.name, "bones": [bone.name for bone in obj.data.bones]}
                      for obj in armatures],
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--body", required=True, type=Path)
    parser.add_argument("--head", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--report", required=True, type=Path)
    parser.add_argument("--render-directory", type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])

    body_path, head_path = args.body.resolve(), args.head.resolve()
    outputs = [args.output.resolve(), args.report.resolve()]
    if args.render_directory:
        outputs.extend((args.render_directory/f"source-{role}-{view}.png").resolve()
                       for role in ("body", "head") for view in ("front", "side"))
    if any(output == source or (output.exists() and source.exists() and output.samefile(source))
           for output in outputs for source in (body_path, head_path)):
        parser.error("Outputs must not overwrite original inputs")
    fingerprints = {}
    for role, path in (("body", body_path), ("head", head_path)):
        if not path.is_file() or path.suffix.lower() != ".glb":
            parser.error(f"Expected an existing GLB file: {path}")
        fingerprints[role] = sha256(path)
        if fingerprints[role] != EXPECTED_INPUTS[role]:
            parser.error(f"{role} source does not match the approved input fingerprint")
    if args.output.suffix.lower() != ".blend" or args.report.suffix.lower() != ".json":
        parser.error("Use a .blend output and .json report")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    archive_scene = bpy.context.scene
    archive_scene.name = "Catreen_Original_Source_Archive"
    body_collection, body_objects = import_glb(body_path, "SOURCE_BODY__DO_NOT_EDIT")
    head_collection, head_objects = import_glb(head_path, "SOURCE_HEAD__DO_NOT_EDIT")
    for role, objects in (("original_body_source", body_objects),
                          ("original_head_donor_static_sculpt", head_objects)):
        for obj in objects:
            obj["catreen_source_role"] = role
    body_scene = review_scene(body_collection, body_objects, "Body")
    head_scene = review_scene(head_collection, head_objects, "Head")
    report = {
        "schema": 2, "purpose": "non_destructive_source_review_only",
        "inputs": {"body": source_report(body_path, body_objects, fingerprints["body"]),
                   "head": source_report(head_path, head_objects, fingerprints["head"])},
        "operations_performed": ["verify exact source fingerprints", "import source GLBs",
                                 "isolate source collections", "measure world bounds",
                                 "preserve source attribution", "frame separate original-source review scenes"],
        "operations_not_performed": ["head alignment", "mesh joining", "neck retopology", "weight transfer",
                                     "facial rigging", "dress creation", "Unity export"],
        "rendered_views": [], "approval": "not_reviewed",
    }
    args.report.parent.mkdir(parents=True, exist_ok=True)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    bpy.context.window.scene = body_scene[0]
    bpy.ops.wm.save_as_mainfile(filepath=str(args.output), compress=True)
    args.report.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    if args.render_directory:
        args.render_directory.mkdir(parents=True, exist_ok=True)
        for role, (scene, center, span) in (("body", body_scene), ("head", head_scene)):
            for side in (False, True):
                point_camera(scene.camera, center, span * 3, side, front_sign=1 if role == "body" else -1)
                view = "side" if side else "front"
                scene.render.filepath = str(args.render_directory / f"source-{role}-{view}.png")
                bpy.ops.render.render(write_still=True, scene=scene.name)
                report["rendered_views"].append({"source": role, "view": view,
                                                 "path": scene.render.filepath})
            point_camera(scene.camera, center, span * 3, front_sign=1 if role == "body" else -1)
    args.report.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"output": str(args.output), "report": str(args.report),
                      "body_triangles": report["inputs"]["body"]["triangles"],
                      "head_triangles": report["inputs"]["head"]["triangles"],
                      "rendered_views": report["rendered_views"]}, indent=2))


if __name__ == "__main__":
    main()
