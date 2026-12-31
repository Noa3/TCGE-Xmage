# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Sol Ring, Mike Bierek's Commander illustration (Scryfall illustration 146aaae4-...).

A plain gold band hovers above a faceted stone altar; a violet-white spiral fills the band and the
altar's top edge glows cyan. The painting shows the band upright, but the table camera looks down at
about 70 degrees, where an upright band collapses into a thin line. The band therefore leans 60 degrees
towards the opponent (its front), which the owner's camera sees almost face-on and the opposite seat
still sees as an open ring.

Run: blender -b --factory-startup -P tools/Art/CardMiniatures/sol_ring_bierek.py -- [--render <dir>]
"""
import math
import random
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import common  # noqa: E402

KEY = 'sol-ring-bierek'
args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
render_dir = Path(args[args.index('--render') + 1]) if '--render' in args else None

scene, model = common.reset('Sol Ring - Bierek')


def galaxy_image(size=192):
    """Spiral nebula, white core to violet arms to indigo rim; seeded star specks (pure Python:
    the distribution's Blender has no numpy)."""
    deep, violet, white = (.10, .05, .26), (.62, .38, 1.0), (1.0, .93, 1.0)
    px = [0.0] * (size * size * 4)
    for y in range(size):
        v = (y + .5) / size * 2 - 1
        for x in range(size):
            u = (x + .5) / size * 2 - 1
            r = math.hypot(u, v)
            a = math.atan2(v, u)
            lr = math.log(max(r, 1e-3))
            arms = (.5 + .5 * math.cos(2 * (a - 3.2 * lr))) ** 2.2 * math.exp(-((r - .45) / .38) ** 2)
            wisps = .5 + .5 * math.cos(5 * (a - 2.1 * lr) + 1.3)
            core = math.exp(-(r / .16) ** 2)
            t = min(1.0, 1.05 * core + .75 * arms + .18 * wisps * math.exp(-(r / .7) ** 2))
            dim = 1 - .55 * min(1.0, max(0.0, (r - .78) / .22))
            i = (y * size + x) * 4  # Blender rows run bottom-up; the spiral does not care.
            for c in range(3):
                base = deep[c] * (1 - t) + violet[c] * t
                px[i + c] = (base * (1 - core) + white[c] * core) * dim
            px[i + 3] = 1.0
    rng = random.Random(269)
    for _ in range(140):
        x, y = rng.randrange(size), rng.randrange(size)
        if math.hypot((x + .5) / size * 2 - 1, (y + .5) / size * 2 - 1) < .95:
            i = (y * size + x) * 4
            px[i:i + 3] = [max(px[i], .95), max(px[i + 1], .95), 1.0]
    img = bpy.data.images.new('SolRingPortal', size, size, alpha=False)
    img.pixels.foreach_set(px)
    img.pack()
    return img


stone = common.material('SolRingStone', (.05, .06, .075), roughness=.7)
rim = common.material('SolRingRimGlow', (.20, .75, 1.0), roughness=.4, emission=(.20, .80, 1.0), strength=1.4)
gold = common.material('SolRingGold', (.86, .62, .30), roughness=.26, metallic=.85, emission=(.95, .62, .25), strength=.18)
portal = common.material('SolRingPortal', (1, 1, 1), roughness=.5, emission=(1, 1, 1), strength=1.6,
                         texture=galaxy_image(), double_sided=True)

# --- Altar: octagonal foot, column, capital slab, glowing top inlay and four keel buttresses.
OCT = 8
PH = math.pi / 8  # flat octagon faces toward +-X and +-Y
foot = common.lathe(model, 'Altar foot', [(.34, 0), (.34, .045), (.30, .06)], stone, sides=OCT, smooth=False, phase=PH)
column = common.lathe(model, 'Altar column', [(.23, .06), (.21, .33), (.25, .36)], stone, sides=OCT, smooth=False, phase=PH)
slab = common.lathe(model, 'Altar slab', [(.30, .36), (.46, .40), (.46, .445), (.40, .46)], stone, sides=OCT, smooth=False, phase=PH)
for o in (foot, column, slab):
    common.add_bevel(o, .008)
# Light from the portal pools on the altar top: a glowing octagonal annulus with a raised bright lip.
inlay = common.lathe(model, 'Altar inlay glow', [(.26, .461), (.405, .461), (.43, .452), (.432, .456), (.41, .466)], rim,
                     sides=OCT, smooth=False, cap_top=False, cap_bottom=False, phase=PH)
for k in range(4):
    a = k * math.pi / 2
    rot = Matrix.Rotation(a, 3, 'Z')
    pts = [rot @ Vector(p) for p in [
        # top face: tangential +-w, radial in/out, slightly proud of the slab
        (-.085, .18, .50), (.085, .18, .50), (-.085, .50, .48), (.085, .50, .48),
        (-.05, .52, .43), (.05, .52, .43),
        # keel ridge and the point it narrows to under the slab
        (0, .47, .30), (0, .27, .12), (-.03, .22, .30), (.03, .22, .30)]]
    common.hull_object(model, f'Altar keel {k}', [Vector(p) for p in pts], stone, bevel=.006)
    edge = [rot @ Vector(p) for p in [(-.07, .49, .482), (.07, .49, .482), (-.07, .505, .474), (.07, .505, .474),
                                      (-.07, .49, .49), (.07, .49, .49)]]
    common.hull_object(model, f'Keel glow {k}', edge, rim)

# The altar is a support, not the subject: keep its footprint inside the ring's.
for o in list(model.objects):
    common.transform(o, Matrix.Diagonal((.82, .82, 1, 1)))

# --- The ring: a gold band (flat, deeper than it is thick) facing +-Y, hovering over the altar.
R, RADIAL, DEPTH, CZ = .33, .03, .045, .72
TILT = Matrix.Translation((0, 0, CZ)) @ Matrix.Rotation(math.radians(-60), 4, 'X') @ Matrix.Translation((0, 0, -CZ))
N, K = 96, 16
verts, faces = [], []
for i in range(N):
    a = 2 * math.pi * i / N
    for j in range(K):
        h = 2 * math.pi * j / K
        rr = R + RADIAL * math.cos(h)
        y = DEPTH * math.sin(h) * (.85 + .15 * abs(math.cos(h)))
        verts.append((rr * math.cos(a), y, CZ + rr * math.sin(a)))
for i in range(N):
    for j in range(K):
        i2, j2 = (i + 1) % N, (j + 1) % K
        faces.append((i * K + j, i2 * K + j, i2 * K + j2, i * K + j2))
common.transform(common.mesh_object(model, 'Ring band', verts, faces, gold, smooth=True), TILT)

# --- Portal disc inside the band (double-sided emissive spiral).
PR, S = R - RADIAL * .55, 48
verts = [(0, 0, CZ)] + [(PR * math.cos(2 * math.pi * i / S), 0, CZ + PR * math.sin(2 * math.pi * i / S)) for i in range(S)]
faces = [(0, 1 + i, 1 + (i + 1) % S) for i in range(S)]
uvs = [(.5 + (vx / PR) * .5, .5 + ((vz - CZ) / PR) * .5) for vx, _, vz in verts]
common.transform(common.mesh_object(model, 'Ring portal', verts, faces, portal, smooth=False, uvs=uvs), TILT)

lo, hi = common.bounds(model)
glb = common.REPO / 'src/TCGEngine.Client/Assets/CardMiniatures' / f'{KEY}.glb'
tris = common.export_by_material(model, glb, 'SolRingBierek')
blend = Path(__file__).resolve().parent / 'source' / f'{KEY}.blend'
blend.parent.mkdir(exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=str(blend), compress=True)
print(f'MINIATURE {KEY} tris={tris} bounds={tuple(round(c, 3) for c in lo)}..{tuple(round(c, 3) for c in hi)} glb={glb}')
if render_dir:
    render_dir.mkdir(parents=True, exist_ok=True)
    common.studio(scene, (0, 0, .55), str(render_dir / KEY), [
        ('front', (0.0, 3.6, 1.0)),          # what the opponent sees, close to the illustration's view
        ('seat', (0.25, -2.6, 2.9)),         # the owner's camera looks over the card from behind
        ('three-quarter', (2.4, 2.4, 1.4))])
