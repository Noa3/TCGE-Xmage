#!/usr/bin/env python3
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Generate the Vanguard avatar catalogue for the Magic module.

WHY A SEPARATE CATALOGUE
------------------------
The Magic catalogue (`Utils/mtg-cards-data.txt`) holds no vanguard card: the card type exists only for
the Vanguard casual variant (CR 313, 902) and the catalogue's source never exported it. The rules need
each avatar's printed name, Oracle text and its two modifiers - the hand modifier (CR 211) and the life
modifier (CR 212) - to put the avatar into the command zone (CR 902.3), start its owner at 20 plus the
life modifier (CR 902.4) with seven plus the hand modifier cards (CR 902.5), and show the card to the
players. They come from Scryfall's `oracle_cards` bulk file (or its public search) and are written here
as a small embedded resource.

WHAT IS IN IT
-------------
Every vanguard card of an official Vanguard product:

    pvan  Vanguard (the 1997-1999 paper cards)
    pmoa  Magic Online Avatars

Left out on purpose, and named so the omission is a decision rather than a gap:

    cmb2  "Mystery Booster Playtest Cards 2021" - Ral's Vanguard, a playtest card whose "Requirement"
          line no comprehensive rule describes

Which of these cards the rules can actually run is NOT data: the rules module keeps that list in code
next to the implementation (`VanguardImplementation.Names`), so a card can never be marked playable by
editing this file. Card text is committed; art is not (same position as the rest of the Magic module).

USAGE
-----
    python3 tools/vanguard/generate_vanguard_cards.py --extract <oracle-cards-*.jsonl.gz>  # refresh source/ from a bulk file
    python3 tools/vanguard/generate_vanguard_cards.py --fetch      # refresh source/ from Scryfall's search
    python3 tools/vanguard/generate_vanguard_cards.py              # source/ -> embedded JSON
    python3 tools/vanguard/generate_vanguard_cards.py --verify     # committed == fresh generation

The output is deterministic (sorted by name, fixed key order, LF, trailing newline). `dataVersion` is a
content hash of the card rows, not a date.
"""

from __future__ import annotations

import argparse
import gzip
import hashlib
import json
import re
import sys
import time
import urllib.request
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
SOURCE = HERE / "source" / "scryfall-vanguards.json"
OUTPUT = ROOT / "src" / "TCGEngine.Games.Magic" / "Data" / "vanguard-cards.json"

SEARCH = "https://api.scryfall.com/cards/search?q=t%3Avanguard&unique=cards&order=name"
OFFICIAL_SETS = {"pvan", "pmoa"}
USER_AGENT = "TCGEngine-vanguard-catalogue/1.0"
KEPT_FIELDS = ("id", "oracle_id", "name", "set", "set_name", "collector_number", "layout", "type_line",
               "oracle_text", "hand_modifier", "life_modifier")
MODIFIER = re.compile(r"\A[+-]?[0-9]{1,2}\Z")


def _write_source(cards: list[dict], fetched_at: str, origin: str) -> None:
    cards = sorted(cards, key=lambda card: (card["name"], card["set"], card["collector_number"]))
    SOURCE.parent.mkdir(parents=True, exist_ok=True)
    payload = {"fetchedAt": fetched_at, "origin": origin, "cards": cards}
    SOURCE.write_text(json.dumps(payload, ensure_ascii=False, indent=1, sort_keys=True) + "\n", encoding="utf-8")
    print(f"archived {len(cards)} vanguard cards -> {SOURCE}")


def is_vanguard(card: dict) -> bool:
    return card.get("layout") == "vanguard" or str(card.get("type_line", "")).startswith("Vanguard")


def extract(bulk: Path) -> None:
    """Archive the vanguard rows of a Scryfall `oracle_cards` bulk file (JSON lines, gzip or plain)."""
    opener = gzip.open if bulk.suffix == ".gz" else open
    cards = []
    with opener(bulk, "rt", encoding="utf-8") as stream:
        for line in stream:
            line = line.strip().rstrip(",")
            if not line or line in ("[", "]"):
                continue
            card = json.loads(line)
            if is_vanguard(card):
                cards.append({key: card.get(key) for key in KEPT_FIELDS})
    # The bulk file names its own timestamp (oracle-cards-YYYYMMDDhhmmss); that is the data's date.
    stamp = re.search(r"(\d{8})\d{6}", bulk.name)
    fetched_at = f"{stamp.group(1)[:4]}-{stamp.group(1)[4:6]}-{stamp.group(1)[6:]}" if stamp else time.strftime("%Y-%m-%d", time.gmtime())
    _write_source(cards, fetched_at, f"Scryfall oracle_cards bulk file {bulk.name}")


def fetch() -> None:
    url, cards = SEARCH, []
    while url:
        request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT, "Accept": "application/json"})
        with urllib.request.urlopen(request, timeout=60) as response:
            page = json.load(response)
        cards.extend({key: card.get(key) for key in KEPT_FIELDS} for card in page["data"])
        url = page.get("next_page") if page.get("has_more") else None
        time.sleep(0.2)  # Scryfall asks for 50-100 ms between requests.
    _write_source(cards, time.strftime("%Y-%m-%d", time.gmtime()), "Scryfall search " + SEARCH)


def modifier(value: object, card: str, which: str) -> int:
    """A printed modifier ("+4", "-3", "+0") as a number; anything else stops the generator (CR 211.1, 212.1)."""
    if not isinstance(value, str) or not MODIFIER.match(value):
        raise ValueError(f"{card}: {which} modifier {value!r} is not a signed number")
    return int(value)


def generate() -> str:
    source = json.loads(SOURCE.read_text(encoding="utf-8"))
    rows = []
    for card in source["cards"]:
        if card["set"] not in OFFICIAL_SETS:
            continue
        if not is_vanguard(card) or card["type_line"] != "Vanguard":
            raise ValueError(f"{card['name']}: not a vanguard card ({card.get('layout')!r}, {card.get('type_line')!r})")
        rows.append({
            "name": card["name"],
            "kind": "vanguard",
            "typeLine": card["type_line"],
            "oracleText": card["oracle_text"],
            "handModifier": modifier(card.get("hand_modifier"), card["name"], "hand"),
            "lifeModifier": modifier(card.get("life_modifier"), card["name"], "life"),
            "set": card["set"].upper(),
            "collectorNumber": card["collector_number"],
            "scryfallId": card["id"],
        })
    rows.sort(key=lambda row: row["name"])
    names = [row["name"] for row in rows]
    if len(names) != len(set(names)):
        raise ValueError("duplicate vanguard names in the source")
    body = json.dumps(rows, ensure_ascii=False, sort_keys=False)
    document = {
        "dataVersion": "vanguard-" + hashlib.sha256(body.encode("utf-8")).hexdigest()[:16],
        "sourceFetchDate": source["fetchedAt"],
        "source": source.get("origin", "Scryfall") + "; vanguard cards of sets " + ", ".join(sorted(OFFICIAL_SETS)),
        "count": len(rows),
        "cards": rows,
    }
    return json.dumps(document, ensure_ascii=False, indent=1) + "\n"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--fetch", action="store_true", help="refresh the source archive from Scryfall's search first")
    group.add_argument("--extract", metavar="BULK", type=Path, help="refresh the source archive from an oracle_cards bulk file first")
    parser.add_argument("--verify", action="store_true", help="fail when the committed file differs from a fresh run")
    args = parser.parse_args()
    if args.fetch:
        fetch()
    if args.extract:
        extract(args.extract)
    text = generate()
    if args.verify:
        current = OUTPUT.read_text(encoding="utf-8") if OUTPUT.exists() else ""
        if current != text:
            print(f"STALE: {OUTPUT} differs from a fresh generation", file=sys.stderr)
            return 1
        print(f"OK: {OUTPUT} is current")
        return 0
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    OUTPUT.write_text(text, encoding="utf-8", newline="\n")
    print(f"wrote {OUTPUT} ({json.loads(text)['count']} cards)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
