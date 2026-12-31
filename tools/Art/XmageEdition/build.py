#!/usr/bin/env python3
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Application icon and boot splash of the XMage edition (Assets/XmageEdition), drawn from the numbers below.
Usage: python3 tools/Art/XmageEdition/build.py      Needs rsvg-convert, ImageMagick, Pillow and numpy.
The mark: two cards crossed to an X, one lavender and one mint, the edition's two colours. The name plate is a render of
its own (kept as Assets/XmageEdition/name-plate.png); the splash puts it on the menu's backdrop."""
import os, struct, subprocess
import numpy as np
from PIL import Image, ImageFilter
HERE = os.path.dirname(os.path.abspath(__file__)); ASSETS = os.path.join(HERE, '../../../src/TCGEngine.Client/Assets')
OUT = os.path.join(ASSETS, 'XmageEdition')
NIGHT = (7, 6, 10)  # the palette's Backdrop; also the splash's background colour in edition.json

DEFS = ('<linearGradient id="l" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#efeafc"/><stop offset=".5" stop-color="#b6a9ea"/><stop offset="1" stop-color="#7d6fc0"/></linearGradient>'
        '<linearGradient id="m" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#d9ffee"/><stop offset=".5" stop-color="#66ecb0"/><stop offset="1" stop-color="#259e74"/></linearGradient>'
        '<radialGradient id="b" cx=".5" cy=".42" r=".8"><stop offset="0" stop-color="#3b3163"/><stop offset=".55" stop-color="#1b1730"/><stop offset="1" stop-color="#0a0911"/></radialGradient>')


def card(angle, fill, line, mono=False):
    """One card of the X round the middle of a 1024 field: the body, an inner line and the picture's lower edge."""
    body = f'<rect x="394" y="152" width="236" height="720" rx="44" fill="{fill}"/>'
    inner = '' if mono else (f'<rect x="420" y="178" width="184" height="668" rx="24" fill="none" stroke="{line}" stroke-width="10" stroke-opacity=".55"/>')
    return f'<g transform="rotate({angle} 512 512)">{body}{inner}</g>'


def mark(mono=False):
    if mono:
        return (card(38, '#fff', '', True).replace('fill="#fff"', 'fill="#fff" fill-opacity=".62"') + card(-38, '#fff', '', True))
    gap = '<g transform="rotate(-38 512 512)"><rect x="376" y="134" width="272" height="756" rx="58" fill="#120f20" fill-opacity=".8"/></g>'
    return card(38, 'url(#m)', '#0c3a2a') + gap + card(-38, 'url(#l)', '#2c2454')


def svg(name, size, body):
    with open(os.path.join(OUT, name + '.svg'), 'w', newline='\n') as f:
        f.write(f'<svg xmlns="http://www.w3.org/2000/svg" width="{size}" height="{size}" viewBox="0 0 {size} {size}">\n<defs>{DEFS}</defs>\n{body}\n</svg>\n')


def png(source, size, name=None):
    path = os.path.join(OUT, (name or f'{source}-{size}') + '.png')
    subprocess.run(['rsvg-convert', '-w', str(size), '-h', str(size), os.path.join(OUT, source + '.svg'), '-o', path], check=True)
    return path


def splash():
    """2400x1080, shown with the "Cover" rule: what matters lies in the middle 1190x1000, the rim is the night colour."""
    wide, high = 2400, 1080
    back = Image.open(os.path.join(ASSETS, 'UI/Menu/xmage/menu-backdrop.png')).convert('RGB')
    back = back.resize((wide, round(back.height * wide / back.width)), Image.LANCZOS)
    top = (back.height - high) // 2
    pic = np.asarray(back.crop((0, top, wide, top + high)).filter(ImageFilter.GaussianBlur(5)), dtype=np.float32) / 255
    y, x = np.mgrid[0:high, 0:wide].astype(np.float32); u, v = (x - wide / 2) / (wide / 2), (y - high / 2) / (high / 2)
    keep = np.clip(1.15 - np.sqrt(u * u * .55 + v * v) * 1.05, 0, 1)[..., None] ** 1.6
    night = np.array(NIGHT, np.float32) / 255
    image = Image.fromarray((np.clip(night + (pic * .5 - night) * keep, 0, 1) * 255 + .5).astype(np.uint8)).convert('RGBA')
    plate = Image.open(os.path.join(OUT, 'name-plate.png')).convert('RGBA')
    plate = plate.resize((1060, round(plate.height * 1060 / plate.width)), Image.LANCZOS)
    shade = Image.new('RGBA', image.size, (0, 0, 0, 0)); cast = Image.new('RGBA', plate.size, (0, 0, 0, 0))
    cast.putalpha(plate.getchannel('A').point(lambda a: int(a * .7)))
    place = ((wide - plate.width) // 2, (high - plate.height) // 2)
    shade.alpha_composite(cast, (place[0], place[1] + 10)); image.alpha_composite(shade.filter(ImageFilter.GaussianBlur(26)))
    image.alpha_composite(plate, place)
    image.convert('RGB').save(os.path.join(OUT, 'boot-splash.png'), optimize=True)


frame = ('<rect width="1024" height="1024" rx="224" fill="url(#b)"/><rect x="10" y="10" width="1004" height="1004" rx="214" fill="none" '
         'stroke="#8d80c4" stroke-width="12" stroke-opacity=".6"/>')
svg('icon', 1024, frame + f'<g transform="translate(512 512) scale(1.1) translate(-512 -512)">{mark()}</g>')
files = {size: png('icon', size) for size in (1024, 512, 256, 192, 48)}
small = {size: png('icon', size, f'tmp-{size}') for size in (16, 24, 32, 64, 128)}
subprocess.run(['magick', *(small.get(s) or files[s] for s in (16, 24, 32, 48, 64, 128, 256)), os.path.join(OUT, 'icon.ico')], check=True)
# icns: PNG pictures in Apple's container, by their type codes.
entries = [(b'icp4', small[16]), (b'icp5', small[32]), (b'icp6', small[64]), (b'ic07', small[128]), (b'ic08', files[256]), (b'ic09', files[512]), (b'ic10', files[1024])]
blob = b''.join(code + struct.pack('>I', os.path.getsize(path) + 8) + open(path, 'rb').read() for code, path in entries)
open(os.path.join(OUT, 'icon.icns'), 'wb').write(b'icns' + struct.pack('>I', len(blob) + 8) + blob)
for path in small.values(): os.remove(path)
# Android's adaptive icon: 108 dp, of which the middle 66 always stay visible; the mark fills those.
svg('android-background', 432, '<rect width="432" height="432" fill="url(#b)"/>')
place = 'translate(216 216) scale(.32) translate(-512 -512)'
svg('android-foreground', 432, f'<g transform="{place}">{mark()}</g>')
svg('android-monochrome', 432, f'<g transform="{place}">{mark(True)}</g>')
for part in ('background', 'foreground', 'monochrome'): png(f'android-{part}', 432, f'android-{part}')
splash()
print('Written to', os.path.normpath(OUT))
