// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// What the client knows about Limited events (Magic Sealed and Draft): the server's catalogue, the event list, and
/// the one event this session sits at, exactly as the server last sent them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Received, never decided.</b> Every field here is a message the server sent (<c>Protocol.Limited.cs</c>). The
/// client keeps the newest state of its event and shows it; whether a pick, a deck or a seat change is allowed is the
/// server's answer, which arrives as the next state or as a refusal sentence.
/// </para>
/// <para>
/// <b>Hidden information.</b> The server sends a pack, a pool and a deck only to their own seat; this class keeps
/// what arrived and adds nothing, so a screen built from it cannot show another seat's cards.
/// </para>
/// <para>Godot-free, so the managed tests drive it against the real lobby registry.</para>
/// </remarks>
public sealed class LimitedEventSession
{
    /// <summary>The formats and sets this server can open packs of; null until asked.</summary>
    public LimitedCatalogMessage? Catalog { get; private set; }

    /// <summary>Events in their lobby that are not private, and the reader's own.</summary>
    public IReadOnlyList<LimitedEventView> Events { get; private set; } = Array.Empty<LimitedEventView>();

    /// <summary>The event this session sits at, as the server last sent it; null when it sits at none.</summary>
    public LimitedEventStateMessage? State { get; private set; }

    /// <summary>Counts every state that changed what the screen shows, so a screen can tell a new one from a repeat.</summary>
    public int Revision { get; private set; }

    /// <summary>The request id of a leave that has not been answered yet.</summary>
    public string? PendingLeave { get; set; }

    public string EventId => State?.Event.EventId ?? string.Empty;
    public bool InEvent => State is { You: not null };
    public LimitedSeatPrivateView? You => State?.You;
    public LimitedEventView? Event => State?.Event;

    /// <summary>The match room the server seated this session in, or empty.</summary>
    public string MatchRoomId => State?.You?.CurrentRoomId ?? string.Empty;

    /// <summary>Takes a Limited message from the server; false for every other message.</summary>
    public bool Apply(ServerMessage message)
    {
        switch (message)
        {
            case LimitedCatalogMessage catalog:
                Catalog = catalog;
                Revision++;
                return true;
            case LimitedEventListMessage list:
                Events = list.Events;
                // The answer to a leave is the list to pick the next event from: the seat is gone.
                if (PendingLeave is not null && list.RequestId == PendingLeave)
                {
                    PendingLeave = null;
                    State = null;
                }
                // A list that no longer carries our event while we were in its lobby means it was closed.
                Revision++;
                return true;
            case LimitedEventStateMessage state:
                // A state of another event is an answer to a look at it (RequestLimitedState) and is kept only
                // while this session sits at no event; it never replaces the event the session plays in.
                if (State is { You: not null } current && state.Event.EventId != current.Event.EventId)
                    return true;
                State = state;
                Revision++;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Forgets the event, e.g. after the connection was lost.</summary>
    public void Reset()
    {
        State = null;
        Events = Array.Empty<LimitedEventView>();
        PendingLeave = null;
        Revision++;
    }

    /// <summary>Whether this session holds the host's seat (seat 0) of its event.</summary>
    public bool IsHost => State?.You?.Seat == 0;

    /// <summary>A match room was started by a Limited event (its host is the event, not a player).</summary>
    public static bool IsEventRoom(LobbyView? room) =>
        room is not null && room.HostSessionId.StartsWith(LimitedRoomHostPrefix, StringComparison.Ordinal);

    /// <summary>The host id the server gives an event's match rooms (<c>LobbyRegistry.StartLimitedMatches</c>).</summary>
    public const string LimitedRoomHostPrefix = "limited:";

    /// <summary>The event id of an event room, from its host id; empty for any other room.</summary>
    public static string EventIdOfRoom(LobbyView? room) =>
        IsEventRoom(room) ? room!.HostSessionId[LimitedRoomHostPrefix.Length..] : string.Empty;
}

/// <summary>The words and order a screen uses for an event; keys only, the screen translates them.</summary>
public static class LimitedEventLabels
{
    /// <summary>
    /// The draft table's status line while a pack is in front of the seat - "Pack 1 · Pick 2 · 14 cards": the round, the
    /// server's pick number in it (<see cref="LimitedSeatPrivateView.PickNumber"/>) and the cards left in the pack. Null
    /// while the seat waits (no pack, or a server that sends no pick number), so the caller keeps its round line.
    /// </summary>
    public static (string Key, object[] Args)? PickStatus(LimitedEventView view, LimitedSeatPrivateView you) =>
        you.PickNumber <= 0 || you.Pack.Count == 0 || view.DraftRound <= 0 ? null
        : (you.Pack.Count == 1 ? "limited.draft.pick_status_one" : "limited.draft.pick_status",
            new object[] { view.DraftRound, you.PickNumber, you.Pack.Count });

    public static string PhaseKey(string phase) => phase switch
    {
        LimitedEventPhases.Lobby => "limited.phase.lobby",
        LimitedEventPhases.Drafting => "limited.phase.drafting",
        LimitedEventPhases.Building => "limited.phase.building",
        LimitedEventPhases.Playing => "limited.phase.playing",
        LimitedEventPhases.Finished => "limited.phase.finished",
        _ => "limited.phase.unknown",
    };

    /// <summary>The label key of a Limited format (<c>lobby.format.magic_booster_draft</c>), present in all five catalogues.</summary>
    public static string FormatKey(string format) => "lobby.format." + format.Replace('-', '_');

    public static string RarityKey(string rarity) => rarity switch
    {
        "common" => "limited.rarity.common",
        "uncommon" => "limited.rarity.uncommon",
        "rare" => "limited.rarity.rare",
        "mythic" => "limited.rarity.mythic",
        _ => "limited.rarity.special",
    };

    /// <summary>Rarity order for a pool or a pack: mythic first, as a player reads a pack.</summary>
    public static int RarityOrder(string rarity) => rarity switch
    {
        "mythic" => 0,
        "rare" => 1,
        "uncommon" => 2,
        "common" => 3,
        _ => 4,
    };

    /// <summary>Hex colour of a rarity stripe (no Godot types here; the screen converts).</summary>
    public static string RarityColour(string rarity) => rarity switch
    {
        "mythic" => "e0703a",
        "rare" => "d8b45c",
        "uncommon" => "a9c3cf",
        _ => "6f7d76",
    };

    public static string MatchStatusKey(string status) => status switch
    {
        "pending" => "limited.match.pending",
        "playing" => "limited.match.playing",
        "finished" => "limited.match.finished",
        "bye" => "limited.match.bye",
        _ => "limited.match.pending",
    };

    public static string TeamResultKey(string result) => result switch
    {
        "won" => "limited.team.won",
        "lost" => "limited.team.lost",
        "draw" => "limited.team.draw",
        _ => "limited.team.undecided",
    };

    /// <summary>The sets an event can be created with: offered first, by name; refused sets keep their reason.</summary>
    public static IReadOnlyList<LimitedSetView> OfferedSets(LimitedCatalogMessage? catalog) =>
        catalog is null ? Array.Empty<LimitedSetView>()
            : catalog.Sets.Where(set => set.Offered).OrderBy(set => set.Name, StringComparer.Ordinal).ToArray();

    /// <summary>Seat counts a host may choose for a format: the format's range, one entry for a fixed table.</summary>
    public static IReadOnlyList<int> SeatChoices(LimitedFormatView? format) =>
        format is null || format.MaxPlayers < format.MinPlayers ? Array.Empty<int>()
            : Enumerable.Range(format.MinPlayers, format.MaxPlayers - format.MinPlayers + 1).ToArray();

    /// <summary>The pick time limits offered in the create form (0 = none); all within the server's 10-600 s.</summary>
    public static IReadOnlyList<int> PickTimerChoices { get; } = new[] { 0, 30, 60, 90, 120 };

    /// <summary>Standings in the order a table reads them: points, then wins, then seat.</summary>
    public static IReadOnlyList<LimitedStandingView> OrderedStandings(LimitedEventView view) =>
        view.Standings.OrderByDescending(row => row.Points).ThenByDescending(row => row.Wins).ThenBy(row => row.Seat).ToArray();

    /// <summary>The seat's name as everybody sees it; seats are shown from 1.</summary>
    public static string SeatName(LimitedEventView view, int seat) =>
        seat >= 0 && seat < view.Seats.Count && view.Seats[seat].DisplayName.Length > 0
            ? view.Seats[seat].DisplayName
            : (seat + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The current round's pairing of a seat, or null.</summary>
    public static LimitedMatchView? CurrentMatchOf(LimitedEventView view, int seat) =>
        view.Matches.Where(match => match.Round == view.MatchRound && (match.SeatA == seat || match.SeatB == seat))
            .OrderByDescending(match => match.Status == "playing").FirstOrDefault();

    /// <summary>A pack, a pool or a deck in reading order: rarity, then name, then id.</summary>
    public static IReadOnlyList<LimitedCardView> Ordered(IEnumerable<LimitedCardView> cards) =>
        cards.OrderBy(card => RarityOrder(card.Rarity)).ThenBy(card => card.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(card => card.CardId, StringComparer.Ordinal).ToArray();
}

/// <summary>
/// The cards a seat has marked in the pack in front of it. A pick is sent only with exactly
/// <see cref="LimitedSeatPrivateView.PicksRequired"/> cards of that pack; a new pack clears the marks.
/// </summary>
public sealed class LimitedPickSelection
{
    private readonly List<string> _marked = new();
    private string _packKey = string.Empty;

    public IReadOnlyList<string> Marked => _marked;
    public int Required { get; private set; }

    /// <summary>Takes the seat's current pack; marks of another pack are dropped, marks of the same pack kept.</summary>
    public void Sync(LimitedSeatPrivateView? you)
    {
        var pack = you?.Pack ?? Array.Empty<LimitedCardView>();
        var key = string.Join("|", pack.Select(card => card.CardId));
        Required = you?.PicksRequired ?? 0;
        if (key != _packKey)
        {
            _packKey = key;
            _marked.Clear();
        }
        var ids = pack.Select(card => card.CardId).ToHashSet(StringComparer.Ordinal);
        _marked.RemoveAll(id => !ids.Contains(id));
        while (_marked.Count > Required && _marked.Count > 0) _marked.RemoveAt(0);
    }

    /// <summary>Marks or unmarks a card of the pack. With one pick to make, a new mark replaces the old one.</summary>
    public bool Toggle(string cardId)
    {
        if (Required <= 0) return false;
        if (_marked.Remove(cardId)) return true;
        if (_marked.Count >= Required)
        {
            if (Required != 1) return false;
            _marked.Clear();
        }
        _marked.Add(cardId);
        return true;
    }

    public bool IsMarked(string cardId) => _marked.Contains(cardId);
    public bool Complete => Required > 0 && _marked.Count == Required;

    /// <summary>The pick to send, or null while the marks do not make one.</summary>
    public MakeDraftPickMessage? Command(string eventId, string requestId) => Complete
        ? new MakeDraftPickMessage { RequestId = requestId, EventId = eventId, CardIds = _marked.ToArray() }
        : null;
}

/// <summary>
/// A seat's deck while it is being built from its pool: pool cards by id in the main deck, the rest sideboard, plus
/// added basic lands. The module validates the deck when it is submitted; this class only counts.
/// </summary>
public sealed class LimitedDeckDraft
{
    /// <summary>The five basic lands a Limited deck may add, by the English name the server reads.</summary>
    public static IReadOnlyList<string> BasicLandNames { get; } = new[] { "Plains", "Island", "Swamp", "Mountain", "Forest" };

    private readonly HashSet<string> _main = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _basics = BasicLandNames.ToDictionary(name => name, _ => 0, StringComparer.Ordinal);
    private IReadOnlyList<LimitedCardView> _pool = Array.Empty<LimitedCardView>();
    private HashSet<string> _blocked = new(StringComparer.Ordinal);
    private string _poolKey = string.Empty;
    private bool _edited;

    public IReadOnlyList<LimitedCardView> Pool => _pool;
    public IReadOnlyCollection<string> Main => _main;
    public IReadOnlyDictionary<string, int> Basics => _basics;
    public int MinimumDeckSize { get; private set; }

    /// <summary>Whether the player changed the draft since the server last confirmed a deck.</summary>
    public bool Edited => _edited;

    /// <summary>
    /// Takes the seat's pool. The first time (and whenever the pool itself changes) the draft starts from the deck the
    /// server accepted, if any; a teammate's card (Team Sealed) can never be in this seat's main deck.
    /// </summary>
    public void Sync(LimitedSeatPrivateView? you, int minimumDeckSize)
    {
        MinimumDeckSize = minimumDeckSize;
        _pool = you?.Pool ?? Array.Empty<LimitedCardView>();
        _blocked = (you?.UsedByTeammates ?? Array.Empty<string>()).ToHashSet(StringComparer.Ordinal);
        var key = string.Join("|", _pool.Select(card => card.CardId));
        var ids = _pool.Select(card => card.CardId).ToHashSet(StringComparer.Ordinal);
        if (key != _poolKey || !_edited)
        {
            _poolKey = key;
            if (!_edited)
            {
                _main.Clear();
                foreach (var id in you?.MainDeck ?? Array.Empty<string>()) _main.Add(id);
                foreach (var name in BasicLandNames)
                    _basics[name] = you?.BasicLands is { } lands && lands.TryGetValue(name, out var count) ? count : 0;
            }
        }
        _main.RemoveWhere(id => !ids.Contains(id) || _blocked.Contains(id));
    }

    public bool IsBlocked(string cardId) => _blocked.Contains(cardId);
    public bool InMain(string cardId) => _main.Contains(cardId);

    /// <summary>Moves a pool card into the main deck or back to the sideboard.</summary>
    public bool Toggle(string cardId)
    {
        if (_blocked.Contains(cardId) || !_pool.Any(card => card.CardId == cardId)) return false;
        if (!_main.Remove(cardId)) _main.Add(cardId);
        _edited = true;
        return true;
    }

    /// <summary>Puts one more copy of a card (by name) into the main deck: the next sideboard copy of it.</summary>
    public bool AddCopy(string name)
    {
        var next = _pool.FirstOrDefault(card => card.Name == name && !_main.Contains(card.CardId) && !_blocked.Contains(card.CardId));
        return next is not null && Toggle(next.CardId);
    }

    /// <summary>Takes one copy of a card (by name) out of the main deck.</summary>
    public bool RemoveCopy(string name)
    {
        var held = _pool.LastOrDefault(card => card.Name == name && _main.Contains(card.CardId));
        return held is not null && Toggle(held.CardId);
    }

    public int CopiesInMain(string name) => _pool.Count(card => card.Name == name && _main.Contains(card.CardId));
    public int CopiesAvailable(string name) => _pool.Count(card => card.Name == name && !_blocked.Contains(card.CardId));

    /// <summary>Adds or removes basic lands; never below zero.</summary>
    public bool Step(string basicLand, int delta)
    {
        if (!_basics.TryGetValue(basicLand, out var count)) return false;
        var next = Math.Max(0, count + delta);
        if (next == count) return false;
        _basics[basicLand] = next;
        _edited = true;
        return true;
    }

    public int BasicCount => _basics.Values.Sum();
    public int Count => _main.Count + BasicCount;

    /// <summary>Whether the count reaches the module's minimum; the module still validates the deck itself.</summary>
    public bool ReachesMinimum => Count >= MinimumDeckSize;

    /// <summary>The deck to send. Basics with zero copies are left out.</summary>
    public SubmitLimitedDeckMessage Command(string eventId, string requestId) => new()
    {
        RequestId = requestId,
        EventId = eventId,
        MainDeck = _pool.Where(card => _main.Contains(card.CardId)).Select(card => card.CardId).ToArray(),
        BasicLands = _basics.Where(pair => pair.Value > 0).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
    };

    /// <summary>After the server accepted the deck: the draft is what the server holds again.</summary>
    public void Accepted() => _edited = false;

    /// <summary>The pool grouped by name in reading order, with the copies of each name.</summary>
    public IReadOnlyList<LimitedPoolGroup> Groups() => LimitedEventLabels.Ordered(_pool)
        .GroupBy(card => card.Name, StringComparer.Ordinal)
        .Select(group => new LimitedPoolGroup(group.First(), group.Count(),
            group.Count(card => _main.Contains(card.CardId)), group.Count(card => _blocked.Contains(card.CardId))))
        .ToArray();
}

/// <summary>One name of a pool: its first card, how many the pool holds, how many are in the main deck or a teammate's.</summary>
public sealed record LimitedPoolGroup(LimitedCardView Card, int Copies, int InMain, int Blocked);
