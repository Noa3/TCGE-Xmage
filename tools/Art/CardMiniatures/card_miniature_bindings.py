#!/usr/bin/env python3
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Rewrite the printing table of src/TCGEngine.Client/Scripts/Presentation/CardMiniatureCatalog.cs.

A card miniature depicts one illustration, so it is bound to exactly the printings that carry that
illustration (Scryfall's `illustration_id`), never to a card name: Sol Ring has 75 different paintings.

Usage: card_miniature_bindings.py <scryfall prints json>...
Each file is a saved `/cards/search?q=!"<name>"&unique=prints` result, downloaded by hand so a run is
repeatable and makes no request of its own:
  curl -s -H 'User-Agent: TCGEngine-art' 'https://api.scryfall.com/cards/search?q=%21%22Sol%20Ring%22&unique=prints'

The local catalogue names a printing by its full set name ("Commander 2013"), other deck sources by
Scryfall's set code ("C13"); a binding accepts either. Set names come from Scryfall and from
src/TCGEngine.Games.Magic/Data/SetCodes.txt (catalogue name -> code), so a catalogue spelling that differs
from Scryfall's is still found.
"""
import json
import pathlib
import re
import sys

REPO = pathlib.Path(__file__).resolve().parents[3]
TARGET = REPO / 'src/TCGEngine.Client/Scripts/Presentation/CardMiniatureCatalog.cs'
SET_CODES = REPO / 'src/TCGEngine.Games.Magic/Data/SetCodes.txt'
CATALOGUE = REPO / 'Utils/mtg-cards-data.txt'

# key -> (card name, illustration id). Keep in step with the entries in CardMiniatureCatalog.cs.
MODELS = {
    'sol-ring-bierek': ('Sol Ring', '146aaae4-93f4-409a-be32-010e86d137da'),
    'reliquary-tower-ejsing': ('Reliquary Tower', 'dc0df863-735d-4e69-9b00-f91422b8b530'),
}


def names_by_code():
    names = {}
    for line in SET_CODES.read_text(encoding='utf-8').splitlines():
        if not line or line.startswith('#'):
            continue
        name, *codes = line.split('|')
        for code in codes:
            if code:
                names.setdefault(code.upper(), set()).add(name)
    return names


def main(paths):
    prints = [c for p in paths for c in json.loads(pathlib.Path(p).read_text(encoding='utf-8'))['data']]
    catalogue_names = names_by_code()
    blocks = []
    for key, (card, illustration) in MODELS.items():
        rows = set()
        for c in prints:
            if c['name'] != card or c.get('illustration_id') != illustration:
                continue
            code = c['set'].upper()
            for set_name in {code, c['set_name'], *catalogue_names.get(code, ())}:
                rows.add((set_name, c['collector_number']))
        if not rows:
            sys.exit(f'no printing of {card} carries illustration {illustration}')
        body = ',\n'.join(f'            ("{s}", "{n}")' for s, n in sorted(rows, key=lambda r: (r[0].lower(), r[1])))
        blocks.append(f'        ["{key}"] = [\n{body},\n        ],')
        local = [l.split('|')[:3] for l in CATALOGUE.read_text(encoding='utf-8').splitlines() if l.startswith(card + '|')] \
            if CATALOGUE.exists() else []
        bound = [r for r in local if (r[1], r[2]) in rows]
        print(f'{key}: {len(rows)} set spellings; local catalogue {len(bound)}/{len(local)} {card} rows bound')
    text = TARGET.read_text(encoding='utf-8')
    new, n = re.subn(r'(// <generated-bindings>\r?\n).*?(\s*// </generated-bindings>)',
                     lambda m: m.group(1) + '\n'.join(blocks) + m.group(2), text, flags=re.S)
    if n != 1:
        sys.exit('generated-bindings markers not found exactly once')
    if new != text:
        TARGET.write_text(new, encoding='utf-8', newline='')
    print('wrote' if new != text else 'unchanged', TARGET)


if __name__ == '__main__':
    main(sys.argv[1:])
