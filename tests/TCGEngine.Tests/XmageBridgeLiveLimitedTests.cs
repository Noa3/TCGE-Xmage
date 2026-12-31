// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Server;
using TCGEngine.XMage.Bridge;
using Xunit.Abstractions;

namespace TCGEngine.Tests;

/// <summary>
/// The live gates of the sideboard step and of Limited events, against an XMage server with a game AI
/// (<c>XMAGE_LIVE_AI_SERVER=host:port</c>, never a public server: an event opens tables everybody sees). Each run opens
/// its own tables under fresh guest names and leaves them with XMage's own calls.
/// </summary>
public sealed class XmageBridgeLiveLimitedTests
{
    private readonly ITestOutputHelper _output;

    public XmageBridgeLiveLimitedTests(ITestOutputHelper output) => _output = output;

    private const string SideboardDeck = """
        #name Live Sideboard Deck
        4 Lightning Bolt (LEA) 161
        56 Mountain (AKH) 264
        SB: 4 Forest (AKH) 254
        """;

    private const string GuestDeck = """
        #name Live Guest Deck
        4 Llanowar Elves (M19) 314
        56 Forest (AKH) 267
        """;

    private static (string Host, int Port) Endpoint()
    {
        var endpoint = Environment.GetEnvironmentVariable(XmageLiveAiFactAttribute.ServerVariable)!;
        if (!BridgeConfig.TryEndpoint(endpoint, out var host, out var port))
            throw new ArgumentException($"{XmageLiveAiFactAttribute.ServerVariable} reads host:port, got '{endpoint}'");
        if (host.Contains("xmage.today", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("the Limited gates never run against a public server");
        return (host, port);
    }

    private static Task<BridgeHost> StartBridgeAsync(bool ignoreGameAi = false)
    {
        var (host, port) = Endpoint();
        return BridgeHost.StartAsync(new BridgeConfig
        {
            XmageHost = host, XmagePort = port, Port = 0, QuietLogs = true,
            JoinConfirmationWindow = TimeSpan.FromSeconds(12), RefusalNoticeWindow = TimeSpan.FromSeconds(2),
            GameStartWindow = TimeSpan.FromSeconds(30), BotSeatConfirmationWindow = TimeSpan.FromSeconds(10),
            // XMage drops a user whose session has not pinged for a while (UserManagerImpl.checkExpired), and an
            // event lasts minutes without a game call.
            KeepAliveInterval = TimeSpan.FromSeconds(15),
            IgnoreGameAi = ignoreGameAi,
        });
    }

    private static string Name(string prefix)
        => prefix + new string(Guid.NewGuid().ToString("N").Take(4).Select(c => (char)('a' + (c <= '9' ? c - '0' : c - 'a' + 10))).ToArray());

    [XmageLiveAiFact]
    public async Task BestOfThreeBetweenTwoGuestsSideboardsACardIntoTheNextGame()
    {
        await using var bridge = await StartBridgeAsync();
        await using var host = await Player.SignInAsync(bridge, Name("sbhost"), "host", _output);
        await using var guest = await Player.SignInAsync(bridge, Name("sbgst"), "guest", _output);
        var id = (await host.AnswerAsync<LobbyStateMessage>(new CreateLobbyMessage
        {
            Name = $"TCG sideboard {DateTime.UtcNow:HHmmss}", Format = LobbyFormat.FreeForAll,
            GameFormat = "Constructed - Freeform Unlimited", MaxPlayers = 2, WinsNeeded = 2,
        }, "create")).Lobby.LobbyId;
        try
        {
            var hostDeck = await host.ImportAsync(SideboardDeck, id);
            await host.AnswerAsync<LobbyStateMessage>(new ChooseDeckMessage { LobbyId = id, DeckId = hostDeck }, "sit");
            var guestDeck = await guest.ImportAsync(GuestDeck, string.Empty);
            await guest.AnswerAsync<LobbyStateMessage>(new JoinLobbyMessage { LobbyId = id, DeckId = guestDeck }, "join");
            await host.Client.SendAsync(new StartMatchMessage { LobbyId = id }, "start");

            // Game 1: the host concedes. Both seats are asked for their decks.
            var steps = await Task.WhenAll(host.ConcedeThenSideboardAsync(), guest.PlayThenSideboardAsync());
            var hostStep = steps[0];
            Assert.Equal(64, hostStep.Cards.Count);
            Assert.Equal(60, hostStep.MainDeck.Count);
            Assert.InRange(hostStep.SecondsLeft, 60, 180);
            _output.WriteLine($"game 1 over; the host's step: {hostStep.Cards.Count} cards, {hostStep.SecondsLeft} s");
            var forest = hostStep.Cards.First(card => card.Name == "Forest").CardId;
            var mountain = hostStep.Cards.First(card => card.Name == "Mountain" && hostStep.MainDeck.Contains(card.CardId)).CardId;
            var changed = hostStep.MainDeck.Where(card => card != mountain).Append(forest).ToList();
            var done = await host.AnswerAsync<SideboardMessage>(new SubmitSideboardMessage { LobbyId = id, MainDeck = changed }, "side-1");
            Assert.True(done.Submitted);
            await guest.AnswerAsync<LobbyStateMessage>(new RematchMessage { LobbyId = id }, "again-1");

            // Game 2: the guest concedes, and XMage's next step shows the deck the host played game 2 with.
            steps = await Task.WhenAll(host.PlayThenSideboardAsync(), guest.ConcedeThenSideboardAsync());
            var third = steps[0];
            var names = third.MainDeck.Select(card => third.Cards.First(known => known.CardId == card).Name).ToList();
            _output.WriteLine($"game 2 over; the host's deck now: {names.Count(name => name == "Forest")} Forest, "
                + $"{names.Count(name => name == "Mountain")} Mountain, {names.Count(name => name == "Lightning Bolt")} Lightning Bolt");
            Assert.Equal(1, names.Count(name => name == "Forest"));
            Assert.Equal(55, names.Count(name => name == "Mountain"));

            // Game 3: both keep their decks with the rematch button, the host concedes, the match is over.
            await host.AnswerAsync<LobbyStateMessage>(new RematchMessage { LobbyId = id }, "again-2");
            await guest.AnswerAsync<LobbyStateMessage>(new RematchMessage { LobbyId = id }, "again-3");
            await Task.WhenAll(host.ConcedeAsync(), guest.PlayUntilOverAsync());
        }
        finally
        {
            await host.TryLeaveAsync(id);
            await guest.TryLeaveAsync(id);
        }
    }

    [XmageLiveAiFact]
    public async Task ABoosterDraftWithXmagesComputersGoesThroughEveryPickIntoTheFirstMatchAndBack()
        => await EventAsync("Booster Draft Elimination", players: 4);

    [XmageLiveAiFact]
    public async Task ASealedEventWithXmagesComputerGoesIntoTheFirstMatchAndBack()
        => await EventAsync("Sealed Elimination", players: 2);

    /// <summary>The bridge reads the server as one without a game AI, so the other seats are XMage's draft bots.</summary>
    [XmageLiveAiFact]
    public async Task ADraftWithDraftBotsOnlyEndsAfterTheDeckAndSaysSo()
        => await EventAsync("Booster Draft Elimination", players: 4, draftBotsOnly: true);

    private async Task EventAsync(string format, int players, bool draftBotsOnly = false)
    {
        await using var bridge = await StartBridgeAsync(draftBotsOnly);
        await using var host = await Player.SignInAsync(bridge, Name("evhost"), "host", _output);
        var catalog = await host.AnswerAsync<LimitedCatalogMessage>(new RequestLimitedCatalogMessage(), "catalog");
        Assert.Contains(catalog.Formats, known => known.Name == format);
        var created = await host.AnswerAsync<LimitedEventStateMessage>(new CreateLimitedEventMessage
        {
            Name = $"TCG {format} {DateTime.UtcNow:HHmmss}", Format = format, SetCode = "M20", MaxPlayers = players, PickSeconds = 150,
        }, "create");
        var id = created.Event.EventId;
        try
        {
            for (var seat = 1; seat < players; seat++)
                await host.AnswerAsync<LimitedEventStateMessage>(new SetLimitedSeatBotMessage { EventId = id, Seat = seat, IsBot = true }, $"bot-{seat}");
            var started = DateTime.UtcNow;
            await host.AnswerAsync<LimitedEventStateMessage>(new StartLimitedEventMessage { EventId = id }, "start");

            // Every pick, then the deck: the first 23 cards of the pool and 17 basic lands.
            var picks = 0;
            LimitedEventStateMessage state;
            LimitedEventStateMessage? known = null;
            while (true)
            {
                // The answer to a pick can already show the next pack: the bots pick at once, and the push of that pack
                // may have gone by while the pick was waiting for its answer.
                state = known ?? (LimitedEventStateMessage)await host.UntilAsync(message => message is LimitedEventStateMessage { RequestId.Length: 0 } pushed
                    && (pushed.You!.Pack.Count > 0 || pushed.Event.Phase == "building"), TimeSpan.FromMinutes(4));
                known = null;
                if (state.Event.Phase == "building" && state.You!.Pool.Count > 0) break;
                if (state.You!.Pack.Count == 0) continue;
                try
                {
                    var answer = await host.AnswerAsync<LimitedEventStateMessage>(new MakeDraftPickMessage
                    {
                        EventId = id, CardIds = new[] { state.You.Pack[0].CardId },
                    }, $"pick-{picks + 1}");
                    picks++;
                    if (answer.You!.Pack.Count > 0 || answer.Event.Phase == "building") known = answer;
                }
                catch (Xunit.Sdk.XunitException error) when (error.Message.Contains("refused", StringComparison.Ordinal))
                {
                    // A state pushed before the last pick was answered still showed the old pack.
                }
            }

            _output.WriteLine($"{format}: {picks} picks, pool {state.You!.Pool.Count} cards after {(DateTime.UtcNow - started).TotalSeconds:0} s; "
                + $"first {state.You.Pool[0].Name} ({state.You.Pool[0].SetCode} {state.You.Pool[0].CollectorNumber}, {state.You.Pool[0].Rarity})");
            if (format.StartsWith("Booster", StringComparison.Ordinal)) Assert.InRange(picks, 39, 45);
            Assert.DoesNotContain(state.You.Pool, card => card.Name.StartsWith("M20 ", StringComparison.Ordinal));
            var deck = await host.AnswerAsync<LimitedEventStateMessage>(new SubmitLimitedDeckMessage
            {
                EventId = id, MainDeck = state.You.Pool.Take(23).Select(card => card.CardId).ToList(),
                BasicLands = new Dictionary<string, int> { ["Forest"] = 9, ["Mountain"] = 8 },
            }, "deck");
            Assert.NotNull(deck.You!.MainDeck);
            if (draftBotsOnly)
            {
                var over = (LimitedEventStateMessage)await host.UntilAsync(message => message is LimitedEventStateMessage { Event.Phase: "finished" },
                    TimeSpan.FromMinutes(3));
                _output.WriteLine($"after the deck: phase {over.Event.Phase}, matches {over.Event.Matches.Count}; notices: "
                    + string.Join(" | ", host.Notices));
                Assert.Empty(over.Event.Matches);
                Assert.Contains(host.Notices, notice => notice.Contains("draft bots", StringComparison.Ordinal));
                Assert.Contains(host.Notices, notice => notice.Contains("The event is over", StringComparison.Ordinal));
                return;
            }

            // The first pairing's match: two games, the host concedes both, then back to the event.
            for (var game = 1; game <= 2; game++)
            {
                var room = (LobbyStateMessage)await host.UntilAsync(message => message is LobbyStateMessage { Lobby.Started: true } entered
                    && entered.Lobby.HostSessionId == "limited:" + id, TimeSpan.FromMinutes(4));
                _output.WriteLine($"game {game}: room {room.Lobby.LobbyId}, seats {string.Join(", ", room.Lobby.Seats.Select(seat => seat.DisplayName))}");
                await host.Client.SendAsync(new RequestViewMessage { LobbyId = room.Lobby.LobbyId }, $"view-{game}");
                await host.ConcedeAsync();
                if (game == 1)
                {
                    var step = (SideboardMessage)await host.UntilAsync(message => message is SideboardMessage, TimeSpan.FromMinutes(2));
                    Assert.Equal(id, step.EventId);
                    Assert.True(step.AddBasicLands);
                    await host.AnswerAsync<SideboardMessage>(new SubmitSideboardMessage { LobbyId = room.Lobby.LobbyId, MainDeck = step.MainDeck }, "side");
                }
            }

            var back = await host.AnswerAsync<LimitedEventStateMessage>(new RequestLimitedStateMessage { EventId = id }, "back");
            var mine = back.Event.Standings.First(row => row.Seat == back.You!.Seat);
            _output.WriteLine($"back at the event: phase {back.Event.Phase}, round {back.Event.MatchRound}, matches "
                + string.Join("; ", back.Event.Matches.Select(match => $"R{match.Round} {match.SeatA}-{match.SeatB} {match.Status}"))
                + $"; my standing {mine.Wins}-{mine.Losses}, {mine.Points} points");
            Assert.Empty(back.You!.CurrentRoomId);
            Assert.Contains(back.Event.Matches, match => match.Round == 1 && (match.SeatA == back.You.Seat || match.SeatB == back.You.Seat));
        }
        finally
        {
            try
            {
                await host.AnswerAsync<LimitedEventListMessage>(new LeaveLimitedEventMessage { EventId = id }, "leave");
            }
            catch (Exception error) when (error is Xunit.Sdk.XunitException)
            {
                _output.WriteLine($"leave: {error.Message}");
            }
        }
    }

    /// <summary>One person at the bridge: requests, and a do-nothing human in a game (keep, first options, pass).</summary>
    private sealed class Player : IAsyncDisposable
    {
        private readonly ITestOutputHelper _output;
        private readonly string _label;
        private int _sent;
        private string _answered = string.Empty;

        private Player(BridgeClient client, string label, ITestOutputHelper output)
        {
            Client = client;
            _label = label;
            _output = output;
        }

        internal BridgeClient Client { get; }

        internal List<string> Notices { get; } = new();

        internal static async Task<Player> SignInAsync(BridgeHost bridge, string name, string label, ITestOutputHelper output)
        {
            var client = await BridgeClient.ConnectAsync(bridge.Port);
            await client.SendAsync(new HelloMessage { DisplayName = name, RequestId = "hello", SupportsSideboard = true });
            await client.ReceiveAsync<WelcomeMessage>(TimeSpan.FromSeconds(30));
            return new Player(client, label, output);
        }

        public ValueTask DisposeAsync() => Client.DisposeAsync();

        /// <summary>Reads until a message is accepted, playing every game view on the way.</summary>
        internal async Task<ServerMessage> UntilAsync(Func<ServerMessage, bool> accept, TimeSpan window)
        {
            // One receive until the deadline: a receive cancelled on a timeout aborts the socket, and the bridge then
            // leaves the event for this player (XMage: "draft player quit, no other humans - draft tournament aborted").
            var deadline = DateTime.UtcNow + window;
            while (DateTime.UtcNow < deadline)
            {
                var next = await Client.ReceiveAnyAsync(deadline - DateTime.UtcNow);

                if (next is ErrorMessage { RequestId.Length: 0 } notice)
                {
                    Notices.Add(notice.Reason);
                    _output.WriteLine($"  [{_label}] notice: {notice.Reason}");
                }

                if (next is MatchOverMessage over) _output.WriteLine($"  [{_label}] game over: {over.Detail}");
                if (accept(next)) return next;
                if (next is ViewMessage { View: { Outcome: null } view }) await PlayAsync(view);
            }

            throw new Xunit.Sdk.XunitException($"[{_label}] waited {window.TotalSeconds:0} s for a message that did not come");
        }

        internal async Task<T> AnswerAsync<T>(ClientMessage message, string requestId) where T : ServerMessage
        {
            await Client.SendAsync(message, requestId);
            var answer = await UntilAsync(next => next.RequestId == requestId && next is T or ErrorMessage, TimeSpan.FromSeconds(60));
            return answer as T ?? throw new Xunit.Sdk.XunitException($"[{_label}] {requestId} was refused: {((ErrorMessage)answer).Reason}");
        }

        internal async Task<string> ImportAsync(string text, string lobbyId)
        {
            await Client.SendAsync(new ImportDeckMessage { Name = "deck", Text = text, LobbyId = lobbyId }, "import");
            var imported = (DeckImportedMessage)await UntilAsync(next => next is DeckImportedMessage { RequestId: "import" }, TimeSpan.FromSeconds(30));
            return imported.DeckId;
        }

        /// <summary>The first view of the next game, then the concession, then the end of the game.</summary>
        internal async Task ConcedeAsync()
        {
            await UntilAsync(next => next is ViewMessage { View.Outcome: null }, TimeSpan.FromMinutes(3));
            await Client.SendAsync(new ConcedeMessage(), $"concede-{++_sent}");
            await UntilAsync(next => next is MatchOverMessage, TimeSpan.FromMinutes(2));
        }

        internal async Task PlayUntilOverAsync()
        {
            await UntilAsync(next => next is ViewMessage { View.Outcome: null }, TimeSpan.FromMinutes(3));
            await UntilAsync(next => next is MatchOverMessage, TimeSpan.FromMinutes(3));
        }

        internal async Task<SideboardMessage> ConcedeThenSideboardAsync()
        {
            await ConcedeAsync();
            return (SideboardMessage)await UntilAsync(next => next is SideboardMessage { Submitted: false }, TimeSpan.FromMinutes(2));
        }

        internal async Task<SideboardMessage> PlayThenSideboardAsync()
        {
            await PlayUntilOverAsync();
            return (SideboardMessage)await UntilAsync(next => next is SideboardMessage { Submitted: false }, TimeSpan.FromMinutes(2));
        }

        internal async Task TryLeaveAsync(string lobbyId)
        {
            try
            {
                await Client.SendAsync(new LeaveLobbyMessage { LobbyId = lobbyId }, "leave");
                await UntilAsync(next => next.RequestId == "leave", TimeSpan.FromSeconds(10));
            }
            catch (Exception)
            {
                // Best effort: the match closed its table.
            }
        }

        private async Task PlayAsync(PlayerView view)
        {
            if (view.PendingDecisions.Count == 0)
            {
                if (view.LegalActions.FirstOrDefault(offer => offer.Action is PassPriorityAction) is { } pass)
                    await Client.SendAsync(new SubmitActionMessage { Action = pass.Action }, $"p{++_sent}");
                return;
            }

            var decision = view.PendingDecisions[0];
            if (_answered == decision.Id.ToString()) return;
            _answered = decision.Id.ToString();
            var enabled = decision.Options.Where(option => option.Enabled).ToList();
            var keep = enabled.FirstOrDefault(option => option.Label.Contains("Keep", StringComparison.OrdinalIgnoreCase));
            var chosen = keep is not null ? new[] { keep.Id } : enabled.Take(decision.MinSelections).Select(option => option.Id).ToArray();
            await Client.SendAsync(new SubmitDecisionMessage { DecisionId = decision.Id, SelectedOptionIds = chosen }, $"d{++_sent}");
        }
    }
}
