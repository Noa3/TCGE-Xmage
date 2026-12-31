# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Shared Blender helpers for printing-bound card miniatures.

Conventions (see README.md):
- Metric-ish units, Z up, ground contact at z = 0, model centred on the origin.
- The model's front looks along Blender +Y. The glTF exporter turns +Y into -Z, which is the top
  edge of a card face in the client, so every miniature looks across the table at the opponent.
- One single-material object per editable piece in the .blend; the export joins evaluated copies
  by material, so the runtime GLB has one mesh surface per material.
"""
import math
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

REPO = Path(__file__).resolve().parents[3]


def reset(collection_name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0  # no .blend1 beside the tracked source
    scene = bpy.context.scene
    model = bpy.data.collections.new(collection_name)
    scene.collection.children.link(model)
    return scene, model


def material(name, base, roughness=.6, metallic=0.0, emission=None, strength=0.0, texture=None, double_sided=False):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.diffuse_color = (*base, 1)
    m.use_backface_culling = not double_sided
    nodes = m.node_tree.nodes
    p = nodes['Principled BSDF']
    p.inputs['Base Color'].default_value = (*base, 1)
    p.inputs['Roughness'].default_value = roughness
    p.inputs['Metallic'].default_value = metallic
    if emission is not None:
        p.inputs['Emission Color'].default_value = (*emission, 1)
        p.inputs['Emission Strength'].default_value = strength
    if texture is not None:
        t = nodes.new('ShaderNodeTexImage')
        t.image = texture
        m.node_tree.links.new(t.outputs['Color'], p.inputs['Base Color'])
        if emission is not None:
            m.node_tree.links.new(t.outputs['Color'], p.inputs['Emission Color'])
    return m


def mesh_object(collection, name, verts, faces, mat, smooth=False, uvs=None):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], faces)
    me.update()
    me.materials.append(mat)
    for poly in me.polygons:
        poly.use_smooth = smooth
    if uvs is not None:
        layer = me.uv_layers.new(name='UVMap')
        for poly in me.polygons:
            for li in poly.loop_indices:
                layer.data[li].uv = uvs[me.loops[li].vertex_index]
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new(name, me)
    collection.objects.link(o)
    return o


def hull_object(collection, name, points, mat, bevel=0.0):
    bm = bmesh.new()
    for p in points:
        bm.verts.new(p)
    bmesh.ops.convex_hull(bm, input=list(bm.verts))
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(1), verts=list(bm.verts), edges=list(bm.edges))
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(mat)
    o = bpy.data.objects.new(name, me)
    collection.objects.link(o)
    if bevel:
        add_bevel(o, bevel)
    return o


def add_bevel(o, width, segments=1):
    b = o.modifiers.new('Bevel', 'BEVEL')
    b.width = width
    b.segments = segments
    b.limit_method = 'ANGLE'
    b.angle_limit = math.radians(35)
    return b


def lathe(collection, name, profile, mat, sides=24, smooth=True, cap_top=True, cap_bottom=True, phase=0.0):
    """Revolve (radius, z) pairs around Z. Profile runs bottom to top."""
    verts, faces = [], []
    n = len(profile)
    for i in range(sides):
        a = phase + 2 * math.pi * i / sides
        for r, z in profile:
            verts.append((r * math.cos(a), r * math.sin(a), z))
    for i in range(sides):
        j = (i + 1) % sides
        for k in range(n - 1):
            faces.append((i * n + k, j * n + k, j * n + k + 1, i * n + k + 1))
    if cap_bottom and profile[0][0] > 1e-6:
        verts.append((0, 0, profile[0][1]))
        c = len(verts) - 1
        for i in range(sides):
            faces.append((c, ((i + 1) % sides) * n, i * n))
    if cap_top and profile[-1][0] > 1e-6:
        verts.append((0, 0, profile[-1][1]))
        c = len(verts) - 1
        for i in range(sides):
            faces.append((c, i * n + n - 1, ((i + 1) % sides) * n + n - 1))
    return mesh_object(collection, name, verts, faces, mat, smooth=smooth)


def transform(o, matrix):
    o.data.transform(matrix)
    o.data.update()


def export_by_material(model, path, root_name):
    """Join evaluated copies per material into one object each and export only those."""
    dg = bpy.context.evaluated_depsgraph_get()
    groups = {}
    for o in model.objects:
        if o.type != 'MESH':
            continue
        assert len(o.data.materials) == 1, o.name
        me = bpy.data.meshes.new_from_object(o.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
        me.transform(o.matrix_world)
        groups.setdefault(o.data.materials[0].name, []).append(me)
    export = bpy.data.collections.new('Export')
    bpy.context.scene.collection.children.link(export)
    root = bpy.data.objects.new(root_name, None)
    export.objects.link(root)
    triangles = 0
    for name, meshes in groups.items():
        bm = bmesh.new()
        for me in meshes:
            bm.from_mesh(me)
        joined = bpy.data.meshes.new(name)
        bm.to_mesh(joined)
        bm.free()
        joined.materials.append(bpy.data.materials[name])
        o = bpy.data.objects.new(name, joined)
        export.objects.link(o)
        o.parent = root
        triangles += sum(len(p.vertices) - 2 for p in joined.polygons)
    for o in bpy.context.scene.objects:
        o.select_set(o.users_collection[0] == export)
    path.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=str(path), export_format='GLB', use_selection=True,
                              export_extras=False, export_animations=False, export_apply=True)
    bpy.data.collections.remove(export)
    return triangles


def bounds(model):
    lo = Vector((1e9, 1e9, 1e9))
    hi = -lo
    for o in model.objects:
        if o.type != 'MESH':
            continue
        for v in o.data.vertices:
            p = o.matrix_world @ v.co
            lo = Vector(map(min, lo, p))
            hi = Vector(map(max, hi, p))
    return lo, hi


def studio(scene, target, out_prefix, views, size=(720, 720), world=(.10, .11, .14), ortho=None):
    """Render each named view (camera location) of the model with a simple three-light studio."""
    scene.world = bpy.data.worlds.new('Studio')
    scene.world.use_nodes = True
    bg = scene.world.node_tree.nodes['Background']
    bg.inputs[0].default_value = (*world, 1)
    bg.inputs[1].default_value = .6
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 48
    scene.cycles.use_denoising = True
    scene.cycles.device = 'CPU'
    scene.view_settings.view_transform = 'AgX'
    scene.render.resolution_x, scene.render.resolution_y = size
    scene.render.film_transparent = False
    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, 0))
    ground = bpy.context.object
    ground.name = 'Studio floor'
    ground.data.materials.append(material('Studio floor', (.05, .05, .06), roughness=.8))
    target = Vector(target)

    def aim(o, at):
        o.rotation_euler = (Vector(at) - o.location).to_track_quat('-Z', 'Y').to_euler()

    for name, loc, watts, colour in [('Key', (-2.5, 2.8, 4.0), 900, (1, .93, .85)),
                                     ('Fill', (3.0, -2.0, 2.5), 300, (.75, .82, 1)),
                                     ('Rim', (0.5, -3.5, 3.0), 400, (1, 1, 1))]:
        light = bpy.data.lights.new(name, 'AREA')
        light.energy = watts
        light.size = 2.5
        light.color = colour
        lo = bpy.data.objects.new(name, light)
        scene.collection.objects.link(lo)
        lo.location = loc
        aim(lo, target)
    cam_data = bpy.data.cameras.new('Studio camera')
    if ortho:
        cam_data.type = 'ORTHO'
        cam_data.ortho_scale = ortho
    else:
        cam_data.lens = 70
    cam = bpy.data.objects.new('Studio camera', cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    written = []
    for name, loc in views:
        cam.location = loc
        aim(cam, target)
        scene.render.filepath = f'{out_prefix}-{name}.png'
        bpy.ops.render.render(write_still=True)
        written.append(scene.render.filepath)
    return written
