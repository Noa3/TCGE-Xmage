#!/usr/bin/env python3
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Generate the Archenemy scheme catalogue for the Magic module.

WHY A SEPARATE CATALOGUE
------------------------
The Magic catalogue (`Utils/mtg-cards-data.txt`) holds no scheme card: schemes exist only for the
Archenemy casual variant (CR 314, 904) and the catalogue's source never exported them. The rules
module needs their printed names, type lines and Oracle text to deal a scheme deck, set a scheme in
motion and show it to the players, so they come from Scryfall's public search and are written here
as a small embedded resource.

WHAT IS IN IT
-------------
Every scheme and ongoing scheme printed in an official Archenemy product:

    oarc  Archenemy Schemes (2010)
    oe01  Archenemy: Nicol Bolas Schemes (2017)
    dsc   Duskmourn: House of Horror Commander (2024, the Archenemy Commander schemes)
    dci   DCI promos (the four promotional schemes of the 2010 release)

A set code the generator has never seen stops the run instead of being included or dropped
silently: a new product is a decision (add it to KNOWN_SETS or to EXCLUDED_SETS with a reason).

Which of these cards the rules can actually run is NOT data: the rules module keeps that list in
code next to the implementation (`ArchenemySchemes.Implemented`), so a card can never be made
playable by editing this file. Card text is committed; art is not (same position as the rest of
the Magic module).

USAGE
-----
    python3 tools/archenemy/generate_scheme_cards.py --fetch      # refresh source/ from Scryfall
    python3 tools/archenemy/generate_scheme_cards.py              # source/ -> embedded JSON
    python3 tools/archenemy/generate_scheme_cards.py --verify     # committed == fresh generation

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
SOURCE = HERE / "source" / "scryfall-schemes.json"
OUTPUT = ROOT / "src" / "TCGEngine.Games.Magic" / "Data" / "archenemy-schemes.json"

SEARCH = "https://api.scryfall.com/cards/search?q=t%3Ascheme&unique=cards&order=name"
KNOWN_SETS = {
    "oarc": "Archenemy Schemes",
    "oe01": "Archenemy: Nicol Bolas Schemes",
    "dsc": "Duskmourn: House of Horror Commander",
    "dci": "DCI Promos",
}
# Set codes that print schemes but are deliberately not part of the catalogue, with the reason.
EXCLUDED_SETS: dict[str, str] = {}
USER_AGENT = "TCGEngine-archenemy-catalogue/1.0"
KEPT_FIELDS = ("id", "name", "set", "set_name", "collector_number", "type_line", "oracle_text")


def fetch() -> None:
    url, cards = SEARCH, []
    while url:
        request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT, "Accept": "application/json"})
        with urllib.request.urlopen(request, timeout=60) as response:
            page = json.load(response)
        # Only the fields the generator reads (and the set name, to judge the set filter by eye): the
        # full Scryfall objects are prices, image URLs and legalities nobody here uses.
        cards.extend({key: card.get(key) for key in KEPT_FIELDS} for card in page["data"])
        url = page.get("next_page") if page.get("has_more") else None
        time.sleep(0.2)  # Scryfall asks for 50-100 ms between requests.
    SOURCE.parent.mkdir(parents=True, exist_ok=True)
    payload = {"fetchedAt": time.strftime("%Y-%m-%d", time.gmtime()), "query": SEARCH, "cards": cards}
    SOURCE.write_text(json.dumps(payload, ensure_ascii=False, indent=1, sort_keys=True) + "\n", encoding="utf-8")
    print(f"fetched {len(cards)} cards -> {SOURCE}")


def kind_of(type_line: str) -> str:
    """The catalogue's kind token for a printed type line (CR 314: 'Scheme' or 'Ongoing Scheme')."""
    if type_line == "Scheme":
        return "scheme"
    if type_line == "Ongoing Scheme":
        return "ongoing-scheme"
    raise ValueError(f"not a scheme: {type_line!r}")


def generate() -> str:
    source = json.loads(SOURCE.read_text(encoding="utf-8"))
    rows = []
    for card in source["cards"]:
        set_code = card["set"]
        if set_code in EXCLUDED_SETS:
            continue
        if set_code not in KNOWN_SETS:
            raise ValueError(f"unknown scheme set {set_code!r} ({card.get('set_name')!r}) on {card['name']!r}: "
                             "add it to KNOWN_SETS or EXCLUDED_SETS with a reason")
        if not card.get("oracle_text"):
            raise ValueError(f"scheme {card['name']!r} has no Oracle text")
        rows.append({
            "name": card["name"],
            "kind": kind_of(card["type_line"]),
            "typeLine": card["type_line"],
            "oracleText": card["oracle_text"],
            "set": set_code.upper(),
            "collectorNumber": card["collector_number"],
            "scryfallId": card["id"],
        })
    rows.sort(key=lambda row: row["name"])
    names = [row["name"] for row in rows]
    if len(names) != len(set(names)):
        raise ValueError("duplicate scheme names in the source")
    body = json.dumps(rows, ensure_ascii=False, sort_keys=False)
    document = {
        "dataVersion": "archenemy-" + hashlib.sha256(body.encode("utf-8")).hexdigest()[:16],
        "sourceFetchDate": source["fetchedAt"],
        "source": "Scryfall search: t:scheme, unique=cards, sets " + ", ".join(sorted(KNOWN_SETS)),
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
