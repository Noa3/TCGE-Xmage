# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Blender script of the TCGE MTG table body (run by build.sh): the pieces MtgTable3D lays round the engraved surface.

blender -b --factory-startup -P table.py -- <client dir> <work dir>

Writes Assets/MtgTable/*.glb (Godot units: metres, the plate's top at y = 0, the long side along x):
  body2   the slate plate of the two-seat table under its 22 x 14 surface, 0.7 deep, a chamfered edge
  rim     one copper moulding, 1 long along x, its inner face at z = 0, outward towards +z; stretched per edge
  corner  a slate block with a copper band; a lamp stands on its top at y = 0.42
  lamp    the cairn lamp: three cut slate drums, a copper bowl, a warm glass light, standing upright on its origin
  basin   the basin in the middle: a copper lip and a dark honed dish, never more than 0.014 above the plate
  ground  dark rock ground round the table, 0.78 below the plate, with boulders only beyond 19 m
Materials use the slate and basalt of Assets/Environment/Stone at 1024 px, so the table and the menu are the same stone.
"""
import bpy, bmesh, math, os, random, sys

argv = sys.argv[sys.argv.index('--') + 1:]
CLIENT, WORK = argv[0], argv[1]
OUT = CLIENT + '/Assets/MtgTable/'
STONE = CLIENT + '/Assets/Environment/Stone/'
os.makedirs(OUT, exist_ok=True); os.makedirs(WORK + '/tex', exist_ok=True)


def small(name):
    """A 1024 px copy of a stone texture, so the models stay small."""
    target = f'{WORK}/tex/{name}'
    if not os.path.exists(target):
        img = bpy.data.images.load(STONE + name); img.scale(1024, 1024); img.filepath_raw = target; img.file_format = 'PNG'; img.save()
        bpy.data.images.remove(img)
    return target


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def material(name, color=(.5, .5, .5), rough=.6, metal=0., albedo=None, normal=None, scale=1., emit=None, strength=0., tint=None):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; p = nt.nodes['Principled BSDF']
    p.inputs['Roughness'].default_value = rough; p.inputs['Metallic'].default_value = metal
    p.inputs['Base Color'].default_value = (*color, 1)
    if albedo or normal:
        uv = nt.nodes.new('ShaderNodeUVMap'); mp = nt.nodes.new('ShaderNodeMapping'); mp.inputs['Scale'].default_value = (scale, scale, 1)
        nt.links.new(uv.outputs['UV'], mp.inputs['Vector'])
    if albedo:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(small(albedo)); nt.links.new(mp.outputs['Vector'], t.inputs['Vector'])
        if tint:
            mix = nt.nodes.new('ShaderNodeMix'); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'; mix.inputs['Factor'].default_value = 1
            nt.links.new(t.outputs['Color'], mix.inputs['A']); mix.inputs['B'].default_value = (*tint, 1)
            nt.links.new(mix.outputs['Result'], p.inputs['Base Color'])
        else:
            nt.links.new(t.outputs['Color'], p.inputs['Base Color'])
    if normal:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(small(normal)); t.image.colorspace_settings.name = 'Non-Color'
        nt.links.new(mp.outputs['Vector'], t.inputs['Vector'])
        n = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(t.outputs['Color'], n.inputs['Color']); nt.links.new(n.outputs['Normal'], p.inputs['Normal'])
    if emit:
        p.inputs['Emission Color'].default_value = (*emit, 1); p.inputs['Emission Strength'].default_value = strength
    return m


def slate(scale=1.):
    return material('slate', albedo='slate-albedo.png', normal='slate-normal.png', rough=.62, scale=scale, tint=(.55, .74, .74))


def copper():
    return material('copper', color=(.78, .47, .30), rough=.32, metal=1.)


def finish(obj, smooth=True, angle=40):
    bpy.context.view_layer.objects.active = obj; obj.select_set(True)
    if smooth:
        bpy.ops.object.shade_smooth_by_angle(angle=math.radians(angle))
    return obj


def cube_uv(obj, size=1.):
    bpy.context.view_layer.objects.active = obj; bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.cube_project(cube_size=size); bpy.ops.object.mode_set(mode='OBJECT')


def box(name, sx, sy, sz, at, mat, bevel=0., segments=3):
    """sx along x, sy along y (Godot -z), sz height; at is the centre (Blender coordinates)."""
    bpy.ops.mesh.primitive_cube_add(size=1, location=at); o = bpy.context.object; o.name = name; o.scale = (sx, sy, sz)
    bpy.ops.object.transform_apply(scale=True)
    if bevel:
        b = o.modifiers.new('bevel', 'BEVEL'); b.width = bevel; b.segments = segments; b.limit_method = 'ANGLE'
        bpy.ops.object.modifier_apply(modifier='bevel')
    o.data.materials.append(mat); return o


def cylinder(name, radius, depth, z, mat, vertices=48, bevel=0.):
    bpy.ops.mesh.primitive_cylinder_add(vertices=vertices, radius=radius, depth=depth, location=(0, 0, z + depth / 2)); o = bpy.context.object
    o.name = name
    if bevel:
        b = o.modifiers.new('bevel', 'BEVEL'); b.width = bevel; b.segments = 3; b.limit_method = 'ANGLE'
        bpy.ops.object.modifier_apply(modifier='bevel')
    o.data.materials.append(mat); return finish(o)


def export(name, objects):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects: o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.gltf(filepath=OUT + name + '.glb', export_format='GLB', use_selection=True, export_apply=True,
                              export_image_format='JPEG', export_jpeg_quality=90)
    print('EXPORTED', name)


# ---- body2: the plate of the two-seat table -------------------------------------------------------------------------
reset()
body = box('Body2', 22.9, 14.7, .7, (0, 0, -.355), slate(.18), bevel=.06)
cube_uv(body, 4); export('body2', [finish(body, angle=30)])

# ---- rim: one copper moulding, profile in the (y, z) plane of Blender = (z, y) of Godot --------------------------------
reset()
profile = [(0.00, -.30), (0.00, .045), (.035, .085), (.08, .10), (.12, .085), (.15, .05), (.19, .05), (.22, .13), (.27, .16),
           (.36, .16), (.40, .13), (.42, .06), (.44, -.02), (.47, -.10), (.47, -.42), (0.00, -.42)]
mesh = bpy.data.meshes.new('rim'); bm = bmesh.new()
ring = []
for x in (-.5, .5):
    ring.append([bm.verts.new((x, -y, z)) for y, z in profile])   # outward is Godot +z = Blender -y
n = len(profile)
for i in range(n):
    j = (i + 1) % n
    bm.faces.new((ring[0][i], ring[0][j], ring[1][j], ring[1][i]))
bm.faces.new(list(reversed(ring[0]))); bm.faces.new(ring[1])
bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(mesh); bm.free()
rim = bpy.data.objects.new('Rim', mesh); bpy.context.collection.objects.link(rim); rim.data.materials.append(copper())
cube_uv(rim, .5); export('rim', [finish(rim, angle=35)])

# ---- corner: slate block with a copper band ---------------------------------------------------------------------------
reset()
block = box('Block', 1.3, 1.3, 1.12, (0, 0, -.14), slate(.5), bevel=.07)
band = box('Band', 1.36, 1.36, .09, (0, 0, .33), copper(), bevel=.025)
cap = box('Cap', 1.12, 1.12, .07, (0, 0, .41), slate(.5), bevel=.03)
for o in (block, band, cap): cube_uv(o, 1.2)
export('corner', [finish(block, angle=30), finish(band), finish(cap, angle=30)])

# ---- lamp: three cut drums, bowl, glass -------------------------------------------------------------------------------
reset()
stone = slate(.9); metal = copper()
glass = material('glass', color=(1, .74, .48), rough=.15, emit=(1, .70, .44), strength=6.)
parts = [cylinder('Drum0', .27, .20, 0, stone, 10, .03), cylinder('Drum1', .19, .44, .20, stone, 10, .025),
         cylinder('Drum2', .25, .09, .64, stone, 10, .02)]
bpy.ops.mesh.primitive_uv_sphere_add(segments=40, ring_count=20, radius=.23, location=(0, 0, .85)); bowl = bpy.context.object; bowl.name = 'Bowl'
for v in bowl.data.vertices:
    if v.co.z > 0: v.co.z = 0
    v.co.z *= .7
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.mesh.remove_doubles(threshold=.002); bpy.ops.object.mode_set(mode='OBJECT')
s = bowl.modifiers.new('solid', 'SOLIDIFY'); s.thickness = .025; bpy.ops.object.modifier_apply(modifier='solid')
bowl.data.materials.append(metal); parts.append(finish(bowl))
bpy.ops.mesh.primitive_uv_sphere_add(segments=32, ring_count=16, radius=.14, location=(0, 0, .88)); light = bpy.context.object; light.name = 'Glass'
light.data.materials.append(glass); parts.append(finish(light))
bpy.ops.mesh.primitive_torus_add(major_radius=.235, minor_radius=.018, location=(0, 0, .85)); lip = bpy.context.object; lip.name = 'Lip'
lip.data.materials.append(metal); parts.append(finish(lip))
for o in parts[:3]: cube_uv(o, .6)
export('lamp', parts)

# ---- basin: copper lip and a honed dish -------------------------------------------------------------------------------
reset()
dish_mat = material('dish', albedo='slate-albedo.png', normal='slate-normal.png', rough=.18, scale=.6, tint=(.16, .24, .26))
bpy.ops.mesh.primitive_circle_add(vertices=96, radius=.92, fill_type='NGON', location=(0, 0, .003)); dish = bpy.context.object; dish.name = 'Dish'
dish.data.materials.append(dish_mat); cube_uv(dish, 2)
bpy.ops.mesh.primitive_torus_add(major_radius=.99, minor_radius=.075, major_segments=128, minor_segments=12, location=(0, 0, 0)); lip = bpy.context.object
lip.name = 'Lip'
for v in lip.data.vertices: v.co.z = max(-.02, v.co.z * .18) + .001
lip.data.materials.append(copper())
bpy.ops.mesh.primitive_torus_add(major_radius=.70, minor_radius=.012, major_segments=96, minor_segments=8, location=(0, 0, .004)); inner = bpy.context.object
inner.name = 'Inner'; inner.data.materials.append(copper())
for v in inner.data.vertices: v.co.z = .004 + max(0, v.co.z) * .4
export('basin', [finish(dish), finish(lip), finish(inner)])

# ---- ground: dark rock round the table -------------------------------------------------------------------------------
reset()
rock = material('rock', albedo='basalt-albedo.png', normal='basalt-normal.png', rough=.92, scale=14, tint=(.13, .15, .16))
bpy.ops.mesh.primitive_grid_add(x_subdivisions=160, y_subdivisions=160, size=130, location=(0, 0, -.78)); ground = bpy.context.object; ground.name = 'Ground'
rnd = random.Random(3)
noise = bpy.data.textures.new('rock', 'CLOUDS'); noise.noise_scale = 3.2; noise.noise_depth = 3
for v in ground.data.vertices:
    r = math.hypot(v.co.x, v.co.y)
    lift = 0 if r < 15 else min(1, (r - 15) / 18)
    v.co.z += (math.sin(v.co.x * .37) * math.cos(v.co.y * .29) * .18 + math.sin(v.co.x * 1.3 + v.co.y * .9) * .05) * (.3 + lift) + lift * 1.6
ground.data.materials.append(rock)
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.cube_project(cube_size=130); bpy.ops.object.mode_set(mode='OBJECT')
pieces = [finish(ground)]
boulder = material('boulder', albedo='basalt-albedo.png', normal='basalt-normal.png', rough=.88, scale=2, tint=(.17, .19, .20))
for k in range(26):
    a = rnd.uniform(0, math.tau); r = rnd.uniform(20, 40); size = rnd.uniform(.8, 2.6)
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=3, radius=1, location=(math.cos(a) * r * 1.25, math.sin(a) * r, -.6)); b = bpy.context.object
    b.scale = (size, size * rnd.uniform(.7, 1.1), size * rnd.uniform(.35, .7)); b.rotation_euler.z = rnd.uniform(0, 3)
    d = b.modifiers.new('d', 'DISPLACE'); d.texture = noise; d.strength = .35; d.texture_coords = 'GLOBAL'
    bpy.ops.object.modifier_apply(modifier='d'); bpy.ops.object.transform_apply(scale=True, rotation=True)
    b.data.materials.append(boulder); cube_uv(b, 2); pieces.append(finish(b, angle=60))
bpy.ops.object.select_all(action='DESELECT')
for o in pieces[1:]: o.select_set(True)
bpy.context.view_layer.objects.active = pieces[1]; bpy.ops.object.join()
export('ground', [pieces[0], bpy.context.object])
print('TABLE DONE')
