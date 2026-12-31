// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using TCGEngine.Bots;
using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Server;

/// <summary>
/// Starting a Limited event's match rooms - and keeping that work off the registry's shared 25 ms loop (finding N4).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why off the loop.</b> Starting a match room runs the module's full closed-domain admission for every deck at the
/// table. The registry loop drives every room's bots and clocks; when it started an eight-seat draft's four rooms in
/// one tick, every other table on the server stood still until they were done. So the loop only <i>hands off</i> a
/// pending pairing: it marks it as starting (still <c>pending</c> on the wire), and a thread-pool task builds and
/// admits the room without the event's gate, then takes the gate for the short commit - registering the room, moving
/// the players into it, recording the pairing and telling the table.
/// </para>
/// <para>
/// <b>What the commit has to re-check</b>, because the event moved on while the room started: the event may have been
/// closed (the room is then dropped, as the event's other rooms are), and a player may have left the event or lost the
/// connection (that player leaves the new room, which plays on without them, CR 800.4a - the same as walking out of a
/// running match). Nothing else about a pairing changes once it is pending.
/// </para>
/// <para>
/// <b>Never waiting for a gate.</b> The loop takes an event's gate with <see cref="Monitor.TryEnter(object)"/> and skips
/// the event for this tick when a client's request holds it - that request may itself be starting rooms on its own
/// connection thread (<see cref="StartLimitedMatches"/>), which blocks that connection, not the loop.
/// </para>
/// </remarks>
public sealed partial class LobbyRegistry
{
    /// <summary>Room starts handed to the thread pool and not committed yet, by pairing.</summary>
    private readonly ConcurrentDictionary<LimitedPairing, Task> _limitedStarts = new(ReferenceEqualityComparer.Instance);

    /// <summary>Test seam: runs on the starting thread right before a handed-off room's admission.</summary>
    internal Action<LimitedEvent, LimitedPairing>? LimitedRoomStartProbe { get; set; }

    /// <summary>What a pairing's room is made of, read under the event's gate.</summary>
    private sealed record LimitedRoomPlan(string LobbyId, string HostId, LobbyView Configuration, IReadOnlyList<LimitedRoomSeat> Seats);

    /// <summary>One room seat: its event seat and deck, and the player's session (null: the bot policy plays it).</summary>
    private sealed record LimitedRoomSeat(int RoomSeat, int EventSeat, string DeckId, string DisplayName, string? SessionId);

    /// <summary>A built room, the players seated in it, and why it did not start (null when it did).</summary>
    private sealed record LimitedRoomAttempt(LimitedRoomPlan Plan, MatchRoom Room, IReadOnlyList<Session> Humans, string? Error);

    /// <summary>
    /// One loop pass over every event: departed players, automatic seats, finished matches, and the hand-off of new
    /// match rooms. Never blocks on an event's gate and never runs a room's admission.
    /// </summary>
    internal void PumpLimitedEventsPass() => RunLimitedPass(waitForGates: false);

    /// <summary>
    /// The pass itself. <paramref name="waitForGates"/> (the step pump only) waits for each event's gate instead of
    /// skipping a held one, so a hand-off the loop is making under that gate is registered before the step pump settles.
    /// </summary>
    private void RunLimitedPass(bool waitForGates)
    {
        foreach (var ev in _limitedEvents.Values)
        {
            if (waitForGates)
                Monitor.Enter(ev.Gate);
            else if (!Monitor.TryEnter(ev.Gate))
                continue;
            try
            {
                var changed = false;
                foreach (var seat in ev.Seats)
                {
                    if (seat.Replaced || seat.SessionId is not { } id || _sessions.ContainsKey(id))
                        continue;
                    // The player's connection is gone: before the start the seat empties, afterwards the bot policy plays it.
                    ev.Leave(id);
                    changed = true;
                }

                if (!ev.HasHumans)
                {
                    CloseLimitedEvent(ev);
                    continue;
                }

                changed |= ev.Advance();
                changed |= ObserveLimitedMatches(ev);
                ScheduleLimitedMatchStarts(ev);
                if (changed)
                    BroadcastLimited(ev);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // One broken event must not stop the pump for every room on the server.
                _limitedEvents.TryRemove(ev.EventId, out _);
                ServerFaultDiagnostics.Report(ServerFaultStage.RegistryBotPump, error);
            }
            finally
            {
                Monitor.Exit(ev.Gate);
            }
        }
    }

    /// <summary>Hands every pending pairing's room start to the thread pool; the caller holds <c>ev.Gate</c>.</summary>
    private void ScheduleLimitedMatchStarts(LimitedEvent ev)
    {
        foreach (var pairing in ev.Pairings.Where(p => p.Status == "pending" && !p.Starting).ToArray())
        {
            pairing.Starting = true;
            var plan = PlanLimitedRoom(ev, pairing);
            var start = new Task(() => StartLimitedMatchOffLoop(ev, pairing, plan));
            _limitedStarts[pairing] = start;
            start.Start(TaskScheduler.Default);
        }
    }

    /// <summary>Builds and admits one room without the event's gate, then commits it under the gate.</summary>
    private void StartLimitedMatchOffLoop(LimitedEvent ev, LimitedPairing pairing, LimitedRoomPlan plan)
    {
        try
        {
            LimitedRoomAttempt attempt;
            try
            {
                LimitedRoomStartProbe?.Invoke(ev, pairing);
                attempt = OpenLimitedRoom(ev, plan);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                attempt = new LimitedRoomAttempt(plan, null!, Array.Empty<Session>(), error.Message);
            }

            lock (ev.Gate)
            {
                pairing.Starting = false;
                // A closed event drops the room, as CloseLimitedEvent dropped the event's other rooms.
                if (!_limitedEvents.ContainsKey(ev.EventId))
                    return;
                CommitLimitedRoom(ev, pairing, attempt);
                ev.AdvanceRound();
                BroadcastLimited(ev);
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            ServerFaultDiagnostics.Report(ServerFaultStage.RegistryBotPump, error);
        }
        finally
        {
            _limitedStarts.TryRemove(pairing, out _);
        }
    }

    /// <summary>Waits until every handed-off room start has been committed (tests, tools and shutdown).</summary>
    internal void SettleLimitedMatchStarts()
    {
        while (_limitedStarts.Values.ToArray() is { Length: > 0 } running)
            Task.WaitAll(running);
    }

    /// <summary>Reads what a pairing's room needs from the event; the caller holds <c>ev.Gate</c>.</summary>
    private LimitedRoomPlan PlanLimitedRoom(LimitedEvent ev, LimitedPairing pairing)
    {
        var lobbyId = NewId("l");
        var seats = pairing.Seats;
        var configuration = new LobbyView
        {
            LobbyId = lobbyId,
            Name = ChatChannel.PublicName($"{ev.Name} {pairing.Round}", ev.Name),
            HostSessionId = $"limited:{ev.EventId}",
            // Two-Headed Giant's teams come from its format (CR 810); a Commander pod is a free-for-all (CR 903.2).
            Format = ev.Format.TwoHeadedGiant ? LobbyFormat.TwoVersusTwo
                : ev.Format.CommanderFromPool ? LobbyFormat.FreeForAll
                : LobbyFormat.Duel,
            GameFormat = ev.Format.Name,
            // CR 103.5: the London mulligan, the procedure of every sanctioned Limited match.
            MulliganRule = "london",
            MaxPlayers = seats.Count,
            StartingLife = ev.Format.MatchFormat.StartingLife,
            Private = true,
            AllowSpectators = true,
            ReplayLimit = ReplayLimit,
        };

        var roomSeats = seats.Select((eventSeat, roomSeat) =>
        {
            var seat = ev.Seats[eventSeat];
            return new LimitedRoomSeat(roomSeat, eventSeat, ev.DeckIdOf(eventSeat), seat.DisplayName, seat.PlaysAsBot ? null : seat.SessionId);
        }).ToArray();
        return new LimitedRoomPlan(lobbyId, configuration.HostSessionId, configuration, roomSeats);
    }

    /// <summary>Builds the room, seats its players and bots, and starts it - the admission runs here.</summary>
    private LimitedRoomAttempt OpenLimitedRoom(LimitedEvent ev, LimitedRoomPlan plan)
    {
        var room = new MatchRoom(plan.LobbyId, plan.Configuration, Pool, _idSource)
        {
            RegelnFuer = Spiele.RegelfabrikFuer("magic"),
            SpielPool = Spiele.PoolFuer("magic"),
            SpielId = "magic",
            // Read off the event's gate: safe only because an event's dealt cards no longer change once it is Playing,
            // the only phase that starts rooms (LimitedEvent.DealtDeck).
            UploadedDeckLookup = ev.DealtDeck,
            ReplayLimit = ReplayLimit,
            ReplayDirectory = ReplayDirectory,
            BotPace = BotPace,
        };

        var humans = new List<Session>();
        string? error = null;
        // In room seat order: a human takes the lowest free seat, which is always the one being filled.
        foreach (var seat in plan.Seats)
        {
            if (seat.SessionId is { } id && _sessions.TryGetValue(id, out var player) && player.Sink is { } sink)
            {
                if (room.TryJoin(player.Id, player.DisplayName, seat.DeckId, sink, out error))
                    humans.Add(player);
            }
            else
            {
                room.TrySetBot(seat.RoomSeat, seat.DisplayName, seat.DeckId, BotDifficulty, out error);
            }

            if (error is not null)
                break;
        }

        if (error is null && !room.TryStart(plan.HostId, out error))
            error ??= "The match room did not start.";
        return new LimitedRoomAttempt(plan, room, humans, error);
    }

    /// <summary>Puts a started room into play for its pairing, or records the pairing without a result; caller holds <c>ev.Gate</c>.</summary>
    private void CommitLimitedRoom(LimitedEvent ev, LimitedPairing pairing, LimitedRoomAttempt attempt)
    {
        if (attempt.Error is null)
        {
            _rooms[attempt.Plan.LobbyId] = attempt.Room;
            var seated = new List<Session>();
            foreach (var player in attempt.Humans)
            {
                if (ev.SeatOfSession(player.Id) is not null && player.LobbyId == ev.EventId)
                {
                    player.LobbyId = attempt.Plan.LobbyId;
                    seated.Add(player);
                }
                else
                    // The player left the event, or lost the connection, while the room was starting.
                    attempt.Room.Leave(player.Id);
            }

            CaptureReplayParticipants(attempt.Room);
            pairing.RoomId = attempt.Plan.LobbyId;
            pairing.Status = "playing";
            // The room's details first, so a client knows its seat before the first view (client hand-off).
            AnnounceLimitedMatchRoom(attempt.Room, seated);
            attempt.Room.BroadcastViews();
            return;
        }

        // Every deck was validated against its pool and every card was certified for this set and table, so a refusal
        // here is a server defect: the match is recorded without a result rather than blocking the event.
        ServerFaultDiagnostics.Report(ServerFaultStage.RegistryBotPump,
            new InvalidOperationException($"Limited match of event {ev.EventId} could not start: {attempt.Error}"));
        if (ev.Format.TwoHeadedGiant)
            ev.RecordTeam(pairing, null);
        else
            ev.Record(pairing, null);
    }
}
