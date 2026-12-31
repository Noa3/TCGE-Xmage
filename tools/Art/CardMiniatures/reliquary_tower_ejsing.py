# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Reliquary Tower, Jesper Ejsing's illustration (Scryfall illustration dc0df863-...).

A wizard's tower toppling into the sea: a wide masonry keep with rows of small windows and a gabled
annex, a flared copper eave studded with blue gems, a copper dome, then a tall ivory spire with a copper bulb
and point, flanked by slender copper-capped turrets and a lone turret at its foot leaning even further.

The lean belongs to this painting only. The whole building tilts 20 degrees, as painted, and sinks into the
water: the keep continues below the surface and is cut off just under it, foam rings it, and rubble and a small
islet lie around it. Other illustrations of Reliquary Tower show an upright tower and must not reuse this script's lean
(see README.md).

The painting shows the tower's front, and the front (+Y) faces the opponent: the opponent sees it exactly as on
the card, leaning to their left; the owner sees it from behind, mirrored, as with a real miniature. The script
builds it as seen from behind (leaning to -X) and mirrors the finished model in X at the end.

Run: blender -b --factory-startup -P tools/Art/CardMiniatures/reliquary_tower_ejsing.py -- [--render <dir>]
"""
import math
import random
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import common  # noqa: E402

KEY = 'reliquary-tower-ejsing'
LEAN = math.radians(-20)  # about +Y: the top moves towards -X, as painted
SINK = .08  # how far the leaning building is pushed into the water
SHIFT = .14  # moves the foot towards +X so the toppling top stays over the water
WATER = .025  # water surface height
args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
render_dir = Path(args[args.index('--render') + 1]) if '--render' in args else None

scene, model = common.reset('Reliquary Tower - Ejsing')
stone = common.material('TowerStone', (.30, .25, .18), roughness=.85)
window = common.material('TowerWindow', (.07, .05, .05), roughness=.7)
copper = common.material('TowerCopper', (.60, .16, .035), roughness=.45, metallic=.3)
gem = common.material('TowerGem', (.10, .35, 1.0), roughness=.2, emission=(.10, .35, 1.0), strength=.6)
ivory = common.material('TowerIvory', (.66, .52, .30), roughness=.6)
rock = common.material('TowerRock', (.12, .13, .15), roughness=.9)
moss = common.material('TowerMoss', (.22, .42, .26), roughness=.9)


def box(name, mat, size, matrix):
    sx, sy, sz = (s / 2 for s in size)
    pts = [Vector((x, y, z)) for x in (-sx, sx) for y in (-sy, sy) for z in (-sz, sz)]
    return common.hull_object(model, name, [matrix @ p for p in pts], mat)


def tangent_frame(angle, radius, z):
    """Matrix placing local +Y outward from the tower axis at the given height."""
    return Matrix.Translation((radius * math.cos(angle), radius * math.sin(angle), z)) @ \
        Matrix.Rotation(angle - math.pi / 2, 4, 'Z')


# --- Keep: slightly tapering masonry drum with a cornice and two rows of windows. It reaches well below the
# ground line, so the sunken, tilted building shows walls (not an underside) where it enters the water.
common.lathe(model, 'Keep', [(.37, -.40), (.36, .03), (.355, .14), (.34, .27)], stone, sides=24, smooth=True)
common.lathe(model, 'Keep cornice', [(.34, .265), (.365, .275), (.365, .29), (.33, .30)], stone, sides=24, smooth=False)
annex_angle = math.radians(62)
for row, z in enumerate((.10, .20)):
    for i in range(12):
        a = 2 * math.pi * (i + .5 * row) / 12
        if abs((a - annex_angle + math.pi) % (2 * math.pi) - math.pi) < .45 and row == 0:
            continue
        r = .36 - .02 * (z / .27)
        box(f'Keep window {row}-{i}', window, (.034, .016, .055), tangent_frame(a, r, z))

# Annex: a small gabled house built against the keep, facing the opponent.
annex = tangent_frame(annex_angle, .36, 0)
box('Annex walls', stone, (.18, .14, .40), annex @ Matrix.Translation((0, .02, -.02)))
roof = [annex @ Vector(p) for p in [(-.11, -.06, .175), (.11, -.06, .175), (-.11, .105, .175), (.11, .105, .175),
                                    (-.11, .022, .255), (.11, .022, .255)]]
common.hull_object(model, 'Annex roof', roof, copper, bevel=.004)
box('Annex door', window, (.045, .012, .075), annex @ Matrix.Translation((-.035, .095, .075)))
box('Annex window', window, (.035, .012, .035), annex @ Matrix.Translation((.045, .095, .11)))

# --- Copper eave, gem band and dome.
common.lathe(model, 'Eave', [(.45, .245), (.455, .26), (.38, .31), (.30, .35)], copper, sides=28, smooth=True,
             cap_bottom=False)
common.lathe(model, 'Eave underside', [(.30, .30), (.45, .245)], copper, sides=28, smooth=True,
             cap_top=False, cap_bottom=False)
common.lathe(model, 'Gem band', [(.31, .345), (.32, .35), (.32, .40), (.31, .405)], copper, sides=28, smooth=True)
for i in range(16):
    a = 2 * math.pi * i / 16
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=1, radius=.022, location=(.325 * math.cos(a), .325 * math.sin(a), .375))
    g = bpy.context.object
    g.name = f'Gem {i}'
    g.data.materials.append(gem)
    bpy.context.scene.collection.objects.unlink(g)
    model.objects.link(g)
common.lathe(model, 'Dome', [(.30, .40), (.34, .44), (.355, .50), (.32, .57), (.25, .63), (.16, .67), (.11, .685)],
             copper, sides=28, smooth=True, cap_bottom=False)
for i in range(8):
    a = 2 * math.pi * (i + .5) / 8
    box(f'Dome dormer {i}', window, (.03, .015, .04), tangent_frame(a, .35, .47) @ Matrix.Rotation(-.25, 4, 'X'))

# --- Drum and spire: ivory with copper rings, a copper bulb and a sharp point.
common.lathe(model, 'Drum', [(.115, .66), (.115, .75), (.125, .76), (.125, .78), (.10, .79)], ivory, sides=20, smooth=True)
for i in range(6):
    a = 2 * math.pi * i / 6
    box(f'Drum window {i}', window, (.025, .012, .045), tangent_frame(a, .115, .71))
common.lathe(model, 'Spire', [(.115, .79), (.095, 1.02), (.076, 1.18)], ivory, sides=16, smooth=True, cap_bottom=False, cap_top=False)
common.lathe(model, 'Spire balcony', [(.10, .935), (.135, .95), (.135, .965), (.098, .975)], copper, sides=16, smooth=True)
common.lathe(model, 'Spire ring', [(.074, 1.175), (.088, 1.185), (.088, 1.21), (.07, 1.22)], copper, sides=16, smooth=True)
for i in range(3):
    a = 2 * math.pi * i / 3 + .4
    box(f'Spire slit {i}', window, (.018, .01, .06), tangent_frame(a, .09, .95))
common.lathe(model, 'Spire bulb', [(.06, 1.22), (.08, 1.255), (.075, 1.29), (.05, 1.31)], copper, sides=16, smooth=True)
common.lathe(model, 'Spire neck', [(.045, 1.31), (.04, 1.36)], ivory, sides=12, smooth=True, cap_bottom=False)
common.lathe(model, 'Spire point', [(.058, 1.36), (.05, 1.39), (.012, 1.50), (0.0, 1.53)], copper, sides=12, smooth=True,
             cap_top=False)


def turret(name, base, height, radius, tilt=(0, 0), cone=.12):
    """Ivory shaft with a copper cone; tilt = (about X, about Y) in radians, pivoting at the base."""
    m = Matrix.Translation(base) @ Matrix.Rotation(tilt[1], 4, 'Y') @ Matrix.Rotation(tilt[0], 4, 'X')
    shaft = common.lathe(model, name + ' shaft', [(radius, 0), (radius * .92, height)], ivory, sides=12, smooth=True)
    common.transform(shaft, m)
    band = common.lathe(model, name + ' band', [(radius * 1.25, height), (radius * 1.25, height + .02)], copper, sides=12, smooth=True)
    common.transform(band, m)
    cap = common.lathe(model, name + ' cone', [(radius * 1.35, height + .02), (0.0, height + .02 + cone)], copper,
                       sides=12, smooth=True, cap_top=False)
    common.transform(cap, m)


# Fewer, stouter turrets than a first pass of four identical sticks, which read as birthday candles.
turret('Turret buttress', (.37, -.06, -.25), .86, .06, tilt=(0, math.radians(8)), cone=.16)
turret('Turret west', (-.26, .06, .47), .16, .05, tilt=(0, math.radians(-22)), cone=.13)
turret('Spire turret north', (.06, .11, .82), .17, .032, tilt=(math.radians(-10), 0), cone=.09)
turret('Spire turret east', (.11, -.03, .80), .12, .028, tilt=(0, math.radians(12)), cone=.08)
# The lone turret at the foot, on the low side, falls further than the tower (about 35 degrees in all).
turret('Turret fallen', (-.36, .06, -.20), .66, .045, tilt=(0, math.radians(-15)), cone=.15)

# --- Lean and sink the building, then cut away everything below the waterline (hidden by the opaque water).
building = list(model.objects)
place = Matrix.Translation((SHIFT, 0, -SINK)) @ Matrix.Rotation(LEAN, 4, 'Y')
for o in building:
    o.data.transform(place @ o.matrix_world)
    o.matrix_world = Matrix.Identity(4)
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, WATER - .012),
                           plane_no=(0, 0, 1), clear_inner=True)
    bm.to_mesh(o.data)
    bm.free()
    o.data.update()
empty = [o for o in building if len(o.data.polygons) == 0]
building = [o for o in building if o not in empty]
for o in empty:
    bpy.data.objects.remove(o)

# --- Water: the tower stands in the sea. One rippled sheet whose texture carries the colour, foam where the
# building and stones break the surface, and an alpha that is opaque over everything sunk below the surface and
# fades out towards the rim, so the water ends softly on the card instead of as a plate edge.
centre = Vector((SHIFT - .02, 0, 0))
cut = [0.0] * 36  # furthest building point at the waterline, per 10-degree bearing from the centre
for o in building:
    for v in o.data.vertices:
        if v.co.z < WATER + .02:
            d = Vector((v.co.x, v.co.y, 0)) - centre
            k = int((math.atan2(d.y, d.x) % (2 * math.pi)) / (2 * math.pi) * 36) % 36
            cut[k] = max(cut[k], d.length)
for k in range(36):  # bearings the building does not reach still get a thin foam line close to its neighbours
    cut[k] = max(cut[k], .5 * (cut[k - 1] + cut[(k + 1) % 36]), .30)
# Opaque a little past the waterline on every bearing, then a short fade; the sheet ends where it is clear, so
# its bounds (which the client fits onto the artwork) follow the building instead of a circle round its widest part.
FOAM, FADE = .05, .22  # seen from the table camera the eave hides a narrower ring
RIM = max(cut) + FOAM + FADE
print('WATER cut', [round(c, 2) for c in cut])
rubble = [(.44, -.16, .045), (.48, .02, .035), (.38, .26, .03), (-.08, .44, .03), (.26, -.36, .04)]
islet = (.42, .10, .13)


def cut_at(a):
    f = (a % (2 * math.pi)) / (2 * math.pi) * 36
    k = int(f) % 36
    t = f - int(f)
    return cut[k] * (1 - t) + cut[(k + 1) % 36] * t


def water_image(size=256):
    deep, crest, foam = (.04, .17, .24), (.12, .34, .42), (.78, .86, .90)
    rng = random.Random(143)
    px = [0.0] * (size * size * 4)
    spots = [(x, y, s * 1.6) for x, y, s in rubble] + [(islet[0], islet[1], islet[2] * 1.25)]
    for j in range(size):
        y = ((j + .5) / size - .5) * 2 * RIM
        for i in range(size):
            x = ((i + .5) / size - .5) * 2 * RIM
            d = math.hypot(x, y)
            a = math.atan2(y, x)
            edge = d - cut_at(a)
            ripple = .5 + .5 * math.sin(edge * 70 - 1.5 * math.sin(3 * a))
            t = ripple ** 3 * math.exp(-max(edge, 0) * 4)
            c = [deep[n] * (1 - t) + crest[n] * t for n in range(3)]
            froth = math.exp(-((edge - .012) / .022) ** 2) * (.75 + .25 * math.sin(a * 23 + 7 * math.sin(a * 5)))
            # Broken wave rings running out from the tower, fading with distance.
            for n in range(4):
                ring = .07 + n * .055
                arcs = max(0.0, math.sin(a * (5 + 2 * n) + 1.7 * n + 2 * math.sin(a * 3)))
                froth = max(froth, (.7 - .14 * n) * arcs * math.exp(-((edge - ring) / .009) ** 2))
            for sx, sy, sr in spots:
                froth = max(froth, .8 * math.exp(-((math.hypot(x - sx + centre.x, y - sy) - sr) / .015) ** 2))
            froth = min(1.0, froth)
            c = [c[n] * (1 - froth) + foam[n] * froth for n in range(3)]
            alpha = 1.0 if edge <= FOAM else max(0.0, 1 - (edge - FOAM) / FADE) ** 1.5
            k = (j * size + i) * 4
            px[k:k + 4] = [c[0], c[1], c[2], alpha]
    img = bpy.data.images.new('TowerWater', size, size, alpha=True)
    img.pixels.foreach_set(px)
    img.pack()
    return img


water = bpy.data.materials.new('TowerWater')
water.use_nodes = True
water.diffuse_color = (.035, .13, .19, 1)
nodes = water.node_tree.nodes
bsdf = nodes['Principled BSDF']
bsdf.inputs['Roughness'].default_value = .12
texture = nodes.new('ShaderNodeTexImage')
texture.image = water_image()
water.node_tree.links.new(texture.outputs['Color'], bsdf.inputs['Base Color'])
water.node_tree.links.new(texture.outputs['Alpha'], bsdf.inputs['Alpha'])
water.surface_render_method = 'BLENDED'
RINGS, SEGMENTS = 12, 48
verts, faces, uvs = [], [], []
for ring in range(RINGS + 1):
    for seg in range(SEGMENTS):
        a = 2 * math.pi * seg / SEGMENTS
        inner = .18
        d = inner + (cut_at(a) + FOAM + FADE - inner) * (ring / RINGS) ** .8
        edge = d - cut_at(a)
        z = WATER + .006 * math.sin(edge * 70 - 1.5 * math.sin(3 * a)) * math.exp(-max(edge, 0) * 3) * (edge > 0)
        x, y = d * math.cos(a), d * math.sin(a)
        verts.append((centre.x + x, y, z))
        uvs.append((.5 + x / (2 * RIM), .5 + y / (2 * RIM)))
verts.append((centre.x, 0, WATER))
uvs.append((.5, .5))
for ring in range(RINGS):
    for seg in range(SEGMENTS):
        n = (seg + 1) % SEGMENTS
        faces.append((ring * SEGMENTS + seg, ring * SEGMENTS + n, (ring + 1) * SEGMENTS + n, (ring + 1) * SEGMENTS + seg))
hub = len(verts) - 1
faces += [(hub, (seg + 1) % SEGMENTS, seg) for seg in range(SEGMENTS)]
common.mesh_object(model, 'Water', verts, faces, water, smooth=True, uvs=uvs)

# Rubble half under water, and a rock islet on the high side with a shrub and a small tree, as in the painting.
for i, (x, y, s) in enumerate(rubble):
    stone_pts = [Vector((x + s * math.cos(k * 2.1), y + s * .8 * math.sin(k * 2.1), WATER + s * (.1 + .8 * (k % 2))))
                 for k in range(6)] + [Vector((x, y, WATER - .015))]
    common.hull_object(model, f'Rubble {i}', stone_pts, rock)
ix, iy, ir = islet
islet_pts = [Vector((ix + ir * math.cos(k * .9) * (1 + .2 * math.sin(k * 2.3)), iy + ir * .75 * math.sin(k * .9),
                     WATER - .015 if k % 2 else WATER + .035)) for k in range(8)] + [Vector((ix, iy, WATER + .05))]
common.hull_object(model, 'Islet', islet_pts, rock, bevel=.006)
for i, (x, y, s) in enumerate([(.44, .14, .05), (.34, .02, .04)]):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=1, radius=s, location=(x, y, WATER + .04 + s * .4))
    tuft = bpy.context.object
    tuft.name = f'Shrub {i}'
    tuft.data.materials.append(moss)
    bpy.context.scene.collection.objects.unlink(tuft)
    model.objects.link(tuft)
    tuft.scale = (1.2, 1, .8)
trunk = common.lathe(model, 'Tree trunk', [(.012, WATER + .04), (.009, WATER + .17)], rock, sides=6, smooth=False)
common.transform(trunk, Matrix.Translation((.48, .16, 0)))
bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=1, radius=.055, location=(.48, .16, WATER + .20))
crown = bpy.context.object
crown.name = 'Tree crown'
crown.data.materials.append(moss)
bpy.context.scene.collection.objects.unlink(crown)
model.objects.link(crown)

# --- Mirror in X so that the front (+Y) shows the painting's view: leaning to the viewer's left.
mirror = Matrix.Diagonal((-1, 1, 1, 1))
for o in model.objects:
    o.data.transform(mirror @ o.matrix_world)
    o.matrix_world = Matrix.Identity(4)
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    bm.to_mesh(o.data)
    bm.free()
    o.data.update()

lo, hi = common.bounds(model)
glb = common.REPO / 'src/TCGEngine.Client/Assets/CardMiniatures' / f'{KEY}.glb'
tris = common.export_by_material(model, glb, 'ReliquaryTowerEjsing')
blend = Path(__file__).resolve().parent / 'source' / f'{KEY}.blend'
blend.parent.mkdir(exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=str(blend), compress=True)
print(f'MINIATURE {KEY} tris={tris} bounds={tuple(round(c, 3) for c in lo)}..{tuple(round(c, 3) for c in hi)} glb={glb}')
if render_dir:
    render_dir.mkdir(parents=True, exist_ok=True)
    common.studio(scene, (0, 0, .7), str(render_dir / KEY), [
        ('front', (0.0, 4.6, 1.3)),
        ('behind', (0.0, -4.6, 1.3)),  # the owner's side: mirrored, as a real miniature would be
        ('seat', (0.3, -3.4, 3.6)),
        ('three-quarter', (3.0, 3.0, 1.8))])
