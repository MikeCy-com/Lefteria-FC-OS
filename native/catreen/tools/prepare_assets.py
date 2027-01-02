#!/usr/bin/env python3
"""Non-destructive Blender staging for the exact Catreen source assets.

Run:
  blender --background --python native/catreen/tools/prepare_assets.py -- \
    --body /path/realistic_female.glb --head /path/sculpt_girl.glb \
    --output /tmp/catreen-source-review.blend --report /tmp/catreen-source-review.json

This deliberately does NOT guess head alignment, retopologise, transfer weights,
or fabricate a dress. It creates a review scene with source assets isolated,
measured bounds and a camera/light setup so a human can perform and inspect
anatomical fitting before any destructive operation.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def bounds_for(objects):
    points = []
    for obj in objects:
        if obj.type != "MESH":
            continue
        points.extend(obj.matrix_world @ Vector(corner) for corner in obj.bound_box)
    if not points:
        raise RuntimeError("Imported GLB contains no mesh geometry.")
    low = [min(p[i] for p in points) for i in range(3)]
    high = [max(p[i] for p in points) for i in range(3)]
    return {"min": low, "max": high, "size": [high[i] - low[i] for i in range(3)]}


def triangles(objects):
    total = 0
    for obj in objects:
        if obj.type != "MESH":
            continue
        mesh = obj.data
        total += sum(max(0, len(poly.vertices) - 2) for poly in mesh.polygons)
    return total


def import_glb(path: Path, collection_name: str):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=str(path))
    imported = list(set(bpy.data.objects) - before)
    collection = bpy.data.collections.new(collection_name)
    bpy.context.scene.collection.children.link(collection)
    for obj in imported:
        for parent in list(obj.users_collection):
            parent.objects.unlink(obj)
        collection.objects.link(obj)
    return collection, imported


def setup_review_scene(body_objects, head_objects):
    scene = bpy.context.scene
    # Keep both originals in their original coordinate systems. Do not apply
    # guessed scale/rotation to the donor sculpt.
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 1200
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False
    scene.world.color = (0.18, 0.18, 0.18)

    # Camera frames both source assets side-by-side for an initial proportion
    # review. The review scene is diagnostic, not the final avatar composition.
    camera_data = bpy.data.cameras.new("Catreen_SourceReview_Camera")
    camera = bpy.data.objects.new("Catreen_SourceReview_Camera", camera_data)
    scene.collection.objects.link(camera)
    camera.location = (4.8, -8.5, 3.1)
    target = Vector((0.0, 0.0, 0.9))
    direction = target - camera.location
    camera.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    camera_data.lens = 48
    scene.camera = camera

    for name, location, energy, size in [
        ("Key", (2.5, -4.0, 5.5), 1800, 4.0),
        ("Fill", (-4.0, -2.0, 3.0), 950, 3.0),
        ("Rim", (1.0, 4.0, 4.5), 1400, 2.5),
    ]:
        light_data = bpy.data.lights.new(name, "AREA")
        light_data.energy = energy
        light_data.shape = "DISK"
        light_data.size = size
        light = bpy.data.objects.new(name, light_data)
        scene.collection.objects.link(light)
        light.location = location
        light.rotation_euler = (Vector((0, 0, 0.9)) - light.location).to_track_quat("-Z", "Y").to_euler()

    # Place review labels as non-rendering viewport metadata, not on the mesh.
    for obj in body_objects:
        obj["catreen_source_role"] = "original_body_source"
    for obj in head_objects:
        obj["catreen_source_role"] = "original_head_donor_static_sculpt"


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--body", required=True, type=Path)
    parser.add_argument("--head", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--report", required=True, type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])

    body_path, head_path = args.body.resolve(), args.head.resolve()
    for path in (body_path, head_path):
        if not path.is_file() or path.suffix.lower() != ".glb":
            parser.error(f"Expected an existing GLB file: {path}")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    body_collection, body_objects = import_glb(body_path, "SOURCE_BODY__DO_NOT_EDIT")
    head_collection, head_objects = import_glb(head_path, "SOURCE_HEAD__DO_NOT_EDIT")
    body_meshes = [o for o in body_objects if o.type == "MESH"]
    head_meshes = [o for o in head_objects if o.type == "MESH"]
    body_skeletons = [o for o in body_objects if o.type == "ARMATURE"]
    head_skeletons = [o for o in head_objects if o.type == "ARMATURE"]
    setup_review_scene(body_objects, head_objects)

    report = {
        "schema": 1,
        "purpose": "non_destructive_source_review_only",
        "inputs": {
            "body": {"name": body_path.name, "bytes": body_path.stat().st_size, "sha256": sha256(body_path),
                     "mesh_objects": len(body_meshes), "armatures": len(body_skeletons),
                     "triangles": triangles(body_objects), "bounds": bounds_for(body_objects)},
            "head": {"name": head_path.name, "bytes": head_path.stat().st_size, "sha256": sha256(head_path),
                     "mesh_objects": len(head_meshes), "armatures": len(head_skeletons),
                     "triangles": triangles(head_objects), "bounds": bounds_for(head_objects)},
        },
        "operations_performed": ["import exact source GLBs", "isolate source collections", "measure world bounds",
                                  "create neutral review camera and lights"],
        "operations_not_performed": ["head alignment", "mesh joining", "neck retopology", "weight transfer",
                                     "facial rigging", "dress creation", "Unity export"],
        "approval": "not_reviewed",
    }
    args.report.parent.mkdir(parents=True, exist_ok=True)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.report.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    bpy.ops.wm.save_as_mainfile(filepath=str(args.output))
    print(json.dumps(report, indent=2))


if __name__ == "__main__":
    main()
