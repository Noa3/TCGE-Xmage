# Mana symbol asset provenance

The SVG files in this directory were downloaded from the `svg_uri` values returned by Scryfall's documented `/symbology` API. `symbols.json` records the original symbol, URL and SHA-256 for every asset. They are bundled for offline display; rendering cards does not contact Scryfall.

- API: https://scryfall.com/docs/api/card-symbols/all
- Fields: https://scryfall.com/docs/api/card-symbols
- Reproduction: `python3 tools/Art/fetch_mana_symbols.py`

Magic: The Gathering, its mana symbols and related trade dress belong to Wizards of the Coast. These are third-party reference/game assets, **not** original TCGEngine artwork and **not** a claim of an open-source asset license. Preserve the provenance when packaging. Review the applicable Wizards Fan Content Policy and Scryfall terms before public/commercial distribution; this implementation does not establish redistribution rights for a commercial release.
