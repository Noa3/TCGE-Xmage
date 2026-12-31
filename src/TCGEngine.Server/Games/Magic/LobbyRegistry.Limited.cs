// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Security.Cryptography;
using TCGEngine.Bots;
using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Server;

/// <summary>
/// Limited events (Magic Sealed and Draft): the registry side - creating, joining and running events, and starting
/// the match rooms of their pairings.
/// </summary>
/// <remarks>
/// <para>
/// <b>Membership.</b> A session in an event has <see cref="Session.LobbyId"/> set to the event id, so it cannot open or
/// join a room meanwhile; while it plays one of the event's matches the field names that match room (so actions
/// route there as in any room), and it goes back to the event id when the match is over.
/// </para>
/// <para>
/// <b>The pump.</b> <see cref="PumpLimitedEventsPass"/> runs on the registry's bot loop: bot picks and decks, pick time
/// limits, seats whose player disconnected, finished matches - and it hands the start of new match rooms to the thread
/// pool rather than run their admission on the loop (<c>LobbyRegistry.LimitedStarts.cs</c>). Every mutation of an
/// event happens under its gate.
/// </para>
/// </remarks>
public sealed partial class LobbyRegistry
{
    private readonly ConcurrentDictionary<string, LimitedEvent> _limitedEvents = new(StringComparer.Ordinal);

    /// <summary>The smallest pick time limit a host may set, in seconds (zero turns the limit off).</summary>
    public const int MinimumPickSeconds = 10;

    /// <summary>The largest pick time limit a host may set, in seconds.</summary>
    public const int MaximumPickSeconds = 600;

    internal LimitedEvent? GetLimitedEvent(string eventId) =>
        _limitedEvents.TryGetValue(eventId, out var ev) ? ev : null;

    private MagicCardPool? LimitedCardPool() =>
        Spiele.PoolFuer("magic") as MagicCardPool ?? Pool as MagicCardPool;

    private static string KindOf(MagicLimitedFormat format) => format.Kind switch
    {
        LimitedEventKind.Sealed => "sealed",
        LimitedEventKind.TeamSealed => "team-sealed",
        LimitedEventKind.BoosterDraft => "booster-draft",
        LimitedEventKind.PickTwoDraft => "pick-two-draft",
        LimitedEventKind.TwoHeadedGiantSealed => "two-headed-giant-sealed",
        LimitedEventKind.TwoHeadedGiantDraft => "two-headed-giant-draft",
        LimitedEventKind.CommanderDraft => "commander-draft",
        _ => "team-draft",
    };

    private static string SetKindOf(LimitedSetKind kind) => kind == LimitedSetKind.CommanderDraft ? "commander-draft" : "core-set";

    /// <summary>The Limited formats, and every catalogued set with its coverage on this server's pool.</summary>
    public LimitedCatalogMessage LimitedCatalog()
    {
        var pool = LimitedCardPool();
        var sets = pool is null
            ? Array.Empty<LimitedBoosterSet>()
            : MagicBoosters.PrepareAll(pool).Concat(MagicBoosters.PrepareFor(pool, MagicLimitedFormats.CommanderDraft)).ToArray();
        return new LimitedCatalogMessage
        {
            Formats = MagicLimitedFormats.All.Select(format => new LimitedFormatView
            {
                Name = format.Name,
                DisplayName = format.DisplayName,
                Kind = KindOf(format),
                MinPlayers = format.MinPlayers,
                MaxPlayers = format.MaxPlayers,
                PacksPerPlayer = format.PacksPerPlayer,
                PacksPerTeam = format.PacksPerTeam,
                PicksPerPass = format.PicksPerPass,
                Teams = format.Teams,
                MinimumDeckSize = format.MatchFormat.DeckSize!.Minimum,
                OfficialPage = format.OfficialPage,
                TeamSize = format.TeamSize,
                TwoHeadedGiant = format.TwoHeadedGiant,
                TeamPicks = format.TeamPicks,
                CommanderFromPool = format.CommanderFromPool,
                SetKind = SetKindOf(format.SetKind),
                PlayersPerMatch = format.TwoHeadedGiant ? MagicTwoHeadedGiant.Teams * MagicTwoHeadedGiant.PlayersPerTeam
                    : format.CommanderFromPool ? 0
                    : 2,
                StartingLife = format.MatchFormat.StartingLife,
            }).ToArray(),
            Sets = sets.Select(set => new LimitedSetView
            {
                Code = set.Set.Code,
                Name = set.Set.Name,
                Offered = set.Offered,
                Reason = set.Coverage.Reason ?? string.Empty,
                Commons = set.Coverage.Commons,
                SupportedCommons = set.Coverage.CertifiedCommons,
                Uncommons = set.Coverage.Uncommons,
                SupportedUncommons = set.Coverage.CertifiedUncommons,
                Rares = set.Coverage.Rares,
                SupportedRares = set.Coverage.CertifiedRares,
                Mythics = set.Coverage.Mythics,
                SupportedMythics = set.Coverage.CertifiedMythics,
                ExpectedPackShare = set.Coverage.ExpectedPackShare,
                Kind = set.Collation == BoosterCollation.CoreSetDraftBooster ? "core-set" : "commander-draft",
                PackSize = set.Coverage.PackSize,
                Legends = set.Coverage.Legends,
                SupportedLegends = set.Coverage.CertifiedLegends,
                Backgrounds = set.Coverage.Backgrounds,
                SupportedBackgrounds = set.Coverage.CertifiedBackgrounds,
                OfferedFormats = MagicLimitedFormats.All
                    .Where(format => MagicBoosters.Offered(pool!, format, set.Set.Code) is not null)
                    .Select(format => format.Name)
                    .ToArray(),
            }).ToArray(),
            CollationNotice = MagicBoosters.CollationNotice,
            DataVersion = MagicLimitedCatalogue.DataVersion,
        };
    }

    /// <summary>Events in their lobby that are not private, and the viewer's own event.</summary>
    public IReadOnlyList<LimitedEventView> ListLimitedEvents(Session viewer)
    {
        var views = new List<LimitedEventView>();
        foreach (var ev in _limitedEvents.Values)
        {
            lock (ev.Gate)
            {
                if (ev.SeatOfSession(viewer.Id) is not null || (!ev.Private && ev.Phase == LimitedEventPhases.Lobby))
                    views.Add(ev.PublicView());
            }
        }

        return views.OrderBy(view => view.Name, StringComparer.Ordinal).ToArray();
    }

    /// <summary>The event as this session sees it: the public table and, when seated, its own seat.</summary>
    public LimitedEventStateMessage? LimitedStateFor(Session session, string eventId)
    {
        if (GetLimitedEvent(eventId) is not { } ev)
            return null;
        lock (ev.Gate)
            return StateFor(ev, session.Id);
    }

    private static LimitedEventStateMessage StateFor(LimitedEvent ev, string sessionId) => new()
    {
        Event = ev.PublicView(),
        You = ev.SeatOfSession(sessionId) is { } seat ? ev.PrivateView(seat) : null,
    };

    public bool TryCreateLimitedEvent(Session host, CreateLimitedEventMessage request, out LimitedEventStateMessage? state, out string? error)
    {
        state = null;
        error = null;
        if (!host.Moderation.TrySend(false, out error))
            return false;
        if (host.LobbyId is not null)
        {
            error = "You are already in a lobby or an event. Leave it first.";
            return false;
        }

        if (MagicLimitedFormats.ByName(request.Format) is not { } format)
        {
            // CR 905 (Conspiracy Draft) is not run exactly yet - the format is absent, and a request for it says why.
            error = string.Equals(request.Format?.Trim(), MagicLimitedFormats.ConspiracyDraftName, StringComparison.OrdinalIgnoreCase)
                ? "Conspiracy Draft is not offered: its cards that work during the draft, its conspiracies in the command zone and hidden agenda (CR 905.2, 905.4, 702.106) are not implemented yet."
                : $"Unknown Limited format '{request.Format}'.";
            return false;
        }

        if (LimitedCardPool() is not { } pool)
        {
            error = "This server cannot run Limited events because it has no Magic card pool.";
            return false;
        }

        var set = MagicBoosters.PrepareFor(pool, format)
            .FirstOrDefault(candidate => string.Equals(candidate.Set.Code, request.SetCode?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (set is null)
        {
            // A known set of the other booster family: say which boosters the format opens.
            var otherFamily = format.SetKind == LimitedSetKind.CommanderDraft
                ? MagicLimitedCatalogue.Find(request.SetCode) is not null
                : MagicCommanderDraftCatalogue.Sets.Any(candidate => string.Equals(candidate.Code, request.SetCode?.Trim(), StringComparison.OrdinalIgnoreCase));
            error = !otherFamily ? $"The set '{request.SetCode}' is not in this server's Limited catalogue."
                : format.SetKind == LimitedSetKind.CommanderDraft
                    ? $"{format.DisplayName} is drafted with Commander Legends, Commander Legends: Battle for Baldur's Gate or Commander Masters boosters, and '{request.SetCode}' is none of them."
                    : $"{format.DisplayName} is played with core set boosters, and '{request.SetCode}' is a Commander Draft set.";
            return false;
        }

        if (!set.Offered)
        {
            error = set.Coverage.Reason;
            return false;
        }

        var seats = format.MinPlayers == format.MaxPlayers ? format.MinPlayers : request.MaxPlayers;
        if (seats < format.MinPlayers || seats > format.MaxPlayers)
        {
            error = $"{format.DisplayName} is played by {format.MinPlayers} to {format.MaxPlayers} players; {request.MaxPlayers} seats were requested.";
            return false;
        }

        if (format.TwoHeadedGiant && seats % format.TeamSize != 0)
        {
            error = $"{format.DisplayName} is played by teams of {format.TeamSize}; {request.MaxPlayers} seats were requested.";
            return false;
        }

        if (request.PickSeconds != 0 && (request.PickSeconds < MinimumPickSeconds || request.PickSeconds > MaximumPickSeconds))
        {
            error = $"A pick time limit must be zero for none, or between {MinimumPickSeconds} and {MaximumPickSeconds} seconds.";
            return false;
        }

        var seed = AllowClientLimitedEventSeed && request.Seed != 0
            ? request.Seed
            : BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8));
        var ev = new LimitedEvent(NewId("e"), ChatChannel.PublicName(request.Name, $"{host.DisplayName}'s {format.DisplayName}"),
            format, set, seats, seed, request.PickSeconds, request.Private, pool);
        lock (ev.Gate)
        {
            ev.TrySeat(host.Id, host.DisplayName);
            _limitedEvents[ev.EventId] = ev;
            host.LobbyId = ev.EventId;
            state = StateFor(ev, host.Id);
        }

        return true;
    }

    public bool TryJoinLimitedEvent(Session session, string eventId, out LimitedEventStateMessage? state, out string? error)
    {
        state = null;
        if (GetLimitedEvent(eventId) is not { } ev)
        {
            error = $"There is no Limited event '{eventId}'.";
            return false;
        }

        if (session.LobbyId is not null && session.LobbyId != eventId)
        {
            error = "You are already in a lobby or an event. Leave it first.";
            return false;
        }

        lock (ev.Gate)
        {
            if ((error = ev.TrySeat(session.Id, session.DisplayName)) is not null)
                return false;
            session.LobbyId = ev.EventId;
            BroadcastLimited(ev);
            state = StateFor(ev, session.Id);
        }

        return true;
    }

    public bool TryLeaveLimitedEvent(Session session, string eventId, out string? error)
    {
        if (GetLimitedEvent(eventId) is not { } ev)
        {
            error = $"There is no Limited event '{eventId}'.";
            return false;
        }

        lock (ev.Gate)
        {
            if (ev.SeatOfSession(session.Id) is null)
            {
                error = "You do not hold a seat at this event.";
                return false;
            }

            // A player who walks out of a running match leaves that room too; the room plays on without them (CR 800.4a).
            if (session.LobbyId is { } roomId && roomId != ev.EventId && _rooms.TryGetValue(roomId, out var room))
            {
                room.Leave(session.Id);
                room.BroadcastViews();
            }

            ev.Leave(session.Id);
            session.LobbyId = null;
            if (!ev.HasHumans)
                CloseLimitedEvent(ev);
            else
            {
                ev.Advance();
                StartLimitedMatches(ev);
                BroadcastLimited(ev);
            }
        }

        error = null;
        return true;
    }

    public bool TrySetLimitedSeatBot(Session session, string eventId, int seat, bool isBot, out LimitedEventStateMessage? state, out string? error)
        => MutateAsHost(session, eventId, ev => ev.TrySetBot(seat, isBot), out state, out error);

    public bool TryStartLimitedEvent(Session session, string eventId, out LimitedEventStateMessage? state, out string? error)
        => MutateAsHost(session, eventId, ev => ev.TryStart(), out state, out error);

    public bool TryDraftPick(Session session, string eventId, IReadOnlyList<string> cardIds, out LimitedEventStateMessage? state, out string? error)
        => MutateAsSeat(session, eventId, (ev, seat) => ev.TryPick(seat, cardIds ?? Array.Empty<string>()), out state, out error);

    public bool TrySubmitLimitedDeck(Session session, string eventId, IReadOnlyList<string> mainDeck, IReadOnlyDictionary<string, int> basicLands,
        out LimitedEventStateMessage? state, out string? error)
        => TrySubmitLimitedDeck(session, eventId, mainDeck, basicLands, Array.Empty<string>(), out state, out error);

    /// <summary>Submits a deck with its commander (Commander Draft names one pool card of the deck; other formats none).</summary>
    public bool TrySubmitLimitedDeck(Session session, string eventId, IReadOnlyList<string> mainDeck, IReadOnlyDictionary<string, int> basicLands,
        IReadOnlyList<string> commanders, out LimitedEventStateMessage? state, out string? error)
        => MutateAsSeat(session, eventId,
            (ev, seat) => ev.TrySubmitDeck(seat, new LimitedDeckSubmission(mainDeck ?? Array.Empty<string>(),
                basicLands ?? new Dictionary<string, int>()) { Commanders = commanders ?? Array.Empty<string>() }),
            out state, out error);

    private bool MutateAsHost(Session session, string eventId, Func<LimitedEvent, string?> change, out LimitedEventStateMessage? state, out string? error)
    {
        state = null;
        if (GetLimitedEvent(eventId) is not { } ev)
        {
            error = $"There is no Limited event '{eventId}'.";
            return false;
        }

        lock (ev.Gate)
        {
            if (ev.HostSessionId != session.Id)
            {
                error = "Only the host of the event may do that.";
                return false;
            }

            return Apply(ev, session, ev2 => change(ev2), out state, out error);
        }
    }

    private bool MutateAsSeat(Session session, string eventId, Func<LimitedEvent, int, string?> change, out LimitedEventStateMessage? state, out string? error)
    {
        state = null;
        if (GetLimitedEvent(eventId) is not { } ev)
        {
            error = $"There is no Limited event '{eventId}'.";
            return false;
        }

        lock (ev.Gate)
        {
            if (ev.SeatOfSession(session.Id) is not { } seat)
            {
                error = "You do not hold a seat at this event.";
                return false;
            }

            return Apply(ev, session, ev2 => change(ev2, seat), out state, out error);
        }
    }

    /// <summary>Applies a change under the event's gate, then lets the server act for automatic seats and broadcasts.</summary>
    private bool Apply(LimitedEvent ev, Session session, Func<LimitedEvent, string?> change, out LimitedEventStateMessage? state, out string? error)
    {
        state = null;
        if ((error = change(ev)) is not null)
            return false;
        ev.Advance();
        StartLimitedMatches(ev);
        BroadcastLimited(ev);
        state = StateFor(ev, session.Id);
        return true;
    }

    /// <summary>
    /// Removes an event nobody is playing any more, with the match rooms it started: once every player has left, the
    /// bots would otherwise play its remaining matches for nobody.
    /// </summary>
    private void CloseLimitedEvent(LimitedEvent ev)
    {
        _limitedEvents.TryRemove(ev.EventId, out _);
        foreach (var pairing in ev.Pairings.Where(p => p.RoomId.Length > 0))
            if (_rooms.TryGetValue(pairing.RoomId, out var room) && !_sessions.Values.Any(session => session.LobbyId == room.LobbyId))
                _rooms.TryRemove(pairing.RoomId, out _);
    }

    /// <summary>
    /// Whether an event still needs this room to read a result from; its bots may play on after every person left. An event
    /// somebody is changing right now counts as one, because the caller asks again on the next tick anyway.
    /// </summary>
    private bool AwaitsLimitedResult(string roomId)
    {
        foreach (var ev in _limitedEvents.Values)
        {
            if (!Monitor.TryEnter(ev.Gate)) return true;
            try
            {
                if (ev.Pairings.Any(pairing => pairing.RoomId == roomId && pairing.Status == "playing")) return true;
            }
            finally { Monitor.Exit(ev.Gate); }
        }

        return false;
    }

    /// <summary>Sends every seated, connected member the event as that member sees it.</summary>
    private void BroadcastLimited(LimitedEvent ev)
    {
        foreach (var seat in ev.Seats)
        {
            if (seat.Replaced || seat.SessionId is not { } id || !_sessions.TryGetValue(id, out var member) || member.Sink is not { } sink)
                continue;
            try
            {
                sink.Send(StateFor(ev, id));
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                ServerFaultDiagnostics.Report(ServerFaultStage.RegistryFaultNotification, error);
            }
        }
    }

    /// <summary>
    /// One pump pass over every event that waits for each event's gate, then a wait until every match room handed off
    /// so far has started - what a test or a tool calls to drive events step by step. The registry's own loop runs
    /// concurrently and calls <see cref="PumpLimitedEventsPass"/>, which never waits: waiting for a gate the loop holds
    /// means the rooms that loop pass hands off are registered before this call settles them.
    /// </summary>
    internal void PumpLimitedEvents()
    {
        RunLimitedPass(waitForGates: true);
        SettleLimitedMatchStarts();
    }

    /// <summary>
    /// Opens and starts a match room for every pending pairing on the calling thread. Returns whether any was started.
    /// </summary>
    /// <remarks>
    /// The request path: a client's own action (a pick, a deck, a departure) finished a round or the deck building,
    /// and the reply it waits for shows the new rooms. It runs on that client's connection thread, holding the event's
    /// gate - which blocks only this event's members, never the registry loop, because the loop skips an event whose
    /// gate is taken (<see cref="PumpLimitedEventsPass"/>). Pairings the loop already handed to the thread pool are left
    /// to that start.
    /// </remarks>
    private bool StartLimitedMatches(LimitedEvent ev)
    {
        var started = false;
        foreach (var pairing in ev.Pairings.Where(p => p.Status == "pending" && !p.Starting).ToArray())
        {
            var attempt = OpenLimitedRoom(ev, PlanLimitedRoom(ev, pairing));
            CommitLimitedRoom(ev, pairing, attempt);
            started = true;
        }

        if (started)
            ev.AdvanceRound();
        return started;
    }

    /// <summary>Records every finished match and sends its players back to the event. Returns whether anything changed.</summary>
    private bool ObserveLimitedMatches(LimitedEvent ev)
    {
        var changed = false;
        foreach (var pairing in ev.Pairings.Where(p => p.Status == "playing").ToArray())
        {
            IReadOnlyList<int> winners = Array.Empty<int>();
            if (_rooms.TryGetValue(pairing.RoomId, out var room))
            {
                var (concluded, _, _) = room.ResolveOutcome();
                if (!concluded)
                    continue;
                (_, winners) = room.ResolveOutcomeStructure();
            }

            // A room that is gone (closed after a server fault) ends its match without a result.
            if (ev.Format.TwoHeadedGiant)
            {
                // Room seats 0-1 are the first team, 2-3 the second (CR 810.8a: a team wins or loses as one).
                var teams = winners.Select(seat => seat < MagicTwoHeadedGiant.PlayersPerTeam ? pairing.TeamA : pairing.TeamB).Distinct().ToArray();
                ev.RecordTeam(pairing, teams.Length == 1 ? teams[0] : null);
            }
            else
            {
                ev.Record(pairing, winners.Count == 1 ? pairing.Seats[winners[0]] : null);
            }

            foreach (var session in _sessions.Values.Where(session => session.LobbyId == pairing.RoomId))
                if (ev.SeatOfSession(session.Id) is not null)
                    session.LobbyId = ev.EventId;
            changed = true;
        }

        if (changed)
            ev.AdvanceRound();
        return changed;
    }
}
