# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Unit tests for generate_scheme_cards.py on made-up input (the real source is checked by --verify)."""

from __future__ import annotations

import hashlib
import json
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import generate_scheme_cards as gen


def card(name, set_code, type_line="Scheme", text="When you set this scheme in motion, draw a card."):
    return {"id": f"id-{name}", "name": name, "set": set_code, "set_name": set_code, "collector_number": "1",
            "type_line": type_line, "oracle_text": text}


class GenerateTests(unittest.TestCase):
    def run_on(self, cards):
        with tempfile.TemporaryDirectory() as tmp:
            source = Path(tmp) / "source.json"
            source.write_text(json.dumps({"fetchedAt": "2026-01-01", "cards": cards}), encoding="utf-8")
            with mock.patch.object(gen, "SOURCE", source):
                return json.loads(gen.generate()), gen.generate()

    def test_kinds_are_the_catalogue_tokens(self):
        self.assertEqual(gen.kind_of("Scheme"), "scheme")
        self.assertEqual(gen.kind_of("Ongoing Scheme"), "ongoing-scheme")
        for other in ("Plane — Dominaria", "Phenomenon", "Legendary Scheme", "Creature — Elf", ""):
            with self.assertRaises(ValueError):
                gen.kind_of(other)

    def test_known_sets_sorted_with_fields(self):
        document, _ = self.run_on([
            card("Zeta", "dsc", "Ongoing Scheme", "(An ongoing scheme remains face up until it's abandoned.)"),
            card("Alpha", "oarc"),
            card("Mid", "oe01"),
            card("Promo", "dci"),
        ])
        self.assertEqual([c["name"] for c in document["cards"]], ["Alpha", "Mid", "Promo", "Zeta"])
        self.assertEqual(document["count"], 4)
        zeta = document["cards"][3]
        self.assertEqual((zeta["kind"], zeta["typeLine"], zeta["set"]), ("ongoing-scheme", "Ongoing Scheme", "DSC"))
        self.assertEqual(document["cards"][0]["kind"], "scheme")
        self.assertEqual(document["sourceFetchDate"], "2026-01-01")
        self.assertEqual(list(document["cards"][0].keys()),
                         ["name", "kind", "typeLine", "oracleText", "set", "collectorNumber", "scryfallId"])

    def test_an_unknown_set_stops_the_run(self):
        with self.assertRaises(ValueError) as raised:
            self.run_on([card("Alpha", "oarc"), card("Playtest", "xyz9")])
        self.assertIn("xyz9", str(raised.exception))

    def test_an_excluded_set_is_left_out(self):
        with mock.patch.dict(gen.EXCLUDED_SETS, {"xyz9": "test exclusion"}):
            document, _ = self.run_on([card("Alpha", "oarc"), card("Playtest", "xyz9")])
        self.assertEqual([c["name"] for c in document["cards"]], ["Alpha"])

    def test_a_scheme_without_text_is_refused(self):
        with self.assertRaises(ValueError):
            self.run_on([card("Blank", "oarc", text="")])

    def test_deterministic_and_content_versioned(self):
        cards = [card("B", "oarc"), card("A", "oe01")]
        first, text1 = self.run_on(cards)
        second, text2 = self.run_on(list(reversed(cards)))
        self.assertEqual(text1, text2)
        body = json.dumps(first["cards"], ensure_ascii=False, sort_keys=False)
        self.assertEqual(first["dataVersion"], "archenemy-" + hashlib.sha256(body.encode("utf-8")).hexdigest()[:16])
        changed, _ = self.run_on([card("B", "oarc", text="Other text."), card("A", "oe01")])
        self.assertNotEqual(first["dataVersion"], changed["dataVersion"])
        self.assertTrue(text1.endswith("\n") and "\r" not in text1)

    def test_duplicate_names_refused(self):
        with self.assertRaises(ValueError):
            self.run_on([card("A", "oarc"), card("A", "dci")])

    def test_the_generation_never_writes_the_committed_file(self):
        before = gen.OUTPUT.read_bytes() if gen.OUTPUT.exists() else None
        self.run_on([card("Only", "oarc")])
        after = gen.OUTPUT.read_bytes() if gen.OUTPUT.exists() else None
        self.assertEqual(before, after)


if __name__ == "__main__":
    unittest.main()
