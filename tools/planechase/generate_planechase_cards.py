#!/usr/bin/env python3
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Generate the Planechase plane/phenomenon catalogue for the Magic module.

WHY A SEPARATE CATALOGUE
------------------------
The Magic catalogue (`Utils/mtg-cards-data.txt`) holds no plane or phenomenon card at all: those
card types exist only for the Planechase casual variant (CR 311, 312, 901) and the catalogue's
source never exported them. The rules module needs their printed names, type lines and Oracle text
to put a plane into the command zone and show it to the players, so they come from Scryfall's
public search and are written here as a small embedded resource.

WHAT IS IN IT
-------------
Every plane and phenomenon printed in an official Planechase product:

    opca  Planechase Anthology planes (reprints every plane of Planechase 2009 and 2012)
    moc   March of the Machine Commander planes
    who   Doctor Who planes

Left out on purpose, and named so the omission is a decision rather than a gap:

    ounk  "Black Lotus Unknown Planechase" - playtest cards, not tournament or casual canon
    pssc  "Secret Lair Showcase Planes" - joke planes ("Finally! Left-Handed Magic Cards")

Which of these cards the rules can actually run is NOT data: the rules module keeps that list in
code next to the implementation (`PlanechaseCards.Implemented`), so a card can never be marked
playable by editing this file. Card text is committed; art is not (same position as the rest of
the Magic module).

USAGE
-----
    python3 tools/planechase/generate_planechase_cards.py --fetch      # refresh source/ from Scryfall
    python3 tools/planechase/generate_planechase_cards.py              # source/ -> embedded JSON
    python3 tools/planechase/generate_planechase_cards.py --verify     # committed == fresh generation

The output is deterministic (sorted by name, fixed key order, LF, trailing newline).
"""

from __future__ import annotations

import argparse
import hashlib
import json
import sys
import time
import urllib.request
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
SOURCE = HERE / "source" / "scryfall-planes.json"
OUTPUT = ROOT / "src" / "TCGEngine.Games.Magic" / "Data" / "planechase-cards.json"

SEARCH = "https://api.scryfall.com/cards/search?q=%28t%3Aplane+or+t%3Aphenomenon%29&unique=cards&order=name"
OFFICIAL_SETS = {"opca", "moc", "who"}
USER_AGENT = "TCGEngine-planechase-catalogue/1.0"
KEPT_FIELDS = ("id", "name", "set", "set_name", "collector_number", "type_line", "oracle_text")


def fetch() -> None:
    url, cards = SEARCH, []
    while url:
        request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT, "Accept": "application/json"})
        with urllib.request.urlopen(request, timeout=60) as response:
            page = json.load(response)
        # Only the fields the generator reads (and the set name, to judge the set filter by eye): the
        # full Scryfall objects are 1.5 MB of prices, image URLs and legalities nobody here uses.
        cards.extend({key: card.get(key) for key in KEPT_FIELDS} for card in page["data"])
        url = page.get("next_page") if page.get("has_more") else None
        time.sleep(0.2)  # Scryfall asks for 50-100 ms between requests.
    SOURCE.parent.mkdir(parents=True, exist_ok=True)
    payload = {"fetchedAt": time.strftime("%Y-%m-%d", time.gmtime()), "query": SEARCH, "cards": cards}
    SOURCE.write_text(json.dumps(payload, ensure_ascii=False, indent=1, sort_keys=True) + "\n", encoding="utf-8")
    print(f"fetched {len(cards)} cards -> {SOURCE}")


def kind_of(type_line: str) -> str:
    head = type_line.split("—")[0].strip()
    if head == "Phenomenon":
        return "phenomenon"
    if head.endswith("Plane"):  # "Plane", "Kindred Plane"
        return "plane"
    raise ValueError(f"not a plane or phenomenon: {type_line!r}")


def generate() -> str:
    source = json.loads(SOURCE.read_text(encoding="utf-8"))
    rows = []
    for card in source["cards"]:
        if card["set"] not in OFFICIAL_SETS:
            continue
        type_line = card["type_line"]
        planar_type = type_line.split("—", 1)[1].strip() if "—" in type_line else ""
        rows.append({
            "name": card["name"],
            "kind": kind_of(type_line),
            "typeLine": type_line,
            "planarType": planar_type,
            "oracleText": card["oracle_text"],
            "set": card["set"].upper(),
            "collectorNumber": card["collector_number"],
            "scryfallId": card["id"],
        })
    rows.sort(key=lambda row: row["name"])
    names = [row["name"] for row in rows]
    if len(names) != len(set(names)):
        raise ValueError("duplicate plane names in the source")
    body = json.dumps(rows, ensure_ascii=False, sort_keys=False)
    document = {
        "dataVersion": "planechase-" + hashlib.sha256(body.encode("utf-8")).hexdigest()[:16],
        "sourceFetchDate": source["fetchedAt"],
        "source": "Scryfall search: (t:plane or t:phenomenon), unique=cards, sets " + ", ".join(sorted(OFFICIAL_SETS)),
        "count": len(rows),
        "cards": rows,
    }
    return json.dumps(document, ensure_ascii=False, indent=1) + "\n"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--fetch", action="store_true", help="refresh the Scryfall source dump first")
    parser.add_argument("--verify", action="store_true", help="fail when the committed file differs from a fresh run")
    args = parser.parse_args()
    if args.fetch:
        fetch()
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
