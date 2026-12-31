// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Server;
using TCGEngine.XMage.Bridge;
using Xunit.Abstractions;

namespace TCGEngine.Tests;

/// <summary>
/// The live end-to-end gate: two guests create a table on a public XMage server, join it with decks,
/// start the match, receive the board as the protocol's own view, and concede.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this is separate from <see cref="XmageBridgeLiveTests"/>.</b> That gate is read-only: it
/// signs in and lists tables, so it proves the lobby reader against a server but never asks the server
/// to run a game. This one deliberately creates a table of its own, so it does not touch anybody
/// else's table, and then exercises the whole M3b path: <c>roomCreateTable</c>, <c>roomJoinTable</c>,
/// <c>deckSubmit</c>, <c>matchStart</c>, <c>gameJoin</c>, the pushed <c>GameView</c>, and
/// <c>sendPlayerAction(CONCEDE)</c>.
/// </para>
/// <para>
/// <b>Two clients, one bridge.</b> A bridge session is one XMage guest. The host and the opponent are
/// therefore two WebSocket clients with two guest names, which is exactly the shape the real client
/// has when two players use one bridge process. The table is created by the host, so starting it is
/// allowed by XMage's own rule.
/// </para>
/// <para>
/// <b>Opt-in and bounded.</b> Like every live gate it is skipped unless <c>XMAGE_LIVE_SERVER</c> is
/// set. It creates one table, starts one game, concedes immediately and leaves. The deck is a legal
/// 60-card constructed list of Mountains and Lightning Bolts; the point is the transport and the
/// mapping, not a long game.
/// </para>
/// </remarks>
public sealed class XmageBridgeLiveMatchTests
{
    private readonly ITestOutputHelper _output;

    public XmageBridgeLiveMatchTests(ITestOutputHelper output) => _output = output;

    /// <summary>
    /// A deck with a card that is not in Amonkhet Block, in XMage's no-ban-list Freeform Unlimited
    /// variant. The old bridge silently chose Block Constructed - Amonkhet; this deck proves the
    /// player's format and cards reach XMage as chosen. The point is the transport and the mapping,
    /// not a long game.
    /// </summary>
    private const string DeckText = """
        #name Bridge Live Match
        4 Lightning Bolt (LEA) 161
        56 Mountain (AKH) 264
        """;

    /// <summary>
    /// A legal 100-card Commander deck: 99 Forests and Yisan in the sideboard, where XMage's own
    /// sample Commander <c>.dck</c> files put the commander. Mono-green keeps the colour identity
    /// trivial, so the test measures the multiplayer seating and not a deck-building edge.
    /// </summary>
    private const string CommanderDeckText = """
        #name Bridge Live Commander
        99 Forest (AKH) 267
        SB: 1 Yisan, the Wanderer Bard (M15) 209
        """;

    [XmageLiveFact]
    public async Task TwoGuestsCreateJoinStartAndConcedeALiveMatch()
    {
        var endpoint = Environment.GetEnvironmentVariable(XmageLiveFactAttribute.ServerVariable)!;
        if (!BridgeConfig.TryEndpoint(endpoint, out var host, out var port))
            throw new ArgumentException(
                $"{XmageLiveFactAttribute.ServerVariable} reads host:port, got '{endpoint}'", nameof(endpoint));

        var stamp = DateTime.UtcNow.ToString("HHmmssfff");
        // XMage's live guest check accepted letters where it declined a digit-bearing name in the
        // first gate run; the alphabet-only suffix keeps every run unique without relying on that.
        var guestA = GuestName("TCGBridgeA");
        var guestB = GuestName("TCGBridgeB");
        // A third short guest watches the match from outside both seats.
        var guestC = GuestName("TCGBridgeC");

        await using var bridge = await BridgeHost.StartAsync(new BridgeConfig
        {
            XmageHost = host,
            XmagePort = port,
            Port = 0,
            QuietLogs = true,
            JoinConfirmationWindow = TimeSpan.FromSeconds(12),
            RefusalNoticeWindow = TimeSpan.FromSeconds(2),
            GameStartWindow = TimeSpan.FromSeconds(25),
            KeepAliveInterval = TimeSpan.FromMinutes(5),
        });
        await using var hostClient = await SignInAsync(bridge, guestA);
        await using var guestClient = await SignInAsync(bridge, guestB);

        string? lobbyId = null;
        try
        {
            _output.WriteLine($"live match gate: {host}:{port}, guests '{guestA}' and '{guestB}'");
            _output.WriteLine($"  bridge on ws://127.0.0.1:{bridge.Port}/ws");

            await hostClient.SendAsync(new CreateLobbyMessage
            {
                SessionId = hostClient.SessionId,
                RequestId = "create-1",
                Name = $"TCGBridge live {stamp}",
                Format = LobbyFormat.Duel,
                // The exact name is accepted verbatim; no token re-mapping. A player can choose any
                // of XMage's 52 deck types the same way.
                GameFormat = "Constructed - Freeform Unlimited",
                MaxPlayers = 2,
                AllowSpectators = true,
            });
            var created = await hostClient.ReceiveAsync<LobbyStateMessage>(
                state => state.RequestId == "create-1", TimeSpan.FromSeconds(30));
            lobbyId = created.Lobby.LobbyId;
            _output.WriteLine($"  created table {lobbyId} '{created.Lobby.Name}'");

            var hostDeck = await ImportDeckAsync(hostClient, "import-host");
            // The picture dialog reads this endpoint; it has to see the real printing that went to
            // XMage, not just the deck name. This is the plan a download uses for every card.
            using (var detailsHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(10) })
            {
                var detailsJson = await detailsHttp.GetStringAsync($"http://127.0.0.1:{bridge.Port}/decks/details");
                var details = System.Text.Json.JsonSerializer.Deserialize<List<BridgeDeckInfo>>(detailsJson,
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                var plan = Assert.Single(details!, entry => entry.DeckId == hostDeck);
                Assert.Contains(plan.Cards, card => card is
                    { Name: "Lightning Bolt", SetCode: "LEA", CollectorNumber: "161", Count: 4 });
                _output.WriteLine($"  picture plan: {plan.Cards.Count} distinct cards, "
                    + string.Join(", ", plan.Cards.Select(card => $"{card.Count}x {card.Name} ({card.SetCode}:{card.CollectorNumber})")));
            }

            await hostClient.SendAsync(new ChooseDeckMessage
            {
                SessionId = hostClient.SessionId,
                RequestId = "choose-host",
                LobbyId = lobbyId,
                DeckId = hostDeck,
            });
            var seatedHost = await hostClient.ReceiveAsync<LobbyStateMessage>(
                state => state.Lobby.LobbyId == lobbyId
                    && state.Lobby.Seats.Any(seat => seat.SessionId == hostClient.SessionId && seat.Occupied),
                TimeSpan.FromSeconds(20));
            _output.WriteLine($"  host seated: {seatedHost.Lobby.Seats.Count(seat => seat.Occupied)} occupied");

            var guestDeck = await ImportDeckAsync(guestClient, "import-guest");
            await guestClient.SendAsync(new JoinLobbyMessage
            {
                SessionId = guestClient.SessionId,
                RequestId = "join-guest",
                LobbyId = lobbyId,
                DeckId = guestDeck,
            });
            var joined = await guestClient.ReceiveAsync<LobbyStateMessage>(
                state => state.Lobby.LobbyId == lobbyId
                    && state.Lobby.Seats.Any(seat => seat.SessionId == guestClient.SessionId && seat.Occupied),
                TimeSpan.FromSeconds(20));
            _output.WriteLine($"  guest seated: {joined.Lobby.Seats.Count(seat => seat.Occupied)} occupied");

            // The table's chat is a real XMage chat session, separate from the main lobby's. Both
            // seats subscribe, the host says one line, and both directions of a private line are
            // measured - /w is parsed by XMage's own server, not by this bridge.
            await hostClient.SendAsync(new ReadChatMessage
            {
                SessionId = hostClient.SessionId, RequestId = "chat-host", RoomId = lobbyId,
            });
            await hostClient.ReceiveAsync<ChatStateMessage>(
                state => state.RequestId == "chat-host", TimeSpan.FromSeconds(15));
            await guestClient.SendAsync(new ReadChatMessage
            {
                SessionId = guestClient.SessionId, RequestId = "chat-guest", RoomId = lobbyId,
            });
            await guestClient.ReceiveAsync<ChatStateMessage>(
                state => state.RequestId == "chat-guest", TimeSpan.FromSeconds(15));

            await hostClient.SendAsync(new SendChatMessage
            {
                SessionId = hostClient.SessionId, RequestId = "chat-say", RoomId = lobbyId,
                Text = "bridge chat hello",
            });
            await hostClient.ReceiveAsync<ChatAcceptedMessage>(
                state => state.RequestId == "chat-say", TimeSpan.FromSeconds(15));
            var tableChat = await guestClient.ReceiveAsync<ChatStateMessage>(
                state => state.Entries.Any(line => line.Text == "bridge chat hello"),
                TimeSpan.FromSeconds(20));
            var publicLine = Assert.Single(tableChat.Entries, line => line.Text == "bridge chat hello");
            Assert.Equal(ChatKinds.Talk, publicLine.Kind);
            Assert.Equal(guestA, publicLine.SenderName);
            _output.WriteLine($"  table chat: '{publicLine.SenderName}: {publicLine.Text}'");

            await hostClient.SendAsync(new SendChatMessage
            {
                SessionId = hostClient.SessionId, RequestId = "whisper-say", RoomId = lobbyId,
                Text = $"/w {guestB} private hello",
            });
            await hostClient.ReceiveAsync<ChatAcceptedMessage>(
                state => state.RequestId == "whisper-say", TimeSpan.FromSeconds(15));
            var whisperIn = await guestClient.ReceiveAsync<ChatStateMessage>(
                state => state.Entries.Any(line => line.Text == "private hello"),
                TimeSpan.FromSeconds(20));
            var privateIn = Assert.Single(whisperIn.Entries, line => line.Text == "private hello");
            Assert.Equal(ChatKinds.WhisperFrom, privateIn.Kind);
            Assert.Equal(guestA, privateIn.SenderName);
            var whisperOut = await hostClient.ReceiveAsync<ChatStateMessage>(
                state => state.Entries.Any(line => line.Text == "private hello"),
                TimeSpan.FromSeconds(20));
            var privateOut = Assert.Single(whisperOut.Entries, line => line.Text == "private hello");
            Assert.Equal(ChatKinds.WhisperTo, privateOut.Kind);
            Assert.Equal(guestB, privateOut.SenderName);
            _output.WriteLine($"  whisper: '{privateIn.SenderName} -> guest' / 'guest -> {privateOut.SenderName}'");

            await hostClient.SendAsync(new StartMatchMessage
            {
                SessionId = hostClient.SessionId,
                RequestId = "start-1",
                LobbyId = lobbyId,
            });

            var hostView = await hostClient.ReceiveAsync<ViewMessage>(
                message => message.View is not null, TimeSpan.FromSeconds(45));
            var guestView = await guestClient.ReceiveAsync<ViewMessage>(
                message => message.View is not null, TimeSpan.FromSeconds(45));

            var hostPlayerView = hostView.View!;
            var guestPlayerView = guestView.View!;
            _output.WriteLine($"  host sees seat {hostPlayerView.Viewer.Value}, "
                + $"turn {hostPlayerView.TurnNumber} {hostPlayerView.Phase}/{hostPlayerView.PhaseStep}, "
                + $"{hostPlayerView.Players.Count} players");
            _output.WriteLine($"  guest sees seat {guestPlayerView.Viewer.Value}, "
                + $"turn {guestPlayerView.TurnNumber} {guestPlayerView.Phase}/{guestPlayerView.PhaseStep}, "
                + $"{guestPlayerView.Players.Count} players");

            Assert.Equal(2, hostPlayerView.Players.Count);
            Assert.Equal(2, guestPlayerView.Players.Count);
            Assert.NotEqual(hostPlayerView.Viewer, guestPlayerView.Viewer);
            Assert.NotEmpty(hostPlayerView.Zones);
            Assert.NotEmpty(guestPlayerView.Zones);

            // A third guest does not take a seat: it asks to watch the running table, receives the
            // same board as a spectator (Viewer none), and is refused every move before XMage sees it.
            await using var watcher = await SignInAsync(bridge, guestC);
            await watcher.SendAsync(new JoinLobbyMessage
            {
                SessionId = watcher.SessionId, RequestId = "watch-1", LobbyId = lobbyId,
            });
            // The join reply and the board race; collect both in one pass so neither order loses
            // the message the gate is waiting for.
            LobbyStateMessage? watchLobby = null;
            ViewMessage? watchView = null;
            var watchDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(45);
            while ((watchLobby is null || watchView is null) && DateTime.UtcNow < watchDeadline)
            {
                var message = await watcher.ReceiveAnyAsync(TimeSpan.FromSeconds(30));
                if (message is ErrorMessage watchError) Assert.Fail($"The watch failed: {watchError.Reason}");
                if (message is LobbyStateMessage { RequestId: "watch-1" } state) watchLobby = state;
                if (message is ViewMessage { View: not null } board) watchView = board;
            }

            Assert.NotNull(watchLobby);
            Assert.NotNull(watchView);
            Assert.True(watchLobby!.Lobby.Started);
            Assert.DoesNotContain(watchLobby.Lobby.Seats, seat => seat.SessionId == watcher.SessionId);
            Assert.Equal(2, watchView!.View!.Players.Count);
            Assert.True(watchView.View.Viewer.Value < 0);
            _output.WriteLine($"  watcher sees {watchView.View.Players.Count} players as viewer "
                + $"{watchView.View.Viewer.Value}");

            await watcher.SendAsync(new ConcedeMessage
            {
                SessionId = watcher.SessionId, RequestId = "watch-concede",
            });
            var watchRefusal = await watcher.ReceiveAsync<ErrorMessage>(
                error => error.RequestId == "watch-concede", TimeSpan.FromSeconds(15));
            Assert.Equal(XmageGameRoom.WatcherRefusal, watchRefusal.Reason);
            // Let the watcher remain while the host concedes. On a busy public server the watcher's
            // roomLeave/gameWatchStop just before the concede occasionally delayed or swallowed the
            // host's GAME_OVER push; the watcher is disposed by `await using` after the result.
            await hostClient.SendAsync(new ConcedeMessage
            {
                SessionId = hostClient.SessionId,
                RequestId = "concede-1",
            });
            var hostOver = await hostClient.ReceiveAsync<MatchOverMessage>(
                _ => true, TimeSpan.FromSeconds(60));
            var guestOver = await guestClient.ReceiveAsync<MatchOverMessage>(
                _ => true, TimeSpan.FromSeconds(60));
            _output.WriteLine($"  host result: {hostOver.Detail}");
            _output.WriteLine($"  guest result: {guestOver.Detail}");
            Assert.False(string.IsNullOrWhiteSpace(hostOver.Detail));
            Assert.False(string.IsNullOrWhiteSpace(guestOver.Detail));
        }
        finally
        {
            if (lobbyId is not null)
            {
                await TryLeaveAsync(hostClient, lobbyId, "leave-host");
                await TryLeaveAsync(guestClient, lobbyId, "leave-guest");
            }
        }
    }

    /// <summary>
    /// The multiplayer gate: three guests create a Commander free-for-all and all three receive the
    /// same three-seat board. Commander is XMage's own deck type and the commander travels in the
    /// sideboard exactly as its sample <c>.dck</c> files write it.
    /// </summary>
    [XmageLiveFact]
    public async Task ThreeGuestsStartACommanderFreeForAll()
    {
        var endpoint = Environment.GetEnvironmentVariable(XmageLiveFactAttribute.ServerVariable)!;
        if (!BridgeConfig.TryEndpoint(endpoint, out var host, out var port))
            throw new ArgumentException(
                $"{XmageLiveFactAttribute.ServerVariable} reads host:port, got '{endpoint}'", nameof(endpoint));

        var stamp = DateTime.UtcNow.ToString("HHmmssfff");
        var guestA = GuestName("TCGBridgeA");
        var guestB = GuestName("TCGBridgeB");
        var guestC = GuestName("TCGBridgeC");

        await using var bridge = await BridgeHost.StartAsync(new BridgeConfig
        {
            XmageHost = host,
            XmagePort = port,
            Port = 0,
            QuietLogs = true,
            JoinConfirmationWindow = TimeSpan.FromSeconds(12),
            RefusalNoticeWindow = TimeSpan.FromSeconds(2),
            GameStartWindow = TimeSpan.FromSeconds(25),
            KeepAliveInterval = TimeSpan.FromMinutes(5),
        });
        await using var hostClient = await SignInAsync(bridge, guestA);
        await using var guest1 = await SignInAsync(bridge, guestB);
        await using var guest2 = await SignInAsync(bridge, guestC);

        string? lobbyId = null;
        try
        {
            _output.WriteLine($"commander gate: {host}:{port}, guests '{guestA}', '{guestB}' and '{guestC}'");

            await hostClient.SendAsync(new CreateLobbyMessage
            {
                SessionId = hostClient.SessionId,
                RequestId = "commander-create",
                Name = $"TCGBridge commander {stamp}",
                Format = LobbyFormat.FreeForAll,
                GameFormat = "commander",
                Commander = true,
                MaxPlayers = 3,
                AllowSpectators = false,
            });
            var created = await hostClient.ReceiveAsync<LobbyStateMessage>(
                state => state.RequestId == "commander-create", TimeSpan.FromSeconds(30));
            lobbyId = created.Lobby.LobbyId;
            Assert.Equal(3, created.Lobby.MaxPlayers);
            Assert.True(created.Lobby.Commander);
            _output.WriteLine($"  created table {lobbyId} '{created.Lobby.Name}' "
                + $"{created.Lobby.GameFormat}/{created.Lobby.Format}");

            var hostDeck = await ImportDeckAsync(hostClient, "commander-import-host",
                CommanderDeckText, "Bridge Live Commander");
            await ChooseAndWaitSeatedAsync(hostClient, "commander-choose-host", lobbyId, hostDeck);
            _output.WriteLine("  host seated");

            var guest1Deck = await ImportDeckAsync(guest1, "commander-import-1",
                CommanderDeckText, "Bridge Live Commander");
            await JoinAndWaitSeatedAsync(guest1, "commander-join-1", lobbyId, guest1Deck);
            _output.WriteLine("  guest 1 seated");

            var guest2Deck = await ImportDeckAsync(guest2, "commander-import-2",
                CommanderDeckText, "Bridge Live Commander");
            await JoinAndWaitSeatedAsync(guest2, "commander-join-2", lobbyId, guest2Deck);
            _output.WriteLine("  guest 2 seated");

            await hostClient.SendAsync(new StartMatchMessage
            {
                SessionId = hostClient.SessionId, RequestId = "commander-start", LobbyId = lobbyId,
            });
            var hostView = await hostClient.ReceiveAsync<ViewMessage>(
                message => message.View is not null, TimeSpan.FromSeconds(60));
            var guest1View = await guest1.ReceiveAsync<ViewMessage>(
                message => message.View is not null, TimeSpan.FromSeconds(60));
            var guest2View = await guest2.ReceiveAsync<ViewMessage>(
                message => message.View is not null, TimeSpan.FromSeconds(60));

            Assert.Equal(3, hostView.View!.Players.Count);
            Assert.Equal(3, guest1View.View!.Players.Count);
            Assert.Equal(3, guest2View.View!.Players.Count);
            Assert.Equal(3, new[]
            {
                hostView.View.Viewer, guest1View.View.Viewer, guest2View.View.Viewer,
            }.Distinct().Count());
            _output.WriteLine($"  viewers: {hostView.View.Viewer}, {guest1View.View.Viewer}, "
                + $"{guest2View.View.Viewer}; all three see {hostView.View.Players.Count} players");

            // A Commander free-for-all does not end on one concession; the gate only needs the
            // three-seat board. The last disposals leave the table to XMage's cleanup.
            foreach (var (client, requestId) in new[]
            {
                (hostClient, "commander-concede-host"),
                (guest1, "commander-concede-1"),
                (guest2, "commander-concede-2"),
            })
            {
                await client.SendAsync(new ConcedeMessage
                {
                    SessionId = client.SessionId, RequestId = requestId,
                });
            }
        }
        finally
        {
            if (lobbyId is not null)
            {
                await TryLeaveAsync(hostClient, lobbyId, "commander-leave-host");
                await TryLeaveAsync(guest1, lobbyId, "commander-leave-1");
                await TryLeaveAsync(guest2, lobbyId, "commander-leave-2");
            }
        }
    }

    private static async Task ChooseAndWaitSeatedAsync(
        BridgeClient client, string requestId, string lobbyId, string deckId)
    {
        await client.SendAsync(new ChooseDeckMessage
        {
            SessionId = client.SessionId, RequestId = requestId, LobbyId = lobbyId, DeckId = deckId,
        });
        await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == requestId
            && state.Lobby.Seats.Any(seat => seat.SessionId == client.SessionId && seat.Occupied),
            TimeSpan.FromSeconds(20));
    }

    private static async Task JoinAndWaitSeatedAsync(
        BridgeClient client, string requestId, string lobbyId, string deckId)
    {
        await client.SendAsync(new JoinLobbyMessage
        {
            SessionId = client.SessionId, RequestId = requestId, LobbyId = lobbyId, DeckId = deckId,
        });
        await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == requestId
            && state.Lobby.Seats.Any(seat => seat.SessionId == client.SessionId && seat.Occupied),
            TimeSpan.FromSeconds(20));
    }

    /// <summary>A unique guest name made only of ASCII letters, so a live run cannot collide with an old one.</summary>
    private static string GuestName(string prefix)
    {
        var hex = Guid.NewGuid().ToString("N");
        var letters = new string(hex.Select(character => (char)('a' + (character <= '9' ? character - '0' : character - 'a' + 10))).ToArray());
        // The live server accepted 14- and 15-character guest names and declined longer unique ones,
        // despite the reference client's 40-character rule; stay at the length that was measured.
        return prefix + letters[..4];
    }

    private static async Task<BridgeClient> SignInAsync(BridgeHost bridge, string name)
    {
        var client = await BridgeClient.ConnectAsync(bridge.Port);
        await client.SendAsync(new HelloMessage { DisplayName = name, RequestId = "hello-1" });
        await client.ReceiveAsync<WelcomeMessage>();
        return client;
    }

    /// <summary>
    /// Uploads the deck and consumes both answers the protocol sends: the import id and the room state
    /// that follows it. A client not in a room receives the empty room, which is still an answer.
    /// </summary>
    private static async Task<string> ImportDeckAsync(
        BridgeClient client, string requestId, string? text = null, string name = "Bridge Live Match")
    {
        await client.SendAsync(new ImportDeckMessage
        {
            SessionId = client.SessionId,
            RequestId = requestId,
            Name = name,
            Text = text ?? DeckText,
        });
        var imported = await client.ReceiveAsync<DeckImportedMessage>();
        await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == requestId);
        return imported.DeckId;
    }

    /// <summary>Leaving is best effort: the game may already have removed the table, and cleanup must not mask the result.</summary>
    private static async Task TryLeaveAsync(BridgeClient client, string lobbyId, string requestId)
    {
        try
        {
            await client.SendAsync(new LeaveLobbyMessage
            {
                SessionId = client.SessionId,
                RequestId = requestId,
                LobbyId = lobbyId,
            });
            await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == requestId, TimeSpan.FromSeconds(10));
        }
        catch (Exception)
        {
            // The socket or the table is already gone; the session disposal below is the real cleanup.
        }
    }
}
