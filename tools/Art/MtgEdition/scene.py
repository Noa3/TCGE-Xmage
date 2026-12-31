# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Blender scene of the TCGE MTG look (run by build.sh): the dawn atlas table, its cairn lamp, the concept renders, the
menu pictures of both editions, the name plates and the result crests.

blender -b --factory-startup -P scene.py -- <client dir> <work dir> <what>[,<what>...]
what: lamp | concepts | menu | xmage | plates | crest  (all when omitted)

Materials reuse the stone textures Magic's tables already carry (Assets/Environment), so the edition's table and its
pictures are made of the same slate. Nothing here is a printed card, a logo or a franchise mark: the card faces are the
plain ones flat.py draws.
"""
import bpy, math, os, sys
from mathutils import Vector

argv = sys.argv[sys.argv.index('--') + 1:]
CLIENT, WORK = argv[0], argv[1]
WHAT = set((argv[2] if len(argv) > 2 else 'lamp,concepts,menu,xmage,plates,crest').split(','))
ENV = CLIENT + '/Assets/Environment/'
OUT_MENU = CLIENT + '/Assets/UI/Menu/'
os.makedirs(WORK + '/renders', exist_ok=True)
SAMPLES = int(os.environ.get('MTG_SAMPLES', '28'))


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True); FACE_MATS.clear()
    s = bpy.context.scene
    s.render.engine = 'CYCLES'; s.cycles.device = 'CPU'; s.cycles.samples = SAMPLES; s.cycles.use_denoising = True
    s.render.threads_mode = 'FIXED'; s.render.threads = int(os.environ.get('MTG_THREADS', '6'))
    s.view_settings.view_transform = 'AgX'; s.view_settings.look = 'None'
    s.render.image_settings.file_format = 'PNG'
    w = bpy.data.worlds.new('World'); s.world = w; w.use_nodes = True
    return s


def image(path):
    return bpy.data.images.load(path, check_existing=True)


def material(name, color=(.5, .5, .5), rough=.6, metal=0., albedo=None, normal=None, tint=None, emit=None, strength=0., scale=1., bright=1.):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; p = nt.nodes['Principled BSDF']
    p.inputs['Roughness'].default_value = rough; p.inputs['Metallic'].default_value = metal
    coord = None
    if albedo or normal:
        coord = nt.nodes.new('ShaderNodeTexCoord'); mapping = nt.nodes.new('ShaderNodeMapping')
        mapping.inputs['Scale'].default_value = (scale, scale, scale); nt.links.new(coord.outputs['Object'], mapping.inputs['Vector'])
        coord = mapping
    if albedo:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = image(albedo); nt.links.new(coord.outputs['Vector'], t.inputs['Vector'])
        mix = nt.nodes.new('ShaderNodeMix'); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'; mix.inputs['Factor'].default_value = 1
        nt.links.new(t.outputs['Color'], mix.inputs['A']); mix.inputs['B'].default_value = (*(tint or (1, 1, 1)), 1)
        gain = nt.nodes.new('ShaderNodeMix'); gain.data_type = 'RGBA'; gain.blend_type = 'MULTIPLY'; gain.inputs['Factor'].default_value = 1
        nt.links.new(mix.outputs['Result'], gain.inputs['A']); gain.inputs['B'].default_value = (bright, bright, bright, 1)
        nt.links.new(gain.outputs['Result'], p.inputs['Base Color'])
    else:
        p.inputs['Base Color'].default_value = (*color, 1)
    if normal:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = image(normal); t.image.colorspace_settings.name = 'Non-Color'
        nt.links.new(coord.outputs['Vector'], t.inputs['Vector'])
        n = nt.nodes.new('ShaderNodeNormalMap'); n.inputs['Strength'].default_value = .8
        nt.links.new(t.outputs['Color'], n.inputs['Color']); nt.links.new(n.outputs['Normal'], p.inputs['Normal'])
    if emit:
        p.inputs['Emission Color'].default_value = (*emit, 1); p.inputs['Emission Strength'].default_value = strength
    return m


def engraved(name, base, line, emit=None, strength=0.):
    """The table top: stone with the inlay mask as engraved and filled lines (copper, ember or water)."""
    m = base; nt = m.node_tree; p = nt.nodes['Principled BSDF']
    uv = nt.nodes.new('ShaderNodeTexCoord')
    t = nt.nodes.new('ShaderNodeTexImage'); t.image = image(CLIENT + '/Assets/MtgEdition/table-inlay.png')
    t.image.colorspace_settings.name = 'Non-Color'; nt.links.new(uv.outputs['UV'], t.inputs['Vector'])
    mix = nt.nodes.new('ShaderNodeMix'); mix.data_type = 'RGBA'; mix.inputs['B'].default_value = (*line, 1)
    nt.links.new(t.outputs['Color'], mix.inputs['Factor'])
    if p.inputs['Base Color'].links: nt.links.new(p.inputs['Base Color'].links[0].from_socket, mix.inputs['A'])
    else: mix.inputs['A'].default_value = p.inputs['Base Color'].default_value
    nt.links.new(mix.outputs['Result'], p.inputs['Base Color'])
    metal = nt.nodes.new('ShaderNodeMath'); metal.operation = 'MULTIPLY'; metal.inputs[1].default_value = .85
    nt.links.new(t.outputs['Color'], metal.inputs[0]); nt.links.new(metal.outputs[0], p.inputs['Metallic'])
    bump = nt.nodes.new('ShaderNodeBump'); bump.inputs['Strength'].default_value = .5; bump.invert = True
    nt.links.new(t.outputs['Color'], bump.inputs['Height'])
    if p.inputs['Normal'].links: nt.links.new(p.inputs['Normal'].links[0].from_socket, bump.inputs['Normal'])
    nt.links.new(bump.outputs['Normal'], p.inputs['Normal'])
    if emit:
        p.inputs['Emission Color'].default_value = (*emit, 1)
        s = nt.nodes.new('ShaderNodeMath'); s.operation = 'MULTIPLY'; s.inputs[1].default_value = strength
        nt.links.new(t.outputs['Color'], s.inputs[0]); nt.links.new(s.outputs[0], p.inputs['Emission Strength'])
    return m


def box(name, size, at=(0, 0, 0), mat=None, bevel=0.):
    bpy.ops.mesh.primitive_cube_add(size=1, location=at); o = bpy.context.object; o.name = name; o.scale = size
    bpy.ops.object.transform_apply(scale=True)
    if bevel:
        b = o.modifiers.new('bevel', 'BEVEL'); b.width = bevel; b.segments = 3
    if mat: o.data.materials.append(mat)
    return o


def stone(name, radius, height, at, mat, seed):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=4, radius=1, location=at); o = bpy.context.object; o.name = name
    o.scale = (radius, radius * .92, height); bpy.ops.object.transform_apply(scale=True)
    tex = bpy.data.textures.new(name + 'n', 'CLOUDS'); tex.noise_scale = .55; tex.noise_basis = 'VORONOI_F1'
    d = o.modifiers.new('rough', 'DISPLACE'); d.texture = tex; d.strength = radius * .16; d.texture_coords = 'GLOBAL'
    bpy.ops.object.modifier_apply(modifier='rough')
    bpy.ops.object.shade_smooth(); o.data.materials.append(mat); o.rotation_euler.z = seed
    return o


def cairn(prefix, at, stone_mat, metal_mat, glow_mat, scale=1.):
    """A lamp of three slate stones with a copper bowl and a glass light: the edition's table lamp (also cairn-lamp.glb)."""
    x, y, z = at; parts = []
    for i, (r, h, dz) in enumerate(((.33, .16, .15), (.27, .13, .43), (.2, .11, .66))):
        parts.append(stone(f'{prefix}stone{i}', r * scale, h * scale, (x, y, z + dz * scale), stone_mat, i * 1.7))
    bpy.ops.mesh.primitive_cylinder_add(vertices=40, radius=.2 * scale, depth=.12 * scale, location=(x, y, z + .84 * scale)); bowl = bpy.context.object
    bowl.name = prefix + 'bowl'; bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='DESELECT'); bpy.ops.object.mode_set(mode='OBJECT')
    for v in bowl.data.vertices:
        if v.co.z < 0: v.co.x *= .62; v.co.y *= .62
    b = bowl.modifiers.new('bevel', 'BEVEL'); b.width = .015 * scale; b.segments = 2
    bowl.data.materials.append(metal_mat); bpy.ops.object.shade_smooth(); parts.append(bowl)
    bpy.ops.mesh.primitive_uv_sphere_add(segments=32, ring_count=16, radius=.13 * scale, location=(x, y, z + .99 * scale)); glow = bpy.context.object
    glow.name = prefix + 'glow'; glow.data.materials.append(glow_mat); bpy.ops.object.shade_smooth(); parts.append(glow)
    bpy.ops.mesh.primitive_torus_add(major_radius=.2 * scale, minor_radius=.016 * scale, location=(x, y, z + .9 * scale)); ring = bpy.context.object
    ring.name = prefix + 'ring'; ring.data.materials.append(metal_mat); parts.append(ring)
    return parts


def faces():
    folder = WORK + '/faces'
    return [image(os.path.join(folder, f)) for f in sorted(os.listdir(folder))]


FACE_MATS = {}


def card(at, rot=0., face=0, back=None, lift=0.):
    """A card 1.3 x 1.82 units, as thin as the table's own; face up unless a back material is given."""
    imgs = faces(); key = (face % len(imgs), back is not None)
    if key not in FACE_MATS:
        m = bpy.data.materials.new(f'card{key}'); m.use_nodes = True; nt = m.node_tree; p = nt.nodes['Principled BSDF']
        p.inputs['Roughness'].default_value = .38
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = imgs[key[0]]; nt.links.new(t.outputs['Color'], p.inputs['Base Color'])
        p.inputs['Emission Color'].default_value = (1, 1, 1, 1)
        nt.links.new(t.outputs['Color'], p.inputs['Emission Color']); p.inputs['Emission Strength'].default_value = .07
        FACE_MATS[key] = back or m
    bpy.ops.mesh.primitive_plane_add(size=1, location=(at[0], at[1], .03 + lift)); o = bpy.context.object
    o.scale = (1.5, 2.1, 1); o.rotation_euler.z = rot; bpy.ops.object.transform_apply(scale=True)
    o.data.materials.append(FACE_MATS[key])
    s = o.modifiers.new('thick', 'SOLIDIFY'); s.thickness = .02
    return o


def table(look, seats=2):
    """The table: an engraved slab, a rim, the basin, four lamps and a floor. look: dawn | ember | tide | dusk."""
    L = LOOKS[look]
    top = engraved('top', material('slab', albedo=ENV + L['albedo'], normal=ENV + L['normal'], tint=L['tint'], rough=.62, scale=.09, bright=L['bright']),
                   L['line'], L.get('line_emit'), L.get('line_strength', 0))
    bpy.ops.mesh.primitive_plane_add(size=1); slab = bpy.context.object; slab.name = 'slab'; slab.scale = (22.4, 14.25, 1)
    bpy.ops.object.transform_apply(scale=True); slab.data.materials.append(top)
    rim = material('rim', color=L['rim'], rough=.34, metal=.9)
    for name, size, at in (('rimN', (23.4, .5, .5), (0, 7.36, -.18)), ('rimS', (23.4, .5, .5), (0, -7.36, -.18)),
                           ('rimE', (.5, 15.2, .5), (11.45, 0, -.18)), ('rimW', (.5, 15.2, .5), (-11.45, 0, -.18))):
        box(name, size, at, rim, .06)
    box('body', (22.9, 14.7, 1.4), (0, 0, -.72), material('body', albedo=ENV + L['albedo'], tint=[v * .5 for v in L['tint']], rough=.8, scale=.12))
    bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=1.05, depth=.05, location=(0, 0, .004)); basin = bpy.context.object
    basin.data.materials.append(material('water', color=L['water'], rough=.3, emit=L['water_glow'], strength=L.get('water_strength', .4) * .35))
    floor = material('floor', albedo=ENV + 'confluence-sanctum_basalt-albedo.png', tint=L['floor'], rough=.9, scale=.05)
    box('floor', (120, 120, .2), (0, 0, -1.6), floor)
    stone_mat = material('cairn', albedo=ENV + L['albedo'], normal=ENV + L['normal'], tint=L['stone'], rough=.7, scale=1.4, bright=L['bright'] * 2.2)
    metal = material('copper', color=L['rim'], rough=.3, metal=1)
    glow = material('glow', color=L['lamp'], rough=.1, emit=L['lamp'], strength=L['lamp_strength'])
    corners = [(11.36, 7.0), (-11.36, 7.0), (11.36, -7.0), (-11.36, -7.0)]
    for i, (x, y) in enumerate(corners):
        cairn(f'lamp{i}', (x, y, .02), stone_mat, metal, glow, 1.15)
        bpy.ops.object.light_add(type='POINT', location=(x, y, 1.25)); lamp = bpy.context.object; lamp.data.color = L['lamp']
        lamp.data.energy = L['lamp_energy']; lamp.data.shadow_soft_size = .15
    s = bpy.context.scene; w = s.world.node_tree.nodes['Background']
    w.inputs['Color'].default_value = (*L['sky'], 1); w.inputs['Strength'].default_value = L['sky_strength']
    bpy.ops.object.light_add(type='AREA', location=L['key_at']); key = bpy.context.object; key.data.size = 9; key.data.energy = L['key_energy']
    key.data.color = L['key']; key.rotation_euler = (Vector((0, 0, 0)) - Vector(L['key_at'])).to_track_quat('-Z', 'Y').to_euler()
    bpy.ops.object.light_add(type='AREA', location=L['rim_at']); fill = bpy.context.object; fill.data.size = 14; fill.data.energy = L['rim_energy']
    fill.data.color = L['fill']; fill.rotation_euler = (Vector((0, 0, 0)) - Vector(L['rim_at'])).to_track_quat('-Z', 'Y').to_euler()
    back = material('back', color=[v * .32 for v in L['tint']], rough=.45, emit=L['line'], strength=.04)
    return back


def deal(back, seats=2):
    """Cards as a match lays them: lands and creatures for each seat, a library pile, a graveyard."""
    if seats == 2:
        for side in (-1, 1):
            for i in range(5): card((-4.8 + i * 1.9, side * 2.45), 0 if side < 0 else math.pi, 1 + i * 2 + (side > 0))
            for i in range(4): card((-5.4 + i * 1.7 + (i == 3) * .35, side * 5.0), (math.pi / 2 if i == 3 else 0) + (side > 0) * math.pi, 4 + (i % 2) * 6)
            for k in range(8): card((side * 8.95, side * 4.6), 0, 0, back, k * .022)
            card((side * 8.95, side * 2.2), .04, 5 + (side > 0))
    else:
        for side in (-1, 1):
            for i in range(4): card((-2.6 + i * 1.7, side * 4.4), 0 if side < 0 else math.pi, 2 + i + (side > 0) * 4)
            for i in range(3): card((side * 8.2, -1.8 + i * 1.8), side * math.pi / 2, 9 + i + (side > 0) * 2)
            for k in range(6): card((side * 4.6, side * -4.6), 0, 0, back, k * .022)


def camera(at, look_at, fov=43, ortho=0.):
    bpy.ops.object.camera_add(location=at); cam = bpy.context.object; bpy.context.scene.camera = cam
    cam.rotation_euler = (Vector(look_at) - Vector(at)).to_track_quat('-Z', 'Y').to_euler()
    cam.data.sensor_fit = 'VERTICAL'; cam.data.angle_y = math.radians(fov)
    if ortho: cam.data.type = 'ORTHO'; cam.data.ortho_scale = ortho
    return cam


def shoot(name, w, h, out=None, transparent=False):
    s = bpy.context.scene; s.render.resolution_x, s.render.resolution_y = w, h; s.render.resolution_percentage = 100
    s.render.film_transparent = transparent; s.render.image_settings.color_mode = 'RGBA' if transparent else 'RGB'
    s.render.filepath = out or f'{WORK}/renders/{name}.png'; bpy.ops.render.render(write_still=True)
    print('RENDERED', s.render.filepath)


LOOKS = {
    'dawn': dict(albedo='confluence-sanctum_slate-albedo.png', normal='confluence-sanctum_slate-normal.png', tint=(.46, .66, .66), bright=.8,
                 line=(.78, .5, .32), rim=(.72, .45, .3), water=(.05, .14, .17), water_glow=(.35, .62, .7), floor=(.13, .16, .17),
                 stone=(.5, .62, .62), lamp=(1, .72, .46), lamp_strength=3.5, lamp_energy=320, sky=(.24, .33, .42), sky_strength=.35,
                 key=(.86, .92, 1), key_at=(-9, -6, 16), key_energy=2600, fill=(1, .64, .42), rim_at=(14, 12, 4), rim_energy=900),
    'ember': dict(albedo='confluence-sanctum_basalt-albedo.png', normal='confluence-sanctum_basalt-normal.png', tint=(.42, .38, .38), bright=.7,
                  line=(.9, .34, .12), line_emit=(1, .36, .1), line_strength=3.5, rim=(.25, .22, .22), water=(.2, .04, .02),
                  water_glow=(1, .3, .08), water_strength=3, floor=(.1, .08, .08), stone=(.22, .2, .2), lamp=(1, .42, .16),
                  lamp_strength=14, lamp_energy=220, sky=(.12, .05, .04), sky_strength=.25, key=(1, .7, .55), key_at=(-6, -9, 15),
                  key_energy=1800, fill=(1, .35, .15), rim_at=(12, 14, 3), rim_energy=700),
    'tide': dict(albedo='confluence-sanctum_slate-albedo.png', normal='confluence-sanctum_slate-normal.png', tint=(1, .94, .82), bright=2.6,
                 line=(.2, .55, .7), line_emit=(.3, .75, 1), line_strength=1.2, rim=(.85, .8, .7), water=(.1, .4, .5),
                 water_glow=(.4, .85, 1), water_strength=1.2, floor=(.5, .48, .42), stone=(.9, .86, .76), lamp=(.8, .95, 1),
                 lamp_strength=6, lamp_energy=80, sky=(.7, .82, .95), sky_strength=1.2, key=(1, .97, .9), key_at=(-8, -8, 18),
                 key_energy=3600, fill=(.6, .8, 1), rim_at=(12, 12, 6), rim_energy=900),
    'dusk': dict(albedo='confluence-sanctum_slate-albedo.png', normal='confluence-sanctum_slate-normal.png', tint=(.42, .4, .58), bright=.75,
                 line=(.62, .9, .78), line_emit=(.45, 1, .75), line_strength=.9, rim=(.55, .52, .72), water=(.06, .05, .12),
                 water_glow=(.45, 1, .75), water_strength=1.4, floor=(.1, .1, .14), stone=(.45, .43, .6), lamp=(.55, 1, .8),
                 lamp_strength=3.5, lamp_energy=280, sky=(.18, .15, .32), sky_strength=.45, key=(.78, .74, 1), key_at=(-9, -6, 16),
                 key_energy=2200, fill=(1, .8, .5), rim_at=(14, 12, 4), rim_energy=600),
}

MATCH_CAMERA = ((0, -12.4, 13.2), (0, -.7, 0))

if 'lamp' in WHAT:
    reset()
    L = LOOKS['dawn']
    stone_mat = material('cairn', color=(.2, .27, .28), rough=.75); metal = material('copper', color=L['rim'], rough=.3, metal=1)
    glow = material('glow', color=L['lamp'], rough=.1, emit=L['lamp'], strength=4)
    parts = cairn('', (0, 0, 0), stone_mat, metal, glow, 1.15)
    for o in parts:
        o.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]; bpy.ops.object.join(); bpy.context.object.name = 'CairnLamp'
    bpy.ops.export_scene.gltf(filepath=CLIENT + '/Assets/TableLights/dawn.glb', export_format='GLB', use_selection=True, export_apply=True)

if 'concepts' in WHAT:
    for look in ('dawn', 'ember', 'tide'):
        reset(); back = table(look); deal(back); camera(*MATCH_CAMERA); shoot(f'concept-{look}', 1920, 1080)
    reset(); back = table('dawn'); deal(back, 4); camera((0, -17, 21), (0, -.5, 0)); shoot('concept-dawn-4', 1920, 1080)

if 'menu' in WHAT:
    reset(); back = table('dawn'); deal(back)
    camera((7.5, -16.5, 6.2), (3.6, 0, .4), 38); shoot('menu-backdrop', 2560, 1440, OUT_MENU + 'mtg/menu-backdrop.png')
    camera((0, 0, 30), (0, 0, 0), 30); shoot('menu-ground', 1280, 720, OUT_MENU + 'mtg/menu-ground.png')
    shots = {'tile-quick': ((0, -9.5, 6.2), (0, 1.2, 0), 34),
             'tile-host': ((14.5, -9.6, 2.6), (11.36, -7, 1.0), 28), 'tile-online': ((0, -3.2, 6.5), (0, .4, 0), 30),
             'tile-decks': ((10.6, -1.0, 4.8), (8.95, 3.4, 0), 30), 'tile-lessons': ((-4, -8, 3.2), (-2, -4, .2), 30),
             'tile-replays': ((-15, 10, 7), (0, 0, 0), 32), 'tile-cards': ((-1.5, -5.6, 3.4), (-1.6, -2.6, 0), 28)}
    for name, (at, aim, fov) in shots.items():
        camera(at, aim, fov); shoot(name, 1280, 560, OUT_MENU + f'mtg/{name}.png')
    reset(); back = table('dawn'); deal(back, 4); camera((-13, -13, 11), (0, 0, 0), 34); shoot('tile-commander', 1280, 560, OUT_MENU + 'mtg/tile-commander.png')

if 'xmage' in WHAT:
    reset(); back = table('dusk'); deal(back)
    camera((-7.5, -16.5, 6.2), (-3.6, 0, .4), 38); shoot('x-menu-backdrop', 2560, 1440, OUT_MENU + 'xmage/menu-backdrop.png')
    camera((0, 0, 30), (0, 0, 0), 30); shoot('x-menu-ground', 1280, 720, OUT_MENU + 'xmage/menu-ground.png')
    for name, (at, aim, fov) in {'tile-online': ((0, -3.2, 6.5), (0, .4, 0), 30), 'tile-decks': ((10.6, -1.0, 4.8), (8.95, 3.4, 0), 30),
                                 'tile-replays': ((-15, 10, 7), (0, 0, 0), 32)}.items():
        camera(at, aim, fov); shoot('x-' + name, 1280, 560, OUT_MENU + f'xmage/{name}.png')


def plate(text, font, colours, out, width=1590, height=480, sub=None):
    reset(); s = bpy.context.scene; face, edge = (material(*c[:1], **c[1]) for c in colours)
    s.world.node_tree.nodes['Background'].inputs['Strength'].default_value = .6
    curve = bpy.data.curves.new('plate', 'FONT'); curve.body = text; curve.font = bpy.data.fonts.load(font)
    curve.align_x = 'CENTER'; curve.align_y = 'CENTER'; curve.size = 1.5; curve.extrude = .08; curve.bevel_depth = .018; curve.space_character = 1.12
    o = bpy.data.objects.new('plate', curve); s.collection.objects.link(o); o.data.materials.append(face)
    bpy.ops.mesh.primitive_plane_add(size=1, location=(0, -.62, 0)); rule = bpy.context.object; rule.scale = (6.2, .035, 1); rule.data.materials.append(edge)
    if sub:
        sc = bpy.data.curves.new('sub', 'FONT'); sc.body = sub; sc.font = curve.font; sc.align_x = 'CENTER'; sc.size = .36; sc.space_character = 1.6
        so = bpy.data.objects.new('sub', sc); so.location = (0, -1.02, 0); s.collection.objects.link(so); so.data.materials.append(edge)
    bpy.ops.object.light_add(type='AREA', location=(-3, -4, 6)); k = bpy.context.object; k.data.energy = 900; k.data.size = 6
    k.rotation_euler = (Vector((0, 0, 0)) - Vector((-3, -4, 6))).to_track_quat('-Z', 'Y').to_euler()
    cam = camera((0, 0, 10), (0, -.1, 0), 30, ortho=4.4); cam.rotation_euler = (0, 0, 0); cam.location = (0, -.3, 10)
    shoot(os.path.basename(out), width, height, out, transparent=True)


if 'plates' in WHAT:
    plate('TCGE MTG', CLIENT + '/Assets/UI/Fonts/Cinzel.ttf', (('face', dict(color=(.86, .58, .38), rough=.3, metal=.7, emit=(.86, .58, .38), strength=.35)),
          ('edge', dict(color=(.55, .78, .7), rough=.4, metal=.6, emit=(.55, .8, .72), strength=.6))), CLIENT + '/Assets/MtgEdition/name-plate.png')
    plate('TCGE XMAGE', CLIENT + '/Assets/UI/Fonts/Oxanium.ttf', (('face', dict(color=(.8, .78, .95), rough=.3, metal=.7, emit=(.8, .78, .95), strength=.35)),
          ('edge', dict(color=(.45, .95, .72), rough=.4, emit=(.45, 1, .72), strength=1.2))), CLIENT + '/Assets/XmageEdition/name-plate.png', sub='FOR XMAGE SERVERS')

if 'crest' in WHAT:
    for kind, lit in (('victory', 1.), ('draw', .5), ('defeat', 0.)):
        reset(); L = LOOKS['dawn']
        bpy.ops.mesh.primitive_cylinder_add(vertices=96, radius=1, depth=.2, location=(0, 0, 0)); disc = bpy.context.object
        b = disc.modifiers.new('b', 'BEVEL'); b.width = .05; b.segments = 4
        slab = material('slab', albedo=ENV + L['albedo'], normal=ENV + L['normal'], tint=L['tint'], rough=.6, scale=1.2, bright=.75)
        disc.data.materials.append(slab)
        bpy.ops.mesh.primitive_torus_add(major_radius=1.0, minor_radius=.06, location=(0, 0, .1)); ring = bpy.context.object
        ring.data.materials.append(material('copper', color=L['rim'], rough=.3, metal=1))
        glow = material('water', color=(.05, .14, .17), rough=.05, emit=(1, .72, .46) if lit else (.2, .3, .34), strength=6 * lit + .3)
        bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=.28, depth=.04, location=(0, 0, .1)); basin = bpy.context.object
        basin.data.materials.append(glow)
        for k in range(5):
            a = math.pi / 2 + k * 2 * math.pi / 5; on = k < round(5 * lit)
            bpy.ops.mesh.primitive_cube_add(size=1, location=(math.cos(a) * .6, math.sin(a) * .6, .1)); river = bpy.context.object
            river.scale = (.6, .045, .02); river.rotation_euler.z = a
            river.data.materials.append(glow if on else material('dry', color=(.08, .1, .11), rough=.8))
        if kind == 'defeat':
            bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, .105)); crack = bpy.context.object
            crack.scale = (2.1, .02, .02); crack.rotation_euler.z = .5; crack.data.materials.append(material('crack', color=(0, 0, 0), rough=1))
        bpy.ops.object.light_add(type='AREA', location=(-2, -3, 5)); k_ = bpy.context.object; k_.data.energy = 300; k_.data.size = 4
        k_.rotation_euler = (Vector((0, 0, 0)) - Vector((-2, -3, 5))).to_track_quat('-Z', 'Y').to_euler()
        camera((0, -.4, 6), (0, 0, 0), 30, ortho=2.5); shoot(kind, 512, 512, CLIENT + f'/Assets/MtgEdition/crest-{kind}.png', transparent=True)
print('SCENE DONE', sorted(WHAT))
