# Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
# No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

"""Fetch Scryfall's documented mana-symbol SVGs for offline UI rendering."""
import hashlib
import json
from pathlib import Path
import time
import urllib.parse
import urllib.request

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "src/TCGEngine.Client/Assets/UI/Mana"
HEADERS = {"User-Agent": "TCGEngine/1.0 (offline UI symbology assets)", "Accept": "application/json,image/svg+xml"}

def fetch(url):
    with urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=30) as response:
        return response.read(1024 * 1024)

def main():
    data = json.loads(fetch("https://api.scryfall.com/symbology"))
    rows = [s for s in data["data"] if s.get("represents_mana") and s.get("svg_uri")]
    OUT.mkdir(parents=True, exist_ok=True)
    entries = []
    for row in rows:
        url = row["svg_uri"]
        parsed = urllib.parse.urlparse(url)
        if parsed.scheme != "https" or parsed.netloc != "svgs.scryfall.io":
            raise ValueError("Unexpected symbol asset host")
        filename = Path(parsed.path).name
        if not filename.endswith(".svg"): raise ValueError("Expected an SVG symbol")
        content = fetch(url)
        if b"<svg" not in content or b"<script" in content.lower(): raise ValueError("Invalid SVG")
        (OUT / filename).write_bytes(content)
        entries.append({"symbol": row["symbol"], "file": filename, "url": url, "sha256": hashlib.sha256(content).hexdigest()})
        time.sleep(.1)
    (OUT / "symbols.json").write_text(json.dumps(entries, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"downloaded": len(entries), "uniqueSymbols": len({r['symbol'] for r in entries}), "directory": str(OUT)}))

if __name__ == "__main__": main()
