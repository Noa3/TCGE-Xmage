# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Unit tests for generate_limited_sets.py on made-up input (the real source is checked by --verify)."""

from __future__ import annotations

import json
import tempfile
import unittest
from pathlib import Path

import generate_limited_sets as gen

SET_CODES = "# header\nCore Set 2020|M20\nMagic 2010|M10\nShared Name|X1\nShared Name Two|X1\n"


def card(name, number, rarity="common", set_code="m20", type_line="Creature — Elf", booster=True, faces=None,
         identity=("G",), layout="normal", digital=False):
    return {"id": f"id-{set_code}-{number}", "name": name, "set": set_code, "set_name": set_code,
            "collector_number": number, "rarity": rarity, "type_line": type_line, "color_identity": list(identity),
            "layout": layout, "booster": booster, "digital": digital, "released_at": "2019-07-12",
            "face_names": faces or []}


class GenerateTests(unittest.TestCase):
    def run_on(self, cards, sets=None, set_codes=SET_CODES):
        sets = sets or [{"code": "m20", "name": "Core Set 2020", "released_at": "2019-07-12", "set_type": "core",
                         "digital": False}]
        with tempfile.TemporaryDirectory() as tmp:
            source = Path(tmp) / "source.json"
            source.write_text(json.dumps({"fetchedAt": "2026-01-01", "sets": sets, "cards": cards}), encoding="utf-8")
            codes = Path(tmp) / "SetCodes.txt"
            codes.write_text(set_codes, encoding="utf-8")
            text = gen.generate(source, codes)
            return json.loads(text), text

    def test_sorted_by_collector_number_with_fields(self):
        document, _ = self.run_on([
            card("Zeta", "10"), card("Alpha", "2", rarity="mythic", identity=("W", "U")),
            card("Forest", "280", type_line="Basic Land — Forest", identity=()),
            card("Kytheon", "23a", faces=["Kytheon, Hero of Akros", "Gideon, Battle-Forged"], layout="transform"),
        ])
        printings = document["sets"][0]["printings"]
        self.assertEqual([p["collectorNumber"] for p in printings], ["2", "10", "23a", "280"])
        self.assertEqual(printings[0]["colorIdentity"], "WU")
        self.assertEqual(printings[0]["rarity"], "mythic")
        self.assertEqual(printings[2]["faceName"], "Kytheon, Hero of Akros")
        self.assertEqual(printings[3]["colorIdentity"], "")
        self.assertEqual(document["sets"][0]["catalogueSet"], "Core Set 2020")
        self.assertEqual((document["setCount"], document["printingCount"]), (1, 4))
        self.assertEqual(document["sourceFetchDate"], "2026-01-01")

    def test_deterministic_and_content_versioned(self):
        cards = [card("B", "2"), card("A", "1")]
        first, text1 = self.run_on(cards)
        _, text2 = self.run_on(list(reversed(cards)))
        self.assertEqual(text1, text2)
        changed, _ = self.run_on([card("B", "2", rarity="uncommon"), card("A", "1")])
        self.assertNotEqual(first["dataVersion"], changed["dataVersion"])
        self.assertTrue(first["dataVersion"].startswith("limited-"))

    def test_refuses_unknown_rarity(self):
        with self.assertRaisesRegex(ValueError, "rarity 'bonus'"):
            self.run_on([card("A", "1", rarity="bonus")])

    def test_refuses_a_printing_outside_boosters(self):
        with self.assertRaisesRegex(ValueError, "not a booster printing"):
            self.run_on([card("A", "1", booster=False)])

    def test_refuses_a_set_without_a_unique_catalogue_name(self):
        sets = [{"code": "x1", "name": "Shared", "released_at": "2020-01-01", "set_type": "core"}]
        with self.assertRaisesRegex(ValueError, "no unique catalogue name"):
            self.run_on([card("A", "1", set_code="x1")], sets=sets)

    def test_refuses_an_empty_set_and_a_duplicate_printing(self):
        with self.assertRaisesRegex(ValueError, "no booster printings"):
            self.run_on([card("A", "1", set_code="m10")])
        with self.assertRaisesRegex(ValueError, "twice"):
            self.run_on([card("A", "1"), card("A", "1")])

    def test_refuses_digital_printings_and_alchemy_cards(self):
        for flag in (True, None):
            with self.assertRaisesRegex(ValueError, "not a paper printing"):
                self.run_on([card("A", "1", digital=flag)])
        with self.assertRaisesRegex(ValueError, "Alchemy rebalanced"):
            self.run_on([card("A-Llanowar Elves", "1")])
        with self.assertRaisesRegex(ValueError, "Alchemy rebalanced"):
            self.run_on([card("Front // Back", "2", faces=["A-Front", "Back"], layout="transform")])

    def test_refuses_a_digital_or_alchemy_set(self):
        for meta in ({"digital": True, "set_type": "core"}, {"digital": False, "set_type": "alchemy"}, {"set_type": "core"}):
            sets = [{"code": "m20", "name": "Core Set 2020", "released_at": "2019-07-12", **meta}]
            with self.assertRaisesRegex(ValueError, "not a paper set"):
                self.run_on([card("A", "1")], sets=sets)

    def test_the_committed_source_is_paper_only(self):
        source = json.loads(gen.SOURCE.read_text(encoding="utf-8"))
        self.assertEqual(len(source["sets"]), 10)
        self.assertTrue(all(s["digital"] is False and s["set_type"] != "alchemy" for s in source["sets"]))
        self.assertTrue(source["cards"])
        self.assertTrue(all(c["digital"] is False for c in source["cards"]))
        self.assertEqual([c["name"] for c in source["cards"] if c["name"].startswith("A-")], [])

    def test_the_commander_draft_catalogue_has_its_own_prefix_source_and_output(self):
        self.assertEqual(set(gen.CATALOGUES), {"core", "commander"})
        core, commander = gen.CATALOGUES["core"], gen.CATALOGUES["commander"]
        self.assertEqual(core, (gen.SETS, gen.SOURCE, gen.OUTPUT, "limited-"))
        self.assertEqual(commander[0], ("cmr", "clb", "cmm"))
        self.assertNotEqual(commander[1], core[1])
        self.assertNotEqual(commander[2], core[2])
        sets = [{"code": "cmr", "name": "Commander Legends", "released_at": "2020-11-20", "set_type": "draft_innovation",
                 "digital": False}]
        codes = "Commander Legends|CMR\n"
        document, _ = self.run_on([card("Kangee, Sky Warden", "283", rarity="uncommon", set_code="cmr",
                                        type_line="Legendary Creature — Bird Wizard", identity=("W", "U"))],
                                  sets=sets, set_codes=codes)
        self.assertTrue(document["dataVersion"].startswith("limited-"))
        with tempfile.TemporaryDirectory() as tmp:
            source = Path(tmp) / "source.json"
            source.write_text(json.dumps({"fetchedAt": "2026-01-01", "sets": sets,
                                          "cards": [card("Kangee, Sky Warden", "283", set_code="cmr")]}), encoding="utf-8")
            table = Path(tmp) / "SetCodes.txt"
            table.write_text(codes, encoding="utf-8")
            text = gen.generate(source, table, "commander-draft-")
        self.assertTrue(json.loads(text)["dataVersion"].startswith("commander-draft-"))

    def test_the_committed_commander_draft_source_is_paper_only_and_complete(self):
        source = json.loads(gen.COMMANDER_SOURCE.read_text(encoding="utf-8"))
        self.assertEqual(sorted(s["code"] for s in source["sets"]), ["clb", "cmm", "cmr"])
        self.assertTrue(all(s["digital"] is False and s["set_type"] != "alchemy" for s in source["sets"]))
        self.assertTrue(all(c["digital"] is False and c["booster"] is True for c in source["cards"]))
        self.assertEqual([c["name"] for c in source["cards"] if c["name"].startswith("A-")], [])
        by_set = {}
        for c in source["cards"]:
            by_set[c["set"]] = by_set.get(c["set"], 0) + 1
        # Scryfall `is:booster`: Commander Legends 361, Battle for Baldur's Gate 361, Commander Masters 451.
        self.assertEqual(by_set, {"cmr": 361, "clb": 361, "cmm": 451})


if __name__ == "__main__":
    unittest.main()
