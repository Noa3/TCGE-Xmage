#!/usr/bin/env python3
# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Tests of tools/vanguard/generate_digital_sets.py: extraction, rendering and the refusals."""

from __future__ import annotations

import json
import tempfile
import unittest
from pathlib import Path

import generate_digital_sets as generator


def sets_document(rows: list[dict]) -> Path:
    handle = tempfile.NamedTemporaryFile("w", suffix=".json", delete=False, encoding="utf-8")
    json.dump({"object": "list", "data": rows}, handle)
    handle.close()
    return Path(handle.name)


class ExtractTests(unittest.TestCase):
    def test_only_sets_flagged_digital_are_kept_sorted_by_name(self) -> None:
        path = sets_document([
            {"name": "Vintage Masters", "code": "vma", "set_type": "masters", "digital": True},
            {"name": "Dominaria", "code": "dom", "set_type": "expansion", "digital": False},
            {"name": "Alchemy: Innistrad", "code": "ymid", "set_type": "alchemy", "digital": True},
            {"name": "Unflagged", "code": "unf", "set_type": "expansion"},
        ])
        extracted = generator.extract(path, "2026-12-08")
        self.assertEqual(["Alchemy: Innistrad", "Vintage Masters"], [entry["name"] for entry in extracted["sets"]])
        self.assertEqual("YMID", extracted["sets"][0]["code"])
        self.assertEqual("2026-12-08", extracted["fetchDate"])

    def test_a_document_without_sets_is_refused(self) -> None:
        with self.assertRaises(SystemExit):
            generator.extract(sets_document([]), "2026-12-08")

    def test_a_digital_set_without_a_code_is_refused(self) -> None:
        with self.assertRaises(SystemExit):
            generator.extract(sets_document([{"name": "Broken", "code": "", "set_type": "masters", "digital": True}]), "2026-12-08")


class RenderTests(unittest.TestCase):
    SOURCE = {"source": "https://api.scryfall.com/sets", "fetchDate": "2026-12-08",
              "sets": [{"name": "Alchemy: Innistrad", "code": "YMID", "setType": "alchemy"},
                       {"name": "Vintage Masters", "code": "VMA", "setType": "masters"}]}

    def test_rows_follow_the_header_and_the_version_is_a_content_hash(self) -> None:
        text = generator.render(self.SOURCE)
        lines = text.splitlines()
        self.assertEqual(["Alchemy: Innistrad|YMID|alchemy", "Vintage Masters|VMA|masters"], [line for line in lines if not line.startswith("#")])
        self.assertTrue(text.endswith("\n"))
        version = next(line for line in lines if line.startswith("# dataVersion: "))
        self.assertEqual(version, next(line for line in generator.render(self.SOURCE).splitlines() if line.startswith("# dataVersion: ")))
        changed = dict(self.SOURCE, sets=self.SOURCE["sets"][:1])
        self.assertNotIn(version, generator.render(changed))

    def test_two_sets_with_one_name_are_refused(self) -> None:
        twice = dict(self.SOURCE, sets=self.SOURCE["sets"] + [{"name": "Vintage Masters", "code": "VM2", "setType": "masters"}])
        with self.assertRaises(SystemExit):
            generator.render(twice)

    def test_the_committed_file_is_current(self) -> None:
        source = json.loads(generator.SOURCE.read_text(encoding="utf-8"))
        self.assertEqual(generator.render(source), generator.OUTPUT.read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()
