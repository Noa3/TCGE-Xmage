#!/usr/bin/env python3
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Catalogue names against the Scryfall-generated tables: the alias ledger the generators apply, and a report.

WHY
---
The format-legality and colour-identity tables (`generate_format_legality.py`, `generate_color_identity.py`) are keyed
by the English name Scryfall prints. The engine looks a card up by the name its catalogue (`Utils/mtg-cards-data.txt`,
XMage) prints, exactly and then through `MagicCardNameFold` (accents and ligatures written out, case ignored). A name
neither finds reads as "not legal" and "unknown identity" - fail closed. This module

* reads `catalogue-name-aliases.tsv`, the hand-checked ledger of catalogue spellings of Scryfall cards (a misspelt
  or preview name, a lost accent, straight quotes for curly ones), which both generators write as extra rows, and
* reports every catalogue name the tables still do not know, by category, so the rest can be named:

    legal-nowhere   Scryfall has the card, but it is legal in none of the thirteen formats: absent on purpose
    alchemy         an MTG Arena rebalanced card ("A-" name); Scryfall's bulk files and search carry none of them
    alias-unwritten a ledger entry whose Scryfall card the tables do not carry (legal nowhere)
    custom          no Scryfall card of that name, folded name or face (XMage-only cards, e.g. its Star Wars set)

USAGE
-----
    python3 tools/magic-formats/catalogue_names.py --catalogue Utils/mtg-cards-data.txt [--cache DIR]

The report reads the committed tables, the newest `oracle-cards-*.jsonl.gz` in the cache (default
`$TCG_SCRATCH/scryfall`) and the catalogue; it writes nothing.
"""

from __future__ import annotations

import argparse
import gzip
import json
import os
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
LEDGER = HERE / "catalogue-name-aliases.tsv"
DATA = ROOT / "src" / "TCGEngine.Games.Magic" / "Data"
FORMATS = ("standard", "pioneer", "modern", "legacy", "vintage", "pauper", "historic", "timeless",
           "alchemy", "brawl", "standardbrawl", "commander", "oathbreaker")

# Bulk-file objects that are not cards a deck can hold (their names repeat real cards' names).
NOT_CARDS = {"art_series", "token", "double_faced_token", "emblem"}

# MagicCardNameFold's letter table (src/TCGEngine.Games.Magic/MagicCardNameFold.cs), mirrored for the report.
FOLD = {"Æ": "Ae", "æ": "ae", "Œ": "Oe", "œ": "oe", "À": "A", "Á": "A", "Â": "A", "Ä": "A", "à": "a", "á": "a",
        "â": "a", "ä": "a", "É": "E", "È": "E", "Ê": "E", "é": "e", "è": "e", "ê": "e", "ë": "e", "Í": "I",
        "í": "i", "î": "i", "ï": "i", "Ñ": "N", "ñ": "n", "Ó": "O", "Ö": "O", "ó": "o", "ô": "o", "õ": "o",
        "ö": "o", "ō": "o", "Ú": "U", "Ü": "U", "ú": "u", "û": "u", "ü": "u", "\uA789": ":"}


def fold(name: str) -> str:
    return "".join(FOLD.get(ch, ch) for ch in name).lower()


def read_ledger(path: Path = LEDGER) -> list[tuple[str, str]]:
    """The ledger's (catalogue name, Scryfall name) pairs; a malformed or repeated line is an error."""
    pairs: list[tuple[str, str]] = []
    seen: set[str] = set()
    for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
        if not line or line.startswith("#"):
            continue
        parts = line.split("\t")
        if len(parts) != 3 or not all(part.strip() == part and part for part in parts):
            raise ValueError(f"{path.name} line {number} is not 'catalogue name<TAB>Scryfall name<TAB>evidence'")
        if parts[0] in seen:
            raise ValueError(f"{path.name} names {parts[0]!r} twice")
        seen.add(parts[0])
        pairs.append((parts[0], parts[1]))
    return pairs


def apply_aliases(rows: dict[str, str], known: set[str], ledger: list[tuple[str, str]]) -> int:
    """Writes each ledger name with the row of the Scryfall name it names; returns how many were written.

    `known` holds every card and face name of the bulk file. An alias whose Scryfall name is unknown there, or whose
    catalogue name is already a table name, means the ledger is stale - an error, never a silent skip. An alias whose
    Scryfall card the table leaves out (legal nowhere) is not written: the catalogue name stays unknown, like the card.
    """
    written = 0
    for catalogue, scryfall in ledger:
        if scryfall not in known:
            raise ValueError(f"alias {catalogue!r}: Scryfall has no card or face named {scryfall!r}")
        if catalogue in rows:
            raise ValueError(f"alias {catalogue!r}: the table already holds that name")
        if scryfall in rows:
            rows[catalogue] = rows[scryfall]
            written += 1
    return written


def bulk_names(cards) -> set[str]:
    names: set[str] = set()
    for card in cards:
        names.add(card["name"])
        for face in card.get("card_faces") or []:
            if face.get("name"):
                names.add(face["name"])
    return names


def read_jsonl(path: Path):
    with gzip.open(path, "rt", encoding="utf-8") as handle:
        for line in handle:
            line = line.strip()
            if line:
                yield json.loads(line)


def catalogue_names(path: Path) -> list[str]:
    """Distinct card names as the engine reads them (XmageCardText.Parse trims the name field)."""
    names: set[str] = set()
    for line in path.read_text(encoding="utf-8").splitlines():
        parts = line.split("|")
        if len(parts) >= 9 and parts[0].strip():
            names.add(parts[0].strip())
    return sorted(names)


def table_names(path: Path) -> set[str]:
    return {line.split("|", 1)[0] for line in path.read_text(encoding="utf-8").splitlines() if line and not line.startswith("#")}


def unique_folds(names: set[str]) -> set[str]:
    counts: dict[str, int] = {}
    for name in names:
        counts[fold(name)] = counts.get(fold(name), 0) + 1
    return {key for key, count in counts.items() if count == 1}


def categorize(catalogue: list[str], table: set[str], cards: list[dict], ledger: list[tuple[str, str]]) -> dict[str, list[str]]:
    """Every catalogue name the table does not know (exactly or by a unique fold), by category."""
    folds = unique_folds(table)
    by_name: dict[str, dict] = {}
    for card in cards:
        if card.get("layout") in NOT_CARDS:
            continue
        by_name.setdefault(card["name"], card)
        for face in card.get("card_faces") or []:
            if face.get("name"):
                by_name.setdefault(face["name"], card)
    scryfall_folds: dict[str, list[str]] = {}
    for name in by_name:
        scryfall_folds.setdefault(fold(name), []).append(name)
    aliased = {catalogue_name for catalogue_name, _ in ledger}
    report: dict[str, list[str]] = {"fold": [], "legal-nowhere": [], "alchemy": [], "alias-unwritten": [], "custom": []}
    for name in catalogue:
        if name in table:
            continue
        if fold(name) in folds:
            report["fold"].append(name)
            continue
        if name.startswith("A-") and name[2:] in by_name:
            report["alchemy"].append(name)
            continue
        if name in aliased:
            report["alias-unwritten"].append(name)
            continue
        card = by_name.get(name)
        if card is None and len(scryfall_folds.get(fold(name), [])) == 1:
            card = by_name[scryfall_folds[fold(name)][0]]
        if card is not None and all((card.get("legalities") or {}).get(f) == "not_legal" for f in FORMATS):
            report["legal-nowhere"].append(name)
        else:
            report["custom"].append(name)
    return report


def newest(cache: Path, prefix: str) -> Path:
    files = sorted(cache.glob(f"{prefix}-*.jsonl.gz"))
    if not files:
        sys.exit(f"no {prefix}-*.jsonl.gz in {cache}")
    return files[-1]


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--catalogue", required=True, help="the engine's catalogue (Utils/mtg-cards-data.txt)")
    parser.add_argument("--cache", help="directory of the Scryfall bulk files (default $TCG_SCRATCH/scryfall)")
    parser.add_argument("--cards", help="oracle_cards .jsonl.gz to use (default: newest in the cache)")
    parser.add_argument("--names", action="store_true", help="list the names of every category")
    args = parser.parse_args()
    if args.cards:
        cards_path = Path(args.cards)
    else:
        cache = Path(args.cache) if args.cache else Path(os.environ.get("TCG_SCRATCH", "")) / "scryfall"
        cards_path = newest(cache, "oracle-cards")
    cards = list(read_jsonl(cards_path))
    catalogue = catalogue_names(Path(args.catalogue))
    ledger = read_ledger()
    print(f"catalogue names: {len(catalogue)} ({Path(args.catalogue).name}); Scryfall: {cards_path.name}")
    for table in ("FormatLegality.txt", "ColorIdentity.txt"):
        names = table_names(DATA / table)
        report = categorize(catalogue, names, cards, ledger)
        exact = sum(1 for name in catalogue if name in names)
        unknown = sum(len(v) for k, v in report.items() if k != "fold")
        print(f"{table}: exact {exact}, fold {len(report['fold'])}, unknown {unknown} = "
              + ", ".join(f"{k} {len(v)}" for k, v in report.items() if k != "fold"))
        if args.names:
            for category, members in report.items():
                if category != "fold" and members:
                    print(f"  {category}: " + "; ".join(members))
    return 0


if __name__ == "__main__":
    sys.exit(main())
