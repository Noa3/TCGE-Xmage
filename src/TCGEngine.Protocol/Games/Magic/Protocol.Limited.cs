// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Server;

// ----------------------------------------------------------------- Limited events (Magic Sealed and Draft)
//
// A Limited event is not a room: it is the table that opens packs or drafts them, lets every seat build a deck from
// its pool, and then starts ordinary match rooms for its pairings - one-on-one, Two-Headed Giant (two teams of two)
// or a Commander Draft pod of three to five. The messages below are the whole client contract of that table; the
// match rooms it starts are played with the existing room messages.
//
// Hidden information, enforced by the server: a pack is sent only to the seat it is in front of, a card pool and a
// deck only to their own seat (a team's pool to its team in Team Sealed), and the event seed - which decides every
// pack - is never sent at all.

/// <summary>Asks for the Limited formats and the sets this server can open packs of.</summary>
public sealed record RequestLimitedCatalogMessage : ClientMessage
{
    /// <summary>The message as text, with every credential it carries redacted.</summary>
    public override string ToString() => Redact.Render(this);
}

/// <summary>Lists the Limited events a session may join, and the one it is in.</summary>
public sealed record ListLimitedEventsMessage : ClientMessage
{
    /// <summary>The message as text, with every credential it carries redacted.</summary>
    public override string ToString() => Redact.Render(this);
}

/// <summary>Opens a Limited event; the creator is its host and holds seat 0.</summary>
public sealed record CreateLimitedEventMessage : ClientMessage
{
    /// <summary>The message as text, with every credential it carries redacted.</summary>
    public override string ToString() => Redact.Render(this);

    public string Name { get; init; } = string.Empty;

    /// <summary>A Limited format name from <see cref="LimitedCatalogMessage.Formats"/> (<c>magic-booster-draft</c>, ...).</summary>
    public string Format { get; init; } = string.Empty;

    /// <summary>A set code from <see cref="LimitedCatalogMessage.Sets"/> (<c>M20</c>, ...).</summary>
    public string SetCode { get; init; } = string.Empty;

    /// <summary>Seats at the table, within the format's player range; ignored by six-seat team formats.</summary>
    public int MaxPlayers { get; init; }

    /// <summary>
    /// A seed to draw every pack from, for tests that need fixed, reproducible packs; zero lets the server choose.
    /// A production server (<see cref="TCGEngine.Server.LobbyRegistry"/>'s default) ignores a nonzero seed here and
    /// draws its own from a CSPRNG regardless - letting a client pick the seed would defeat the hidden-pack
    /// guarantee, since every pack and pool is derived from it deterministically. Never sent back to anyone.
    /// </summary>
    public ulong Seed { get; init; }

    /// <summary>Seconds a seat may take for one pick before the server picks for it; zero for no limit.</summary>
    public int PickSeconds { get; init; }

    public bool Private { get; init; }
}

/// <summary>Takes a free seat at an event that has not started.</summary>
public sealed record JoinLimitedEventMessage : ClientMessage
{
    /// <summary>The message as text, with every credential it carries redacted.</summary>
    public override string ToString() => Redact.Render(this);

    public string EventId { get; init; } = string.Empty;
}

/// <summary>Leaves an event. Before the start the seat empties; after it the server plays the seat with its bot policy.</summary>
public sealed record LeaveLimitedEventMessage : ClientMessage
{
    /// <summary>The message as text, with every credential it carries redacted.</summary>
    public override string ToString() => Redact.Render(this);

    public string EventId { get; init; } = string.Empty;
}

/// <summary>Host only, before the start: puts a bot into an empty seat, or takes a bot out.</summary>
public sealed record SetLimitedSeatBotMessage : ClientMessage
{
    /// <summary>The message as text, with every credential it carries redacted.</summary>
    public override string ToString() => Redact.Render(this);

    public string EventId { get; init; } = string.Empty;
    public int Seat { get; init; }
    public bool IsBot { get; init; }
}

/// <summary>Host only: starts the event once every seat is filled; packs are opened or the draft begins.</summary>
public sealed record StartLimitedEventMessage : ClientMessage
{
    /// <summary>The message as text, with every credential it carries redacted.</summary>
    public override string ToString() => Redact.Render(this);

    public string EventId { get; init; } = string.Empty;
}

/// <summary>Takes cards from the pack in front of the sender's seat (as many as <see cref="LimitedSeatPrivateView.PicksRequired"/>).</summary>
public sealed record MakeDraftPickMessage : ClientMessage
{
    /// <summary>The message as text, with every credential it carries redacted.</summary>
    public override string ToString() => Redact.Render(this);

    public string EventId { get; init; } = string.Empty;

    /// <summary><see cref="LimitedCardView.CardId"/>s from <see cref="LimitedSeatPrivateView.Pack"/>.</summary>
    public IReadOnlyList<string> CardIds { get; init; } = Array.Empty<string>();
}

/// <summary>Submits (or replaces) the sender's deck: pool cards by id plus added basic lands.</summary>
public sealed record SubmitLimitedDeckMessage : ClientMessage
{
    /// <summary>The message as text, with every credential it carries redacted.</summary>
    public override string ToString() => Redact.Render(this);

    public string EventId { get; init; } = string.Empty;

    /// <summary><see cref="LimitedCardView.CardId"/>s from the sender's pool; everything else is the sideboard.</summary>
    public IReadOnlyList<string> MainDeck { get; init; } = Array.Empty<string>();

    /// <summary>Added basic lands by English name (Plains, Island, Swamp, Mountain, Forest) and count.</summary>
    public IReadOnlyDictionary<string, int> BasicLands { get; init; } = new Dictionary<string, int>();

    /// <summary>
    /// Commander Draft: the <see cref="LimitedCardView.CardId"/> of the deck's commander, one id from
    /// <see cref="MainDeck"/> (CR 903.13f). Empty for every other format; more than one id is refused (no partners yet).
    /// </summary>
    public IReadOnlyList<string> Commanders { get; init; } = Array.Empty<string>();
}

/// <summary>Asks for the event as the sender sees it, e.g. after a reconnect or at the end of a match.</summary>
public sealed record RequestLimitedStateMessage : ClientMessage
{
    /// <summary>The message as text, with every credential it carries redacted.</summary>
    public override string ToString() => Redact.Render(this);

    public string EventId { get; init; } = string.Empty;
}

// ----------------------------------------------------------------- server pushes

/// <summary>The formats and sets a Limited event can be created with.</summary>
public sealed record LimitedCatalogMessage : ServerMessage
{
    public IReadOnlyList<LimitedFormatView> Formats { get; init; } = Array.Empty<LimitedFormatView>();

    /// <summary>Every catalogued set, offered or not, with its coverage numbers.</summary>
    public IReadOnlyList<LimitedSetView> Sets { get; init; } = Array.Empty<LimitedSetView>();

    /// <summary>What a pack is and is not; a client shows it with every pack.</summary>
    public string CollationNotice { get; init; } = string.Empty;

    /// <summary>The booster catalogue's content hash, so a client can tell two servers' packs apart.</summary>
    public string DataVersion { get; init; } = string.Empty;
}

/// <summary>The events a session may join, and its own.</summary>
public sealed record LimitedEventListMessage : ServerMessage
{
    public IReadOnlyList<LimitedEventView> Events { get; init; } = Array.Empty<LimitedEventView>();
}

/// <summary>
/// One event as one reader sees it: the public table, and the reader's own seat. Pushed to every member on every
/// change, built per reader.
/// </summary>
public sealed record LimitedEventStateMessage : ServerMessage
{
    public LimitedEventView Event { get; init; } = new();

    /// <summary>The reader's own seat; null for a reader without one.</summary>
    public LimitedSeatPrivateView? You { get; init; }
}

/// <summary>A Limited format as a menu shows it.</summary>
public sealed record LimitedFormatView
{
    public string Name { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>
    /// <c>sealed</c>, <c>team-sealed</c>, <c>booster-draft</c>, <c>pick-two-draft</c>, <c>team-draft</c>,
    /// <c>two-headed-giant-sealed</c>, <c>two-headed-giant-draft</c> or <c>commander-draft</c>.
    /// </summary>
    public string Kind { get; init; } = string.Empty;

    public int MinPlayers { get; init; }
    public int MaxPlayers { get; init; }
    public int PacksPerPlayer { get; init; }
    public int PacksPerTeam { get; init; }

    /// <summary>Cards per pick; zero for a sealed format.</summary>
    public int PicksPerPass { get; init; }

    /// <summary>
    /// The seconds a creator may choose for the first pick, the usual choice first; a later pick of a pack then has less time.
    /// Empty where the server takes any limit, or none, for every pick alike.
    /// </summary>
    public IReadOnlyList<int> FirstPickSeconds { get; init; } = Array.Empty<int>();

    public bool Teams { get; init; }
    public int MinimumDeckSize { get; init; }
    public string OfficialPage { get; init; } = string.Empty;

    /// <summary>Players per team in a team format (3, or 2 in Two-Headed Giant); 0 otherwise.</summary>
    public int TeamSize { get; init; }

    /// <summary>The matches are Two-Headed Giant games of two teams (four players a room, a shared life total of 30).</summary>
    public bool TwoHeadedGiant { get; init; }

    /// <summary>A team drafts as one seat: either teammate takes the team's picks from the team's pack.</summary>
    public bool TeamPicks { get; init; }

    /// <summary>Each deck names a commander from the pool (<see cref="SubmitLimitedDeckMessage.Commanders"/>).</summary>
    public bool CommanderFromPool { get; init; }

    /// <summary>The booster family the format opens: <c>core-set</c> or <c>commander-draft</c> (see <see cref="LimitedSetView.Kind"/>).</summary>
    public string SetKind { get; init; } = string.Empty;

    /// <summary>Players in one match room: 2, 4 for Two-Headed Giant, 0 for Commander Draft's pods of three to five.</summary>
    public int PlayersPerMatch { get; init; }

    /// <summary>Starting life of a player (Two-Headed Giant: of a team).</summary>
    public int StartingLife { get; init; }
}

/// <summary>A catalogued set, its coverage, and whether events can use it.</summary>
public sealed record LimitedSetView
{
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public bool Offered { get; init; }

    /// <summary>Why the set is not offered; empty when it is.</summary>
    public string Reason { get; init; } = string.Empty;

    public int Commons { get; init; }
    public int SupportedCommons { get; init; }
    public int Uncommons { get; init; }
    public int SupportedUncommons { get; init; }
    public int Rares { get; init; }
    public int SupportedRares { get; init; }
    public int Mythics { get; init; }
    public int SupportedMythics { get; init; }

    /// <summary>The expected share of a real pack's cards this server can deal, from 0 to 1.</summary>
    public double ExpectedPackShare { get; init; }

    /// <summary><c>core-set</c> (15-card packs) or <c>commander-draft</c> (20-card packs with legend and foil slots).</summary>
    public string Kind { get; init; } = string.Empty;

    public int PackSize { get; init; }

    /// <summary>Commander Draft sets: the legendary creatures and planeswalkers of the legend slots.</summary>
    public int Legends { get; init; }
    public int SupportedLegends { get; init; }

    /// <summary>Commander Legends: Battle for Baldur's Gate: the legendary Backgrounds of its Background slot.</summary>
    public int Backgrounds { get; init; }
    public int SupportedBackgrounds { get; init; }

    /// <summary>
    /// The format names an event can be created with on this set here. A Two-Headed Giant format may miss a set the
    /// others have, because its packs leave out the cards its shared team turns do not run yet.
    /// </summary>
    public IReadOnlyList<string> OfferedFormats { get; init; } = Array.Empty<string>();
}

/// <summary>Event phases, as the wire spells them.</summary>
public static class LimitedEventPhases
{
    /// <summary>Seats are being filled; the host starts.</summary>
    public const string Lobby = "lobby";

    /// <summary>A draft is running; seats with a pack in front of them pick.</summary>
    public const string Drafting = "drafting";

    /// <summary>Every seat builds and submits a deck from its pool.</summary>
    public const string Building = "building";

    /// <summary>Match rooms are running for the current round's pairings.</summary>
    public const string Playing = "playing";

    /// <summary>Every round is played; the standings are final.</summary>
    public const string Finished = "finished";
}

/// <summary>The public side of an event: what everybody at the table may know.</summary>
public sealed record LimitedEventView
{
    public string EventId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string HostSeatName { get; init; } = string.Empty;
    public string Format { get; init; } = string.Empty;
    public string FormatDisplayName { get; init; } = string.Empty;
    public string SetCode { get; init; } = string.Empty;
    public string SetName { get; init; } = string.Empty;

    /// <summary>One of <see cref="LimitedEventPhases"/>.</summary>
    public string Phase { get; init; } = LimitedEventPhases.Lobby;

    public int MaxPlayers { get; init; }
    public bool Private { get; init; }
    public int PickSeconds { get; init; }
    public int MinimumDeckSize { get; init; }
    public string CollationNotice { get; init; } = string.Empty;
    public IReadOnlyList<LimitedSeatView> Seats { get; init; } = Array.Empty<LimitedSeatView>();

    /// <summary>The current draft round (1-3) while drafting, else 0.</summary>
    public int DraftRound { get; init; }

    /// <summary><c>left</c> (to the next seat) or <c>right</c> (to the previous seat) while drafting, else empty.</summary>
    public string PassDirection { get; init; } = string.Empty;

    public int PicksPerPass { get; init; }

    /// <summary>The match round being played (from 1), or the last one once finished; 0 before play.</summary>
    public int MatchRound { get; init; }

    public int MatchRounds { get; init; }
    public IReadOnlyList<LimitedMatchView> Matches { get; init; } = Array.Empty<LimitedMatchView>();
    public IReadOnlyList<LimitedStandingView> Standings { get; init; } = Array.Empty<LimitedStandingView>();

    /// <summary>Team formats: each team's match wins and result; empty otherwise.</summary>
    public IReadOnlyList<LimitedTeamView> Teams { get; init; } = Array.Empty<LimitedTeamView>();
}

/// <summary>One seat of an event, as everybody sees it. No pool, pack or deck content.</summary>
public sealed record LimitedSeatView
{
    public int Index { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public bool Occupied { get; init; }
    public bool IsBot { get; init; }

    /// <summary>The player left after the start; the server plays the seat with its bot policy.</summary>
    public bool Replaced { get; init; }

    /// <summary>The seat plays no further round: beaten in an elimination event, or gone where nobody plays on for it.</summary>
    public bool Out { get; init; }

    public bool Connected { get; init; }

    /// <summary>Team number (0 or 1) in a team format, else null.</summary>
    public int? Team { get; init; }

    /// <summary>Packs waiting in front of the seat while drafting (a table can see the piles).</summary>
    public int PacksWaiting { get; init; }

    public bool DeckSubmitted { get; init; }
}

/// <summary>One pairing of the event, with the room it is played in.</summary>
public sealed record LimitedMatchView
{
    public int Round { get; init; }

    /// <summary>The two event seats; room seat 0 is <see cref="SeatA"/>, room seat 1 is <see cref="SeatB"/>.</summary>
    public int SeatA { get; init; }

    /// <summary>-1 for a bye.</summary>
    public int SeatB { get; init; }

    /// <summary>
    /// Every event seat of the match in room seat order (room seat i plays <c>Seats[i]</c>): two for a one-on-one match,
    /// four for Two-Headed Giant (the team of room seats 0-1 takes the first turn), three to five for a Commander pod.
    /// </summary>
    public IReadOnlyList<int> Seats { get; init; } = Array.Empty<int>();

    /// <summary>Two-Headed Giant: the team in room seats 0-1 and the other team (null for a bye); null otherwise.</summary>
    public int? TeamA { get; init; }
    public int? TeamB { get; init; }

    /// <summary>Two-Headed Giant: the winning team, or null for a draw, no result, or a match still running.</summary>
    public int? WinnerTeam { get; init; }

    /// <summary>The match room's lobby id; empty for a bye or before the room exists.</summary>
    public string RoomId { get; init; } = string.Empty;

    /// <summary><c>pending</c>, <c>playing</c>, <c>finished</c> or <c>bye</c>.</summary>
    public string Status { get; init; } = string.Empty;

    /// <summary>The winning event seat, or null for a draw, a match without result, or one still running.</summary>
    public int? WinnerSeat { get; init; }
}

/// <summary>One seat's match record.</summary>
public sealed record LimitedStandingView
{
    public int Seat { get; init; }
    public int Wins { get; init; }
    public int Losses { get; init; }
    public int Draws { get; init; }

    /// <summary>Three per win (a bye counts as a win), one per draw.</summary>
    public int Points { get; init; }
}

/// <summary>One team's result in a team format: two match wins win the team match.</summary>
public sealed record LimitedTeamView
{
    public int Team { get; init; }
    public IReadOnlyList<int> Seats { get; init; } = Array.Empty<int>();
    public int MatchWins { get; init; }

    /// <summary>Two-Headed Giant: the team's Swiss points (three a win or bye, one a draw); 0 in the other team formats.</summary>
    public int Points { get; init; }

    /// <summary><c>undecided</c>, <c>won</c>, <c>lost</c> or <c>draw</c>.</summary>
    public string Result { get; init; } = "undecided";
}

/// <summary>A card of a pack, a pool or a deck.</summary>
public sealed record LimitedCardView
{
    /// <summary>Unique within the event; picks and decks name cards by it.</summary>
    public string CardId { get; init; } = string.Empty;

    /// <summary>The card pool definition the card is dealt as (artwork and text are looked up by it).</summary>
    public string DefinitionId { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    /// <summary><c>common</c>, <c>uncommon</c>, <c>rare</c>, <c>mythic</c> or <c>special</c>.</summary>
    public string Rarity { get; init; } = string.Empty;

    public string SetCode { get; init; } = string.Empty;
    public string CollectorNumber { get; init; } = string.Empty;

    /// <summary>The foil card of a Commander Draft pack; it plays exactly like the same card unfoiled.</summary>
    public bool Foil { get; init; }
}

/// <summary>What only the reader's own seat may see.</summary>
public sealed record LimitedSeatPrivateView
{
    public int Seat { get; init; }
    public int? Team { get; init; }

    /// <summary>The pack in front of the seat while drafting; empty otherwise.</summary>
    public IReadOnlyList<LimitedCardView> Pack { get; init; } = Array.Empty<LimitedCardView>();

    /// <summary>Cards to take from <see cref="Pack"/> now; zero when the seat waits.</summary>
    public int PicksRequired { get; init; }

    /// <summary>Which pick of the current draft round <see cref="Pack"/> is (from 1); zero when the seat waits.</summary>
    public int PickNumber { get; init; }

    /// <summary>Seconds left for this pick when the event has a pick limit, else -1.</summary>
    public int PickSecondsLeft { get; init; } = -1;

    /// <summary>
    /// The seat's card pool: its picks, its opened packs, or its team's pool (Team Sealed; Two-Headed Giant, whose
    /// draft picks are the team's - both teammates see the team's pack and pool).
    /// </summary>
    public IReadOnlyList<LimitedCardView> Pool { get; init; } = Array.Empty<LimitedCardView>();

    /// <summary>Team Sealed: pool cards already in a teammate's submitted deck.</summary>
    public IReadOnlyList<string> UsedByTeammates { get; init; } = Array.Empty<string>();

    /// <summary>The seat's accepted deck, or null before one was accepted.</summary>
    public IReadOnlyList<string>? MainDeck { get; init; }

    public IReadOnlyDictionary<string, int>? BasicLands { get; init; }

    /// <summary>Commander Draft: the accepted deck's commander (a pool card id), or null.</summary>
    public IReadOnlyList<string>? Commanders { get; init; }

    /// <summary>The match room the seat has to play in now, or empty.</summary>
    public string CurrentRoomId { get; init; } = string.Empty;
}
