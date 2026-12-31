#!/usr/bin/env python3
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Generate the Magic colour-identity table (CR 903.4, 903.5c-d) from Scryfall's oracle_cards bulk file.

WHY
---
Commander 1v1, Brawl and Oathbreaker decks may only hold cards whose colour identity lies inside their
commander's (CR 903.5c), and a card with a basic land type only when every colour that type produces does
(CR 903.5d). The engine's catalogue (`Utils/mtg-cards-data.txt`) cannot answer that exactly: it lists the
back face of a double-faced card as a row of its own with nothing tying it to its front (CR 903.4d counts the
back face), and its rules text still carries reminder text (CR 903.4c ignores it). Scryfall publishes the
identity Wizards' rules define for every card in the same `oracle_cards` bulk file the format-legality table
is generated from (`generate_format_legality.py`), so this script turns that field into a small embedded
table instead of re-deriving it from card text.

The older Commander metadata (`Data/VerifiedCommanderDeckCards.json`, 717 cards from retained API receipts)
was what the formats `commander` and `commander-teams` read until December 2026; since then every format with a
commander reads this table (all 717 cards are in it with the same identity).

FORMAT
------
    Name|<colour identity: letters of WUBRG, in that order>|<colours of the card's basic land types>

The third field lists the colours its basic land types produce (Plains W, Island U, Swamp B, Mountain R,
Forest G), taken from the type line of every face. Empty fields are written as nothing (`Wastes||`).
A name is written once; the faces of a two-faced, split or adventure card are written too (a deck list may
name a face) with the whole card's values (CR 903.4d), unless that face name is another card's name or the
cards sharing it disagree - then the face is left out, because unknown beats wrong. Cards that are not
legal, banned or restricted in any of the thirteen formats the legality table tracks are left out: no format
that asks for a colour identity can hold them, and a missing name reads as "unknown" (fail closed). The catalogue's
own spellings of Scryfall cards (`catalogue-name-aliases.tsv`, checked by hand) are written with their card's values.

USAGE
-----
    python3 tools/magic-formats/generate_color_identity.py            # bulk file -> embedded table
    python3 tools/magic-formats/generate_color_identity.py --verify   # committed == fresh generation

The bulk file is the one `generate_format_legality.py --download` caches in `$TCG_SCRATCH/scryfall` (or
`--cache`). The output names the bulk file it was built from and nothing else time-dependent, so the same
input gives the same bytes on any day.
"""

from __future__ import annotations

import argparse
import gzip
import json
import os
import sys
from pathlib import Path

from catalogue_names import LEDGER, apply_aliases, read_ledger

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
OUTPUT = ROOT / "src" / "TCGEngine.Games.Magic" / "Data" / "ColorIdentity.txt"

# The same thirteen keys as generate_format_legality.py: a card legal in none of them is left out.
FORMATS = ("standard", "pioneer", "modern", "legacy", "vintage", "pauper", "historic", "timeless",
           "alchemy", "brawl", "standardbrawl", "commander", "oathbreaker")
WUBRG = "WUBRG"
BASIC_LAND_TYPES = (("Plains", "W"), ("Island", "U"), ("Swamp", "B"), ("Mountain", "R"), ("Forest", "G"))


def cache_dir(arg: str | None) -> Path:
    if arg:
        return Path(arg)
    scratch = os.environ.get("TCG_SCRATCH")
    if not scratch:
        sys.exit("set TCG_SCRATCH or pass --cache <dir> for the Scryfall bulk file")
    return Path(scratch) / "scryfall"


def newest(cache: Path, prefix: str) -> Path:
    files = sorted(cache.glob(f"{prefix}-*.jsonl.gz"))
    if not files:
        sys.exit(f"no {prefix}-*.jsonl.gz in {cache}; run generate_format_legality.py --download")
    return files[-1]


def read_jsonl(path: Path):
    with gzip.open(path, "rt", encoding="utf-8") as handle:
        for line in handle:
            line = line.strip()
            if line:
                yield json.loads(line)


def ordered(letters) -> str:
    letters = set(letters)
    unknown = letters - set(WUBRG)
    if unknown:
        raise ValueError(f"colour letters outside WUBRG: {sorted(unknown)}")
    return "".join(c for c in WUBRG if c in letters)


def basic_land_colours(card: dict) -> str:
    lines = [card.get("type_line") or ""] + [face.get("type_line") or "" for face in card.get("card_faces") or []]
    words = set(" ".join(lines).replace("—", " ").split())
    return "".join(colour for land, colour in BASIC_LAND_TYPES if land in words)


def generate(cards_path: Path, ledger: Path = LEDGER) -> str:
    rows: dict[str, str] = {}
    faces: dict[str, set[str]] = {}
    known: set[str] = set()
    for card in read_jsonl(cards_path):
        known.add(card["name"])
        known.update(face["name"] for face in card.get("card_faces") or [] if face.get("name"))
        legal = card.get("legalities") or {}
        missing = [f for f in FORMATS if f not in legal]
        if missing:
            raise ValueError(f"{card['name']}: no legality for {missing}")
        if all(legal[f] == "not_legal" for f in FORMATS):
            continue
        if "color_identity" not in card:
            raise ValueError(f"{card['name']}: no color_identity")
        value = f"{ordered(card['color_identity'])}|{ordered(basic_land_colours(card))}"
        name = card["name"]
        if name in rows and rows[name] != value:
            raise ValueError(f"two oracle cards named {name!r} with different values")
        rows[name] = value
        for face in card.get("card_faces") or []:
            if face.get("name") and face["name"] != name:
                faces.setdefault(face["name"], set()).add(value)

    for face, values in faces.items():
        if face in rows or len(values) != 1:
            continue  # the face is also a card's own name, or its cards disagree: leave it unknown
        rows[face] = next(iter(values))

    # The catalogue's own spellings of Scryfall cards (catalogue-name-aliases.tsv, checked by hand).
    aliases = apply_aliases(rows, known, read_ledger(ledger))

    for name in rows:
        if "|" in name or "\n" in name:
            raise ValueError(f"name {name!r} cannot be written in this format")
    header = [
        "# Generated by tools/magic-formats/generate_color_identity.py - do not edit by hand.",
        f"# Source: Scryfall {cards_path.name}",
        f"# Catalogue spellings: {aliases} names from {ledger.name}",
        "# Fields: name|colour identity (CR 903.4)|colours of its basic land types (CR 903.5d), letters of WUBRG.",
    ]
    body = [f"{name}|{rows[name]}" for name in sorted(rows)]
    return "\n".join(header + body) + "\n"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--cache", help="directory of the Scryfall bulk files (default $TCG_SCRATCH/scryfall)")
    parser.add_argument("--verify", action="store_true", help="fail when the committed table differs")
    parser.add_argument("--cards", help="oracle_cards .jsonl.gz to use (default: newest in the cache)")
    parser.add_argument("--out", help="write here instead of the embedded table (for a byte comparison)")
    args = parser.parse_args()
    cards = Path(args.cards) if args.cards else newest(cache_dir(args.cache), "oracle-cards")
    text = generate(cards)
    if args.verify:
        current = OUTPUT.read_text(encoding="utf-8") if OUTPUT.exists() else ""
        if current != text:
            print(f"STALE: {OUTPUT} differs from a fresh generation from {cards.name}", file=sys.stderr)
            return 1
        print(f"OK: {OUTPUT} is current")
        return 0
    target = Path(args.out) if args.out else OUTPUT
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(text, encoding="utf-8", newline="\n")
    print(f"wrote {target} ({text.count(chr(10)) - 4} names)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
