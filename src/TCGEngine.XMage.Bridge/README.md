# TCGEngine XMage bridge (stages M2-M3d)

A bridge process. Toward the TCGEngine client it is a server that speaks the usual JSON WebSocket
protocol; toward an XMage server it is a client that speaks JBoss Remoting with Java serialization. A
player signs in as a guest on an XMage server, sees that server's tables as lobbies, hands over a deck,
sits down, starts the match and plays the game. The rules and the card implementations are XMage's, so
the bridge can play every card XMage can - not only the subset this repository's own rules module has
ported.

It is not a game server. The rules are on the XMage machine. The bridge translates, and where it has
nothing to translate it refuses with a sentence instead of inventing a state — that is the design in
[`../../execplan/xmage-bridge.md`](../../execplan/xmage-bridge.md).

## Run it

```sh
export PATH="$HOME/.dotnet8:$PATH"
dotnet run --project src/TCGEngine.XMage.Bridge -- --xmage beta.xmage.today:17171 --port 5371
```

Then point the TCGEngine client at `ws://127.0.0.1:5371/ws` and sign in. Every message after the hello is
checked against the session id the welcome gave out, exactly as with this repository's own server.

Options (`--help` says the same):

| Option | Meaning | Default |
| --- | --- | --- |
| `--xmage HOST:PORT` | The XMage server to bridge. | `beta.xmage.today:17171` |
| `--port N` | The WebSocket/HTTP port serving `/ws`. | `5371` |
| `--listen ADDR` | The address to bind. | `127.0.0.1` |
| `--guest NAME` | Sign every client in under this XMage name instead of its own. | each client's own name, folded |
| `--ai-skill N` | The skill (1-10) XMage's computer players get in bot seats. | `2`, XMage's own default |
| `--test-ignore-game-ai` | TEST ONLY: read the server as one without a game AI, so the host bots play (for a local test server, which ships XMage's AI). | off |
| `--help` | The short version of this file. | |

`GET /health` answers with the XMage endpoint, the protocol version, the words `lobby, game`, and the list
of what this build refuses by name, so an operator can tell at a glance what a running bridge is able to do.

## How an XMage table becomes a lobby

| TCGEngine lobby | XMage table |
| --- | --- |
| `LobbyId` | `tableId`, as lowercase text — joining a lobby is `roomJoinTable` for that id |
| `Name` | `tableName` (a live server had tables whose name was empty; the bridge does not invent one) |
| `GameId` | always `magic` — that is what an XMage server plays |
| `MaxPlayers`, `Seats` | the `seats` rows of the `TableView`, indexes included |
| `Started` | `tableState` is not `WAITING` |
| `Format` | derived from `gameType` (duel / free-for-all / 2v2 / commander-2v2), seat count as the fallback |
| `GameFormat` | `deckType` mapped onto this protocol's format token (`constructed`, `limited`, `draft`, `commander`, `magic-brawl`, `magic-oathbreaker`, `magic-commander-draft`) |
| list | one `roomGetAllTables`. Never one call per table. A pushed `TABLE_INFO`/`JOINED_TABLE`/`PLAYER_LEFT` … costs one refreshed list, coalesced per 300 ms |

No XMage equivalent, left at its default and said so in the code: `Seed`, `StartingLife`,
`TurnLimitSeconds`, `MulliganRule`, `Rollback`, `ReplayLimit` (a `TableView` does not carry them — the
match keeps them), and `HostSessionId` for a table this bridge did not create (XMage names its table host by
player name, which is not a TCGEngine session id). XMage has no per-seat ready flag either: `SetReady` is
recorded and shown, and no call goes out.

## What is implemented

Sign in as a guest (`Hello` → `Welcome`, including XMage's refusal when a name is taken), `ListLobbies`,
`CreateLobby` (→ `roomCreateTable`, with a mode and a format chosen from what the server itself offers),
`JoinLobby` (→ `roomJoinTable` carrying the deck), `ImportDeck` / `RefreshDeckInventory` / `ChooseDeck`
(→ `deckSubmit`), `SetReady`, the lobby chat (`chatFindByRoom` + `chatJoin`, `chatSendMessage`, pushes
routed by the **chat session id**, which is what a push's `objectId` carries), `LeaveLobby`
(→ `roomLeaveTableOrTournament`), and `ErrorMessage` refusals with XMage's own words when it sent any.

The chat is XMage's chat, not a plain text box:

- the main room's chat is joined on sign-in, as XMage's own client does, so a join notice or a whisper is
  already in the transcript when the panel opens;
- a table's chat and the same table's game chat are merged into one room transcript; XMage's
  `CHATMESSAGE` push is routed by the chat session id, never by the room id;
- `TALK`, `STATUS`, `USER_INFO`, `WHISPER_FROM` and `WHISPER_TO` keep their kind (and XMage's colour and
  turn stamp), so a private line reads as private and server prose reads as prose;
- `/w name text` is forwarded to XMage, whose server parses it and delivers the two directions itself;
  `ListLobbyUsers` answers from `roomGetUsers`, which is the same roster XMage's lobby shows;
- XMage's HTML (`<br/>`, `<font>`, `[[card]]`) is stripped on the way in; the protocol carries words.

## Bot seats (XMage's own computer players)

XMage types every seat when a table is created: `MatchOptions.playerTypes` says, per seat, whether a
person or a computer sits there, and a computer can only take a computer seat
(`Table.getNextAvailableSeat`). XMage's own client therefore asks Human or Computer per seat in its create
dialog. The bridge maps that, and nothing more:

- The welcome says `BotSeats = "reserved"` when the server offers `COMPUTER_MAD` (else
  `COMPUTER_MONTE_CARLO`), and `"any"` otherwise: beta.xmage.today offers only `HUMAN` and
  `COMPUTER_DRAFT_BOT` - a draft bot cannot play a game - so there the host's bots are this bridge's own
  (next section).
- `CreateLobby` with `BotSeats = n` (0 to seats-1) creates the table with the last n seats of that computer
  type and the rest `HUMAN`; each such seat carries `SeatView.BotSeat = true`. A count on a server without a
  game AI, or a count that leaves no seat for the host, is refused before any call.
- Before the start, bots are the bridge's notes, never XMage calls. The host's `SetSeatBot(seat, true)` on
  an empty bot seat sets up "Bot N" (N = seat + 1); `ChooseDeck` with `Seat` and `ImportDeck` with
  `TargetSeat` choose that seat's deck; without one the bot plays the host's own deck once the host sits.
  `SetSeatBot(seat, false)` and `KickSeat` remove a pending bot. The host's lobby shows a pending bot as an
  occupied, ready bot with its deck name; everybody else sees XMage's empty bot seat until the start.
- `StartMatch` first checks that every seat is taken or has a pending bot (XMage starts only a full
  table), then seats the pending bots through a short-lived second guest session named after the host
  (`name_b`, then `name_b2`...): `roomJoinTable(..., COMPUTER_MAD, skill, deck, "")` per bot, each confirmed
  by reading the table back (a computer join gets no `JOINED_TABLE` push). The helper disconnects and the
  usual `matchStart` follows. While the game runs XMage's server plays the computer seats.

**Why a second session.** When the table's OWNER joins any player - a computer included - with a deck the
format refuses, XMage removes the whole table and everybody at it (`TableController.joinTable`, "owner must
create table with valid deck only"). The same refusal for any other session is a false answer with a user
message. So a bot deck XMage refuses fails that one join: the start is refused in XMage's words naming the
bot, no `matchStart` is sent, the table and its players stay, and the remaining bots stay pending.

**What cannot be undone.** XMage cannot unseat a computer player: `roomLeaveTableOrTournament` only releases
the caller's own human seat, and the owner leaving a waiting table removes the table. That is why bots are
committed only at the start; a computer XMage already seated (say, one seated before a later bot's deck
was refused) stays, and removing it is refused with that reason. A bot in a seat that was not reserved
when the table was created is refused too: XMage typed that seat for a person.

## Host bots (servers without a game AI)

On a server whose state offers no game AI the welcome says `BotSeats = "any"`: the host can put a bot into
any free seat before the start and take it back. No seat is reserved (`CreateLobby` with `BotSeats > 0` is
still refused there, with the sentence above).

- **A bot is a person to XMage.** `SetSeatBot(seat, true)` from the host of a table this bridge created, while
  it waits, signs a guest session of the bot's own in (`<host name>_h1`, folded to 3-14 characters of
  `[a-z0-9_]`, the next digit when a name is taken) and sits it down with `roomJoinTable(..., HUMAN, deck,
  password)`. That is a non-owner join: a deck XMage refuses refuses only the bot, in XMage's words, and the
  table and everybody at it stay. The bot plays the deck chosen for that seat (`ChooseDeck` with `Seat`,
  `ImportDeck` with `TargetSeat`), else the host's own.
- XMage seats a person in the first free person's seat, so the host's view finds the bot by its name and
  shows it as occupied, a bot, ready, with its deck; other readers see the person XMage shows.
- **Taking it back** (`SetSeatBot(seat, false)`, `KickSeat` on a bot's seat) is that session leaving the
  table (`roomLeaveTableOrTournament`, its own seat only) and signing out. A new deck for a seated bot
  before the start is a leave and a new join with that deck. A person's seat is never touched: XMage has no
  kick, and the refusals say so.
- **Playing.** At the start each bot gets `START_GAME` like any seated person, joins the game and plays it
  in-process through the bridge's own `XmageGameRoom`/`XmageGameProjection`: it reads the same `PlayerView`
  (offers and decision) a human client reads and answers through the same `Submit`/`Answer`
  (`XmageHostBotPolicy`, `XmageBotPlayer`). Every question gets an answer within about a second; one the
  policy cannot read gets the safest legal default; a loop it cannot leave, or a dialog the bridge cannot
  show, ends in a concession whose reason the host is told.
- The bots belong to the host's connection: when the host's socket closes, a bot in a running game
  concedes, leaves and signs out; a new table or the host leaving a waiting table ends them too.

`StartMatch` on a table this bridge created is implemented (stage M3b, the next section); on one it did not
create it is refused, because in XMage the host starts the match. A guest whose table is started joins the
game on XMage's `START_GAME` push, so both seats can be played through the bridge.

A table that is already playing is not joined: the bridge calls `roomWatchTable`, waits for XMage's
`WATCHGAME` push (a null player id), calls `gameWatchStart`, and shows the same board to a spectator with
`PlayerId.None`. Every action and answer from that connection is refused before it reaches XMage, and
leaving sends `gameWatchStop`.

Deck text is read in the notations the client writes and reads (`4 Card Name`, `4x`, `4 Name (SET) 123`,
XMage's `SB: 4 [M19:123] Name`, section headings, `#name` headers). Nothing is dropped quietly: an
un-readable line or a maybeboard section is refused with what it found, and a card XMage does not know is
refused **by name**, quoting the server's notice — the bridge owns no card catalogue and does not guess at
one.

If XMage's connection fails, the client is told: `BisocketConnection.Fault` and `IsClosed` are checked
around every call and by the session keep-alive, and the result is an `ErrorMessage` plus a closed room
with `CloseReason = server-fault`, not a lobby that stops moving.

## All cards, formats and pictures

Rules run on XMage, so a card needs no C# implementation here to be playable. What the bridge has to get
right is the deck and the table format:

- `constructed` on a new table means **Constructed - Freeform Unlimited**, XMage's no-ban-list,
  no-rotation variant, not whichever block sorted first. The old choice was Block Constructed -
  Amonkhet, which refused every card outside that block.
- `WelcomeMessage.AvailableGameFormats` carries the canonical tokens and every exact XMage deck type.
  Choosing `Constructed - Modern`, `Vintage`, `Commander` or any other exact name sends that name
  verbatim; the bridge does not remap it.
- XMage loads a card by set and number and by nothing else (`Deck.createCard`). The bridge reads `[SET:NUMBER]`,
  `(SET) NUMBER` and bare names, and gives each line a printing out of its card index, as XMage's own deck import does:
  the printing the line names when it is that card, else one of the same set, else the card's newest regular one. A name
  the index does not have is refused by name when the deck is imported; with a set and number it goes to the server, which
  may be newer.
- XMage reads commanders, an Oathbreaker's Signature Spell and a companion from the sideboard. The bridge puts them
  there, whether the list has a section, an `SB:` line or this application's `COMMANDER:`, `PARTNER:` and `SIGNATURE:`
  headers.
- Imported decks are published at `GET /decks/details` in the same shape the own server uses. That is
  what the client's picture dialog reads; without it a bridge deck had a name and no cards to download.
- The picture provider is Scryfall by printing. For a bridge server it is allowed one name-only retry
  when the exact XMage printing is not on Scryfall (custom sets, re-coded sets). A card with no public
  printing at all - some tokens, planes and custom cards - keeps its text face and says so; the bridge
  does not substitute a different card's art.
- This is separate from the normal project's own rules. `Utils/mtg-cards-data.txt` (65,848 printed
  rows) is loaded into `MagicCardPool` for own-server games, but a card works there only as far as
  `OracleInterpreter` and the effect library implement it. The bridge never uses that pool for a
  match: XMage is the authority, so a card with no C# effect is still fully playable through the
  bridge.
- Commander free-for-all works with more than two players: the canonical `commander` format picks
  Variant Magic - Freeform Unlimited Commander and three or more seats pick XMage's Commander Free
  For All. A three-guest live gate takes three seats and all three see the same three-player board.
  The client's Start gate treats an occupied XMage seat as ready because XMage seats only after a
  deck; it no longer waits for deck ids it cannot see for other seats. Two-versus-two Commander
  teams are not mapped: the bridge chooses a free-for-all mode from the seat count.

## How a running game becomes the client's table (stage M3b)

`StartMatch` on a table this bridge created is `matchStart`. XMage then says `START_GAME` with the game's
id and this side's seat, and the bridge joins it with `gameJoin` — which answers void on the wire, so the
game itself is only ever announced by pushes. The bridge pumps them and is the only thing between them and
the client:

| TCGEngine | XMage |
| --- | --- |
| `ViewMessage` / `PlayerView` | the `mage.view.GameView` of `GAME_INIT` / `GAME_UPDATE` / `GAME_UPDATE_AND_INFORM` / `GAME_INFORM_PERSONAL` |
| zones per seat | the seat's `battlefield`, `graveyard`, `exile`, `commandList`, `sideboard`; own `hand` as cards, anyone's `library` and a foreign `hand` as a count — XMage's hidden-zone rule, kept |
| `CardView` | XMage's own card view: name, type words (`CREATURE` → `Creature`), rules lines, power/toughness, set code and collector number. The bridge owns no card catalogue, so the card on screen is the card XMage described |
| mana pool, poison, monarch | `manaPool` (private, so only its owner is told) and `counters` / `designationNames` (public) |
| attackers and blockers | the `combat` groups, read as XMage's `attackers`/`blockers` card windows |
| the offers on screen | `canPlayObjects`: an `ActivateAbilityAction` carrying the ability's own UUID, a `PassPriorityAction`, and a special action for `"special"` |
| a dialog | the `mage.choices` / prompt payload of `GAME_ASK`, `GAME_TARGET`, `GAME_CHOOSE_CARD`, `GAME_CHOOSE_ABILITY`, `GAME_CHOOSE_CHOICE`, `GAME_CHOOSE_PILE`, `GAME_PLAY_MANA`, `GAME_PLAY_XMANA`, `GAME_GET_AMOUNT` — asked in XMage's own words, with its own button labels |
| the answer | `sendPlayerUUID` / `sendPlayerBoolean` / `sendPlayerInteger` / `sendPlayerString` / `sendPlayerAction`, one call per answer, the next one sent only when XMage re-asks (that is how `HumanPlayer` runs its loops) |
| a rollback request | `sendPlayerAction(ROLLBACK_TURNS, …, steps)`; the other players receive XMage's `UserRequestMessage` and their Accept/Deny buttons go back as `ADD_PERMISSION_TO_ROLLBACK_TURN` / `DENY_PERMISSION_TO_ROLLBACK_TURN`. Tables are created with `rollbackTurnsAllowed=true`, and every view from turn two carries `ViewMessage.Rollback` with one available step so the client's undo control is visible. XMage applies the rollback only when all accept, on the requester's priority |
| the end | `GAME_OVER` for the sentence and `END_GAME_INFO` for the score: a final `ViewMessage` with an outcome **and** a `MatchOverMessage` whose detail is XMage's own words |
| leaving | `matchQuit` for a player, `gameWatchStop` for a watcher |
| the game's chat | `chatFindByGame` + `chatJoin`, its lines carried into the same transcript as the table's |

XMage's combat selects carry no card window: the creatures they take are their `possibleAttackers` /
`possibleBlockers` options, and those are the rows of the attack and block decisions (the finishing
answer after them is XMage's OK). A target row naming a player is labelled with the player's name and
grouped `player`. While XMage waits on a question that is not its priority window or a mana payment (a
cleanup discard, a target, a yes/no, a choice), the view offers no Pass and a Pass is refused: XMage reads
that boolean as "nothing chosen" and asks again, which a client pressing Pass once looped ~11 800 times.

A prompt is refused, visibly and by name, only when no answer of it exists that XMage would take from this
client: a dialog kind the bridge does not model at all, a multi-amount question whose limits no split can meet,
and a choice with neither rows nor a free-text button that is required. Every other dialog this client cannot
show gets one row, *Send XMage's default answer*, in a sentence that says why (`XmagePromptMap.DefaultAnswer`):
what XMage itself answers when it cannot ask (`MultiAmountType.prepareDefaultValues`; the lowest number of an
amount; no choice). Nothing is invented - the default is checked against `XmageChoices.Accepts` first. Every
`mage.choices` class is a `ChoiceImpl` with no field of its own, so a choice is read by its superclass chain
whatever it is called; the vote family (`VoteHandler`, `TwoChoiceVote`) asks its players through the ordinary
yes/no and choice dialogs and needs nothing of its own.

**A split over rows** (`GAME_GET_MULTI_AMOUNT`: combat damage among several blockers, trample, dividing damage
or counters) is asked in steps, and one answer goes out at the end, so no protocol message and no client
control is added (`XmageDialogFlows.cs`, `XmageGameRoom.Flow.cs`). The first question offers *XMage's split*
(each row's default, brought inside the totals the way `MultiAmountType.prepareDefaultValues` does) or *Divide
it myself*. Dividing asks one `ChooseAmount` per row: it names the row's object and the total, offers what the
row may still take (its own `min`/`max`, and what the rows after it still need to bring the total inside
`totalMin`/`totalMax`), and skips a row that the limits already fix. A last step shows the split and offers
*Send this split* or *Start over*; until then nothing has reached XMage. When only one split is legal the
question is not asked at all, as XMage's own `getMultiAmountWithIndividualConstraints` does not ask it of a
person. A row whose range is longer than 40 numbers is asked group first (`20 to 29`), then the number.
Before sending, the total is checked against XMage's own `isGoodValues`.

**A number out of a long range** (`GAME_GET_AMOUNT`, an X value, paying life) is a list of numbers up to 40 rows. A
longer range is asked in the same way as a split's row: the group of numbers first (`20 to 29`; hundreds first
when the range is that large), then the number in it, each step naming the range it is in (`XmageAmountFlow`).
Every legal value can be answered.

**XMage's extra buttons.** A select dialog that names a `specialButton` option (`HumanPlayer.selectAttackers`:
"All attack") gets one more row in its decision, in XMage's own word for it. Choosing it sends the string
`special` and nothing after it: XMage declares every creature that may attack and asks the question again with
what is left, which the player confirms like any other. The host bot never takes that row. The other `special`,
in a mana payment (`playManaHandling`: convoke, delve, improvise and the like, `activateSpecialAction`), carries
no option of its own; XMage says it has special actions for this player through `GameView.special`, and while it
does the view offers one special action, in the priority window and in a payment alike. XMage then asks which
one in an ability dialog, which is answered like any other.

**Moving through a turn.** Beside the plain *Pass* (the main button, the only pass the client's autopilot and the
host bot take) the priority window offers XMage's own skips as special actions without a card, whose ids start
with `xmage:skip:` (`XmageSkips.cs`, `XmageGameProjection.Skips.cs`, `XmageGameRoom.Skips.cs`): *Pass until my
next turn* (`PASS_PRIORITY_UNTIL_MY_NEXT_TURN`, F9), *Pass until the end of this turn*
(`PASS_PRIORITY_UNTIL_TURN_END_STEP`, F5; not in the end step) and *Pass until the stack is resolved*
(`PASS_PRIORITY_UNTIL_STACK_RESOLVED`, F10; only while the stack holds something, as XMage does nothing for an
empty one). The skip answers the open window itself (`HumanPlayer.skip`), so the view stops offering it at once.
XMage cancels a skip by itself whenever the player has to answer (blocks, a target); *Stop passing*
(`PASS_PRIORITY_CANCEL_ALL_ACTIONS`) is offered while the seat's own pass flags in the view say a skip runs and no
question needs an answer, and is refused in front of one. A client's own pass of an empty combat window must ignore
these ids.

XMage stops at the declare-attackers step of every turn although nobody attacked: `UserSkipPrioritySteps` has no
setting for that step (only `SkipPrioritySteps` for upkeep, draw, main phases, begin and end of combat and the end
step), the blockers and damage steps are skipped when there are no attackers (`DeclareBlockersStep.skipStep`), and
the guest's `endOfCombat` default is false, so the window the player then sees is the declare-attackers one,
which the projection names "end of combat". The bridge passes that window by itself only when nothing could come of
it: no attacker, an empty stack, no special action, and nothing playable but plain mana taps. Any playable card
or non-mana ability keeps the window.

## Coming back to a running match

XMage holds the seats and games of a user whose line was lost for three minutes (`User.onLostConnection`,
`UserManagerImpl.checkExpired`), and a `connectUser` that names the old line's session id as its restore id gets
that user back: XMage pushes `JOINED_TABLE`, `START_GAME` and `GAME_INIT` again and asks the open question again
(`User.onReconnect`). The bridge uses that in two places.

- **The line to XMage breaks** while the player sits at a table or plays (`XmageGateway.Return.cs`,
  `BridgeSession.Return.cs`). The client's socket stays. The bridge signs in again with the restore id at once, then
  after 1, 2, 4, 8 and 15 seconds and then every 30, for `ReturnWindow` (150 s, inside XMage's three minutes). The
  player reads "The line to the XMage server broke…" and "…is back." as notices; a request meanwhile is refused with
  "…is being restored. Try again when it is back.", so an answer that went into the dead line is given again. On the
  new line the bridge joins the chats again, asks for a watched game again, joins the game on the repeated
  `START_GAME` and sends the board. When XMage no longer holds the seat, or the window runs out, the session ends as
  before, with the reason. A server newer than this build that closes the line right after a call is not asked
  again: the reason names its version and the call.
- **The program ends.** `RejoinToken` is answered with a token (`XmageReturnTicket`: endpoint, guest name, restore
  id, table, game, host bots), a secret like the own server's. The client sends it in `Hello.RejoinToken`, so the
  bridge signs in with the restore id inside `connectUser`, and `RejoinLobby` sits the player down in the game XMage
  gave back. A plain hello and the return button work too: XMage gives a guest of the same name from the same host its
  held user by itself (`ANON_IDENTIFY_BY_HOST`), and otherwise the rejoin signs in again with the token's restore id.
  When the client's socket closes during a game, the bridge leaves XMage with `$DISCONNECT$` only: XMage reads
  `removeListener` as leaving every table (`DisconnectedByUser`), an ended lease as a lost line that keeps them.

Host bots are guest sessions of their own: a broken bot line comes back the same way, by itself. After a program end
the bots are gone (they concede on a clean close, XMage times them out after a kill), and the returning player is
told so.

## What is not implemented

A computer in a seat that was not kept for bots when the table was created
(on a server with a game AI),
unseating a computer XMage already seated, `JoinLobby` with `AsBot`, renaming a table and `SaveReplay` are
refused with a message that says so — a replay is XMage's file to keep, not this bridge's. After the match is
over XMage closes the table, and the refusal says to create a new one rather than inventing a rematch.

### The sideboard step between games

`CreateLobby.WinsNeeded = 2` opens a best of three (`MatchOptions.winsNeeded`). Between two
games XMage pushes `SIDEBOARD` with the seat's deck and the seconds it waits (`Match.SIDEBOARD_TIME`, 180). A
client that says `Hello.SupportsSideboard` gets `SideboardMessage`: every card of deck and sideboard with its
name and rarity (from the card index below), which are in the deck, whether basic lands may be added (a
Limited deck: the push's flag) and the seconds left. It answers with `SubmitSideboard` (card ids for the deck,
added basics), or with its `Rematch` button, which hands the deck in as it stands; three seconds before XMage's
clock the bridge does the same, because XMage's own timeout completes a deck by its own rules. Each goes to
`deckSubmit`, once. A client without the step keeps the old way: the deck goes in unchanged after
`NextGamePause`. XMage validates the deck; its notice is the refusal.

### Limited events: booster draft and sealed

The client's Limited screen drives XMage's tournaments through the own server's Limited messages
(`Protocol.Limited.cs`). The catalogue lists the server's `Booster Draft` and `Sealed` modes, elimination and
Swiss, with packs of one set. Cube, random-set (Random, Reshuffled, Rich Man) and Jumpstart modes need a choice
the screen has no place for, and constructed tournaments bring decks the screen does not ask for: each is
refused by name. So is a private event (XMage lists every table) and a seed (XMage shuffles itself).

| Limited message | XMage |
| --- | --- |
| `CreateLimitedEvent` | `roomCreateTournament` (`DraftOptions`/`LimitedOptions` as XMage's create dialog writes them, one set code per pack, best-of-three `Two Player Duel` matches of deck type `Limited`), then `roomJoinTournament` for the host |
| `ListLimitedEvents` / `JoinLimitedEvent` | the room's tournament tables / `roomJoinTournament` |
| `SetLimitedSeatBot` | XMage types seats at creation, so the table is opened again with the new types while the host sits alone; the event keeps its id. A computer is the server's game AI (it drafts and plays) or, without one, in a draft XMage's draft bot (drafts, then loses without playing) |
| `StartLimitedEvent` | `roomJoinTournament` for each computer, `tournamentStart`; then `tournamentJoin` on `START_TOURNAMENT` and `draftJoin` on `START_DRAFT` |
| the pack, `MakeDraftPick` | `DRAFT_INIT`/`DRAFT_PICK` (answered with `draftSetBoosterLoaded`), `sendDraftCardPick`; the seconds are the pick's own timeout |
| the pool, `SubmitLimitedDeck` | `CONSTRUCT` (the pool in the sideboard), `deckSubmit` on the tournament's table with basic lands as printings of the pool's set |
| pairings, standings | `tournamentFindById` every two seconds, as XMage's client does: rounds, games, each player's result line and points |
| the match | `START_GAME` with a parent table: the normal game room, its room hosted by `limited:<event>`, so the client opens the table and returns to the event after it |
| `LeaveLimitedEvent` | before the start `roomLeaveTableOrTournament` (the host's leaving closes the table, as in XMage's client), after it `tournamentQuit`, which gives a drafting seat to a draft bot and touches no other table |

**The card index.** XMage sends a pack, a pool and a deck as printings only (`SimpleCardView`: set code and
collector number) and its client looks names up in its own card database. The bridge carries the part of that
database it needs — names, rarities, sets with packs and basic-land printings — as `xmage-cards.tsv.gz`, cut
from a release's `cards.h2` by `tools/xmage/card-index.sh`. A printing a newer release adds shows as
"SET 123" and still plays, because XMage reads printings.

Replays are refused by method name rather than half-shown. Rollback is a request with XMage's own permission dialog;
XMage decides whether this player has priority and whether every opponent accepted.
`WelcomeMessage.SupportsCardBacks` is `false`: XMage does not say what a face-down card is, and the bridge
does not guess.

## Tests

```sh
export PATH="$HOME/.dotnet8:$PATH"
dotnet test tests/TCGEngine.Tests/TCGEngine.Tests.csproj --filter "FullyQualifiedName~XmageBridge"
```

`XmageBridgeTests` starts the real bridge host on a loopback port, with `FakeXmageServer` behind it: the
fake server answers the handshake and the lobby calls with the live bytes of
`tests/fixtures/xmage/2026-12-11-beta/wire_server_005718_1_p17171.bin` — 22 tables included — and the
client drives it over a real `ClientWebSocket`.

`XmageBridgeGameTests` and `XmageBridgeProjectionTests` drive a match the same way: the fake starts it,
pushes the board and the dialogs, and the test asserts the message contents the client receives and the
typed calls the fake receives back. **The game bytes are synthesized from the class definitions, not
captured from a server** — the fixtures hold a lobby visit and no game, so what those tests prove is that
bridge and readers agree with the XMage source, and a real match capture is what would prove they agree with
a server. `XmageGameFixture` says which of its shapes (notably a zone's `java.util.HashMap` standing in for
`mage.view.CardsView`) still need that capture.

`XmageBridgeLiveTests` is skipped unless an operator asks for it, and then it logs in as a guest on a real
server and reads its tables. It writes nothing: no table is created, no seat is taken, no chat is sent.

`XmageBridgeLiveMatchTests` is the writable opt-in gate: two guests create their own table in
`Constructed - Freeform Unlimited`, hand over a deck containing a card outside Amonkhet Block (four
Lightning Bolts), read the picture plan from `/decks/details`, exchange a table-chat line and a private
`/w` line in both directions, start the match, see the board as the protocol's own view, let a third guest
watch the same board without a seat, refuse that watcher's concede, and finally concede from the host. It
never joins a table it did not create. The live server's full-table list can omit a table that
`roomGetTableById` still returns; the bridge confirms by id before closing a seated room.

```sh
XMAGE_LIVE_SERVER=beta.xmage.today:17171 XMAGE_LIVE_GUEST=TCGBridgeTest \
  dotnet test tests/TCGEngine.Tests/TCGEngine.Tests.csproj --filter "FullyQualifiedName~XmageBridgeLiveTests"

XMAGE_LIVE_SERVER=beta.xmage.today:17171 \
  dotnet test tests/TCGEngine.Tests/TCGEngine.Tests.csproj --filter "FullyQualifiedName~XmageBridgeLiveMatchTests"
```

`XmageBridgeReturnTests` cuts lines and ends bridges against the fake server, which keeps a user whose line ended
without `removeListener` and repeats `User.onReconnect` for a restore id. `XmageBridgeLiveReturnTests` is opt-in
for a local server (it refuses an `xmage.today` endpoint): two guests start a match, one guest's line is cut hard
and restored, its program is closed and comes back with the token, it is killed and comes back from a plain hello,
and after each return a move is made.

```sh
XMAGE_LIVE_SERVER=127.0.0.1:17164 \
  dotnet test tests/TCGEngine.Tests/TCGEngine.Tests.csproj --filter "FullyQualifiedName~XmageBridgeLiveReturnTests"
```

`XmageBridgeBotSeatTests` drives the bot seats against the fake server, whose replayed server state is
re-encoded with `COMPUTER_MAD` added. `XmageBridgeLiveAiTests` is a separate opt-in gate for a server
WITH a game AI - a local XMage, never the public beta (the test refuses an `xmage.today` endpoint): two
humans and two computers at one four-seat table play until a computer has played a land or turn 3, and a
Commander table whose bot holds a 60-card deck shows the start refused while the table and both humans
stay.

```sh
XMAGE_LIVE_AI_SERVER=127.0.0.1:17171 \
  dotnet test tests/TCGEngine.Tests/TCGEngine.Tests.csproj --filter "FullyQualifiedName~XmageBridgeLiveAiTests"
```

XMage's protocol is not encrypted. A guest sign-in sends no secret; an account sign-in would, and this
bridge does not offer one.
