# Play Magic on XMage servers through the existing TCGEngine client

This ExecPlan is a living document. Keep Progress, Surprises & Discoveries, Decision Log and
Outcomes & Retrospective current. Code, comments and documents in English. Commit and push each
stage to `origin/main`.

## Purpose / Big Picture

A player opens the TCGEngine client as always, picks a server, and sits at a table whose rules are
run by [XMage](https://github.com/magefree/mage) — all of Magic, thousands of cards, public
servers included — instead of by this repository's own Magic module. The client itself stays a
presentation and input layer that talks only to the existing JSON WebSocket protocol.

The way to get there is a **bridge process**: it is a TCGEngine *server* toward the client and an
XMage *client* toward the mage server. That keeps both layer models intact: the client still never
evaluates rules and never trusts itself, the bridge is simply the thing that holds the authoritative
state, which is exactly what the protocol expects of a server. It also leaves the own-server path
untouched, so playing on a TCGEngine server remains a choice and not a fallback — XMage is what a
player selects, not what the client falls into.

## Progress

- [x] Probe the protocol from this machine and record wire captures (2026-12-11).
- [x] Fix the architecture in this document.
- [x] Port the Java-serialization subset and the Bisocket handshake into `src/TCGEngine.XMage/`,
      replay-tested against the captures.
  - [x] M1a: reader, writer and the class/UID contract (2026-12-11, 49 tests). The two captured
        invoker-socket streams decode to their last byte — 12 messages each, 494 back-references
        resolved — and the values match `lobby-snapshot.txt` table for table.
  - [x] M1b: Bisocket connection and remoting framing (2026-12-11). The call layer rewrites the
        captured client stream byte for byte (all 12 messages, 12 234 bytes), and a guest session
        against `beta.xmage.today:17171` runs from C#: protocol `1.4.63-V2`, main room, tables and
        roster read, one callback socket opened on the server's command, clean disconnect.
- [x] Lobby half of the bridge: connect, lobby list, tables, seats, deck hand-over (2026-12-11,
      `src/TCGEngine.XMage.Bridge/`). 98 tests plus 2 opt-in live gates; against the public server a
      client is welcomed as a guest and sees that server's 19 real tables as lobbies, and a refused
      join comes back in XMage's own words. Stops at "seated, deck submitted": starting and playing
      are refused with a sentence, not faked.
- [x] Table mapping both directions: XMage state and choices → `ViewMessage`/`PlayerView`, and
      `SubmitAction`/`SubmitDecision` → XMage player calls.
  - [x] M3a: the game data layer (2026-12-11). Readers for `GameClientMessage`/`GameView`/
        `mage.view.PlayerView`/cards/zones/combat/prompts, writers for the answers, and a contract of
        49 game classes checked against the real Java sources. 131 tests plus 2 opt-in live gates.
        Proof level, stated plainly: the decoded-game tests are **synthesized from the class
        definitions, not captured from a server** — the fixtures hold a lobby only. A real match
        capture is what turns this from "agrees with the source" into "agrees with the server".
  - [x] M3b: the live table round trip (2026-12-11). Two guests create their own table on
        `beta.xmage.today`, hand over decks, start the match, receive the board as this protocol's
        `PlayerView` in both seats, and concede. The live gate exposed and fixed two host-only
        assumptions: a full table can vanish from `roomGetAllTables` while `roomGetTableById` still
        holds it, and a seated guest joins on XMage's `START_GAME` push rather than on a request.
  - [x] M3c: chat, whispers and watching (2026-12-11). The main room's chat is joined on sign-in and
        the table/game chats merge into one transcript; XMage's `TALK`/`STATUS`/`USER_INFO`/
        `WHISPER_FROM`/`WHISPER_TO` keep their kind, and the client draws a player list from
        `roomGetUsers` with `/w name` prefilled. A third guest watches a running table with
        `roomWatchTable` + `gameWatchStart`, gets the board as `Viewer = -1`, and is refused every
        move. `Rematch` submits the deck between games, and the host now joins XMage's automatic
        next `START_GAME`; `WATCHGAME` carries its game id in the callback, not the payload.
  - [x] M3d: all cards, formats and pictures (2026-12-11). Canonical `constructed` now means
        Constructed - Freeform Unlimited instead of the alphabetical accident of Block Constructed -
        Amonkhet; every exact XMage deck type is offered and used verbatim. A live table started with
        four `Lightning Bolt (LEA) 161` and fifty-six Amonkhet Mountains, proving a card outside the
        old forced block is playable. Imported decks are published at `GET /decks/details` in the
        own server's `DeckInfoView` shape, so the client's picture dialog has a card list; the
        bridge's Scryfall calls may retry by name when XMage's printing is not on Scryfall.
  - [x] M3e: rollback and permission dialogs (2026-12-11). `RollbackMessage` becomes
        `sendPlayerAction(ROLLBACK_TURNS, …, steps)`. The opponent's `USER_REQUEST_DIALOG` is read as a
        `mage.view.UserRequestMessage` and presented as one decision with XMage's button labels; the
        answer goes back as `ADD_PERMISSION_TO_ROLLBACK_TURN` or `DENY_PERMISSION_TO_ROLLBACK_TURN`.
        Tables are created with `rollbackTurnsAllowed=true`, and `ViewMessage.Rollback` gives the
        client an undo state with one available step from turn two. XMage still decides whether the
        requester has priority and whether every opponent accepted. The permission and client-state
        round trip is fixture-tested; a live rollback is not in the gate.
  - [x] M3f: more than two players (2026-12-11). `commander` plus three seats creates XMage's
        Commander Free For All; three live guests each received the same three-player board
        (viewers P2/P1/P0). The client's Start gate now opens for a bridge room: an occupied XMage
        seat is ready because XMage seats only after a deck, and the bridge no longer asks the client
        to see deck ids for other seats. Two-versus-two Commander teams remain unmapped.
- [x] Connect-screen server picker with the official servers, own server still the default.
- [x] Gates: fixture tests, one live guest match as evidence, checkpoint note under `docs/`.

## Context and Orientation

**Verified on 2026-12-11, not assumed.**

| Fact | Evidence |
| --- | --- |
| The public server answers from this machine: `beta.xmage.today:17171`, guest login, 22 tables, 17 game modes. | `tests/fixtures/xmage/2026-12-11-beta/lobby-snapshot.txt` |
| `xmage.de` and `mtgdecks.net` do not answer on 17171 any more, as the reference client's own server list already says. | Probe output; `xmage-rust/src/lobby_ui.rs` `STANDARD_SERVERS` |
| The transport is JBoss Remoting over plain TCP with **Java serialization** (`aced 00 05`, remoting version 22, `org.jboss.remoting.InvocationRequest`/`InvocationResponse`/`NameBasedInvocation`). There is no JSON or HTTP API to lean on. | `tests/fixtures/xmage/2026-12-11-beta/*.bin`, `tests/fixtures/xmage/xmage-java-classes.txt` |
| Remoting is Bisocket: the invoker socket answers, then the client opens a **control channel on a port the server names in its reply** (`getSecondaryInvokerLocator`; here 17179, not a fixed offset) and further **callback sockets** on command bytes `02`/`04`. | `xmage-rust/src/client.rs:198-212`, `src/wire.rs:22-24`, capture headers |
| Server pushes arrive wrapped in `mage.remote.traffic.ZippedObjectImpl`: gzip inside the Java stream. | Capture `wire_server_005718_3_p17179.bin` |
| The server reports its protocol version and the client must refuse a mismatch; the reference supports exactly `1.4.63-V2`. | `xmage-rust/src/client.rs:24,302-313` |
| Guest names are 1-40 ASCII letters, digits or underscores. XMage sends passwords and reset codes in **plain text**. | `src/client.rs:1394-1413`, `src/lobby_ui.rs:33-36` |
| Decks travel to the server as `mage.cards.decks.DeckCardLists` on the join/start calls, not as files. | `src/client.rs:826-830,871,1068,1122` |
| **Bisocket never dials the client.** Every connection, including the callback sockets that carry the server's pushes, is opened by the client; the control channel only carries a command byte telling it to open another one. The advertised `callbackServerHost/Port` is an identity the listener is keyed by, not a target — `listenerId` is what binds the registration, the control channel and the callback sockets. From this machine the advertised address is a private LAN address with an ephemeral port, and the lobby session and its callback socket worked anyway. | JBoss Remoting 2.5 Bisocket documentation; the captured push arriving on a client-dialled socket; and a live run from this machine on 2026-12-11 |
| Remote surface. Lobby: `connectUser`, `connectSetUserData`, `getServerState`, `serverGetMainRoomId`, `chatJoin`, `ping`, `roomGetAllTables`, `roomGetUsers`, `roomGetTableById`, `roomCreateTable`, `roomJoinTable`, `roomLeaveTableOrTournament`, `tableIsOwner`, `tableSwapSeats`, `deckSubmit`. Game (read from `MageServer.java`, corrected against it rather than against a guess): `matchStart`, `gameJoin`, `gameWatchStart`, `gameWatchStop`, `matchQuit`, `chatFindByGame`, `sendPlayerUUID`, `sendPlayerString`, `sendPlayerBoolean`, `sendPlayerInteger`, `sendPlayerManaType`, `sendPlayerAction`. There is **no** `gameLeave` and **no** `gameChoose`, and a prompt is answered by one of those typed `sendPlayer…` calls — never by serializing a `Choice` object back. | `grep` of `xmage-rust/src/client.rs`; `Mage.Common/src/main/java/mage/remote/interfaces/MageServer.java`; `Mage.Server/src/main/java/mage/server/game/GameSessionPlayer.java` |

**In this repository.** `src/TCGEngine.Protocol/Protocol.cs` is the wire the client already speaks
(`Hello`/`Welcome`, `ListLobbies`/`LobbyList`, `JoinLobby`, `ChooseDeck`, `StartMatch`,
`SubmitAction`, `SubmitDecision`, `ViewMessage` with the authoritative per-player `PlayerView`,
`TurnSecondsLeft`, `Presence`, `Outcome`). `src/TCGEngine.Server/WebSocketSession.cs` is the server
side of it, `Program.cs` maps `/ws`. The client connects to any `ws://host:port/ws`
(the client's `ServerConnection.cs` and `LoginScreen.cs`) and starts a
local server for quick matches (`App.Hosting.cs`), so a second server implementation needs no client
change to *connect*; step 6 only adds the choice in the UI.
The client's `DeckExports.cs` already writes an XMage `.dck` and
`DeckDialects.cs` already reads one — the deck path is partly built.

## Milestones and Plan of Work

**M1 — protocol core (`src/TCGEngine.XMage/`, plain `net8.0`, no Godot, no ASP.NET).**
A Java-serialization reader and writer for the subset XMage uses (class desc, handles, field
types, enums, arrays, strings, block data, stream reset, gzip payloads) plus the Bisocket
connection: version handshake, `InvocationRequest` framing, control socket, callback sockets,
lease pings. Ported from `xmage-rust/src/java.rs`, `jwrite.rs`, `wire.rs` (MIT, attribution kept),
with the class/UID contract from `xmage-java-classes.txt`. Acceptance: reading the captured server
streams yields the same lobby the reference client printed, and writing a connect call reproduces
captured client bytes.

**M2 — lobby bridge (`src/TCGEngine.XMage.Bridge/`, ASP.NET Core host serving `/ws`).**
One WebSocket session ↔ one XMage user. `Hello` → `connectUser`/`connectSetUserData`/
`getServerState`; `ListLobbies`/`JoinLobby` → `roomGetAllTables`/`roomGetTableById`; deck choice →
`DeckCardLists` from the repository's own deck files; `SendChatMessage` → the chat session. Guest
login first; account login only behind an explicit warning about the plain-text protocol.

**M3 — table mapping.**
XMage `TableState`/`GamePlayer`/`Player`/`Choice` → `PlayerView` plus the prompt the client draws;
`SubmitAction`/`SubmitDecision` → `sendPlayerAction` and the typed `sendPlayer…` calls. The bridge
is the first place where two different interaction models meet: XMage pushes a pending `Choice` and
waits for one answer, TCGEngine pushes a view with offered actions and decisions. The mapping is a
translator table, one row per XMage choice type, and unknown types fail loudly as a refused prompt
rather than as a silent no-op.

**M4 — the choice in the client.** Connect screen offers "TCGEngine server" (unchanged default,
loopback quick match included) and "XMage server" with the official entries (XMage Beta
`beta.xmage.today:17171`, this computer `localhost:17171`) plus a free address field. Bridge started
on demand or as its own executable.

**M5 — gates and evidence.** Fixture tests always; a live guest match against a public server as an
opt-in gate; artwork through the existing Scryfall image provider; checkpoint note under `docs/`.

## Concrete Steps

1. `src/TCGEngine.XMage/JavaStream.cs` reader + writer, `BisocketConnection.cs`, `Remoting.cs`;
   tests replay `tests/fixtures/xmage/2026-12-11-beta/` byte for byte.
2. `XmageClient.cs` over the verified method list; a decoder for `ServerState`, tables, users.
3. Bridge host: `WebSocket` endpoint reusing `WireProtocol.Options` and the message records from
   `TCGEngine.Protocol` — the bridge must not invent a dialect of its own protocol.
4. Deck path: repository deck → `DeckCardLists` (reuse `DeckExports`/set codes where reusable).
5. Table translator + choice table; replay of the pushed state into the client's view model.
6. Server picker in `LoginScreen`/`App`, saved preferences keep the last choice, default unchanged.
7. Live gate behind an explicit opt-in switch, evidence stored, the bridge checkpoint notes (kept with the full repository).

## Validation and Acceptance

- Fixture tests: the captured lobby streams decode to the tables in `lobby-snapshot.txt`; written
  connect bytes match the capture.
- A guest can, against the public server: see tables, join one, submit a deck, play turns to a
  conclusion, chat, and concede — in the normal TCGEngine client, with no client-side rule logic.
- Playing on a TCGEngine server is unchanged: default address, quick match, replays, accounts.
- `dotnet build` clean; the XMage tests green in the repository's own test project
  (`export PATH="$HOME/.dotnet8:$PATH" && dotnet test tests/TCGEngine.Tests/TCGEngine.Tests.csproj
  --filter "FullyQualifiedName~Xmage"`).
- **Name the filter precisely.** The repository already contained tests starting with `Xmage` that
  mean the XMage *card-catalogue* file format (`XmageDeckPlayabilityTests`, `XmageTypeLookupTests`,
  `XmageCatalogTests`, `OathbreakerDeckTests`); they want a catalogue file at a Windows path
  (`E:/TCGEngine/Utils/mtg-cards-data.txt`) and fail here whatever the protocol code does. The
  protocol gate is
  `--filter "FullyQualifiedName~XmageJava|FullyQualifiedName~XmageClassContract|FullyQualifiedName~XmageCall|FullyQualifiedName~XmageBisocket|FullyQualifiedName~XmageLive"`,
  which is 75 tests plus the live one, and the live one reports as *skipped* rather than passed when
  `XMAGE_LIVE_SERVER` is unset — so a green run can never hide the fact that the gate did not run.
- **The whole suite is not green on this machine, and that is not this feature.** Measured
  2026-12-11: `CardInvariantTests`, `MagicDeckCopyLimitTests`, `EntryDrawAndLifeLossLifecycleTests`
  and twelve other game-module classes fail here — they read the real card catalogue
  (`TCG_CATALOGUE`), and the catalogue on this machine is not the one those assertions were written
  against. Proven pre-existing by running the same classes in a worktree at the commit before the
  XMage work started: identical failures, more of them (117/117 in the two classes checked). So the
  gate for this feature is the filtered XMage run plus a named list of pre-existing failures, not a
  bare "full suite green".
- The full suite takes 40+ minutes here and was still running when the 40-minute cap fired, so it is
  worth running as a background job with the output kept in a file rather than piped.

## Idempotence and Recovery

The bridge is a separate executable: removing it leaves the client and server exactly as they were.
No schema, no stored-format change. Server-side state lives on the XMage server; the bridge keeps
only session state in memory, so a bridge restart means a reconnect and a rejoin, and the existing
return-ticket path is what handles that. Captured fixtures are dated folders and are never rewritten.

## Surprises & Discoveries

- `xmage.de`/`mtgdecks.net` are gone; `beta.xmage.today` is the live public server. The official
  server list the picker shows must be the reference client's current list, not the older one.
- The control-channel port comes from the server reply, so the bridge cannot hard-code `port + 1`.
  It also breaks naive single-port port-forwarding, which is why the capture needed a two-port proxy.
- This machine has .NET 9 but **no Java**, so a local XMage server cannot be started here; the live
  gate runs against the public server, and a local server needs a JRE installed first.
- It also had **no .NET 8 runtime**, which is what `tests/TCGEngine.Tests` targets, so the repo's
  own test suite could not start at all — unrelated to this work, and easy to mistake for a broken
  change. Fixed by installing the SDK and the ASP.NET Core runtime side by side
  (`dotnet-install.sh --channel 8.0`, then again with `--runtime dotnet` and `--runtime aspnetcore`
  into `~/.dotnet8`); gates run with `export PATH="$HOME/.dotnet8:$PATH"`.
- **The client needs the opposite SDK.** The Godot client does not compile under the .NET 8
  SDK: `Scripts/CardViewCheck.ActionRailLanguage.cs:134` puts a collection expression in both
  branches of a conditional (`cond ? [a, b] : [c]`), which C# 12 rejects with CS1026/CS1002 and C# 14
  accepts — measured on a clean tree, so it is pre-existing and not this feature. Building the
  client therefore uses the installed .NET 10 SDK while the test host needs .NET 8. Either pin this
  in `ARCHITECTURE.md` or change that one line to `new[] { … }` so both SDKs work; the line fix is
  one edit and out of this feature's way.
- **This machine cannot run the repository's screenshot-based native checks.** There is no X11 or
  Wayland and no `Xvfb`, and headless Godot never emits `RenderingServer.frame_post_draw`, which is
  what every `Capture()` waits for — such a run builds the real screen and then hangs, or exits 0
  having asserted nothing. Two more blockers are platform-shaped, not code-shaped: `HostedServer`
  cannot load `Microsoft.AspNetCore, Version=8.0.0.0` inside Godot here, and
  `RememberedAccountSecret` wants Windows Credential Manager. Capture-free headless checks do run,
  and that is the native gate available on this box.
- Three wire traps the captures exposed, all now pinned by tests: `java.util.HashMap` writes an
  **8-byte** custom block (capacity, size) because the load factor is already a declared field, not
  the 12 bytes the JDK documentation describes; an enum constant takes its handle **before** its name
  string, and the other order decodes a shared constant as a plain string without any error; the
  inline type name after a reference field in a class descriptor **does** take a handle slot, and
  skipping it shifts every later reference.
- One Java stream per session, each message preceded by `77 01 16` and a `TC_RESET`, so a handle is
  only valid inside one message. The server ends the invoker socket with `77 02 FE FE`, which is
  remoting framing and not an object.
- **The callback greeting's order was wrong in the connection layer, and nothing could show it.** A
  callback socket opens with `04`, the listener id, and only then the Java stream header — the
  capture is 43 bytes in exactly that order. With the header first, a server reads the id as a
  44 269-byte string, the greeting never completes, and no push ever arrives while the socket looks
  perfectly open from this side. M1b's live check counted callback sockets, so it could not see the
  order; the bridge's stand-in server, which reads the way JBoss does, caught it immediately. The
  lesson is that a live check has to make the peer *say something back*, not just accept a connect.
- **`roomJoinTable` answers `true` before the seat exists.** XMage confirms a seat with a
  `JOINED_TABLE` push and reports a refusal as a separate `SHOW_USERMESSAGE` sentence, so every
  mutating call needs a window in which to notice that second message — otherwise the bridge says
  "joined" about a table the player was turned away from.
- A public XMage server's table names are unmoderated free text: the live run listed tables whose
  names were empty and names nobody would print in an interface. The bridge invents nothing and
  shows what the server says, which is the honest choice for a bridge but is worth remembering for
  anything that renders those names.
- **Field order on the wire is not the order in the `.java` file.** Java writes a class's
  serializable primitives sorted by name and then its references sorted by name, so a catalog
  transcribed from the source's declaration order is wrong. The class-contract test is what catches
  this, which is also why it was worth writing: it corrected the game catalog and independently
  confirmed the 23 lobby classes already in use.
- **24 of the game classes declare no `serialVersionUID`**, so their UID is computed by the JVM from
  the class shape (`SimpleCardView`, `CardsView`, `GameEndView`, `MatchView`, all of
  `mage.choices.*`, …). Reading them is fine — the server writes the descriptor itself — but
  *writing* one from a catalog entry would be a guess, so a test forbids those classes on the write
  side rather than trusting a remembered number.
- The local server's own `MageVersion` answers `releaseInfo = ""` while the public server answers
  `"V2"`. The protocol version gate treats the release-info slot as not part of the version, or a
  local server would be refused for a label.

- **A full table can disappear from `roomGetAllTables` while it is still alive.** The first live
  two-guest run saw the host's table missing from the room list immediately after both players sat
  down; the old refresh treated that as "your seat is gone" and closed the room. `roomGetTableById`
  still returned it. The fix asks by id before closing a seated room, and a fake-server regression
  test (`XmageBridgeKeepsAFullTableThatTheRoomListOmits`) pins it.
- **A guest has no `StartMatch` request to wait on.** The bridge's game-start path was built around
  the host calling `start`, so the guest's seated session queued XMage's `START_GAME` push and never
  consumed it. The live match exposed it: the host saw the board, the guest saw only lobby pushes.
  `XmageGateway.GameStarted` now hands the push to a seated guest, which joins and attaches the game
  room; the host keeps its request path.
- **`WATCHGAME` puts the game id in the callback, not the payload.** `User.ccWatchGame` builds its
  `TableClientMessage` with `withTable` only; the game id is the callback's `objectId`. The first
  live watch silently dropped the push because the reader required a matching `gameId` field. The
  reader now accepts the callback id and checks the field only when it is present. The fake server
  mirrors the real payload so the fixture test pins it.
- **The host also needs the automatic next-game path.** XMage starts the next game of a normal match
  after sideboarding with a `START_GAME` nobody requested. The guest joined it, but the host's
  callback path returned early because it assumed its own `StartMatch` request always owned the
  push. Both seats now join when no start request is in flight. `Rematch` is XMage's sideboard step,
  not a `matchStart`: it submits the deck this seat already brought.
- **The live server declined longer unique guest names.** It accepted the 14- and 15-character
  names used by the successful two-guest runs and declined 19- and 22-character names with only
  "declined the guest sign-in"; the server did not expose whether length or another rule was the
  cause. The live gate uses short explicit names. The bridge still validates the documented 1-40
  rule because that is what the server's own source says, and it relays the server's refusal
  rather than guessing a narrower local rule.
- **`constructed` was silently Amonkhet Block.** The old `PickDeckType` preferred a name without a
  dash and all constructed names have one, so it fell back to alphabetical order and chose "Block
  Constructed - Amonkhet". Any deck outside that block was refused by XMage. The token now prefers
  Constructed - Freeform Unlimited, and exact XMage deck types are offered in the lobby and used
  verbatim. The live gate proves it with four Lightning Bolts, a card that is not legal in Amonkhet
  Block.
- **XMage's `DeckCardLists` needs a printing.** A deck line with a bare card name made
  `roomJoinTable` throw `InvocationTargetException`; `4 Lightning Bolt (LEA) 161` is accepted. The
  client's deck export already writes set and number, and the bridge's live gate now does too.
- **A bridge deck had no picture list.** The client's `GET /decks/details` had no bridge endpoint, so
  the dialog could not plan a single download. The bridge now publishes imported decks in the own
  server's `DeckInfoView` shape and the client refreshes it after a successful import.

## Decision Log

- **Bridge (server to the client, client to XMage) rather than teaching the Godot client XMage
  directly.** The client must stay presentation-only and must never be trusted with state; a
  bridge keeps that invariant and reuses every client screen, and it is what keeps the own-server
  option honest instead of deprecated.
- **Port the protocol to C# instead of driving `xmage-rust` as a subprocess.** One language in the
  build, no Rust toolchain in the release path, and the wire code becomes testable against
  fixtures. `xmage-rust` (MIT) stays the reference implementation and is credited.
- **Guest login first, account login behind a plain-text warning.** XMage's protocol is unencrypted.
- **Unknown XMage choice types refuse loudly.** A silently unmapped prompt would let a player stall
  a table without knowing why.
- **A seated guest joins on `START_GAME`, not on a client request.** The host's `matchStart` is the
  only request that starts a match; the guest's session learns from XMage's push and joins the game
  itself. A full table is confirmed with `roomGetTableById` before a room is closed, because the
  room list is an overview and not a membership check.
- **The writer does not share references by default** (`ShareReferences = false`). Java's own writer
  reuses class descriptors, strings and objects through back-references and the live server does
  that heavily, but the captured client bytes — the only XMage-client bytes on hand, and the ones a
  real server accepted — carry none, so the default reproduces what is proven to work. Sharing is
  implemented and tested both ways, so it can be turned on after a live check rather than argued
  about.

## Outcomes & Retrospective

Started and finished 2026-12-11. The protocol is proven reachable from this machine and recorded as
fixtures; the C# port replays them; the bridge lists, creates and joins tables, hands over decks, chats
in the lobby and at the table, carries private `/w` lines both ways, starts a match, shows the board and
prompts in both seats, watches a running table from a third connection, answers typed XMage calls,
concedes and leaves. It offers every exact XMage deck type, defaults constructed to Freeform Unlimited,
and plays every card XMage implements because the rules stay on XMage; imported decks are published for
the client's picture dialog. Commander free-for-all works with three live guests and three seats; the
client's Start gate now opens on occupied XMage seats. The connect screen offers the own server
(unchanged default), XMage Beta, a local XMage server and a custom address. Evidence is in
the bridge checkpoint notes (kept with the full repository).

The remaining work is deliberately out of scope and refused by name: rejoin/return tickets, bot seats,
drafts, sealed, a sideboard/construct editor, tournaments and replays. Rollback is forwarded to XMage
with its permission dialog; XMage decides priority and acceptance. A normal match's next
game does start: between games `Rematch` submits the deck this seat already brought, and both seats join
XMage's automatic `START_GAME`; after the match is over XMage closes the table, so there is no same-table
rematch to promise. The bridge owns no card catalogue and no rules; where it has no translation it says
so instead of inventing a state.
