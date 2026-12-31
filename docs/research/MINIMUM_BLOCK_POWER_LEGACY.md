# Legacy Orcs catalogue entries

These four bundled entries use the same blocking restriction as the original [Orc batch](MINIMUM_BLOCK_POWER.md). Reference printings were matched by name, edition, mana cost, type, stats and complete Oracle text. The collector numbers below come from two different catalogues and are not interchangeable.

| Card | Edition | Bundled number | Reference |
| --- | --- | --- | --- |
| Brassclaw Orcs | Fallen Empires | `100` | `49a` [1], `49b` [2], `49c` [3], `49d` [4] |
| Ironclaw Orcs | Fourth Edition | `224` | `206` [5] |
| Ironclaw Orcs | Limited Edition Alpha | `160` | `159` [6] |
| Ironclaw Orcs | Limited Edition Beta | `161` | `160` [7] |

Fallen Empires has four reference variants, all with the same rules. The bundled row has no verified artwork mapping to a particular variant. The engine admits that one row, not four separate printings, and keeps each original catalogue ID and collector number.

Import [LegacyOrcsPreview.txt](../examples/magic/LegacyOrcsPreview.txt) in casual Constructed. Each Orc can block an otherwise eligible attacker with 1 power but cannot block one with 2 or greater power. The engine checks current power when blockers are declared.

This change uses rules version `2026.11-magic-legacy-orc-block-restrictions`. Start a new match instead of loading an older replay or save.

## Sources

[1] https://api.scryfall.com/cards/fem/49a — Brassclaw Orcs — Fallen Empires #49a
[2] https://api.scryfall.com/cards/fem/49b — Brassclaw Orcs — Fallen Empires #49b
[3] https://api.scryfall.com/cards/fem/49c — Brassclaw Orcs — Fallen Empires #49c
[4] https://api.scryfall.com/cards/fem/49d — Brassclaw Orcs — Fallen Empires #49d
[5] https://api.scryfall.com/cards/4ed/206 — Ironclaw Orcs — Fourth Edition #206
[6] https://api.scryfall.com/cards/lea/159 — Ironclaw Orcs — Limited Edition Alpha #159
[7] https://api.scryfall.com/cards/leb/160 — Ironclaw Orcs — Limited Edition Beta #160
