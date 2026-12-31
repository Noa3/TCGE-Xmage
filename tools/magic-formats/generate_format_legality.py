#!/usr/bin/env python3
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Generate the Magic format-legality table (and Commander bracket markers) from Scryfall bulk data.

WHY
---
A Magic format is mostly a list of which cards a deck may hold: Standard's sets, Modern's banned list,
Vintage's restricted list, Pauper's "printed at common". None of that is in the engine's catalogue
(`Utils/mtg-cards-data.txt`, a local file without legality), and none of it can be derived from card
text. Scryfall publishes the per-card legality Wizards announces, for every format Scryfall tracks, in
its `oracle_cards` bulk file; this script turns it into a small embedded table.

The same table carries three Commander Brackets markers (magic.wizards.com/en/formats/commander):

    G  on the official Game Changers list (Scryfall's `game_changer`, which follows the official list)
    M  "mass land denial" - Scryfall Tagger's oracle tag of that name, whose description is the official
       definition; the tag membership itself is community-curated, not an official Wizards list
    T  "extra turn" - Scryfall Tagger's oracle tag (community-curated)

FORMAT
------
    Name|<one status letter per format, in FORMATS order>|<flags>

Status letters: L legal, N not legal, B banned, R restricted. A name is written once; the faces of a
two-faced, split or adventure card are written too (a deck list may name a face), unless that face name
belongs to another card with different values, in which case the face is left out (unknown beats wrong).
Cards that are not legal anywhere and carry no flag are left out: a missing name reads as "not legal".
The engine's catalogue spells some cards differently (a preview name, a lost accent): the hand-checked ledger
`catalogue-name-aliases.tsv` writes each such catalogue name with its Scryfall card's values (`catalogue_names.py`).

USAGE
-----
    python3 tools/magic-formats/generate_format_legality.py --download   # fetch the two bulk files first
    python3 tools/magic-formats/generate_format_legality.py              # bulk files -> embedded table
    python3 tools/magic-formats/generate_format_legality.py --verify     # committed == fresh generation

The bulk files are large (about 30 MB compressed) and are not committed; they are cached in
`$TCG_SCRATCH/scryfall` (or `--cache`). The output names the bulk files it was built from and nothing
else time-dependent, so the same inputs give the same bytes on any day.
"""

from __future__ import annotations

import argparse
import gzip
import json
import os
import sys
import urllib.request
from pathlib import Path

from catalogue_names import LEDGER, apply_aliases, read_ledger

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
OUTPUT = ROOT / "src" / "TCGEngine.Games.Magic" / "Data" / "FormatLegality.txt"
BULK_INDEX = "https://api.scryfall.com/bulk-data"
USER_AGENT = "TCGEngine-format-legality/1.0"

# Order is part of the file format: the reader indexes letters by this list (MagicFormatLegality.Keys).
FORMATS = ("standard", "pioneer", "modern", "legacy", "vintage", "pauper", "historic", "timeless",
           "alchemy", "brawl", "standardbrawl", "commander", "oathbreaker")
STATUS = {"legal": "L", "not_legal": "N", "banned": "B", "restricted": "R"}
MASS_LAND_DENIAL, EXTRA_TURN = "mass-land-denial", "extra-turn"


def cache_dir(arg: str | None) -> Path:
    if arg:
        return Path(arg)
    scratch = os.environ.get("TCG_SCRATCH")
    if not scratch:
        sys.exit("set TCG_SCRATCH or pass --cache <dir> for the Scryfall bulk files")
    return Path(scratch) / "scryfall"


def download(cache: Path) -> None:
    request = urllib.request.Request(BULK_INDEX, headers={"User-Agent": USER_AGENT, "Accept": "application/json"})
    with urllib.request.urlopen(request, timeout=60) as response:
        entries = {entry["type"]: entry for entry in json.load(response)["data"]}
    cache.mkdir(parents=True, exist_ok=True)
    for kind in ("oracle_cards", "oracle_tags"):
        uri = entries[kind]["jsonl_download_uri"]  # the bulk index names no plain download_uri
        target = cache / uri.rsplit("/", 1)[1]
        if not target.exists():
            urllib.request.urlretrieve(uri, target)
        print(f"{kind}: {target}")


def newest(cache: Path, prefix: str) -> Path:
    files = sorted(cache.glob(f"{prefix}-*.jsonl.gz"))
    if not files:
        sys.exit(f"no {prefix}-*.jsonl.gz in {cache}; run with --download")
    return files[-1]


def read_jsonl(path: Path):
    with gzip.open(path, "rt", encoding="utf-8") as handle:
        for line in handle:
            line = line.strip()
            if line:
                yield json.loads(line)


def generate(cards_path: Path, tags_path: Path, ledger: Path = LEDGER) -> str:
    tagged: dict[str, set[str]] = {MASS_LAND_DENIAL: set(), EXTRA_TURN: set()}
    for tag in read_jsonl(tags_path):
        if tag.get("slug") in tagged:
            tagged[tag["slug"]].update(t["oracle_id"] for t in tag.get("taggings", []))
    for slug, ids in tagged.items():
        if not ids:
            raise ValueError(f"the tag {slug} is missing or empty in {tags_path.name}")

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
        codes = "".join(STATUS[legal[f]] for f in FORMATS)
        flags = ("G" if card.get("game_changer") else "") \
            + ("M" if card.get("oracle_id") in tagged[MASS_LAND_DENIAL] else "") \
            + ("T" if card.get("oracle_id") in tagged[EXTRA_TURN] else "")
        if set(codes) == {"N"} and not flags:
            continue
        value = f"{codes}|{flags}"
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
        "# Generated by tools/magic-formats/generate_format_legality.py - do not edit by hand.",
        f"# Source: Scryfall {cards_path.name}, {tags_path.name}",
        f"# Catalogue spellings: {aliases} names from {ledger.name}",
        "# Formats: " + " ".join(FORMATS),
        "# Status: L legal, N not legal, B banned, R restricted. Flags: G Game Changer (official list),",
        "# M mass land denial, T extra turn (both Scryfall Tagger oracle tags, community-curated).",
    ]
    body = [f"{name}|{rows[name]}" for name in sorted(rows)]
    return "\n".join(header + body) + "\n"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--cache", help="directory of the Scryfall bulk files (default $TCG_SCRATCH/scryfall)")
    parser.add_argument("--download", action="store_true", help="fetch the newest bulk files into the cache")
    parser.add_argument("--verify", action="store_true", help="fail when the committed table differs")
    parser.add_argument("--cards", help="oracle_cards .jsonl.gz to use (default: newest in the cache)")
    parser.add_argument("--tags", help="oracle_tags .jsonl.gz to use (default: newest in the cache)")
    args = parser.parse_args()
    cache = cache_dir(args.cache)
    if args.download:
        download(cache)
    cards = Path(args.cards) if args.cards else newest(cache, "oracle-cards")
    tags = Path(args.tags) if args.tags else newest(cache, "oracle-tags")
    text = generate(cards, tags)
    if args.verify:
        current = OUTPUT.read_text(encoding="utf-8") if OUTPUT.exists() else ""
        if current != text:
            print(f"STALE: {OUTPUT} differs from a fresh generation from {cards.name}", file=sys.stderr)
            return 1
        print(f"OK: {OUTPUT} is current")
        return 0
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    OUTPUT.write_text(text, encoding="utf-8", newline="\n")
    print(f"wrote {OUTPUT} ({text.count(chr(10)) - 6} names)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
