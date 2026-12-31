# TCGE Xmage

A free game client with a 3D table for XMage servers: choose a server, type a name and play Magic with the people there.
Decks, your own tables, bots and five languages (English, German, Spanish, Japanese, simplified Chinese).

This repository holds the source of the game, generated from the author's engine repository, and its downloads are on the
*Releases* page; there is no other official source.

## What the game does

- You choose a server (XMage's public one, XMage on your own computer, or another address), type a guest name and play. Rules and
  cards come from the XMage server, so everything that server offers is playable: its formats, two-player duels, Commander
  and other multiplayer tables.
- Decks: import or paste a deck list; a deck workshop is part of the game.
- Tables: create your own (format, seats, password, single game or best of 3 / best of 5, clock per player, mulligan), join one,
  watch one, chat. Free seats at your own table can be filled with bots.
- Change the deck between the games of a match, draft and play sealed events, and come back to a running match after a lost
  connection.
- The game updates itself from its menu (Windows, Linux; on Android through the system installer; on a Mac it leads to the
  download page).
- It works with XMage 1.4.63-V2 to 1.4.64-V1 and speaks the version the server reports.

Limits: you need an XMage server (on the internet, or one you run at home); only guest names work, not the XMage accounts of
registered users; XMage's own connection is not encrypted.

## What is here

| part | folder |
|---|---|
| the client (Godot) | `src/TCGEngine.Client` |
| the XMage protocol layer | `src/TCGEngine.XMage` |
| the bridge between XMage and the client | `src/TCGEngine.XMage.Bridge` |
| Magic rules module | `src/TCGEngine.Games.Magic` |
| tests | `tests/TCGEngine.Tests` (the XMage ones: filter `Xmage`) |

## Build and test

Requires the .NET 10 SDK and the .NET 8 runtime (the libraries target `net8.0`).

```bash
dotnet build TCGE-Xmage.slnx
dotnet test tests/TCGEngine.Tests/TCGEngine.Tests.csproj --filter "FullyQualifiedName~Xmage&FullyQualifiedName!~Live"
```

The game itself opens in GodotN 4.9 with .NET: import `src/TCGEngine.Client/project.godot`,
build and run. The live tests (names with `Live`) need a running XMage server and are skipped unless `XMAGE_LIVE_SERVER=host:port`
is set.

## Downloads

Each release has the game for Windows (x64), macOS (Apple silicon and Intel), Linux (x64, arm64) and Android (arm64), with
`SHA256SUMS`. The macOS build is **not notarised** by Apple: macOS asks before the first start; the project page says how to open it.

## Pictures and card data

Card pictures are not part of this repository or of a release. After a question, the game downloads the picture of each card it
shows from Scryfall.

## Contributing

Read `CONTRIBUTING.md`. Changes arrive as pull requests, and the author, Noa3, reviews each of them.

## Licence

See `LICENSE.md`. People may play, study and contribute; AI systems may not be trained on it, copy it or decompile it.

The part that speaks the XMage protocol is a port of MIT-licensed work (xmage-rust, XMage). It keeps the MIT licence; the
notices are in `src/TCGEngine.XMage/THIRD-PARTY-NOTICE.md` and `CREDITS.md`.

Not part of the XMage project. Unofficial fan content, not approved or endorsed by Wizards of the Coast. Portions of the materials
used are property of Wizards of the Coast LLC.
