// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Server;
using TCGEngine.XMage.Bridge;
using Xunit.Abstractions;

namespace TCGEngine.Tests;

/// <summary>
/// Skips unless <c>XMAGE_LIVE_AI_SERVER=host:port</c> names an XMage server with a game AI
/// (<c>Computer - mad</c>). A separate variable from <c>XMAGE_LIVE_SERVER</c> on purpose: those gates run
/// against the public beta, which has no game AI, and this one seats computer players.
/// </summary>
public sealed class XmageLiveAiFactAttribute : FactAttribute
{
    public const string ServerVariable = "XMAGE_LIVE_AI_SERVER";

    public XmageLiveAiFactAttribute()
    {
        if (Environment.GetEnvironmentVariable(ServerVariable) is not { Length: > 0 })
        {
            Skip = $"set {ServerVariable}=host:port to run the live bot-seat gate against an XMage server "
                + "with a game AI (a local one; beta.xmage.today has none)";
        }
    }
}

/// <summary>
/// The live bot-seat gate: two humans and two of XMage's computer players at one table, through the
/// bridge, against a local XMage server. Nobody is removed from the table at any point; a bot deck the
/// format refuses fails the start with XMage's words and the table and both humans stay.
/// </summary>
public sealed class XmageBridgeLiveAiTests
{
    private readonly ITestOutputHelper _output;

    public XmageBridgeLiveAiTests(ITestOutputHelper output) => _output = output;

    private const string HostDeck = """
        #name Live Host Deck
        4 Lightning Bolt (LEA) 161
        56 Mountain (AKH) 264
        """;

    /// <summary>
    /// With printings: the first live run gave this deck as bare names ("4 Llanowar Elves", "52 Forest") and
    /// XMage 1.4.63 refused the join with a server exception (Deck.load resolves a card by set and number).
    /// </summary>
    private const string BotDeck = """
        #name Live Bot Deck
        4 Llanowar Elves (M19) 314
        56 Forest (AKH) 267
        """;

    private const string CommanderDeck = """
        #name Live Commander
        99 Forest (AKH) 267
        SB: 1 Yisan, the Wanderer Bard (M15) 209
        """;

    private (string Host, int Port) Endpoint()
    {
        var endpoint = Environment.GetEnvironmentVariable(XmageLiveAiFactAttribute.ServerVariable)!;
        if (!BridgeConfig.TryEndpoint(endpoint, out var host, out var port))
            throw new ArgumentException($"{XmageLiveAiFactAttribute.ServerVariable} reads host:port, got '{endpoint}'");
        if (host.Contains("xmage.today", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("the bot-seat gate never runs against the public beta server");
        return (host, port);
    }

    private static Task<BridgeHost> StartBridgeAsync(string host, int port) => BridgeHost.StartAsync(new BridgeConfig
    {
        XmageHost = host,
        XmagePort = port,
        Port = 0,
        QuietLogs = true,
        JoinConfirmationWindow = TimeSpan.FromSeconds(12),
        RefusalNoticeWindow = TimeSpan.FromSeconds(2),
        GameStartWindow = TimeSpan.FromSeconds(30),
        BotSeatConfirmationWindow = TimeSpan.FromSeconds(10),
        KeepAliveInterval = TimeSpan.FromMinutes(5),
    });

    [XmageLiveAiFact]
    public async Task TwoHumansAndTwoXmageBotsPlayAtOneTableAndNobodyIsRemoved()
    {
        var (host, port) = Endpoint();
        await using var bridge = await StartBridgeAsync(host, port);
        var hostName = Name("hosta");
        var guestName = Name("guesta");
        var hostClient = new Recorder(await SignInAsync(bridge, hostName), "host", _output);
        await using var hostScope = hostClient.Client;
        Assert.Equal(BotSeatModes.Reserved, hostClient.Welcome!.BotSeats);
        _output.WriteLine($"bot gate: {host}:{port}, bridge ws://127.0.0.1:{bridge.Port}/ws, host '{hostName}'");

        var created = await hostClient.AnswerAsync(new CreateLobbyMessage
        {
            Name = $"TCG bots {DateTime.UtcNow:HHmmss}", Format = LobbyFormat.FreeForAll,
            GameFormat = "Constructed - Freeform Unlimited", MaxPlayers = 4, BotSeats = 2, AllowSpectators = true,
        }, "create");
        var lobbyId = created.LobbyId;
        _output.WriteLine($"  table {lobbyId}: seats {Describe(created)}");
        Assert.Equal(new[] { false, false, true, true }, created.Seats.Select(seat => seat.BotSeat));

        var hostDeck = await hostClient.ImportAsync(HostDeck, "import-host", lobbyId);
        await hostClient.AnswerAsync(new ChooseDeckMessage { LobbyId = lobbyId, DeckId = hostDeck }, "host-sit");
        // Bot 3 plays the host's deck (the fallback); Bot 4 plays its own uploaded deck.
        await hostClient.AnswerAsync(new SetSeatBotMessage { LobbyId = lobbyId, Seat = 2, IsBot = true }, "bot-2");
        await hostClient.ImportAsync(BotDeck, "import-bot", lobbyId, targetSeat: 3);
        var pending = await hostClient.AnswerAsync(new SetSeatBotMessage { LobbyId = lobbyId, Seat = 3, IsBot = true }, "bot-3");
        _output.WriteLine($"  host's view with pending bots: {Describe(pending)}");
        Assert.True(pending.Seats[2].IsBot && pending.Seats[3].IsBot);
        Assert.Equal("Live Bot Deck", pending.Seats[3].DeckName);

        var guestClient = new Recorder(await SignInAsync(bridge, guestName), "guest", _output);
        await using var guestScope = guestClient.Client;
        var guestDeck = await guestClient.ImportAsync(HostDeck, "import-guest");
        var guestSeated = await guestClient.AnswerAsync(new JoinLobbyMessage { LobbyId = lobbyId, DeckId = guestDeck }, "guest-join");
        _output.WriteLine($"  guest's view before the start: {Describe(guestSeated)}");
        Assert.False(guestSeated.Seats[2].Occupied);
        Assert.True(guestSeated.Seats[2].BotSeat);

        try
        {
            await hostClient.Client.SendAsync(new StartMatchMessage { LobbyId = lobbyId }, "start");
            var hostPilot = hostClient.AutoPilotAsync(lobbyId);
            var guestPilot = guestClient.AutoPilotAsync(lobbyId);

            // Wait until a computer played a land, or turn 3 is reached.
            var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(3);
            while (DateTime.UtcNow < deadline && !hostClient.BotsActed && !guestClient.BotsActed
                   && hostClient.StartRefusal is null)
                await Task.Delay(500);
            hostClient.LogSummary();
            guestClient.LogSummary();
            hostClient.LogTrace(25);
            guestClient.LogTrace(25);

            Assert.Null(hostClient.StartRefusal);
            Assert.True(hostClient.BotsActed || guestClient.BotsActed,
                "no computer played a land and turn 3 was not reached within three minutes");
            Assert.Equal(4, hostClient.MaxPlayers);
            Assert.Equal(4, guestClient.MaxPlayers);
            Assert.Contains(hostClient.PlayerNames, name => name == "Bot 3");
            Assert.Contains(hostClient.PlayerNames, name => name == "Bot 4");

            // The pilots stop first: one socket takes one sender at a time.
            hostClient.Stop();
            guestClient.Stop();
            await Task.WhenAll(hostPilot, guestPilot);
            hostClient.Conceding();
            guestClient.Conceding();
            await hostClient.Client.SendAsync(new ConcedeMessage { SessionId = hostClient.Client.SessionId, RequestId = "concede" });
            await hostClient.DrainAsync(TimeSpan.FromSeconds(8));
            hostClient.LogSummary();

            // Nobody was removed: no close of the room reached either human before the concession, and
            // every board either saw had all four players without a loss before it.
            Assert.Empty(hostClient.Closed);
            Assert.Empty(guestClient.Closed);
            Assert.Equal(0, hostClient.LostBeforeConcede);
            Assert.Equal(0, guestClient.LostBeforeConcede);
        }
        finally
        {
            await hostClient.TryLeaveAsync(lobbyId);
            await guestClient.TryLeaveAsync(lobbyId);
        }
    }

    [XmageLiveAiFact]
    public async Task ABotDeckXmageRefusesFailsTheStartAndTheTableAndBothHumansStay()
    {
        var (host, port) = Endpoint();
        await using var bridge = await StartBridgeAsync(host, port);
        var hostClient = new Recorder(await SignInAsync(bridge, Name("hostb")), "host", _output);
        await using var hostScope = hostClient.Client;

        var created = await hostClient.AnswerAsync(new CreateLobbyMessage
        {
            Name = $"TCG bad bot {DateTime.UtcNow:HHmmss}", Format = LobbyFormat.FreeForAll,
            // The exact deck type: "commander" picks Freeform Unlimited Commander, whose validator took the
            // 60-card deck in the first live run.
            GameFormat = "Variant Magic - Commander", MaxPlayers = 3, BotSeats = 1, AllowSpectators = true,
        }, "create");
        var lobbyId = created.LobbyId;
        _output.WriteLine($"  commander table {lobbyId}: {Describe(created)}");
        var commander = await hostClient.ImportAsync(CommanderDeck, "import-host", lobbyId);
        await hostClient.AnswerAsync(new ChooseDeckMessage { LobbyId = lobbyId, DeckId = commander }, "host-sit");
        // A 60-card constructed deck for the bot: XMage's Commander validator refuses it.
        await hostClient.ImportAsync(HostDeck, "import-bad", lobbyId, targetSeat: 2);
        await hostClient.AnswerAsync(new SetSeatBotMessage { LobbyId = lobbyId, Seat = 2, IsBot = true }, "bot-2");

        var guestClient = new Recorder(await SignInAsync(bridge, Name("guestb")), "guest", _output);
        await using var guestScope = guestClient.Client;
        var guestDeck = await guestClient.ImportAsync(CommanderDeck, "import-guest");
        await guestClient.AnswerAsync(new JoinLobbyMessage { LobbyId = lobbyId, DeckId = guestDeck }, "guest-join");

        try
        {
            var reason = await hostClient.RefusalAsync(new StartMatchMessage { LobbyId = lobbyId }, "start");
            _output.WriteLine($"  start refused: {reason}");
            Assert.Contains("Bot 3 (seat 2) was not seated", reason);
            Assert.Contains("invalid deck", reason, StringComparison.OrdinalIgnoreCase);

            await Task.Delay(TimeSpan.FromSeconds(3));
            var hostView = await hostClient.AnswerAsync(new RequestViewMessage { LobbyId = lobbyId }, "view-host");
            var list = await guestClient.ListAsync();
            var row = list.FirstOrDefault(lobby => lobby.LobbyId == lobbyId);
            _output.WriteLine($"  host's view after: {Describe(hostView)}");
            _output.WriteLine($"  table in the guest's list: {(row is null ? "absent" : Describe(row))}");
            Assert.NotNull(row);
            Assert.False(row!.Started);
            Assert.True(row.Seats[0].Occupied && row.Seats[1].Occupied);
            Assert.False(row.Seats[2].Occupied);
            Assert.True(hostView.Seats[2].IsBot, "the refused bot stays pending");
            Assert.Empty(hostClient.Closed);
            Assert.Empty(guestClient.Closed);
        }
        finally
        {
            await guestClient.TryLeaveAsync(lobbyId);
            await hostClient.TryLeaveAsync(lobbyId);
        }
    }

    private static string Describe(LobbyView lobby) => string.Join(" | ", lobby.Seats.Select(seat =>
        $"{seat.Index}:{(seat.Occupied ? seat.DisplayName : "-")}{(seat.IsBot ? " bot" : "")}{(seat.BotSeat ? " [bot seat]" : "")}"
        + (seat.DeckName.Length > 0 ? $" ({seat.DeckName})" : "")));

    /// <summary>A unique XMage-legal guest name: lowercase letters, at most 14 characters.</summary>
    private static string Name(string prefix)
    {
        var letters = new string(Guid.NewGuid().ToString("N").Select(c => (char)('a' + (c <= '9' ? c - '0' : c - 'a' + 10))).ToArray());
        return prefix + letters[..4];
    }

    private static async Task<(BridgeClient, WelcomeMessage)> SignInAsync(BridgeHost bridge, string name)
    {
        var client = await BridgeClient.ConnectAsync(bridge.Port);
        await client.SendAsync(new HelloMessage { DisplayName = name, RequestId = "hello" });
        var welcome = await client.ReceiveAsync<WelcomeMessage>(TimeSpan.FromSeconds(30));
        return (client, welcome);
    }

    /// <summary>
    /// One human client: sends requests, and - once the match runs - reads every message on its socket,
    /// keeps the evidence (board sizes, names, closes) and plays a do-nothing human: keep the hand, answer a
    /// forced choice with the first options, pass priority. The computers are what the gate watches.
    /// </summary>
    private sealed class Recorder
    {
        private readonly ITestOutputHelper _output;
        private readonly string _label;
        private readonly CancellationTokenSource _stop = new();
        private int _sent;
        private string _lastAnswered = string.Empty;
        private bool _conceding;

        internal Recorder((BridgeClient Client, WelcomeMessage Welcome) signedIn, string label, ITestOutputHelper output)
        {
            Client = signedIn.Client;
            Welcome = signedIn.Welcome;
            _label = label;
            _output = output;
        }

        internal BridgeClient Client { get; }
        internal WelcomeMessage? Welcome { get; }
        internal List<string> Closed { get; } = new();
        internal HashSet<string> PlayerNames { get; } = new();
        internal int MaxPlayers { get; private set; }
        internal int MaxTurn { get; private set; }
        internal bool BotsActed { get; private set; }
        internal string? BotLand { get; private set; }
        internal int LostBeforeConcede { get; private set; }
        internal string? StartRefusal { get; private set; }
        internal int Views { get; private set; }
        internal List<string> Errors { get; } = new();

        /// <summary>One line per view and per refusal, so a stalled game says where it stalled.</summary>
        internal List<string> Trace { get; } = new();

        internal void LogTrace(int last)
        {
            foreach (var line in Trace.TakeLast(last)) _output.WriteLine($"    [{_label}] {line}");
        }

        internal void Stop() => _stop.Cancel();

        internal void LogSummary() => _output.WriteLine($"  [{_label}] views {Views}, max players {MaxPlayers}, "
            + $"names {string.Join(",", PlayerNames)}, max turn {MaxTurn}, bot land {BotLand ?? "none"}, "
            + $"errors {Errors.Count}{(Errors.Count > 0 ? ": " + string.Join(" / ", Errors.Take(3)) : "")}, closes {Closed.Count}");

        private void Track(ServerMessage message)
        {
            // Only a close before the concession counts: XMage ends the table after the match, as it should.
            if (message is LobbyStateMessage { ClosedLobbyId: { Length: > 0 } closed } state && !_conceding)
                Closed.Add($"{closed} {state.CloseReason}");
        }

        internal async Task<LobbyView> AnswerAsync(ClientMessage message, string requestId)
        {
            await Client.SendAsync(message, requestId);
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(45);
            while (DateTime.UtcNow < deadline)
            {
                var next = await Client.ReceiveAnyAsync(TimeSpan.FromSeconds(45));
                Track(next);
                if (next is ErrorMessage error && error.RequestId == requestId)
                    throw new Xunit.Sdk.XunitException($"{requestId} was refused: {error.Reason}");
                if (next is LobbyStateMessage state && state.RequestId == requestId) return state.Lobby;
            }

            throw new Xunit.Sdk.XunitException($"{requestId} got no answer");
        }

        internal async Task<string> RefusalAsync(ClientMessage message, string requestId)
        {
            await Client.SendAsync(message, requestId);
            while (true)
            {
                var next = await Client.ReceiveAnyAsync(TimeSpan.FromSeconds(60));
                Track(next);
                if (next is ErrorMessage error && error.RequestId == requestId) return error.Reason;
                if (next is LobbyStateMessage state && state.RequestId == requestId)
                    throw new Xunit.Sdk.XunitException($"{requestId} was answered instead of refused");
            }
        }

        internal async Task<IReadOnlyList<LobbyView>> ListAsync()
        {
            await Client.SendAsync(new ListLobbiesMessage(), "list");
            while (true)
            {
                var next = await Client.ReceiveAnyAsync(TimeSpan.FromSeconds(30));
                Track(next);
                if (next is LobbyListMessage list && list.RequestId == "list") return list.Lobbies;
            }
        }

        internal async Task<string> ImportAsync(string text, string requestId, string lobbyId = "", int? targetSeat = null)
        {
            await Client.SendAsync(new ImportDeckMessage { Name = "deck", Text = text, LobbyId = lobbyId, TargetSeat = targetSeat }, requestId);
            string? deckId = null;
            while (true)
            {
                var next = await Client.ReceiveAnyAsync(TimeSpan.FromSeconds(30));
                Track(next);
                if (next is ErrorMessage error && error.RequestId == requestId)
                    throw new Xunit.Sdk.XunitException($"{requestId} was refused: {error.Reason}");
                if (next is DeckImportedMessage imported && imported.RequestId == requestId) deckId = imported.DeckId;
                if (next is LobbyStateMessage state && state.RequestId == requestId && deckId is not null) return deckId;
            }
        }

        internal async Task TryLeaveAsync(string lobbyId)
        {
            try
            {
                await Client.SendAsync(new LeaveLobbyMessage { LobbyId = lobbyId }, "leave");
                await Client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == "leave", TimeSpan.FromSeconds(10));
            }
            catch (Exception)
            {
                // Best effort: the game may already have closed the table.
            }
        }

        internal Task AutoPilotAsync(string lobbyId) => Task.Run(async () =>
        {
            while (!_stop.IsCancellationRequested)
            {
                ServerMessage next;
                try
                {
                    next = await Client.ReceiveAnyAsync(TimeSpan.FromSeconds(2));
                }
                catch (Xunit.Sdk.XunitException)
                {
                    continue;
                }

                Track(next);
                if (next is ErrorMessage error)
                {
                    if (error.RequestId == "start") StartRefusal = error.Reason;
                    Errors.Add($"{error.RequestId}: {error.Reason}");
                    Trace.Add($"error {error.RequestId}: {error.Reason}");
                    continue;
                }

                if (next is ViewMessage { View: { } view }) await PlayAsync(view);
            }
        });

        private async Task PlayAsync(PlayerView view)
        {
            Views++;
            MaxPlayers = Math.Max(MaxPlayers, view.Players.Count);
            MaxTurn = Math.Max(MaxTurn, view.TurnNumber);
            foreach (var player in view.Players) PlayerNames.Add(player.DisplayName);
            if (!_conceding && view.Players.Any(player => player.HasLost)) LostBeforeConcede++;
            var bots = view.Players.Where(player => player.DisplayName.StartsWith("Bot ", StringComparison.Ordinal))
                .Select(player => player.Id).ToHashSet();
            var battlefield = string.Join(",", view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield)
                .Select(zone => $"{zone.Zone.Owner?.Value.ToString() ?? "shared"}={zone.Count}"));
            Trace.Add($"view t{view.TurnNumber} {view.Phase}/{view.PhaseStep} active {view.ActivePlayer.Value} "
                + $"prio {view.PriorityPlayer.Value} me {view.Viewer.Value} bf[{battlefield}] "
                + $"decisions[{string.Join(";", view.PendingDecisions.Select(d => $"{d.Kind} '{d.Prompt}' {d.MinSelections}-{d.MaxSelections}: {string.Join("/", d.Options.Select(o => o.Label))}"))}] "
                + $"actions[{string.Join(";", view.LegalActions.Select(a => a.Label))}]");
            var land = view.Zones
                .Where(zone => zone.Zone.Kind == ZoneKind.Battlefield && zone.Zone.Owner is { } owner && bots.Contains(owner))
                .SelectMany(zone => zone.Cards)
                .Select(card => view.AllKnownCards.FirstOrDefault(known => known.Id == card.Id))
                .FirstOrDefault(card => card is not null && card.Types.Any(type => type.Contains("Land", StringComparison.OrdinalIgnoreCase)));
            if (land is not null) BotLand ??= $"{land.Name} (turn {view.TurnNumber})";
            if (land is not null || view.TurnNumber >= 3)
            {
                if (!BotsActed) _output.WriteLine($"  [{_label}] bots acted: land={BotLand ?? "none"}, turn {view.TurnNumber}, "
                    + $"players {string.Join(", ", view.Players.Select(player => $"{player.DisplayName} {player.Life}"))}");
                BotsActed = true;
            }

            if (_stop.IsCancellationRequested) return;

            // A do-nothing human: a dialog that needs an answer (Keep, a starting player, a discard) gets its
            // Keep button or its first options, one that may stay empty stays empty, and XMage's priority window -
            // offers with a pass among them and no decision - gets the offered pass. The bridge offers a pass only
            // while XMage waits for one, so every view that has it is an open window.
            if (view.PendingDecisions.Count == 0)
            {
                if (view.LegalActions.FirstOrDefault(offer => offer.Action is PassPriorityAction) is { } pass)
                    await Client.SendAsync(new SubmitActionMessage { Action = pass.Action }
                        with { SessionId = Client.SessionId, RequestId = $"p{++_sent}" });
                return;
            }

            var decision = view.PendingDecisions[0];
            var key = decision.Id.ToString();
            if (_lastAnswered == key) return;
            _lastAnswered = key;
            {
                var enabled = decision.Options.Where(option => option.Enabled).ToList();
                var keep = enabled.FirstOrDefault(option => option.Label.Contains("Keep", StringComparison.OrdinalIgnoreCase));
                var chosen = keep is not null
                    ? new[] { keep.Id }
                    : enabled.Take(decision.MinSelections).Select(option => option.Id).ToArray();
                await Client.SendAsync(new SubmitDecisionMessage { DecisionId = decision.Id, SelectedOptionIds = chosen }
                    with { SessionId = Client.SessionId, RequestId = $"d{++_sent}" });
            }
        }

        internal void Conceding() => _conceding = true;

        /// <summary>Reads what arrives for a while, keeping the evidence, without answering anything.</summary>
        internal async Task DrainAsync(TimeSpan window)
        {
            var deadline = DateTime.UtcNow + window;
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    var next = await Client.ReceiveAnyAsync(TimeSpan.FromSeconds(1));
                    Track(next);
                    if (next is MatchOverMessage over) _output.WriteLine($"  [{_label}] match over: {over.Detail}");
                }
                catch (Xunit.Sdk.XunitException)
                {
                    // Nothing this second.
                }
            }
        }
    }
}
