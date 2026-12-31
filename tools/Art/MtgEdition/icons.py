#!/usr/bin/env python3
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Application icon of TCGE MTG from its own render, the victory crest, and both name plates cut to their letters."""
import os
from PIL import Image, ImageDraw
CLIENT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../../src/TCGEngine.Client'))
for edition, source in (('MtgEdition', 'MtgEdition/crest-victory.png'),):
    path = f'{CLIENT}/Assets/{source}'
    if not os.path.exists(path): continue
    art = Image.open(path).convert('RGBA'); w, h = art.size; side = min(w, h)
    art = art.crop(((w - side) // 2, (h - side) // 2, (w + side) // 2, (h + side) // 2)).resize((1024, 1024), Image.LANCZOS)
    ground = Image.new('RGBA', (1024, 1024), (10, 20, 22, 255))
    ground.alpha_composite(art)
    mask = Image.new('L', (1024, 1024), 0); ImageDraw.Draw(mask).rounded_rectangle([0, 0, 1023, 1023], 200, fill=255)
    ground.putalpha(mask)
    for size in (1024, 512, 256, 192, 48): ground.resize((size, size), Image.LANCZOS).save(f'{CLIENT}/Assets/{edition}/icon-{size}.png')
    ground.save(f'{CLIENT}/Assets/{edition}/icon.ico', sizes=[(256, 256), (48, 48), (32, 32), (16, 16)])
for edition in ('MtgEdition', 'XmageEdition'):
    # The name plate is kept to its letters, so the menu can show it large.
    path = f'{CLIENT}/Assets/{edition}/name-plate.png'
    if os.path.exists(path):
        plate = Image.open(path); x0, y0, x1, y1 = plate.getbbox(); pad = 18
        if (x0, y0) > (pad, pad): plate.crop((x0 - pad, y0 - pad, x1 + pad, y1 + pad)).save(path)
print('icons written')
