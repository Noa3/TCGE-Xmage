# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Unit tests for generate_vanguard_cards.py on made-up input (the real source is checked by --verify)."""

from __future__ import annotations

import gzip
import hashlib
import json
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import generate_vanguard_cards as gen


def card(name, set_code="pmoa", hand="+0", life="+4", text="{X}: Do something.", layout="vanguard", type_line="Vanguard"):
    return {"id": f"id-{name}", "oracle_id": f"oracle-{name}", "name": name, "set": set_code, "set_name": set_code,
            "collector_number": "1", "layout": layout, "type_line": type_line, "oracle_text": text,
            "hand_modifier": hand, "life_modifier": life}


class GenerateTests(unittest.TestCase):
    def run_on(self, cards):
        with tempfile.TemporaryDirectory() as tmp:
            source = Path(tmp) / "source.json"
            source.write_text(json.dumps({"fetchedAt": "2026-01-01", "origin": "test", "cards": cards}), encoding="utf-8")
            with mock.patch.object(gen, "SOURCE", source):
                return json.loads(gen.generate()), gen.generate()

    def test_modifiers_are_signed_numbers(self):
        self.assertEqual(gen.modifier("+4", "A", "life"), 4)
        self.assertEqual(gen.modifier("-3", "A", "life"), -3)
        self.assertEqual(gen.modifier("+0", "A", "hand"), 0)
        self.assertEqual(gen.modifier("18", "A", "life"), 18)
        for bad in (None, "", "+", "four", "+4.5", "4 ", 4):
            with self.assertRaises(ValueError, msg=repr(bad)):
                gen.modifier(bad, "A", "hand")

    def test_only_official_sets_sorted_with_fields(self):
        document, _ = self.run_on([
            card("Zeta Avatar", "pmoa", "-1", "+2"),
            card("Ral's Vanguard", "cmb2", "+1", "-5"),
            card("Alpha", "pvan", "+3", "-8"),
        ])
        self.assertEqual([c["name"] for c in document["cards"]], ["Alpha", "Zeta Avatar"])
        self.assertEqual(document["count"], 2)
        alpha = document["cards"][0]
        self.assertEqual((alpha["kind"], alpha["typeLine"], alpha["set"], alpha["handModifier"], alpha["lifeModifier"]),
                         ("vanguard", "Vanguard", "PVAN", 3, -8))
        self.assertEqual(document["sourceFetchDate"], "2026-01-01")
        self.assertTrue(document["dataVersion"].startswith("vanguard-"))

    def test_deterministic_and_content_versioned(self):
        cards = [card("B"), card("A")]
        first, text1 = self.run_on(cards)
        second, text2 = self.run_on(list(reversed(cards)))
        self.assertEqual(text1, text2)
        changed, _ = self.run_on([card("B", life="+5"), card("A")])
        self.assertNotEqual(first["dataVersion"], changed["dataVersion"])

    def test_duplicate_names_refused(self):
        with self.assertRaises(ValueError):
            self.run_on([card("A", "pmoa"), card("A", "pvan")])

    def test_a_non_vanguard_row_in_an_official_set_is_refused(self):
        with self.assertRaises(ValueError):
            self.run_on([card("Grizzly Bears", "pvan", layout="normal", type_line="Creature — Bear")])

    def test_a_malformed_modifier_stops_the_generator(self):
        with self.assertRaises(ValueError):
            self.run_on([card("A", hand="seven")])

    def test_extract_reads_a_bulk_file_and_dates_it_from_its_name(self):
        rows = [card("Momir", "pmoa"), {"name": "Forest", "set": "lea", "layout": "normal", "type_line": "Basic Land — Forest",
                                        "collector_number": "1", "id": "f", "oracle_text": ""}]
        with tempfile.TemporaryDirectory() as tmp:
            bulk = Path(tmp) / "oracle-cards-20261207220202.jsonl.gz"
            with gzip.open(bulk, "wt", encoding="utf-8") as stream:
                for row in rows:
                    stream.write(json.dumps(row) + "\n")
            source = Path(tmp) / "source" / "archive.json"
            output = Path(tmp) / "out.json"
            real = gen.OUTPUT.read_bytes() if gen.OUTPUT.exists() else b""
            with mock.patch.object(gen, "SOURCE", source), mock.patch.object(gen, "OUTPUT", output):
                gen.extract(bulk)
                archived = json.loads(source.read_text(encoding="utf-8"))
                self.assertEqual(archived["fetchedAt"], "2026-12-07")
                self.assertEqual([c["name"] for c in archived["cards"]], ["Momir"])
                self.assertEqual(json.loads(gen.generate())["count"], 1)
            # The fixture run never touches the committed catalogue.
            after = gen.OUTPUT.read_bytes() if gen.OUTPUT.exists() else b""
            self.assertEqual(hashlib.sha256(real).hexdigest(), hashlib.sha256(after).hexdigest())

    def test_the_committed_catalogue_holds_momir_vig_with_its_printed_modifiers(self):
        document = json.loads(gen.OUTPUT.read_text(encoding="utf-8"))
        momir = next(c for c in document["cards"] if c["name"] == "Momir Vig, Simic Visionary Avatar")
        self.assertEqual((momir["handModifier"], momir["lifeModifier"]), (0, 4))
        self.assertEqual(momir["oracleText"], "{X}, Discard a card: Create a token that's a copy of a creature card with mana "
                                              "value X chosen at random. Activate only as a sorcery and only once each turn.")
        self.assertEqual(document["count"], len(document["cards"]))


if __name__ == "__main__":
    unittest.main()
