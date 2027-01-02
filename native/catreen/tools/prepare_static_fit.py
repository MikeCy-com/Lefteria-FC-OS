#!/usr/bin/env python3
"""Create a reversible static Catreen fitting study from verified source-review data.

This produces a DCC review asset, never a runtime manifest. The body is a snapshot
of the supplied animation's first frame. The donor keeps its actual geometry;
materials, garment fit, optimization and the neck junction remain review work.
No facial rig, cloth simulation, walking clip or visual approval is fabricated.
"""
from __future__ import annotations

import argparse
import importlib.util
import json
import math
import sys
from pathlib import Path

import bpy
import bmesh
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

SCALE = .060
HEAD_TRANSLATION = Vector((.007, -.035, 1.346))


def material(name, color, roughness=.5, metallic=0):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1)
    mat.use_nodes = True
    p = mat.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value = (*color, 1)
    p.inputs['Roughness'].default_value = roughness
    p.inputs['Metallic'].default_value = metallic
    p.inputs['Specular IOR Level'].default_value = .25
    return mat


def mesh_object(name, vertices, faces, collection, materials=()):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    ob = bpy.data.objects.new(name, mesh)
    collection.objects.link(ob)
    for mat in materials:
        mesh.materials.append(mat)
    for polygon in mesh.polygons:
        polygon.use_smooth = True
    return ob


def set_active(ob):
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob


def trim_below(ob, z):
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.bisect_plane(bm, geom=list(bm.verts) + list(bm.edges) + list(bm.faces),
                          dist=.00001, plane_co=(0, 0, z), plane_no=(0, 0, 1), clear_inner=True)
    bm.to_mesh(ob.data)
    bm.free()
    ob.data.update()


def components(bm):
    seen = set()
    parts = []
    for v in bm.verts:
        if v in seen:
            continue
        seen.add(v)
        pending, part = [v], []
        while pending:
            v = pending.pop()
            part.append(v)
            for edge in v.link_edges:
                w = edge.other_vert(v)
                if w not in seen:
                    seen.add(w)
                    pending.append(w)
        parts.append(part)
    return sorted(parts, key=len, reverse=True)


def donor_meshes(source, collection, mats):
    verts, faces = [], []
    for ob in source.objects:
        if ob.type != 'MESH':
            continue
        offset = len(verts)
        verts.extend(tuple(ob.matrix_world @ v.co) for v in ob.data.vertices)
        faces.extend(tuple(offset + i for i in p.vertices) for p in ob.data.polygons)
    mesh = bpy.data.meshes.new('Donor_Welded_Review_Copy')
    mesh.from_pydata(verts, [], faces)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    # The GLB splits the same sculpt at 65k-index boundaries. Weld those seams
    # before decimation; optimizing each of its 17 chunks would introduce cracks.
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.00001)
    bm.verts.index_update()
    parts = components(bm)
    summaries = []
    grouped = {key: [] for key in ('Skin', 'Hair', 'Eyes', 'Lashes')}
    for rank, part in enumerate(parts):
        low = [min(v.co[k] for v in part) for k in range(3)]
        high = [max(v.co[k] for v in part) for k in range(3)]
        # Measured component identification from the actual source front/side
        # renders and its welded topology, not a generic replacement mesh.
        is_hoodie = low[2] < -.8 and high[2] < 3.3 and high[0] - low[0] > 5
        if is_hoodie:
            label = 'Removed original donor hoodie'
        elif rank == 0 or (len(part) > 8000 and high[2] < 4.3):
            label = 'Skin'
        elif len(part) > 4000 and high[2] - low[2] < .6 and low[2] > 3.5:
            label = 'Eyes'
        elif high[2] < 4.7 and low[2] > 3.5 and len(part) < 4000:
            label = 'Lashes'
        else:
            label = 'Hair'
        if rank < 10:
            summaries.append({'rank': rank, 'vertices': len(part), 'min': low, 'max': high, 'role': label})
        if label in grouped:
            grouped[label].extend(part)
    out = []
    ratios = {'Skin': .09, 'Hair': .036, 'Eyes': .16, 'Lashes': .18}
    for label, vertices in grouped.items():
        indices = {v: i for i, v in enumerate(vertices)}
        face_set = {f for v in vertices for f in v.link_faces}
        local_faces = [tuple(indices[v] for v in f.verts) for f in face_set
                       if all(v in indices for v in f.verts)]
        ob = mesh_object('Catreen_Donor_' + label, [tuple(v.co) for v in vertices], local_faces,
                         collection, (mats[label], mats['Lips'], mats['Iris'], mats['Pupil']))
        if label == 'Skin':
            trim_below(ob, 1.30)
        for polygon in ob.data.polygons:
            c = polygon.center
            if label == 'Skin':
                # Subtle material only on the sculpt's actual lip surface.
                polygon.material_index = 0  # Lip color awaits an authored surface map.
            elif label == 'Eyes':
                ex = .473 if c.x > 0 else -.423
                radius = math.hypot(c.x-ex, c.z-3.943)
                if c.y < .01 and radius < .105:
                    polygon.material_index = 3 if radius < .045 else 2
        for v in ob.data.vertices:
            v.co = v.co * SCALE + HEAD_TRANSLATION
        set_active(ob)
        modifier = ob.modifiers.new('Review optimization — silhouette must be accepted', 'DECIMATE')
        modifier.ratio = ratios[label]
        bpy.ops.object.modifier_apply(modifier=modifier.name)
        out.append(ob)
    bm.free()
    bpy.data.meshes.remove(mesh)
    return out, summaries


def copied_body(collection):
    source = bpy.data.collections['SOURCE_BODY__DO_NOT_EDIT']
    depsgraph = bpy.context.evaluated_depsgraph_get()
    rotation = Matrix.Rotation(math.pi, 4, 'Z')
    snapshots = []
    for ob in source.objects:
        if ob.type != 'MESH':
            continue
        names = {m.name for m in ob.data.materials if m}
        if not names.intersection({'Std_Skin_Body', 'Std_Skin_Arm', 'Std_Skin_Leg', 'Std_Nails', 'High_Heels', 'Std_Skin_Head'}):
            continue
        eval_ob = ob.evaluated_get(depsgraph)
        mesh = bpy.data.meshes.new_from_object(eval_ob, preserve_all_data_layers=True, depsgraph=depsgraph)
        mesh.transform(rotation @ ob.matrix_world)
        if 'Std_Skin_Head' in names:
            # Keep only the supplied body's neck base. Its original face is
            # removed above this plane; the exact donor owns every facial surface.
            bm = bmesh.new()
            bm.from_mesh(mesh)
            bmesh.ops.bisect_plane(bm, geom=list(bm.verts)+list(bm.edges)+list(bm.faces),
                                  dist=.00001, plane_co=(0,0,1.435), plane_no=(0,0,1), clear_outer=True)
            bm.to_mesh(mesh)
            bm.free()
        copy = bpy.data.objects.new('Catreen_Body_' + ob.name, mesh)
        collection.objects.link(copy)
        snapshots.append(copy)
    if len(snapshots) != 6:
        raise RuntimeError(f'Expected five body surfaces and the preserved neck base, got {len(snapshots)}')
    return snapshots


def make_dress(body, collection, cloth, zipper):
    torso = next(ob for ob in body if any(m and m.name == 'Std_Skin_Body' for m in ob.data.materials))
    points = [v.co.copy() for v in torso.data.vertices]
    faces = [tuple(p.vertices) for p in torso.data.polygons]
    surface = BVHTree.FromPolygons(points, faces)
    center = Vector((.002, .015, 0))
    # Cross sections follow the supplied torso. The short skirt bridges the
    # thighs with opaque geometry instead of recoloring the body surface.
    levels = [.755 + i*(1.435-.755)/38 for i in range(39)] + [1.451]
    segments = 96
    vertices = []
    def radius_point(theta, z):
        direction = Vector((math.sin(theta), -math.cos(theta), 0))
        at = Vector((center.x, center.y, z))
        if z < 1.0:
            rx = .177 - (.91-z)*.025
            ry = .135 + (.91-z)*.015
            skirt = Vector((center.x+math.sin(theta)*rx, center.y-math.cos(theta)*ry, z))
            hit = surface.ray_cast(at, direction, .4)[0]
            if hit is None or z <= .83:
                return skirt
            amount = min(1, max(0, (z-.83)/.17))
            amount = amount*amount*(3-2*amount)
            return skirt.lerp(hit+direction*.007, amount)
        if z > 1.420:
            amount = min(1, (z-1.420)/.031)
            rx = .145*(1-amount) + .045*amount
            ry = .067*(1-amount) + .043*amount
            return Vector((center.x+math.sin(theta)*rx, .025+.020*amount-math.cos(theta)*ry, z-.012*(1-amount)*math.sin(theta)**2))
        if z > 1.33:
            start = surface.ray_cast(Vector((center.x, center.y, 1.33)), direction, .4)[0]
            if start is None:
                start = Vector((center.x+math.sin(theta)*.16, center.y-math.cos(theta)*.10, 1.33))
            amount = (z-1.33)/.09
            top = Vector((center.x+math.sin(theta)*.145, .025-math.cos(theta)*.067, z-.012*amount*math.sin(theta)**2))
            start += direction*.007
            start.z = z
            return start.lerp(top, amount)
        hit = surface.ray_cast(at, direction, .4)[0]
        if hit is None:
            return Vector((center.x+math.sin(theta)*.16, center.y-math.cos(theta)*.10, z))
        return hit + direction * .007
    angles = []
    stride = segments+1
    for z in levels:
        # Put the opening on a continuous mesh boundary. Deleting rectangular
        # grid cells at the neckline leaves visible staircase-shaped edges.
        half_width = .0445*min(1, max(0, (z-1.295)/.156))
        low, high = 0.0, math.pi/2
        for _ in range(16):
            middle = (low+high)/2
            if radius_point(middle,z).x-center.x < half_width:
                low = middle
            else:
                high = middle
        opening = (low+high)/2 if half_width else 0
        row_angles = [opening+j*(math.tau-2*opening)/segments for j in range(stride)]
        angles.append(row_angles)
        vertices.extend(tuple(radius_point(theta,z)) for theta in row_angles)
    faces = []
    for row in range(len(levels)-1):
        z = (levels[row]+levels[row+1])/2
        for j in range(segments):
            theta = (angles[row][j]+angles[row][j+1]+angles[row+1][j]+angles[row+1][j+1])/4
            if 1.305 < z < 1.407 and abs(math.sin(theta)) > .94:
                continue
            a = row*stride+j
            b = a+1
            faces.append((a,b,b+stride,a+stride))
    dress = mesh_object('Catreen_Black_Sleeveless_MiniDress', vertices, faces, collection, (cloth,))
    bm = bmesh.new()
    bm.from_mesh(dress.data)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.000001)
    bm.to_mesh(dress.data)
    bm.free()
    solid = dress.modifiers.new('Opaque fabric thickness', 'SOLIDIFY')
    solid.thickness = .0015
    solid.offset = 0
    set_active(dress)
    bpy.ops.object.modifier_apply(modifier=solid.name)
    # Compact athletic polo collar: narrower leaves, a defined stand and no
    # oversized lapels. Keep every piece separate for later skinning/weights.
    collar_verts, collar_faces = [], []
    for sign in (-1, 1):
        off=len(collar_verts)
        collar_verts.extend([(sign*.012,-.024,1.448),(sign*.034,.004,1.451),
                             (sign*.057,-.039,1.414),(sign*.026,-.071,1.416)])
        collar_faces.append(tuple(off+i for i in range(4)))
    collar = mesh_object('Catreen_Polo_Collar', collar_verts, collar_faces, collection, (cloth,))
    solid=collar.modifiers.new('Collar thickness','SOLIDIFY');solid.thickness=.0018
    set_active(collar);bpy.ops.object.modifier_apply(modifier=solid.name)
    # Low-profile collar stand follows the neck base; it remains separate so
    # a later deformation pass can weight it to neck/clavicle bones.
    stand_vertices, stand_faces = [], []
    stand_segments=48
    for z,rx,ry in [(1.430,.049,.043),(1.449,.046,.041)]:
        for j in range(stand_segments):
            theta=math.tau*j/stand_segments
            stand_vertices.append((center.x+math.sin(theta)*rx,.025-math.cos(theta)*ry,z))
    for j in range(stand_segments):
        a=j;b=(j+1)%stand_segments
        stand_faces.append((a,b,b+stand_segments,a+stand_segments))
    stand=mesh_object('Catreen_Collar_Stand',stand_vertices,stand_faces,collection,(cloth,))
    solid=stand.modifiers.new('Stand fabric thickness','SOLIDIFY');solid.thickness=.0015
    set_active(stand);bpy.ops.object.modifier_apply(modifier=solid.name)
    # Separate low-profile centre zipper tape, teeth and pull are inspectable.
    vertices, faces = [], []
    for index in range(96):
        z=1.145+index*.00235
        p=radius_point(0,z);p.y-=.002
        off=len(vertices)
        vertices.extend([(p.x-.0022,p.y,z-.00055),(p.x+.0022,p.y,z-.00055),
                         (p.x+.0022,p.y,z+.00055),(p.x-.0022,p.y,z+.00055)])
        faces.append(tuple(off+i for i in range(4)))
    zip_mesh=mesh_object('Catreen_Center_Zipper_Teeth',vertices,faces,collection,(zipper,))
    p=radius_point(0,1.371);p.y-=.004
    pull=mesh_object('Catreen_Zipper_Pull',[(p.x-.0018,p.y,1.369),(p.x+.0018,p.y,1.369),
                                         (p.x+.0022,p.y-.0015,1.354),(p.x-.0022,p.y-.0015,1.354)],[(0,1,2,3)],collection,(zipper,))
    return [dress, collar, stand, zip_mesh, pull]




def mask_occluded_body(body):
    """Cull only the hidden surface beneath opaque clothing on the review copy."""
    removed = 0
    for ob in body:
        names = {m.name for m in ob.data.materials if m}
        if 'Std_Skin_Body' not in names and 'Std_Skin_Leg' not in names:
            continue
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        before = len(bm.faces)
        z = 1.295 if 'Std_Skin_Body' in names else .755
        bmesh.ops.bisect_plane(bm, geom=list(bm.verts)+list(bm.edges)+list(bm.faces),
                              dist=.00001, plane_co=(0,0,z), plane_no=(0,0,1),
                              clear_inner='Std_Skin_Body' in names, clear_outer='Std_Skin_Leg' in names)
        removed += max(0, before-len(bm.faces))
        bm.to_mesh(ob.data)
        bm.free()
    return removed


def compact_candidate(body, head, dress, render_scene):
    """Keep the review export small while retaining originals in the source file."""
    def join_group(group, name):
        if len(group) == 1:
            group[0].name = name
            return group[0]
        bpy.ops.object.select_all(action='DESELECT')
        for ob in group:
            ob.select_set(True)
        bpy.context.view_layer.objects.active = group[0]
        bpy.ops.object.join()
        ob = bpy.context.view_layer.objects.active
        ob.name = name
        return ob
    body_mesh = join_group(body, 'Catreen_Exact_Body_Static_Snapshot')
    garment = join_group(dress, 'Catreen_Black_Dress_Collar_Zipper_Study')
    objects = [body_mesh, *head, garment]
    for ob in objects:
        used = sorted({poly.material_index for poly in ob.data.polygons})
        materials = [ob.data.materials[i] for i in used]
        remap = {old: new for new, old in enumerate(used)}
        indices = [remap[poly.material_index] for poly in ob.data.polygons]
        ob.data.materials.clear()
        for mat in materials:
            ob.data.materials.append(mat)
        # Clearing Blender material slots also resets polygon assignments.
        # Restore the captured indices only after the new slots exist.
        for poly, index in zip(ob.data.polygons, indices):
            poly.material_index = index
    for scene in list(bpy.data.scenes):
        if scene != render_scene:
            bpy.data.scenes.remove(scene)
    # Collections not belonging to the candidate are not needed in this export.
    for collection in list(bpy.data.collections):
        if collection.name != 'CATREEN_STATIC_FIT__NOT_APPROVED':
            bpy.data.collections.remove(collection)
    bpy.ops.outliner.orphans_purge(do_recursive=True)
    for image in bpy.data.images:
        if image.source != 'VIEWER' and max(image.size) > 2048:
            scale = 2048/max(image.size)
            image.scale(max(1, round(image.size[0]*scale)), max(1, round(image.size[1]*scale)))
            image.pack()
    return objects


def main():
    ap=argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--source-review',required=True,type=Path)
    ap.add_argument('--source-report',required=True,type=Path)
    ap.add_argument('--output-directory',required=True,type=Path)
    ap.add_argument('--render',action='store_true')
    args=ap.parse_args(sys.argv[sys.argv.index('--')+1:])
    review_inputs = [args.source_review.resolve(), args.source_report.resolve()]
    output_names = ['catreen-static-fit.blend', 'catreen-static-fit.glb', 'catreen-static-fit.json']
    if args.render:
        output_names += [f'catreen-static-fit-{view}.png' for view in ('front', 'three-quarter', 'head-close')]
    outputs = [(args.output_directory/name).resolve() for name in output_names]
    if any(output == source or (output.exists() and source.exists() and output.samefile(source))
           for output in outputs for source in review_inputs):
        ap.error('Output paths must not overwrite source-review inputs')
    source_report=json.loads(args.source_report.read_text())
    spec=importlib.util.spec_from_file_location('catreen_prepare',Path(__file__).with_name('prepare_assets.py'))
    support=importlib.util.module_from_spec(spec);spec.loader.exec_module(support)
    if any(source_report['inputs'][role]['sha256']!=sha for role,sha in support.EXPECTED_INPUTS.items()):
        raise ValueError('The source review does not identify both approved source files')
    args.output_directory.mkdir(parents=True,exist_ok=True)
    bpy.ops.wm.open_mainfile(filepath=str(args.source_review), use_scripts=False)
    bpy.context.window.scene=bpy.data.scenes['Catreen_Body_Review']
    collection=bpy.data.collections.new('CATREEN_STATIC_FIT__NOT_APPROVED')
    bpy.context.scene.collection.children.link(collection)
    body=copied_body(collection)
    scene=bpy.data.scenes.new('Catreen_Static_Fitting_Review')
    scene.collection.children.link(collection)
    bpy.context.window.scene=scene
    mats={
        'Skin':material('Catreen_Donor_Skin_Study',(.40,.23,.15),.53),
        'Lips':material('Catreen_Donor_Lips_Study',(.28,.11,.09),.4),
        'Hair':material('Catreen_Donor_Hair_Study',(.018,.007,.003),.64),
        'Eyes':material('Catreen_Donor_Eyes_Study',(.62,.65,.65),.23),
        'Iris':material('Catreen_Donor_Iris_Study',(.045,.018,.006),.26),
        'Pupil':material('Catreen_Donor_Pupil_Study',(.002,.001,.001),.2),
        'Lashes':material('Catreen_Donor_Lashes_Study',(.016,.006,.003),.6),
    }
    head, topology=donor_meshes(bpy.data.collections['SOURCE_HEAD__DO_NOT_EDIT'],collection,mats)
    cloth=material('Catreen_Matte_Black_Athletic_Fabric',(.002,.003,.004),.70)
    zipper=material('Catreen_Zipper_Graphite',(.18,.20,.22),.3,.75)
    dress=make_dress(body,collection,cloth,zipper)
    objects=body+head+dress
    for ob in objects:
        ob['catreen_review_status']='static_fitting_not_approved'
    # Review scene generated through the same bounded camera helper, then given
    # the candidate's actual forward direction and lower studio illuminance.
    render_scene,center,span=support.review_scene(collection,objects,'StaticFit')
    bpy.context.window.scene=render_scene
    render_scene.cycles.samples=32
    render_scene.render.resolution_x=900
    render_scene.render.resolution_y=1200
    render_scene.camera.data.ortho_scale=1.94
    center=Vector((.0,.03,.87))
    support.point_camera(render_scene.camera,center,5)
    for ob in render_scene.objects:
        if ob.type=='LIGHT':ob.data.energy*=.36
    render_scene.world.node_tree.nodes['Background'].inputs['Strength'].default_value=.23
    hidden_body_faces=mask_occluded_body(body)
    objects=compact_candidate(body,head,dress,render_scene)
    report={
        'schema':1,'purpose':'static_fitting_study_only','approval':'not_reviewed',
        'input_fingerprints':{role:x['sha256'] for role,x in source_report['inputs'].items()},
        'attributions':{role:x['embedded_asset_metadata'] for role,x in source_report['inputs'].items()},
        'head_alignment':{'uniform_scale':SCALE,'translation_metres':list(HEAD_TRANSLATION),
                          'basis':'Source eye line about 3.94 aligns to body eye line about 1.582 m; donor chin about 2.4 aligns to 1.490 m. Inspect front/side/neck before accepting.',
                          'nonuniform_face_deformation':False},
        'source_topology':topology,
        'triangles':support.triangles(objects),
        'mesh_objects':len(objects),'material_slots':sum(len(ob.data.materials) for ob in objects),
        'skinned_renderers':0,
        'textures':[{'name':image.name,'width':image.size[0],'height':image.size[1]} for image in bpy.data.images if image.source != 'VIEWER'],
        'meshes':[{'name':ob.name,'triangles':support.triangles([ob])} for ob in objects],
        'body_proportions':'Unchanged visible source frame-one surface; only occluded torso/upper-leg faces below opaque garment are culled on this copy.',
        'occluded_body_faces_culled':hidden_body_faces,
        'neck_junction':'The original body neck base is preserved only below 1.435 m, overlapping the donor neck start near 1.424 m. This closes the visual gap but is not a welded/deformation-verified seam.',
        'garment':'Separate opaque sleeveless mini-dress, collar and zipper meshes; static draft fit.',
        'operations_not_performed':['facial rigging','viseme creation','weight transfer','cloth simulation',
                                    'neck topology bridging','normal-map baking','Unity prefab or WebGL build','visual acceptance'],
        'limitations':['Donor material colors are a preliminary study, not realistic skin/hair textures.',
                       'Decimation is a review optimization, not accepted facial retopology.',
                       'A static frame does not demonstrate walking or fabric deformation.'],
        'renders':[],
    }
    render_scene['catreen_source_attributions']=json.dumps(report['attributions'],ensure_ascii=True)
    render_scene['catreen_approval']='not_reviewed'
    render_scene['catreen_purpose']='static_fitting_study_only'
    bpy.context.preferences.filepaths.save_version=0
    out=args.output_directory/'catreen-static-fit.blend'
    bpy.ops.wm.save_as_mainfile(filepath=str(out),compress=True)
    bpy.ops.object.select_all(action='DESELECT')
    for ob in objects:
        ob.select_set(True)
    bpy.context.view_layer.objects.active=objects[0]
    bpy.ops.export_scene.gltf(filepath=str(args.output_directory/'catreen-static-fit.glb'),
                              export_format='GLB', use_selection=True, export_animations=False, export_extras=True)
    (args.output_directory/'catreen-static-fit.json').write_text(json.dumps(report,indent=2)+'\n')
    if args.render:
        for name,position,target in [('front',(0,-5,.9),(0,.03,.87)),
                                     ('three-quarter',(2.4,-5,1.3),(0,.03,.90)),
                                     ('head-close',(.45,-3,1.67),(0,.02,1.52))]:
            camera=render_scene.camera
            camera.location=position
            camera.rotation_euler=(Vector(target)-camera.location).to_track_quat('-Z','Y').to_euler()
            camera.data.ortho_scale=.55 if name=='head-close' else 1.94
            render_scene.render.filepath=str(args.output_directory/f'catreen-static-fit-{name}.png')
            bpy.ops.render.render(write_still=True,scene=render_scene.name)
            report['renders'].append(render_scene.render.filepath)
    (args.output_directory/'catreen-static-fit.json').write_text(json.dumps(report,indent=2)+'\n')
    print(json.dumps({'triangles':report['triangles'],'output':str(out),'renders':report['renders']}))


if __name__=='__main__':
    main()
