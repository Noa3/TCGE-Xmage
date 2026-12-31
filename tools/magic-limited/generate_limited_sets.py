#!/usr/bin/env python3
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Generate the Limited booster catalogue for the Magic module.

WHY A SEPARATE CATALOGUE
------------------------
The Magic catalogue (`Utils/mtg-cards-data.txt`) carries one row per printing with a rarity letter, but it does
not say which printings are found in a set's booster packs: planeswalker-deck exclusives, Buy-a-Box promos,
showcase and borderless variants share the set name and rarity with the booster cards. Scryfall marks every
printing with a `booster` flag. This generator reads Scryfall's printings for a fixed list of sets
(`is:booster unique:prints`) and writes, per set, the printings a booster can contain with their rarity, type
line and colour identity, as a small embedded resource.

WHAT IS IN IT, AND WHAT IS NOT
------------------------------
Facts about printed cards only: name, front-face name, collector number, rarity, type line, colour identity
and layout. Two things are deliberately NOT data:

* which of these printings the rules can run - the Magic module asks its own match admission at runtime
  (`MagicLimitedCertification`), so editing this file can never make a card playable;
* the pack shape (how many commons, uncommons, rares and lands a pack holds) - that is code next to the
  generator of packs (`MagicBoosters`), because it is a decision about which collation is implemented.

The sets are listed in CATALOGUES below, one embedded file per family of pack shapes: the core sets
(`limited-sets.json`, SETS) and the Commander Draft sets (`commander-draft-sets.json`, COMMANDER_DRAFT_SETS), each
from its own Scryfall source file, so adding the second family left the first file byte-identical. `catalogueSet` is
the set's name as the bundled catalogue writes it, taken from the module's own set-code table
(`src/TCGEngine.Games.Magic/Data/SetCodes.txt`); a set the table cannot map is refused rather than guessed.

USAGE
-----
    python3 tools/magic-limited/generate_limited_sets.py --fetch     # refresh source/ from Scryfall
    python3 tools/magic-limited/generate_limited_sets.py             # source/ -> embedded JSON
    python3 tools/magic-limited/generate_limited_sets.py --verify    # committed == fresh generation
    ... --catalogue core|commander                                   # only one of the two files

The output is deterministic (sets by code, printings by collector number, fixed key order, LF, trailing
newline) and `dataVersion` is a content hash of the payload.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import sys
import time
import urllib.parse
import urllib.request
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
SOURCE = HERE / "source" / "scryfall-booster-printings.json"
SET_CODES = ROOT / "src" / "TCGEngine.Games.Magic" / "Data" / "SetCodes.txt"
OUTPUT = ROOT / "src" / "TCGEngine.Games.Magic" / "Data" / "limited-sets.json"

# The core sets of the mythic-rare era (Magic 2010 to Core Set 2021). Their draft boosters have the shape Wizards
# describes for a draft booster ("Project Booster Fun", Making Magic, 2019-07-20: 1 rare/mythic rare, 3 uncommons,
# 10 commons, 1 land) and no special slot (no double-faced or guild slot), which is what MagicBoosters implements.
SETS = ("m10", "m11", "m12", "m13", "m14", "m15", "ori", "m19", "m20", "m21")

# The three sets CR 903.13a / the Commander Limited page name for Commander Draft (Commander Legends, Commander
# Legends: Battle for Baldur's Gate, Commander Masters). Their 20-card draft boosters have legend, Background and
# foil slots; MagicBoosters implements those shapes in code, this file only lists the printings.
COMMANDER_DRAFT_SETS = ("cmr", "clb", "cmm")
COMMANDER_SOURCE = HERE / "source" / "scryfall-commander-draft-printings.json"
COMMANDER_OUTPUT = ROOT / "src" / "TCGEngine.Games.Magic" / "Data" / "commander-draft-sets.json"

# name -> (sets, Scryfall source dump, embedded output, dataVersion prefix)
CATALOGUES = {
    "core": (SETS, SOURCE, OUTPUT, "limited-"),
    "commander": (COMMANDER_DRAFT_SETS, COMMANDER_SOURCE, COMMANDER_OUTPUT, "commander-draft-"),
}
RARITIES = ("common", "uncommon", "rare", "mythic", "special")
USER_AGENT = "TCGEngine-limited-catalogue/1.0"
SEARCH = "https://api.scryfall.com/cards/search?q={query}&unique=prints&order=set"
SET_URL = "https://api.scryfall.com/sets/{code}"
KEPT_FIELDS = ("id", "name", "set", "set_name", "collector_number", "rarity", "type_line", "color_identity",
               "layout", "booster", "digital", "released_at")


def _get(url: str) -> dict:
    request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT, "Accept": "application/json"})
    with urllib.request.urlopen(request, timeout=60) as response:
        return json.load(response)


def fetch(set_list=SETS, source_path: Path = SOURCE) -> None:
    sets, cards = [], []
    for code in set_list:
        meta = _get(SET_URL.format(code=code))
        sets.append({"code": meta["code"], "name": meta["name"], "released_at": meta.get("released_at"),
                     "set_type": meta.get("set_type"), "digital": meta.get("digital")})
        time.sleep(0.1)
        url = SEARCH.format(query=urllib.parse.quote(f"e:{code} is:booster"))
        while url:
            page = _get(url)
            for card in page["data"]:
                kept = {key: card.get(key) for key in KEPT_FIELDS}
                # Only the face names: the whole face objects carry art URLs and prices nobody here reads.
                kept["face_names"] = [face.get("name") for face in card.get("card_faces") or []]
                cards.append(kept)
            url = page.get("next_page") if page.get("has_more") else None
            time.sleep(0.1)  # Scryfall asks for 50-100 ms between requests.
    source_path.parent.mkdir(parents=True, exist_ok=True)
    payload = {"fetchedAt": time.strftime("%Y-%m-%d", time.gmtime()), "query": "e:<set> is:booster, unique=prints",
               "sets": sets, "cards": cards}
    source_path.write_text(json.dumps(payload, ensure_ascii=False, indent=1, sort_keys=True) + "\n", encoding="utf-8")
    print(f"fetched {len(cards)} printings of {len(sets)} sets -> {source_path}")


def catalogue_names(set_codes_text: str) -> dict[str, str]:
    """Set code (upper case, every code a line lists) -> the catalogue's set name."""
    names: dict[str, set[str]] = {}
    for line in set_codes_text.splitlines():
        if not line or line.startswith("#"):
            continue
        parts = line.split("|")
        for code in parts[1:]:
            if code:
                names.setdefault(code.strip().upper(), set()).add(parts[0])
    return {code: next(iter(found)) for code, found in names.items() if len(found) == 1}


def collector_key(number: str) -> tuple:
    match = re.match(r"^(\d+)(.*)$", number)
    return (int(match.group(1)), match.group(2)) if match else (sys.maxsize, number)


def generate(source_path: Path | None = None, set_codes_path: Path | None = None, prefix: str = "limited-") -> str:
    source = json.loads((source_path or SOURCE).read_text(encoding="utf-8"))
    by_code = catalogue_names((set_codes_path or SET_CODES).read_text(encoding="utf-8"))
    sets_out = []
    for meta in sorted(source["sets"], key=lambda s: s["code"]):
        code = meta["code"].upper()
        catalogue_set = by_code.get(code)
        if catalogue_set is None:
            raise ValueError(f"set {code} has no unique catalogue name in SetCodes.txt")
        # Paper only: a digital set (Alchemy, Arena-only) never had a paper booster, and Scryfall must say so
        # explicitly - a missing flag is refused, not read as paper.
        if meta.get("digital") is not False or meta.get("set_type") == "alchemy":
            raise ValueError(f"set {code} is not a paper set (digital {meta.get('digital')!r}, type {meta.get('set_type')!r})")
        printings = []
        for card in source["cards"]:
            if card["set"].upper() != code:
                continue
            if card.get("booster") is not True:
                raise ValueError(f"{card['name']} ({code} {card['collector_number']}) is not a booster printing")
            if card["rarity"] not in RARITIES:
                raise ValueError(f"{card['name']} ({code} {card['collector_number']}) has rarity {card['rarity']!r}")
            if card.get("digital") is not False:
                raise ValueError(f"{card['name']} ({code} {card['collector_number']}) is not a paper printing "
                                 f"(digital {card.get('digital')!r})")
            faces = [name for name in card.get("face_names") or [] if name]
            # Alchemy rebalanced cards are named "A-<name>" and exist only digitally.
            if any(name.startswith("A-") for name in [card["name"], *faces]):
                raise ValueError(f"{card['name']} ({code} {card['collector_number']}) is an Alchemy rebalanced card")
            printings.append({
                "name": card["name"],
                "faceName": faces[0] if faces else card["name"],
                "collectorNumber": card["collector_number"],
                "rarity": card["rarity"],
                "typeLine": card["type_line"],
                "colorIdentity": "".join(c for c in "WUBRG" if c in (card.get("color_identity") or [])),
                "layout": card["layout"],
            })
        if not printings:
            raise ValueError(f"set {code} has no booster printings in the source")
        printings.sort(key=lambda p: (collector_key(p["collectorNumber"]), p["name"]))
        keys = [(p["collectorNumber"], p["name"]) for p in printings]
        if len(keys) != len(set(keys)):
            raise ValueError(f"set {code} lists one printing twice")
        sets_out.append({"code": code, "name": meta["name"], "catalogueSet": catalogue_set,
                         "releasedAt": meta.get("released_at") or "", "printings": printings})
    body = json.dumps(sets_out, ensure_ascii=False, sort_keys=False)
    document = {
        "dataVersion": prefix + hashlib.sha256(body.encode("utf-8")).hexdigest()[:16],
        "sourceFetchDate": source["fetchedAt"],
        "source": "Scryfall search: e:<set> is:booster, unique=prints; sets " + ", ".join(s["code"] for s in sets_out),
        "setCount": len(sets_out),
        "printingCount": sum(len(s["printings"]) for s in sets_out),
        "sets": sets_out,
    }
    return json.dumps(document, ensure_ascii=False, indent=1) + "\n"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--fetch", action="store_true", help="refresh the Scryfall source dump first")
    parser.add_argument("--verify", action="store_true", help="fail when the committed file differs from a fresh run")
    parser.add_argument("--catalogue", choices=sorted(CATALOGUES), help="only this catalogue (default: every one)")
    args = parser.parse_args()
    status = 0
    for name, (set_list, source_path, output, prefix) in CATALOGUES.items():
        if args.catalogue and args.catalogue != name:
            continue
        if args.fetch:
            fetch(set_list, source_path)
        text = generate(source_path, None, prefix)
        if args.verify:
            current = output.read_text(encoding="utf-8") if output.exists() else ""
            if current != text:
                print(f"STALE: {output} differs from a fresh generation", file=sys.stderr)
                status = 1
            else:
                print(f"OK: {output} is current")
            continue
        output.parent.mkdir(parents=True, exist_ok=True)
        output.write_text(text, encoding="utf-8", newline="\n")
        document = json.loads(text)
        print(f"wrote {output} ({document['setCount']} sets, {document['printingCount']} printings, {document['dataVersion']})")
    return status


if __name__ == "__main__":
    sys.exit(main())
