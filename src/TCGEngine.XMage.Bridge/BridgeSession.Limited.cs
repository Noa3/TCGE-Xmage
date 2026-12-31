// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Server;
using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

// XMage's booster drafts and sealed events through the Limited messages of the own server (Protocol.Limited.cs), so
// the client's Limited screen drives them. One event per connection, the one this seat sits at. What the screen asks
// that XMage cannot do is refused in a sentence: see XmageLimitedEvent and the README.
//
// The course of an event is XMage's (TournamentController, DraftController, TableController):
//   roomCreateTournament + roomJoinTournament (each seat, a computer's by the owner) -> tournamentStart
//   START_TOURNAMENT -> tournamentJoin; START_DRAFT -> draftJoin; DRAFT_INIT/DRAFT_PICK -> draftSetBoosterLoaded,
//   sendDraftCardPick; CONSTRUCT -> deckSubmit on the tournament's table; START_GAME with a parent table -> the match
//   through the normal XmageGameRoom, its room hosted by "limited:<event>" so the client returns to the event after it.
public sealed partial class BridgeSession
{
    private LimitedRun? _event;

    /// <summary>The prefix of an event's match room host, which is how the client's Limited screen knows the room.</summary>
    private const string EventRoomHost = "limited:";

    private const string CollationNotice = "XMage opens the packs of this event with its own collation.";

    private sealed class LimitedRun
    {
        public required string EventId { get; init; }
        public required XmageGameMode Mode { get; init; }
        public required string SetCode { get; init; }
        public required string Name { get; init; }
        public required int Players { get; init; }
        public required bool Host { get; init; }
        public required string Timing { get; init; }
        public Guid TableId { get; set; }
        public Guid? TournamentId { get; set; }
        public Guid? DraftId { get; set; }
        public Dictionary<int, string> Bots { get; } = new();
        public XmageDraftView? Draft { get; set; }
        public XmageDraftPick? Pick { get; set; }
        public DateTime PickAt { get; set; }
        public HashSet<Guid> PickedIds { get; } = new();
        public bool ToldFinished { get; set; }
        public IReadOnlyList<XmagePrinting> Pool { get; set; } = Array.Empty<XmagePrinting>();
        public XmageTableMessage? Construct { get; set; }
        public IReadOnlyList<string>? Main { get; set; }
        public IReadOnlyDictionary<string, int>? Basics { get; set; }
        public Guid? MatchTable { get; set; }
        public IReadOnlyList<string>? MatchPlayers { get; set; }
        public XmageTournament? Last { get; set; }
        public string LastSent { get; set; } = string.Empty;
        public bool Polling { get; set; }
    }

    /// <summary>The messages of the sideboard step and of Limited events; false for any other.</summary>
    private async Task<bool> DispatchMoreAsync(ClientMessage message)
    {
        switch (message)
        {
            case SubmitSideboardMessage submit:
                await SubmitSideboardAsync(submit).ConfigureAwait(false);
                return true;
            case RequestLimitedCatalogMessage catalog:
                await SendAsync(Catalog(catalog.RequestId)).ConfigureAwait(false);
                return true;
            case ListLimitedEventsMessage list:
                await SendAsync(new LimitedEventListMessage { RequestId = list.RequestId, Events = ListEvents() }).ConfigureAwait(false);
                return true;
            case CreateLimitedEventMessage create:
                await CreateEventAsync(create).ConfigureAwait(false);
                return true;
            case JoinLimitedEventMessage join:
                await JoinEventAsync(join).ConfigureAwait(false);
                return true;
            case SetLimitedSeatBotMessage bot:
                await SetEventBotAsync(bot).ConfigureAwait(false);
                return true;
            case StartLimitedEventMessage start:
                await StartEventAsync(start).ConfigureAwait(false);
                return true;
            case MakeDraftPickMessage pick:
                await PickAsync(pick).ConfigureAwait(false);
                return true;
            case SubmitLimitedDeckMessage deck:
                await SubmitEventDeckAsync(deck).ConfigureAwait(false);
                return true;
            case RequestLimitedStateMessage state:
                await EventStateAsync(state).ConfigureAwait(false);
                return true;
            case LeaveLimitedEventMessage leave:
                await LeaveEventAsync(leave).ConfigureAwait(false);
                return true;
            default:
                return false;
        }
    }

    private void HookLimited(XmageGateway gateway)
    {
        gateway.SideboardRequested += OnSideboardRequested;
        gateway.TournamentStarted += OnTournamentStarted;
        gateway.DraftStarted += OnDraftStarted;
        gateway.DraftChanged += OnDraftChanged;
        gateway.ConstructRequested += OnConstruct;
        gateway.TournamentChanged += id => { if (_event is { } run && run.TournamentId == id) PushEvent(run); };
        gateway.DraftEnded += id => { if (_event is { } run && run.DraftId == id) PushEvent(run); };
        gateway.TournamentGameStarted += OnTournamentGame;
    }

    /// <summary>The event a tournament's match belongs to, or empty for a match of its own.</summary>
    private string EventIdOfMatch(Guid? parentTableId)
        => _event is { } run && parentTableId == run.TableId ? run.EventId : string.Empty;

    // ------------------------------------------------------------------ catalogue and list

    private IEnumerable<XmageGameMode> Offered()
        => Gateway().ServerState.TournamentModes.Where(mode => XmageLimitedEvent.Refusal(mode) is null && mode.Boosters > 0);

    private LimitedCatalogMessage Catalog(string requestId)
    {
        var formats = Offered().Select(mode => new LimitedFormatView
        {
            Name = mode.Name,
            DisplayName = mode.Name,
            Kind = XmageLimitedEvent.Kind(mode),
            MinPlayers = mode.MinPlayers,
            MaxPlayers = mode.MaxPlayers,
            PacksPerPlayer = mode.Boosters,
            PicksPerPass = mode.Draft ? 1 : 0,
            FirstPickSeconds = mode.Draft ? XmageLimitedEvent.FirstPickChoices : Array.Empty<int>(),
            MinimumDeckSize = XmageLimitedEvent.MinimumDeckSize,
            PlayersPerMatch = 2,
            StartingLife = 20,
        }).ToList();
        var names = formats.Select(format => format.Name).ToList();
        var index = XmageCardIndex.Shared;
        return new LimitedCatalogMessage
        {
            RequestId = requestId,
            Formats = formats,
            // Newest first, as XMage's own dialog lists them.
            Sets = index.Sets.Where(set => set.Boosters).Reverse().Select(set => new LimitedSetView
            {
                Code = set.Code, Name = set.Name, Offered = true, OfferedFormats = names,
            }).ToList(),
            CollationNotice = CollationNotice,
            DataVersion = index.Release,
        };
    }

    private IReadOnlyList<LimitedEventView> ListEvents()
        => Gateway().ListTables()
            .Where(table => table.Tournament && table.Limited)
            .Select(table => _event is { } run && run.TableId == table.Id ? EventView(run) : RowView(table))
            .ToList();

    /// <summary>Somebody else's event as the room's table row shows it.</summary>
    private static LimitedEventView RowView(XmageTable table) => new()
    {
        EventId = table.Id.ToString("N"),
        Name = table.Name,
        HostSeatName = table.ControllerName,
        Format = table.GameType,
        FormatDisplayName = table.GameType,
        SetCode = SetOf(table.DeckType),
        SetName = XmageCardIndex.Shared.Set(SetOf(table.DeckType))?.Name ?? string.Empty,
        Phase = XmageLimitedEvent.Phase(table.State),
        MaxPlayers = table.Seats.Count,
        MinimumDeckSize = XmageLimitedEvent.MinimumDeckSize,
        CollationNotice = CollationNotice,
        Seats = table.Seats.Select((seat, index) => new LimitedSeatView
        {
            Index = index, DisplayName = seat.PlayerName, Occupied = seat.PlayerName.Length > 0,
            IsBot = IsComputer(seat.PlayerType), Connected = seat.PlayerName.Length > 0,
        }).ToList(),
    };

    /// <summary>The set of a tournament row: its deck type is <c>Limited</c> and the booster info, <c>M20 M20 M20</c>.</summary>
    private static string SetOf(string deckType)
        => deckType.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(word => word != "Limited" && XmageCardIndex.Shared.Set(word) is not null) ?? string.Empty;

    private static bool IsComputer(string playerType)
        => playerType.Length > 0 && !playerType.Equals("HUMAN", StringComparison.OrdinalIgnoreCase);

    // ------------------------------------------------------------------ before the start

    private async Task CreateEventAsync(CreateLimitedEventMessage create)
    {
        if (_event is not null || _joined is not null)
        {
            await Reject(create.RequestId, "Leave the event or the table you are at before you open another one.").ConfigureAwait(false);
            return;
        }

        var mode = Gateway().ServerState.TournamentModes
            .FirstOrDefault(candidate => string.Equals(candidate.Name, create.Format, StringComparison.OrdinalIgnoreCase));
        if (mode is null)
        {
            await Reject(create.RequestId, $"This XMage server has no event format named \"{create.Format}\".").ConfigureAwait(false);
            return;
        }

        if (XmageLimitedEvent.Refusal(mode) is { } refused)
        {
            await Reject(create.RequestId, refused).ConfigureAwait(false);
            return;
        }

        if (XmageCardIndex.Shared.Set(create.SetCode) is not { Boosters: true } set)
        {
            await Reject(create.RequestId, $"XMage has no packs of the set \"{create.SetCode}\".").ConfigureAwait(false);
            return;
        }

        if (create.Private)
        {
            await Reject(create.RequestId, "An XMage event is listed for everybody on the server; a private event cannot be opened there.")
                .ConfigureAwait(false);
            return;
        }

        if (create.MaxPlayers < mode.MinPlayers || create.MaxPlayers > mode.MaxPlayers)
        {
            await Reject(create.RequestId, $"\"{mode.Name}\" on XMage seats {mode.MinPlayers} to {mode.MaxPlayers} players; "
                + "fill the seats you do not need with computer players.").ConfigureAwait(false);
            return;
        }

        var run = new LimitedRun
        {
            EventId = string.Empty, Mode = mode, SetCode = set.Code, Players = create.MaxPlayers, Host = true,
            Name = create.Name.Length > 0 ? create.Name : $"{_identity!.DisplayName}'s {mode.Name}",
            Timing = XmageLimitedEvent.Timing(create.PickSeconds),
        };
        if (OpenEventTable(run, out var refusal) is not { } table)
        {
            await Reject(create.RequestId, refusal!).ConfigureAwait(false);
            return;
        }

        _event = new LimitedRun
        {
            EventId = table.ToString("N"), Mode = run.Mode, SetCode = run.SetCode, Players = run.Players, Host = true,
            Name = run.Name, Timing = run.Timing, TableId = table,
        };
        await SendAsync(StateOf(_event, create.RequestId)).ConfigureAwait(false);
    }

    /// <summary>A tournament table with the run's seat types, and the host in its first seat.</summary>
    private Guid? OpenEventTable(LimitedRun run, out string? refusal)
    {
        var types = Enumerable.Range(0, run.Players)
            .Select(seat => run.Bots.TryGetValue(seat, out var bot) ? bot : "HUMAN").ToList();
        var gateway = Gateway();
        XmageTable table;
        try
        {
            table = gateway.CreateTournament(XmageLimitedEvent.Options(run.Name, run.Mode, run.SetCode, types, run.Timing));
        }
        catch (XmageRejectException error)
        {
            refusal = error.ServerMessage is { Length: > 0 } words ? words : "XMage did not open the event.";
            return null;
        }

        if (!gateway.JoinTournamentTable(table.Id, _identity!.DisplayName, "HUMAN", 1, null, string.Empty, out refusal))
        {
            gateway.TryLeaveTable(table.Id);
            return null;
        }

        return table.Id;
    }

    private async Task JoinEventAsync(JoinLimitedEventMessage join)
    {
        if (_event is not null || _joined is not null)
        {
            await Reject(join.RequestId, "Leave the event or the table you are at before you join another one.").ConfigureAwait(false);
            return;
        }

        var gateway = Gateway();
        var table = Guid.TryParse(join.EventId, out var id) ? gateway.ListTables().FirstOrDefault(row => row.Id == id) : null;
        if (table is null || !table.Tournament)
        {
            await Reject(join.RequestId, "That event is not open on the XMage server any more.").ConfigureAwait(false);
            return;
        }

        var mode = gateway.ServerState.TournamentModes.FirstOrDefault(candidate => candidate.Name == table.GameType);
        if (mode is null || XmageLimitedEvent.Refusal(mode) is { } refused)
        {
            await Reject(join.RequestId, mode is null ? $"\"{table.GameType}\" is no event this screen can show."
                : XmageLimitedEvent.Refusal(mode)!).ConfigureAwait(false);
            return;
        }

        if (!gateway.JoinTournamentTable(table.Id, _identity!.DisplayName, "HUMAN", 1, null, string.Empty, out var refusal))
        {
            await Reject(join.RequestId, refusal!).ConfigureAwait(false);
            return;
        }

        _event = new LimitedRun
        {
            EventId = table.Id.ToString("N"), Mode = mode, SetCode = SetOf(table.DeckType), Players = table.Seats.Count,
            Host = false, Name = table.Name, Timing = string.Empty, TableId = table.Id,
        };
        await SendAsync(StateOf(_event, join.RequestId)).ConfigureAwait(false);
    }

    /// <summary>
    /// A computer seat on or off. XMage types every seat when the table is opened, so the bridge opens the table again
    /// with the new types while the host sits alone; the event keeps its id. With another person seated it is refused.
    /// </summary>
    private async Task SetEventBotAsync(SetLimitedSeatBotMessage bot)
    {
        if (await MyEventAsync(bot.EventId, bot.RequestId).ConfigureAwait(false) is not { } run) return;
        if (!run.Host || run.TournamentId is not null)
        {
            await Reject(bot.RequestId, "Only the event's host chooses computer seats, and only before the start.").ConfigureAwait(false);
            return;
        }

        if (bot.Seat <= 0 || bot.Seat >= run.Players)
        {
            await Reject(bot.RequestId, "There is no such seat to give to a computer player.").ConfigureAwait(false);
            return;
        }

        var row = Gateway().ReadTable(run.TableId);
        if (row.Seats.Skip(1).Any(seat => seat.PlayerName.Length > 0 && !IsComputer(seat.PlayerType)))
        {
            await Reject(bot.RequestId, "XMage fixes which seats are for computer players when the event is opened; "
                + "with another player seated, they can no longer change.").ConfigureAwait(false);
            return;
        }

        if (bot.IsBot)
        {
            if (ComputerFor(run.Mode) is not { } type)
            {
                await Reject(bot.RequestId, "This XMage server has no computer player that plays a sealed deck; "
                    + "fill the seats with people.").ConfigureAwait(false);
                return;
            }

            run.Bots[bot.Seat] = type;
        }
        else
        {
            run.Bots.Remove(bot.Seat);
        }

        Gateway().TryLeaveTable(run.TableId);
        if (OpenEventTable(run, out var refusal) is not { } table)
        {
            _event = null;
            await Reject(bot.RequestId, $"The event closed: XMage did not open it again with the new seats. {refusal}").ConfigureAwait(false);
            return;
        }

        run.TableId = table;
        await SendAsync(StateOf(run, bot.RequestId)).ConfigureAwait(false);
    }

    /// <summary>
    /// The computer for a seat: XMage's game AI where the server has one (it drafts and plays), else in a draft the
    /// draft bot, which drafts and then loses its matches without playing (<c>PlayerType.isWorkablePlayer</c>).
    /// </summary>
    private string? ComputerFor(XmageGameMode mode) => _aiType ?? (mode.Draft ? "COMPUTER_DRAFT_BOT" : null);

    private async Task StartEventAsync(StartLimitedEventMessage start)
    {
        if (await MyEventAsync(start.EventId, start.RequestId).ConfigureAwait(false) is not { } run) return;
        if (!run.Host)
        {
            await Reject(start.RequestId, "Only the event's host starts it.").ConfigureAwait(false);
            return;
        }

        var gateway = Gateway();
        var draftBots = run.Bots.Count(pair => pair.Value == "COMPUTER_DRAFT_BOT");
        foreach (var (seat, type) in run.Bots.OrderBy(pair => pair.Key).ToList())
        {
            if (!gateway.JoinTournamentTable(run.TableId, $"Computer {seat + 1}", type, _config.AiSkill, null, string.Empty, out var why))
            {
                await Reject(start.RequestId, $"XMage did not seat Computer {seat + 1}: {why}").ConfigureAwait(false);
                return;
            }

            run.Bots.Remove(seat);
        }

        if (!gateway.StartTournament(run.TableId, out var refusal))
        {
            await Reject(start.RequestId, refusal!).ConfigureAwait(false);
            return;
        }

        await SendAsync(StateOf(run, start.RequestId)).ConfigureAwait(false);
        // XMage's draft bot only drafts (PlayerType.isWorkablePlayer): it is eliminated before the first round, and an
        // event whose other seats are all draft bots ends after deck building without a match (TournamentImpl).
        if (draftBots > 0 && draftBots == run.Players - 1)
            _ = SendAsync(new ErrorMessage { Reason = "The other seats are XMage's draft bots, which only draft: after the deck building XMage ends the "
                + "event without a match, and you win it." });
        else if (draftBots > 0)
            _ = SendAsync(new ErrorMessage { Reason = "XMage's draft bots only draft: after the deck building they lose their matches without playing." });
    }

    // ------------------------------------------------------------------ the course of the event

    private void OnTournamentStarted(Guid tournamentId, XmageTableMessage message)
    {
        if (_event is not { } run || message.CurrentTableId != run.TableId) return;
        run.TournamentId = tournamentId;
        _ = Task.Run(() =>
        {
            try
            {
                Gateway().JoinTournament(tournamentId);
            }
            catch (XmageException error)
            {
                _ = SendAsync(new ErrorMessage { Reason = $"XMage did not take this seat into the event: {error.Message}" });
            }

            PushEvent(run);
            _ = PollEventAsync(run);
        });
    }

    private void OnDraftStarted(Guid draftId, XmageTableMessage message)
    {
        if (_event is not { } run || message.CurrentTableId != run.TableId) return;
        run.DraftId = draftId;
        _ = Task.Run(() =>
        {
            try
            {
                Gateway().JoinDraft(draftId);
            }
            catch (XmageException error)
            {
                _ = SendAsync(new ErrorMessage { Reason = $"XMage did not take this seat into the draft: {error.Message}" });
            }
        });
    }

    private void OnDraftChanged(Guid draftId, XmageDraftMessage message, string method)
    {
        if (_event is not { } run || run.DraftId != draftId) return;
        if (message.Draft is { } draft) run.Draft = draft;
        if (message.Pick is { } pick)
        {
            if (pick.Picks.Count > 0) run.Pool = pick.Picks;
            // XMage sends a pack again every two seconds until it hears that it arrived, and a copy can come after the
            // pick: a pack that still holds a card this seat picked is that copy, and picking from it is "an outdated
            // pick" XMage ignores. The pick position is no test: DRAFT_UPDATE moves it before the seat has picked.
            var stale = pick.Booster.Any(card => run.PickedIds.Contains(card.Id));
            if (stale) BridgeTrace.Note("draft: a pack already picked from, again");
            if (method != "DRAFT_UPDATE" && pick.Booster.Count > 0)
            {
                // A copy of the pack in front of the seat keeps the first one: its timeout is the time left at the copy.
                if (!stale && run.Pick?.Booster.Select(card => card.Id).SequenceEqual(pick.Booster.Select(card => card.Id)) != true)
                {
                    run.Pick = pick;
                    run.PickAt = DateTime.UtcNow;
                }

                // Confirmed every time, also a copy: an unconfirmed pack is sent again until its time runs out.
                _ = Task.Run(() =>
                {
                    try
                    {
                        Gateway().BoosterLoaded(draftId);
                    }
                    catch (XmageException)
                    {
                        // XMage sends the pack once more.
                    }
                });
            }
        }

        PushEvent(run);
    }

    private void OnConstruct(Guid tableId, XmageTableMessage message)
    {
        if (_event is not { } run || tableId != run.TableId) return;
        run.Construct = message;
        run.Pick = null;
        if (message.Deck is { } deck) run.Pool = deck.Main.Concat(deck.Sideboard).ToList();
        run.Main = null;
        run.Basics = null;
        PushEvent(run);
    }

    private void OnTournamentGame(Guid gameId, Guid playerId, Guid tableId, Guid parentTableId)
    {
        if (_event is not { } run || parentTableId != run.TableId) return;
        if (_game is { IsOver: false } running && running.LobbyId == tableId.ToString("N")) return;
        if (run.MatchTable != tableId) run.MatchPlayers = null;
        run.MatchTable = tableId;
        _joined = tableId;
        if (_betweenGames == tableId) _betweenGames = null;
        _ = Task.Run(async () =>
        {
            // The pairing's seats, before the room is shown: the tournament lists the match from its first game on.
            if (run.MatchPlayers is null && run.TournamentId is { } tournament)
            {
                try
                {
                    run.Last = Gateway().ReadTournament(tournament);
                }
                catch (Exception error) when (error is XmageException or XmageProtocolException)
                {
                    // The room shows this seat alone until the next look.
                }

                if (run.Last?.Games.LastOrDefault(game => game.TableId == tableId) is { } listed)
                    run.MatchPlayers = listed.Players.Split(" - ", StringSplitOptions.TrimEntries);
            }

            await JoinStartedGameAsync(gameId, playerId, tableId).ConfigureAwait(false);
        });
    }

    /// <summary>The room of this seat's running event match, hosted by the event so the client goes back to it.</summary>
    private LobbyView? EventRoom()
    {
        if (_event is not { MatchTable: { } match } run || _joined != match) return null;
        var players = run.MatchPlayers
            ?? run.Last?.Games.LastOrDefault(game => game.TableId == match)?.Players.Split(" - ", StringSplitOptions.TrimEntries)
            ?? new[] { _identity!.DisplayName };
        return new LobbyView
        {
            LobbyId = match.ToString("N"),
            Name = run.Name,
            GameId = XmageTableMap.MagicGameId,
            GameFormat = "limited",
            Started = true,
            HostSessionId = EventRoomHost + run.EventId,
            MaxPlayers = 2,
            RequiresDeckAssignments = false,
            Seats = players.Select((name, index) => new SeatView
            {
                Index = index, DisplayName = name, Occupied = true, Connected = true, Ready = true,
                SessionId = name == _identity!.DisplayName ? _identity.SessionId : null,
            }).ToList(),
        };
    }

    // ------------------------------------------------------------------ picks and the deck

    private async Task PickAsync(MakeDraftPickMessage pick)
    {
        if (await MyEventAsync(pick.EventId, pick.RequestId).ConfigureAwait(false) is not { } run) return;
        if (run is not { DraftId: { } draftId, Pick: { Booster.Count: > 0 } pack })
        {
            await Reject(pick.RequestId, "There is no pack in front of you right now.").ConfigureAwait(false);
            return;
        }

        if (pick.CardIds.Count != 1 || pack.Booster.FirstOrDefault(card => card.Id.ToString("N") == pick.CardIds[0]) is not { } card)
        {
            await Reject(pick.RequestId, "Pick one card of the pack in front of you.").ConfigureAwait(false);
            return;
        }

        var answer = Gateway().Pick(draftId, card.Id);
        if (answer is null)
        {
            await Reject(pick.RequestId, "XMage did not take the pick; the time for it may have run out.").ConfigureAwait(false);
            return;
        }

        BridgeTrace.Note($"draft: picked {card.SetCode} {card.CardNumber} at {run.Draft?.BoosterNum}/{run.Draft?.CardNum}");
        run.PickedIds.Add(card.Id);
        run.Pool = answer.Picks;
        if (ReferenceEquals(run.Pick, pack)) run.Pick = null;
        await SendAsync(StateOf(run, pick.RequestId)).ConfigureAwait(false);
    }

    private async Task SubmitEventDeckAsync(SubmitLimitedDeckMessage submit)
    {
        if (await MyEventAsync(submit.EventId, submit.RequestId).ConfigureAwait(false) is not { } run) return;
        if (run.Construct is null || run.Main is not null)
        {
            await Reject(submit.RequestId, run.Main is not null ? "Your deck for this event is already in." : "The event is not building decks now.")
                .ConfigureAwait(false);
            return;
        }

        if (submit.Commanders.Count > 0)
        {
            await Reject(submit.RequestId, "An XMage Limited event plays without a commander.").ConfigureAwait(false);
            return;
        }

        var cards = run.Pool.Select(card => (card.Id.ToString("N"), card)).ToList();
        var deck = DeckOf(run.Construct.Deck?.Name is { Length: > 0 } named ? named : run.Name, cards, submit.MainDeck,
            submit.BasicLands, basicsAllowed: true, out var error);
        if (deck is null)
        {
            await Reject(submit.RequestId, error!).ConfigureAwait(false);
            return;
        }

        if (!Gateway().SubmitDeck(run.TableId, deck, out var refusal))
        {
            await Reject(submit.RequestId, refusal!).ConfigureAwait(false);
            return;
        }

        run.Main = submit.MainDeck;
        run.Basics = submit.BasicLands;
        await SendAsync(StateOf(run, submit.RequestId)).ConfigureAwait(false);
    }

    private async Task EventStateAsync(RequestLimitedStateMessage request)
    {
        if (await MyEventAsync(request.EventId, request.RequestId).ConfigureAwait(false) is not { } run) return;
        // Back from a match that is over: the seat is the event's again.
        if (run.MatchTable is { } match && _joined == match && _game is not { IsOver: false })
        {
            LeaveChatFor(match.ToString("N"));
            _game = null;
            Gateway().AttachGameSink(null);
            _joined = null;
        }

        await SendAsync(StateOf(run, request.RequestId)).ConfigureAwait(false);
    }

    /// <summary>
    /// Leaves with XMage's own calls: before the start the seat is given up (the host's leaving closes the table, as in
    /// XMage's client); after it <c>tournamentQuit</c>, which gives a drafting seat to a draft bot and ends this
    /// seat's running match, and touches no other table.
    /// </summary>
    private async Task LeaveEventAsync(LeaveLimitedEventMessage leave)
    {
        if (await MyEventAsync(leave.EventId, leave.RequestId).ConfigureAwait(false) is not { } run) return;
        _event = null;
        var gateway = Gateway();
        if (run.TournamentId is { } tournament)
        {
            try
            {
                gateway.QuitTournament(tournament);
            }
            catch (XmageException)
            {
                // A finished event has nothing to leave.
            }
        }
        else
        {
            gateway.TryLeaveTable(run.TableId);
        }

        if (run.MatchTable is { } match && _joined == match)
        {
            _game = null;
            gateway.AttachGameSink(null);
            _joined = null;
        }

        await SendAsync(new LimitedEventListMessage { RequestId = leave.RequestId, Events = ListEvents() }).ConfigureAwait(false);
    }

    private async Task<LimitedRun?> MyEventAsync(string eventId, string requestId)
    {
        if (_event is { } run && run.EventId == eventId) return run;
        await Reject(requestId, "You are not at that event.").ConfigureAwait(false);
        return null;
    }

    // ------------------------------------------------------------------ the state the screen shows

    /// <summary>Pushes the event's state when it changed since the last push.</summary>
    private void PushEvent(LimitedRun run)
    {
        if (!ReferenceEquals(_event, run)) return;
        _ = Task.Run(async () =>
        {
            try
            {
                var state = StateOf(run, string.Empty);
                if (state.Event.Phase == "finished" && !run.ToldFinished)
                {
                    run.ToldFinished = true;
                    _ = SendAsync(new ErrorMessage { Reason = "The event is over; its final standings are on the event screen." });
                }

                var text = JsonSerializer.Serialize(state.Event) + JsonSerializer.Serialize(state.You! with { PickSecondsLeft = 0 });
                lock (run)
                {
                    if (text == run.LastSent) return;
                    run.LastSent = text;
                }

                await SendAsync(state).ConfigureAwait(false);
            }
            catch (XmageException)
            {
                // The next push or the poll tries again.
            }
        });
    }

    /// <summary>
    /// Looks at the tournament every two seconds, as XMage's own client does (<c>UpdateTournamentTask</c>): rounds,
    /// pairings and results come with no push of their own.
    /// </summary>
    private async Task PollEventAsync(LimitedRun run)
    {
        if (run.Polling) return;
        run.Polling = true;
        try
        {
            while (ReferenceEquals(_event, run) && !_closing.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), _closing.Token).ConfigureAwait(false);
                PushEvent(run);
                if (run.Last is { } last && XmageLimitedEvent.Phase(last.State) == "finished") return;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private LimitedEventStateMessage StateOf(LimitedRun run, string requestId)
    {
        if (run.TournamentId is { } tournament)
        {
            try
            {
                run.Last = Gateway().ReadTournament(tournament);
            }
            catch (Exception error) when (error is XmageRejectException or XmageProtocolException)
            {
                // Removed after its end: the last view stays.
            }
        }

        var view = EventView(run);
        var me = view.Seats.FirstOrDefault(seat => seat.DisplayName == _identity!.DisplayName)?.Index ?? 0;
        var pack = run.Pick is { Picking: true } pick ? pick.Booster : Array.Empty<XmagePrinting>();
        return new LimitedEventStateMessage
        {
            RequestId = requestId,
            Event = view,
            You = new LimitedSeatPrivateView
            {
                Seat = me,
                Pack = pack.Select(card => CardView(card.Id.ToString("N"), card)).ToList(),
                PicksRequired = pack.Count > 0 ? 1 : 0,
                PickNumber = run.Draft?.CardNum ?? 0,
                PickSecondsLeft = pack.Count > 0 && run.Pick!.Timeout > 0
                    ? Math.Max(0, run.Pick.Timeout - (int)(DateTime.UtcNow - run.PickAt).TotalSeconds)
                    : -1,
                Pool = run.Pool.Select(card => CardView(card.Id.ToString("N"), card)).ToList(),
                MainDeck = run.Main,
                BasicLands = run.Basics,
                CurrentRoomId = run.MatchTable is { } match && _joined == match && _game is { IsOver: false }
                    ? match.ToString("N")
                    : string.Empty,
            },
        };
    }

    private LimitedEventView EventView(LimitedRun run)
    {
        var tournament = run.Last;
        var phase = tournament is not null ? XmageLimitedEvent.Phase(tournament.State) : "lobby";
        if (phase == "lobby" && run.TournamentId is not null) phase = run.Mode.Draft ? "drafting" : "building";
        if (run.Construct is not null && phase is "lobby" or "drafting") phase = "building";
        IReadOnlyList<LimitedSeatView> seats;
        if (tournament is { Players.Count: > 0 })
        {
            seats = tournament.Players.Select((player, index) => new LimitedSeatView
            {
                Index = index, DisplayName = player.Name, Occupied = true, Connected = !XmageLimitedEvent.Gone(player),
                IsBot = player.Name.StartsWith("Computer ", StringComparison.Ordinal),
                Out = XmageLimitedEvent.Out(player),
                DeckSubmitted = phase == "building" && !player.State.StartsWith("Constructing", StringComparison.Ordinal),
            }).ToList();
        }
        else
        {
            var row = Gateway().ReadTable(run.TableId);
            seats = row.Seats.Select((seat, index) => new LimitedSeatView
            {
                Index = index,
                DisplayName = seat.PlayerName.Length > 0 ? seat.PlayerName
                    : run.Bots.ContainsKey(index) ? $"Computer {index + 1}" : string.Empty,
                Occupied = seat.PlayerName.Length > 0 || run.Bots.ContainsKey(index),
                Connected = seat.PlayerName.Length > 0 || run.Bots.ContainsKey(index),
                IsBot = IsComputer(seat.PlayerType) || run.Bots.ContainsKey(index),
            }).ToList();
        }

        int SeatOf(string name) => seats.FirstOrDefault(seat => seat.DisplayName == name)?.Index ?? -1;
        var matches = (tournament?.Games ?? Array.Empty<XmageTournamentGame>())
            .GroupBy(game => (game.Round, game.TableId))
            .Select(match =>
            {
                var names = match.Last().Players.Split(" - ", StringSplitOptions.TrimEntries);
                return new LimitedMatchView
                {
                    Round = match.Key.Round,
                    SeatA = SeatOf(names.ElementAtOrDefault(0) ?? string.Empty),
                    SeatB = SeatOf(names.ElementAtOrDefault(1) ?? string.Empty),
                    Seats = names.Select(SeatOf).ToList(),
                    Status = match.Any(game => game.State.StartsWith("Dueling", StringComparison.Ordinal)) ? "playing" : "finished",
                    RoomId = match.Key.TableId is { } table && table == run.MatchTable ? table.ToString("N") : string.Empty,
                };
            }).ToList();
        var standings = (tournament?.Players ?? Array.Empty<XmageTournamentPlayer>()).Select((player, index) =>
        {
            var (wins, losses, draws) = XmageLimitedEvent.Results(player.Results);
            return new LimitedStandingView { Seat = index, Wins = wins, Losses = losses, Draws = draws, Points = player.Points };
        }).ToList();
        return new LimitedEventView
        {
            EventId = run.EventId,
            Name = run.Name,
            HostSeatName = seats.FirstOrDefault()?.DisplayName ?? string.Empty,
            Format = run.Mode.Name,
            FormatDisplayName = run.Mode.Name,
            SetCode = run.SetCode,
            SetName = XmageCardIndex.Shared.Set(run.SetCode)?.Name ?? string.Empty,
            Phase = phase,
            MaxPlayers = run.Players,
            PickSeconds = run.Timing.Length > 0 ? XmageLimitedEvent.FirstPickSeconds(run.Timing) : 0,
            MinimumDeckSize = XmageLimitedEvent.MinimumDeckSize,
            CollationNotice = CollationNotice,
            Seats = seats,
            DraftRound = run.Draft?.BoosterNum ?? 0,
            // BoosterDraft passes the first and third pack to the left, the second to the right.
            PassDirection = run.Draft is { BoosterNum: > 0 } draft ? (draft.BoosterNum % 2 == 1 ? "left" : "right") : string.Empty,
            PicksPerPass = run.Mode.Draft ? 1 : 0,
            MatchRound = matches.Count > 0 ? matches.Max(match => match.Round) : 0,
            // Half of the players go in every elimination round, which makes as many rounds as Swiss plays.
            MatchRounds = XmageLimitedEvent.SwissRounds(run.Players),
            Matches = matches,
            Standings = standings,
        };
    }
}
