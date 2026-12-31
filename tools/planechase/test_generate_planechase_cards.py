# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Unit tests for generate_planechase_cards.py on made-up input (the real source is checked by --verify)."""

from __future__ import annotations

import json
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import generate_planechase_cards as gen


def card(name, set_code, type_line, text="Whenever chaos ensues, draw a card."):
    return {"id": f"id-{name}", "name": name, "set": set_code, "set_name": set_code, "collector_number": "1",
            "type_line": type_line, "oracle_text": text}


class GenerateTests(unittest.TestCase):
    def run_on(self, cards):
        with tempfile.TemporaryDirectory() as tmp:
            source = Path(tmp) / "source.json"
            source.write_text(json.dumps({"fetchedAt": "2026-01-01", "cards": cards}), encoding="utf-8")
            with mock.patch.object(gen, "SOURCE", source):
                return json.loads(gen.generate()), gen.generate()

    def test_kinds(self):
        self.assertEqual(gen.kind_of("Plane — Dominaria"), "plane")
        self.assertEqual(gen.kind_of("Kindred Plane — Eldraine"), "plane")
        self.assertEqual(gen.kind_of("Phenomenon"), "phenomenon")
        with self.assertRaises(ValueError):
            gen.kind_of("Creature — Elf")

    def test_only_official_sets_sorted_with_fields(self):
        document, _ = self.run_on([
            card("Zeta", "moc", "Plane — Rath"),
            card("Joke", "pssc", "Plane — Secret Lair"),
            card("Playtest", "ounk", "Plane — Somewhere"),
            card("Alpha", "opca", "Phenomenon"),
            card("Who", "who", "Plane — Earth"),
        ])
        self.assertEqual([c["name"] for c in document["cards"]], ["Alpha", "Who", "Zeta"])
        self.assertEqual(document["count"], 3)
        alpha = document["cards"][0]
        self.assertEqual((alpha["kind"], alpha["planarType"], alpha["set"]), ("phenomenon", "", "OPCA"))
        self.assertEqual(document["cards"][2]["planarType"], "Rath")
        self.assertEqual(document["sourceFetchDate"], "2026-01-01")

    def test_deterministic_and_content_versioned(self):
        cards = [card("B", "moc", "Plane — Rath"), card("A", "moc", "Plane — Rath")]
        first, text1 = self.run_on(cards)
        second, text2 = self.run_on(list(reversed(cards)))
        self.assertEqual(text1, text2)
        changed, _ = self.run_on([card("B", "moc", "Plane — Rath", "Other text."), card("A", "moc", "Plane — Rath")])
        self.assertNotEqual(first["dataVersion"], changed["dataVersion"])

    def test_duplicate_names_refused(self):
        with self.assertRaises(ValueError):
            self.run_on([card("A", "moc", "Plane — Rath"), card("A", "who", "Plane — Earth")])


if __name__ == "__main__":
    unittest.main()
