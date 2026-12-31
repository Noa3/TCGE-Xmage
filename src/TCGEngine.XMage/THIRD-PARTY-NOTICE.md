# Third-party notice for the XMage protocol layer

Parts of this directory are a port of [xmage-rust](https://github.com/eddinn/xmage-rust) — the
Java-serialization subset (`src/java.rs`, `src/jwrite.rs`) and the Bisocket remoting layer
(`src/wire.rs`) — and of behaviour observed in [XMage](https://github.com/magefree/mage)
(`mage/remote/*`, `mage.client.remote.*`). Both are MIT licensed; the notices are reproduced below
because a port is a substantial portion of the original, not a clean-room reimplementation.

## xmage-rust

MIT License

Copyright (c) 2026 edvin

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and
associated documentation files (the "Software"), to deal in the Software without restriction, including
without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the
following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial
portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT
LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN
NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## XMage

MIT License

Copyright (c) 2010 betasteward@gmail.com

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

XMage is used as the authority on the wire format and on the class and serialization-UID contract
this writer emits. The captured bytes under `tests/fixtures/xmage/` were produced by the xmage-rust
client against a public XMage server; see that directory's README. The bridge's list of printings
(`src/TCGEngine.XMage.Bridge/xmage-cards.tsv.gz`) is cut from the card database of an XMage release.

## What this repository adds on top

The byte-level traps this port had to get right were found by reading the captures, not by reading
either project's source: the eight-byte `HashMap` custom block, the enum handle before its name
string, and the handle slot taken by a class descriptor's inline type name. The C# API, the guard
limits and their reasons, and every test in `tests/TCGEngine.Tests/Xmage{Java,Call,Bisocket,Live,
ClassContract}*.cs` are this repository's own work.

## The game layer (stage M3a)

`XmageGame.cs`, `XmageChoices.cs` and `XmageGameClasses.cs` are not a port. Their field names, UIDs,
parent chains and answer rules were read out of the XMage Java sources
(`mage/view/*`, `mage/choices/*`, `mage/interfaces/MageServer.java`,
`mage/server/game/GameSessionPlayer.java`) and machine-checked against them by
`XmageJavaSourceContractTests`. The xmage-rust client (`src/game.rs`, `src/client.rs`, MIT, above) was
consulted for two things the Java sources do not state directly: which prompt kinds a working client
actually answers, and the `#` prefix a special answer carries. It is cited at both places, and nothing
of its code was copied.

Fan content: unofficial, not approved or endorsed by Wizards of the Coast. Portions of the materials
used are property of Wizards of the Coast LLC.
