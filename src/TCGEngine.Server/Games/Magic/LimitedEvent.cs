// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Security.Cryptography;
using System.Text;
using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Server;

/// <summary>One seat of a Limited event.</summary>
internal sealed class LimitedSeat
{
    public int Index { get; init; }
    public string? SessionId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public bool IsBot { get; set; }

    /// <summary>A human held the seat and left after the start; the server plays it with the bot policy.</summary>
    public bool Replaced { get; set; }

    public int? Team { get; set; }

    /// <summary>The seat's own card pool (sealed packs or draft picks); team pools live on the event.</summary>
    public List<LimitedCard> Pool { get; } = new();

    public LimitedDeckSubmission? Deck { get; set; }
    public IReadOnlyList<string>? DealtCards { get; set; }

    /// <summary>When the pack now in front of the seat arrived there, for the pick limit.</summary>
    public DateTimeOffset? PackSince { get; set; }

    public bool Occupied => IsBot || Replaced || SessionId is not null;
    public bool PlaysAsBot => IsBot || Replaced;
}

/// <summary>One pairing of a match round: two seats, two Two-Headed Giant teams, or a Commander pod.</summary>
internal sealed class LimitedPairing
{
    public int Round { get; init; }

    /// <summary>Room seat 0's event seat (a team's first seat, a pod's first seat).</summary>
    public int SeatA { get; init; }

    /// <summary>Room seat 1's event seat in a one-on-one match, the second team's first seat, a pod's second; -1 for a bye.</summary>
    public int SeatB { get; init; }

    /// <summary>
    /// Every event seat of the match in room seat order (room seat i plays event seat <c>RoomSeats[i]</c>); empty for
    /// a one-on-one pairing, whose seats are <see cref="SeatA"/> and <see cref="SeatB"/>.
    /// </summary>
    public IReadOnlyList<int> RoomSeats { get; init; } = Array.Empty<int>();

    /// <summary>Two-Headed Giant: the team in room seats 0-1 (it takes the first turn) and the other one (null for a bye).</summary>
    public int? TeamA { get; init; }
    public int? TeamB { get; init; }

    public string RoomId { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";

    /// <summary>The winning event seat of a one-on-one match or a pod.</summary>
    public int? Winner { get; set; }

    /// <summary>The winning team of a Two-Headed Giant match.</summary>
    public int? WinnerTeam { get; set; }

    public bool Draw { get; set; }
    public bool IsBye => SeatB < 0;

    /// <summary>The registry is starting this pairing's room off its pump (still "pending" on the wire).</summary>
    internal bool Starting { get; set; }

    /// <summary>The event seats of the match in room seat order.</summary>
    public IReadOnlyList<int> Seats => RoomSeats.Count > 0 ? RoomSeats : IsBye ? new[] { SeatA } : new[] { SeatA, SeatB };
}

/// <summary>
/// A Limited event: seats, packs or a draft, deck building from the pools, and the pairings of its matches.
/// </summary>
/// <remarks>
/// <para>
/// <b>What the event owns and what it does not.</b> It owns every card pool and deck, the draft, and the results;
/// it never plays a game. Its matches are ordinary match rooms the registry starts for each pairing
/// (<see cref="LobbyRegistry"/>), dealt the decks this event validated against the pools.
/// </para>
/// <para>
/// <b>Determinism.</b> Every random choice draws from its own stream, derived from the event seed and a label
/// that names the choice (<c>draft:2:5</c> is the pack seat 5 opens in round two), so the same seed, set and seat
/// count give the same packs whatever order anything happens in. The seed is never sent to a client: it decides
/// every pack.
/// </para>
/// <para>
/// <b>Pairings.</b> Individual formats play Swiss rounds, as many as ceil(log2 players): round one pairs each seat
/// with the one across the table, later rounds pair by match points (three for a win or a bye, one for a draw)
/// without a rematch where one can be avoided. For four players that is exactly the Pick-Two Draft page's
/// "winning players from the first round pairing up, and the other two players also pairing up". Team Sealed and
/// Team Booster Draft play one round of three one-on-one matches between the teams, and a team with two match wins
/// wins (Team Sealed page). Two-Headed Giant pairs teams the same Swiss way, each match one game of both teams
/// (Magic Tournament Rules 9.1). A drawn game is recorded as a drawn match, as for one-on-one matches: MTR 9.1 plays
/// another game "as long as match time allows", and these events have no match clock. Commander Draft plays one
/// free-for-all game per pod of three to five ("play in groups of four"), the pods and their seating drawn at random
/// (the page: "the seating arrangement should be at random").
/// </para>
/// <para>Not thread-safe by itself: every caller holds <see cref="Gate"/>.</para>
/// </remarks>
internal sealed class LimitedEvent
{
    internal readonly object Gate = new();

    public LimitedEvent(string eventId, string name, MagicLimitedFormat format, LimitedBoosterSet set, int maxPlayers, ulong seed,
        int pickSeconds, bool isPrivate, MagicCardPool cards)
    {
        EventId = eventId;
        Name = name;
        Format = format;
        Set = set;
        MaxPlayers = maxPlayers;
        Seed = seed;
        PickSeconds = pickSeconds;
        Private = isPrivate;
        Cards = cards;
        Seats = Enumerable.Range(0, maxPlayers).Select(index => new LimitedSeat
        {
            Index = index,
            Team = format.Kind switch
            {
                // Team Sealed: the two teams sit together; Team Booster Draft: "seating alternates between the teams".
                LimitedEventKind.TeamSealed => index / format.TeamSize,
                LimitedEventKind.TeamDraft => index % 2,
                // Two-Headed Giant: "Teammates sit next to each other" (MTR 9.7; CR 810.3).
                LimitedEventKind.TwoHeadedGiantSealed or LimitedEventKind.TwoHeadedGiantDraft => index / format.TeamSize,
                _ => null,
            },
        }).ToArray();
        TeamPools = format.SharedTeamPool
            ? Enumerable.Range(0, maxPlayers / format.TeamSize).Select(_ => new List<LimitedCard>()).ToArray()
            : Array.Empty<List<LimitedCard>>();
    }

    public string EventId { get; }
    public string Name { get; }
    public MagicLimitedFormat Format { get; }
    public LimitedBoosterSet Set { get; }
    public int MaxPlayers { get; }
    public ulong Seed { get; }
    public int PickSeconds { get; }
    public bool Private { get; }
    public MagicCardPool Cards { get; }
    public string Phase { get; private set; } = LimitedEventPhases.Lobby;
    public LimitedSeat[] Seats { get; }
    public MagicDraft? Draft { get; private set; }
    public List<LimitedCard>[] TeamPools { get; }
    public List<LimitedPairing> Pairings { get; } = new();
    public int MatchRound { get; private set; }
    public int MatchRounds { get; private set; }
    public Func<DateTimeOffset> Now { get; set; } = () => DateTimeOffset.UtcNow;

    /// <summary>The session that may change seats and start the event; passes to the next player if the host leaves the lobby.</summary>
    public string? HostSessionId { get; private set; }

    /// <summary>The deck id a seat's matches are dealt under; it names no card.</summary>
    public string DeckIdOf(int seat) => $"limited-{EventId}-seat{seat}";

    public int? SeatOfSession(string sessionId) =>
        Seats.FirstOrDefault(seat => !seat.Replaced && seat.SessionId == sessionId)?.Index;

    /// <summary>The cards a deck id of this event is dealt as, or null when it is not one of this event's decks.</summary>
    public IReadOnlyList<string>? DealtDeck(string deckId) =>
        Seats.FirstOrDefault(seat => DeckIdOf(seat.Index) == deckId)?.DealtCards;

    /// <summary>How many teams the event seats (two for the three-player team formats, two to four in Two-Headed Giant).</summary>
    public int TeamCount => Format.Teams ? Seats.Length / Format.TeamSize : 0;

    /// <summary>A team's event seats, in seat order.</summary>
    public IReadOnlyList<int> SeatsOfTeam(int team) => Seats.Where(seat => seat.Team == team).Select(seat => seat.Index).ToArray();

    // ------------------------------------------------------------------ lobby

    /// <summary>Why this session cannot take a seat now, or null.</summary>
    public string? SeatRefusal(string sessionId)
    {
        if (Phase != LimitedEventPhases.Lobby)
            return "This event has already started.";
        if (SeatOfSession(sessionId) is null && Seats.All(seat => seat.Occupied))
            return "This event is full.";
        return null;
    }

    public string? TrySeat(string sessionId, string displayName)
    {
        if (SeatRefusal(sessionId) is { } refusal)
            return refusal;
        if (SeatOfSession(sessionId) is not null)
            return null;
        var free = Seats.First(seat => !seat.Occupied);
        free.SessionId = sessionId;
        free.DisplayName = displayName;
        free.IsBot = false;
        HostSessionId ??= sessionId;
        return null;
    }

    /// <summary>Why this seat cannot be given to or taken from a bot now, or null.</summary>
    public string? BotSeatRefusal(int seat)
    {
        if (Phase != LimitedEventPhases.Lobby)
            return "Seats can only be changed before the event starts.";
        if (seat < 0 || seat >= Seats.Length)
            return "There is no such seat at this event.";
        if (Seats[seat].SessionId is not null)
            return "That seat is held by a player.";
        return null;
    }

    public string? TrySetBot(int seat, bool isBot)
    {
        if (BotSeatRefusal(seat) is { } refusal)
            return refusal;
        var target = Seats[seat];
        target.IsBot = isBot;
        target.DisplayName = isBot ? $"Bot {seat + 1}" : string.Empty;
        return null;
    }

    /// <summary>A player leaves: before the start the seat empties, afterwards the bot policy plays it.</summary>
    public void Leave(string sessionId)
    {
        if (SeatOfSession(sessionId) is not { } index)
            return;
        var seat = Seats[index];
        if (Phase == LimitedEventPhases.Lobby)
        {
            seat.SessionId = null;
            seat.DisplayName = string.Empty;
        }
        else
        {
            seat.Replaced = true;
        }

        if (HostSessionId == sessionId)
            HostSessionId = Seats.FirstOrDefault(other => other.SessionId is not null && !other.Replaced)?.SessionId;
    }

    public bool HasHumans => Seats.Any(seat => seat.SessionId is not null && !seat.Replaced);

    // ------------------------------------------------------------------ start

    /// <summary>Why the event cannot start now, or null.</summary>
    public string? StartRefusal()
    {
        if (Phase != LimitedEventPhases.Lobby)
            return "This event has already started.";
        var empty = Seats.Where(seat => !seat.Occupied).Select(seat => seat.Index).ToArray();
        if (empty.Length == 1)
            return $"Seat {empty[0]} is empty; fill it with a player or a bot first.";
        if (empty.Length > 1)
            return $"Seats {string.Join(", ", empty)} are empty; fill them with players or bots first.";
        return null;
    }

    public string? TryStart()
    {
        if (StartRefusal() is { } refusal)
            return refusal;

        switch (Format.Kind)
        {
            case LimitedEventKind.Sealed:
                foreach (var seat in Seats)
                    for (var pack = 0; pack < Format.PacksPerPlayer; pack++)
                        seat.Pool.AddRange(Open($"sealed:{seat.Index}:{pack}", $"s{seat.Index}p{pack + 1}c"));
                Phase = LimitedEventPhases.Building;
                break;

            case LimitedEventKind.TeamSealed:
                for (var team = 0; team < TeamPools.Length; team++)
                    for (var pack = 0; pack < Format.PacksPerTeam; pack++)
                        TeamPools[team].AddRange(Open($"team-sealed:{team}:{pack}", $"t{team}p{pack + 1}c"));
                Phase = LimitedEventPhases.Building;
                break;

            case LimitedEventKind.TwoHeadedGiantSealed:
                // MTR 9.6: eight boosters per team, opened into the team's one pool.
                for (var team = 0; team < TeamPools.Length; team++)
                    for (var pack = 0; pack < Format.PacksPerTeam; pack++)
                        TeamPools[team].AddRange(Open($"2hg-sealed:{team}:{pack}", $"t{team}p{pack + 1}c"));
                Phase = LimitedEventPhases.Building;
                break;

            default:
                // A drafting seat is a player, or in Two-Headed Giant a team (MTR 9.7: the team chooses two cards).
                var drafters = Format.TeamPicks ? TeamCount : Seats.Length;
                var prefix = Format.TeamPicks ? "t" : "s";
                var stream = Format.TeamPicks ? "2hg-draft" : "draft";
                var packs = Enumerable.Range(1, Format.DraftRounds)
                    .Select(round => (IReadOnlyList<IReadOnlyList<LimitedCard>>)Enumerable.Range(0, drafters)
                        .Select(drafter => Open($"{stream}:{round}:{drafter}", $"r{round}{prefix}{drafter}c"))
                        .ToArray())
                    .ToArray();
                Draft = new MagicDraft(packs, Format.PicksPerPass);
                Phase = LimitedEventPhases.Drafting;
                var now = Now();
                foreach (var seat in Seats)
                    seat.PackSince = now;
                break;
        }

        return null;
    }

    private IReadOnlyList<LimitedCard> Open(string stream, string idPrefix) =>
        MagicBoosters.OpenPack(Set, Stream(stream), idPrefix);

    /// <summary>The random stream for one labelled choice: a function of the event seed and the label only.</summary>
    private IRandomSource Stream(string label) =>
        new DeterministicRandom(BitConverter.ToUInt64(SHA256.HashData(Encoding.UTF8.GetBytes($"{Seed}:{label}")), 0), label);

    // ------------------------------------------------------------------ draft

    /// <summary>The draft seat a seat picks for: itself, or its team when the team drafts as one (MTR 9.7).</summary>
    public int DraftSeatOf(int seat) => Format.TeamPicks ? Seats[seat].Team!.Value : seat;

    /// <summary>The event seats picking for one draft seat.</summary>
    private IEnumerable<LimitedSeat> SeatsPickingFor(int draftSeat) =>
        Format.TeamPicks ? Seats.Where(seat => seat.Team == draftSeat) : new[] { Seats[draftSeat] };

    /// <summary>Why a seat cannot pick these cards now, or null.</summary>
    public string? PickRefusal(int seat, IReadOnlyList<string> cardIds)
    {
        if (Phase != LimitedEventPhases.Drafting || Draft is null)
            return "There is no draft running at this event.";
        if (seat < 0 || seat >= Seats.Length)
            return Draft.PickRefusal(-1, cardIds);
        return Draft.PickRefusal(DraftSeatOf(seat), cardIds);
    }

    public string? TryPick(int seat, IReadOnlyList<string> cardIds)
    {
        if (PickRefusal(seat, cardIds) is { } pickRefusal)
            return pickRefusal;
        return TryPickFor(DraftSeatOf(seat), cardIds);
    }

    private string? TryPickFor(int draftSeat, IReadOnlyList<string> cardIds)
    {
        var draft = Draft!;
        var before = Enumerable.Range(0, draft.Seats).Select(draft.PackInFrontOf).ToArray();
        if (draft.TryPick(draftSeat, cardIds) is { } refusal)
            return refusal;

        var now = Now();
        foreach (var s in Seats)
        {
            var mine = DraftSeatOf(s.Index);
            if (!ReferenceEquals(before[mine], draft.PackInFrontOf(mine)) || mine == draftSeat)
                s.PackSince = now;
        }

        if (draft.IsComplete)
        {
            if (Format.TeamPicks)
                for (var team = 0; team < TeamPools.Length; team++)
                    TeamPools[team].AddRange(draft.Picks(team));
            else
                foreach (var s in Seats)
                    s.Pool.AddRange(draft.Picks(s.Index));
            Phase = LimitedEventPhases.Building;
        }

        return null;
    }

    // ------------------------------------------------------------------ deck building

    /// <summary>The pool a seat builds from: its own, or its team's when teammates share one (CR 100.4c-d).</summary>
    public IReadOnlyList<LimitedCard> PoolOf(int seat) =>
        Format.SharedTeamPool ? TeamPools[Seats[seat].Team!.Value] : Seats[seat].Pool;

    /// <summary>Pool cards a teammate's accepted deck already holds (CR 100.4c-d), for the shared-pool formats.</summary>
    public IReadOnlySet<string> UsedByTeammates(int seat)
    {
        if (!Format.SharedTeamPool)
            return new HashSet<string>(StringComparer.Ordinal);
        return Seats
            .Where(other => other.Index != seat && other.Team == Seats[seat].Team && other.Deck is not null)
            .SelectMany(other => other.Deck!.MainDeck)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Why this deck cannot be this seat's deck now, or null (CR 100.2b, 100.4c-d; 903.13f in Commander Draft).</summary>
    public string? DeckRefusal(int seat, LimitedDeckSubmission deck)
    {
        if (Phase != LimitedEventPhases.Building)
            return "Decks can only be submitted while the event is building decks.";
        if (Format.CommanderFromPool)
            return MagicCommanderDraftDecks.DeckRefusal(Cards, Format, PoolOf(seat), deck, Set.BasicLandDefinitions);
        if ((deck.Commanders?.Count ?? 0) > 0)
            return "This format is played without a commander, so a deck for it cannot name one.";
        return MagicLimitedDecks.DeckRefusal(PoolOf(seat), deck, Format.MatchFormat.DeckSize!.Minimum, UsedByTeammates(seat));
    }

    public string? TrySubmitDeck(int seat, LimitedDeckSubmission deck)
    {
        if (DeckRefusal(seat, deck) is { } refusal)
            return refusal;

        Seats[seat].Deck = deck with
        {
            MainDeck = deck.MainDeck.ToArray(),
            BasicLands = deck.BasicLands.Where(pair => pair.Value > 0).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
            Commanders = (deck.Commanders ?? Array.Empty<string>()).ToArray(),
        };
        Seats[seat].DealtCards = MagicLimitedDecks.DealtCards(PoolOf(seat), Seats[seat].Deck!, Set.BasicLandDefinitions);
        // CR 903.6: the commander starts in the command zone - the pool keeps the designation for the deck id, the way
        // an uploaded Commander deck's is kept, so the match admission and setup find it.
        if (Format.CommanderFromPool)
            Cards.RegisterUploadedCommander(DeckIdOf(seat), Seats[seat].DealtCards!,
                MagicCommanderDraftDecks.CommanderDefinition(PoolOf(seat), Seats[seat].Deck!));
        return null;
    }

    // ------------------------------------------------------------------ automatic seats

    /// <summary>
    /// Everything the server does for bot seats, seats a player left, and seats whose pick time ran out. Returns
    /// whether anything changed.
    /// </summary>
    public bool Advance()
    {
        var changed = false;
        for (var guard = 0; guard < 10_000; guard++)
        {
            var step = false;
            if (Phase == LimitedEventPhases.Drafting && Draft is not null)
            {
                for (var drafter = 0; drafter < Draft.Seats; drafter++)
                {
                    if (Draft.PackInFrontOf(drafter) is not { } pack)
                        continue;
                    var pickers = SeatsPickingFor(drafter).ToArray();
                    var timedOut = PickSeconds > 0 && pickers[0].PackSince is { } since && Now() - since >= TimeSpan.FromSeconds(PickSeconds);
                    // A team drafts by its players; its bots defer to a human teammate (as they do at deck building).
                    if (pickers.Any(picker => !picker.PlaysAsBot) && !timedOut)
                        continue;
                    var picks = Format.CommanderFromPool
                        ? MagicCommanderDraftDecks.BotPicks(Cards, pack, Draft.Picks(drafter), Draft.PicksRequired(drafter))
                        : MagicLimitedDecks.BotPicks(Cards, pack, Draft.Picks(drafter), Draft.PicksRequired(drafter));
                    if (TryPickFor(drafter, picks) is { } refusal)
                        throw new InvalidOperationException($"The bot policy chose a pick the draft refused: {refusal}");
                    step = true;
                    break;
                }
            }
            else if (Phase == LimitedEventPhases.Building)
            {
                foreach (var seat in Seats.Where(seat => seat.Deck is null && seat.PlaysAsBot))
                {
                    // Where teammates share a pool a bot builds from what its human teammates left, once they have chosen.
                    if (Format.SharedTeamPool
                        && Seats.Any(mate => mate.Team == seat.Team && !mate.PlaysAsBot && mate.Deck is null))
                        continue;
                    var deck = Format.CommanderFromPool
                        ? MagicCommanderDraftDecks.BotDeck(Cards, Format, PoolOf(seat.Index))
                            ?? throw new InvalidOperationException("The bot policy found no legendary creature to lead a deck in its pool.")
                        : MagicLimitedDecks.BotDeck(Cards, PoolOf(seat.Index), Format.MatchFormat.DeckSize!.Minimum, UsedByTeammates(seat.Index));
                    if (TrySubmitDeck(seat.Index, deck) is { } refusal)
                        throw new InvalidOperationException($"The bot policy built a deck the event refused: {refusal}");
                    step = true;
                    break;
                }

                if (!step && Seats.All(seat => seat.Deck is not null))
                {
                    BeginPlay();
                    step = true;
                }
            }

            if (!step)
                break;
            changed = true;
        }

        return changed;
    }

    // ------------------------------------------------------------------ play

    private void BeginPlay()
    {
        Phase = LimitedEventPhases.Playing;
        MatchRounds = Format.TwoHeadedGiant ? SwissRounds(TeamCount)
            : Format.Teams || Format.CommanderFromPool ? 1
            : SwissRounds(Seats.Length);
        MatchRound = 1;
        Pairings.AddRange(PairRound(1));
    }

    /// <summary>ceil(log2 n): enough Swiss rounds that one undefeated player remains.</summary>
    public static int SwissRounds(int players)
    {
        var rounds = 0;
        while ((1 << rounds) < players)
            rounds++;
        return Math.Max(rounds, 1);
    }

    /// <summary>
    /// The sizes of Commander Draft's game pods for this many players: one pod up to five, otherwise as few pods of
    /// four as hold everyone, as even as possible (six: 3+3, seven: 4+3, eight: 4+4) - the page's "play in groups of
    /// four" within its three to five players a game.
    /// </summary>
    public static IReadOnlyList<int> PodSizes(int players)
    {
        if (players <= 5)
            return new[] { players };
        var pods = (players + 3) / 4;
        return Enumerable.Range(0, pods).Select(pod => players / pods + (pod < players % pods ? 1 : 0)).ToArray();
    }

    /// <summary>
    /// A pairing whose two seats are put in room order by a coin flip from the event seed.
    /// </summary>
    /// <remarks>
    /// The match engine gives the first turn to room seat 0, and CR 103.1 has the players determine at random who
    /// chooses who goes first. Without a play-or-draw choice in the engine, the flip's winner sits in seat 0 and
    /// plays first - so the first player is random and never the same seat by construction.
    /// </remarks>
    private LimitedPairing Pair(int round, int a, int b) =>
        Stream($"first-turn:{round}:{Math.Min(a, b)}:{Math.Max(a, b)}").NextInt(2) == 0
            ? new LimitedPairing { Round = round, SeatA = a, SeatB = b }
            : new LimitedPairing { Round = round, SeatA = b, SeatB = a };

    /// <summary>
    /// A Two-Headed Giant match of two teams: a coin flip from the event seed puts one team in room seats 0-1, and that
    /// team takes the first turn (CR 103.1, 805.3; MTR 9.3 - the engine has no play-or-draw choice). Each team sits
    /// together in event seat order (CR 810.3).
    /// </summary>
    private LimitedPairing PairTeams(int round, int a, int b)
    {
        var (first, second) = Stream($"first-turn:{round}:t{Math.Min(a, b)}:t{Math.Max(a, b)}").NextInt(2) == 0 ? (a, b) : (b, a);
        var seats = SeatsOfTeam(first).Concat(SeatsOfTeam(second)).ToArray();
        return new LimitedPairing
        {
            Round = round,
            SeatA = SeatsOfTeam(first)[0],
            SeatB = SeatsOfTeam(second)[0],
            RoomSeats = seats,
            TeamA = first,
            TeamB = second,
        };
    }

    private LimitedPairing TeamBye(int round, int team) => new()
    {
        Round = round,
        SeatA = SeatsOfTeam(team)[0],
        SeatB = -1,
        RoomSeats = SeatsOfTeam(team),
        TeamA = team,
        Status = "bye",
        WinnerTeam = team,
    };

    private IEnumerable<LimitedPairing> PairRound(int round)
    {
        if (Format.Kind == LimitedEventKind.TeamSealed)
            return Enumerable.Range(0, Format.TeamSize).Select(i => Pair(round, i, i + Format.TeamSize)).ToArray();

        if (Format.Kind == LimitedEventKind.TeamDraft)
            // Alternating seats: each player meets the opposing player across the table (seat + 3), always the other team.
            return Enumerable.Range(0, Format.TeamSize).Select(i => Pair(round, 2 * i, (2 * i + Format.TeamSize) % Seats.Length)).ToArray();

        if (Format.TwoHeadedGiant)
            return Swiss(round, TeamCount, TeamPoints, (a, b) => PairsHavePlayed(a, b, teams: true), PairTeams, TeamBye);

        if (Format.CommanderFromPool)
            return Pods(round);

        return Swiss(round, Seats.Length, seat => Standings()[seat].Points, (a, b) => PairsHavePlayed(a, b, teams: false), Pair,
            (r, seat) => new LimitedPairing { Round = r, SeatA = seat, SeatB = -1, Status = "bye", Winner = seat });
    }

    /// <summary>
    /// Swiss pairing of entrants (seats, or teams in Two-Headed Giant): round one across the table, later rounds by
    /// points without a rematch where one can be avoided, a bye to the lowest-ranked entrant without one.
    /// </summary>
    private IReadOnlyList<LimitedPairing> Swiss(int round, int entrants, Func<int, int> points, Func<int, int, bool> havePlayed,
        Func<int, int, int, LimitedPairing> pair, Func<int, int, LimitedPairing> bye)
    {
        if (round == 1)
        {
            var half = (entrants + 1) / 2;
            var pairs = new List<LimitedPairing>();
            for (var i = 0; i < entrants / 2; i++)
                pairs.Add(pair(round, i, i + half));
            if (entrants % 2 == 1)
                pairs.Add(bye(round, half - 1));
            return pairs;
        }

        var standings = Enumerable.Range(0, entrants).OrderByDescending(points).ThenBy(entrant => entrant).ToList();
        var result = new List<LimitedPairing>();
        if (standings.Count % 2 == 1)
        {
            var byes = Pairings.Where(p => p.IsBye).Select(p => Format.TwoHeadedGiant ? p.TeamA!.Value : p.SeatA).ToHashSet();
            var lowest = standings.LastOrDefault(entrant => !byes.Contains(entrant), standings[^1]);
            standings.Remove(lowest);
            result.Add(bye(round, lowest));
        }

        while (standings.Count > 0)
        {
            var first = standings[0];
            standings.RemoveAt(0);
            var opponent = standings.FirstOrDefault(other => !havePlayed(first, other), standings[0]);
            standings.Remove(opponent);
            result.Add(pair(round, first, opponent));
        }

        return result;
    }

    private bool PairsHavePlayed(int a, int b, bool teams) => teams
        ? Pairings.Any(p => (p.TeamA == a && p.TeamB == b) || (p.TeamA == b && p.TeamB == a))
        : Pairings.Any(p => (p.SeatA == a && p.SeatB == b) || (p.SeatA == b && p.SeatB == a));

    /// <summary>Commander Draft: the seats shuffled from the event seed, cut into pods; a pod's order is its room order.</summary>
    private IEnumerable<LimitedPairing> Pods(int round)
    {
        var random = Stream($"pods:{round}");
        var order = Enumerable.Range(0, Seats.Length).ToArray();
        for (var i = order.Length - 1; i > 0; i--)
        {
            var j = random.NextInt(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }

        var pairings = new List<LimitedPairing>();
        var start = 0;
        foreach (var size in PodSizes(Seats.Length))
        {
            var pod = order.Skip(start).Take(size).ToArray();
            start += size;
            pairings.Add(new LimitedPairing { Round = round, SeatA = pod[0], SeatB = pod[1], RoomSeats = pod });
        }

        return pairings;
    }

    /// <summary>Records a finished match: a winning event seat, or null for a draw or a match without a result.</summary>
    public void Record(LimitedPairing pairing, int? winner)
    {
        pairing.Status = "finished";
        pairing.Winner = winner;
        pairing.Draw = winner is null;
    }

    /// <summary>Records a finished Two-Headed Giant match: the winning team, or null for a draw or no result.</summary>
    public void RecordTeam(LimitedPairing pairing, int? winnerTeam)
    {
        pairing.Status = "finished";
        pairing.WinnerTeam = winnerTeam;
        pairing.Draw = winnerTeam is null;
    }

    /// <summary>Starts the next round, or finishes the event, once every match of the current round is over.</summary>
    public bool AdvanceRound()
    {
        if (Phase != LimitedEventPhases.Playing)
            return false;
        if (Pairings.Any(p => p.Round == MatchRound && p.Status is not ("finished" or "bye")))
            return false;
        if (MatchRound >= MatchRounds)
        {
            Phase = LimitedEventPhases.Finished;
            return true;
        }

        MatchRound++;
        Pairings.AddRange(PairRound(MatchRound));
        return true;
    }

    /// <summary>Whether a pairing is one of this seat's matches (its team's, in Two-Headed Giant).</summary>
    private bool Involves(LimitedPairing pairing, LimitedSeat seat) => Format.TwoHeadedGiant
        ? pairing.TeamA == seat.Team || pairing.TeamB == seat.Team
        : pairing.Seats.Contains(seat.Index);

    private bool Won(LimitedPairing pairing, LimitedSeat seat) => Format.TwoHeadedGiant
        ? pairing.WinnerTeam is { } team && team == seat.Team
        : pairing.Winner == seat.Index;

    public IReadOnlyList<LimitedStandingView> Standings() => Seats.Select(seat =>
    {
        var played = Pairings.Where(p => Involves(p, seat)).Where(p => p.Status is "finished" or "bye").ToArray();
        var wins = played.Count(p => Won(p, seat));
        var draws = played.Count(p => p.Draw);
        var losses = played.Length - wins - draws;
        return new LimitedStandingView { Seat = seat.Index, Wins = wins, Losses = losses, Draws = draws, Points = 3 * wins + draws };
    }).ToArray();

    /// <summary>A Two-Headed Giant team's match points: three for a win or a bye, one for a draw.</summary>
    private int TeamPoints(int team) => Standings()[SeatsOfTeam(team)[0]].Points;

    /// <summary>Team formats: each team's match wins, and the team result once it is decided.</summary>
    public IReadOnlyList<LimitedTeamView> TeamResults()
    {
        if (!Format.Teams)
            return Array.Empty<LimitedTeamView>();
        if (Format.TwoHeadedGiant)
            return TwoHeadedGiantTeamResults();
        var wins = new int[2];
        foreach (var pairing in Pairings.Where(p => p.Status == "finished" && p.Winner is not null))
            wins[Seats[pairing.Winner!.Value].Team!.Value]++;
        var open = Pairings.Count(p => p.Status != "finished");
        var needed = Format.TeamSize / 2 + 1;
        return Enumerable.Range(0, 2).Select(team => new LimitedTeamView
        {
            Team = team,
            Seats = Seats.Where(seat => seat.Team == team).Select(seat => seat.Index).ToArray(),
            MatchWins = wins[team],
            Result = wins[team] >= needed ? "won"
                : wins[1 - team] >= needed ? "lost"
                : open == 0 && Phase != LimitedEventPhases.Lobby && Pairings.Count > 0 ? "draw"
                : "undecided",
        }).ToArray();
    }

    /// <summary>
    /// Two-Headed Giant: every team's match wins and Swiss points; once the event is finished the team with the most
    /// points has won (two or more level on points: a draw between them), the others have lost.
    /// </summary>
    private IReadOnlyList<LimitedTeamView> TwoHeadedGiantTeamResults()
    {
        var points = Enumerable.Range(0, TeamCount).Select(TeamPoints).ToArray();
        var top = points.Length == 0 ? 0 : points.Max();
        var leaders = points.Count(p => p == top);
        return Enumerable.Range(0, TeamCount).Select(team => new LimitedTeamView
        {
            Team = team,
            Seats = SeatsOfTeam(team),
            MatchWins = Pairings.Count(p => p.Status == "finished" && p.WinnerTeam == team),
            Points = points[team],
            Result = Phase != LimitedEventPhases.Finished ? "undecided"
                : points[team] < top ? "lost"
                : leaders == 1 ? "won"
                : "draw",
        }).ToArray();
    }

    // ------------------------------------------------------------------ views

    public LimitedEventView PublicView() => new()
    {
        EventId = EventId,
        Name = Name,
        HostSeatName = Seats.FirstOrDefault(seat => seat.SessionId is not null && seat.SessionId == HostSessionId)?.DisplayName ?? string.Empty,
        Format = Format.Name,
        FormatDisplayName = Format.DisplayName,
        SetCode = Set.Set.Code,
        SetName = Set.Set.Name,
        Phase = Phase,
        MaxPlayers = MaxPlayers,
        Private = Private,
        PickSeconds = PickSeconds,
        MinimumDeckSize = Format.MatchFormat.DeckSize!.Minimum,
        CollationNotice = MagicBoosters.CollationNoticeFor(Format),
        Seats = Seats.Select(seat => new LimitedSeatView
        {
            Index = seat.Index,
            DisplayName = seat.DisplayName,
            Occupied = seat.Occupied,
            IsBot = seat.IsBot,
            Replaced = seat.Replaced,
            Connected = seat.IsBot || (seat.SessionId is not null && !seat.Replaced),
            Team = seat.Team,
            PacksWaiting = Phase == LimitedEventPhases.Drafting && Draft is not null ? Draft.PacksWaiting(DraftSeatOf(seat.Index)) : 0,
            DeckSubmitted = seat.Deck is not null,
        }).ToArray(),
        DraftRound = Phase == LimitedEventPhases.Drafting && Draft is not null ? Draft.Round : 0,
        PassDirection = Phase == LimitedEventPhases.Drafting && Draft is not null ? (Draft.PassesLeft ? "left" : "right") : string.Empty,
        PicksPerPass = Format.PicksPerPass,
        MatchRound = MatchRound,
        MatchRounds = MatchRounds,
        Matches = Pairings.Select(p => new LimitedMatchView
        {
            Round = p.Round,
            SeatA = p.SeatA,
            SeatB = p.SeatB,
            Seats = p.Seats,
            TeamA = p.TeamA,
            TeamB = p.TeamB,
            RoomId = p.RoomId,
            Status = p.Status,
            WinnerSeat = p.Winner,
            WinnerTeam = p.WinnerTeam,
        }).ToArray(),
        Standings = Standings(),
        Teams = TeamResults(),
    };

    public LimitedSeatPrivateView PrivateView(int index)
    {
        var seat = Seats[index];
        var drafter = DraftSeatOf(index);
        var pack = Phase == LimitedEventPhases.Drafting ? Draft?.PackInFrontOf(drafter) : null;
        var current = Pairings.LastOrDefault(p => p.Status == "playing" && p.Seats.Contains(index));
        return new LimitedSeatPrivateView
        {
            Seat = index,
            Team = seat.Team,
            Pack = pack?.Select(View).ToArray() ?? Array.Empty<LimitedCardView>(),
            PicksRequired = pack is null ? 0 : Draft!.PicksRequired(drafter),
            PickNumber = pack is null ? 0 : Draft!.PickInRound(drafter),
            PickSecondsLeft = pack is not null && PickSeconds > 0 && seat.PackSince is { } since
                ? Math.Max(0, PickSeconds - (int)(Now() - since).TotalSeconds)
                : -1,
            Pool = (Phase == LimitedEventPhases.Drafting && Draft is not null ? Draft.Picks(drafter) : PoolOf(index)).Select(View).ToArray(),
            UsedByTeammates = UsedByTeammates(index).OrderBy(id => id, StringComparer.Ordinal).ToArray(),
            MainDeck = seat.Deck?.MainDeck,
            BasicLands = seat.Deck?.BasicLands,
            Commanders = seat.Deck?.Commanders,
            CurrentRoomId = current?.RoomId ?? string.Empty,
        };
    }

    private static LimitedCardView View(LimitedCard card) => new()
    {
        CardId = card.CardId,
        DefinitionId = card.DefinitionId,
        Name = card.Name,
        Rarity = card.Rarity switch
        {
            BoosterRarity.Common => "common",
            BoosterRarity.Uncommon => "uncommon",
            BoosterRarity.Rare => "rare",
            BoosterRarity.Mythic => "mythic",
            _ => "special",
        },
        SetCode = card.SetCode,
        CollectorNumber = card.CollectorNumber,
        Foil = card.Foil,
    };
}
