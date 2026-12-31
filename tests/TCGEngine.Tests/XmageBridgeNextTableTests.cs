// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Server;
using TCGEngine.XMage.Bridge;

namespace TCGEngine.Tests;

/// <summary>
/// What comes after a game at an XMage table, end to end through the bridge and the fake server: the host's next
/// table, the guest who is taken along, the next game of a longer match, and the ways out of a room.
/// </summary>
/// <remarks>
/// XMage closes a table with its match and tells nobody about a new one, so everything here is the bridge's doing.
/// What a test asserts is the calls the fake received and the messages a client of this protocol gets.
/// </remarks>
public sealed class XmageBridgeNextTableTests
{
    private const string HostName = "TCGBridgeHost";

    private const string HostDeck = """
        #name Host Deck
        4 Lightning Bolt (M19) 123
        2 Mountain (M19) 261
        """;

    private const string BotDeck = """
        #name Bot Deck
        4 Llanowar Elves (M19) 314
        2 Forest (M19) 280
        """;

    private static async Task<(FakeXmageServer Server, BridgeHost Bridge)> StartAsync(bool gameAi = false, double pause = 60, double confirmAfter = 0)
    {
        var server = FakeXmageServer.Start(new FakeXmageServer.FakeOptions
        {
            OfferComputerMad = gameAi, StartGame = true, ConfirmJoinAfter = TimeSpan.FromSeconds(confirmAfter),
        });
        var bridge = await BridgeHost.StartAsync(new BridgeConfig
        {
            XmageHost = "127.0.0.1",
            XmagePort = server.InvokerPort,
            Port = 0,
            QuietLogs = true,
            JoinConfirmationWindow = TimeSpan.FromSeconds(4),
            RefusalNoticeWindow = TimeSpan.FromSeconds(1),
            GameStartWindow = TimeSpan.FromSeconds(6),
            BotSeatConfirmationWindow = TimeSpan.FromSeconds(4),
            KeepAliveInterval = TimeSpan.FromMinutes(5),
            NextGamePause = TimeSpan.FromSeconds(pause),
            NextTablePoll = TimeSpan.FromMilliseconds(200),
        });
        return (server, bridge);
    }

    private static async Task<BridgeClient> SignInAsync(BridgeHost bridge, string name)
    {
        var client = await BridgeClient.ConnectAsync(bridge.Port);
        await client.SendAsync(new HelloMessage { DisplayName = name, RequestId = "hello-1" });
        await client.ReceiveAsync<WelcomeMessage>();
        return client;
    }

    private static async Task<LobbyView> AnswerAsync(BridgeClient client, ClientMessage message, string requestId)
    {
        await client.SendAsync(message, requestId);
        while (true)
        {
            var next = await client.ReceiveAnyAsync(TimeSpan.FromSeconds(20));
            if (next is ErrorMessage error && error.RequestId == requestId)
                throw new Xunit.Sdk.XunitException($"{requestId} was refused: {error.Reason}");
            if (next is LobbyStateMessage state && state.RequestId == requestId) return state.Lobby;
        }
    }

    private static async Task<string> RefusalAsync(BridgeClient client, ClientMessage message, string requestId)
    {
        await client.SendAsync(message, requestId);
        while (true)
        {
            var next = await client.ReceiveAnyAsync(TimeSpan.FromSeconds(20));
            if (next is ErrorMessage error && error.RequestId == requestId) return error.Reason;
            if (next is LobbyStateMessage state && state.RequestId == requestId)
                throw new Xunit.Sdk.XunitException($"{requestId} was answered with a room instead of a refusal");
        }
    }

    private static async Task<string> ImportAsync(BridgeClient client, string text, string requestId, string lobbyId = "", int? targetSeat = null)
    {
        await client.SendAsync(new ImportDeckMessage { Name = "deck", Text = text, LobbyId = lobbyId, TargetSeat = targetSeat }, requestId);
        var imported = await client.ReceiveAsync<DeckImportedMessage>(message => message.RequestId == requestId);
        await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == requestId);
        return imported.DeckId;
    }

    private static CreateLobbyMessage Table(int players, int botSeats = 0) => new()
    {
        Name = "Friday table", Format = LobbyFormat.FreeForAll, GameFormat = "constructed", MaxPlayers = players,
        BotSeats = botSeats, AllowSpectators = true, Password = "sesame",
    };

    /// <summary>The host's table with the host's deck in its first seat.</summary>
    private static async Task<string> HostAsync(BridgeClient host, int players, int botSeats = 0)
    {
        var id = (await AnswerAsync(host, Table(players, botSeats), "create-1")).LobbyId;
        var deck = await ImportAsync(host, HostDeck, "import-host", id);
        await AnswerAsync(host, new ChooseDeckMessage { LobbyId = id, DeckId = deck }, "host-sit");
        return id;
    }

    private static async Task PlayAsync(BridgeClient host, string id, string requestId, params BridgeClient[] others)
    {
        await host.SendAsync(new StartMatchMessage { LobbyId = id }, requestId);
        foreach (var client in others.Prepend(host))
            await client.ReceiveAsync<ViewMessage>(message => message.View is not null, TimeSpan.FromSeconds(20));
    }

    private static async Task EndAsync(FakeXmageServer server, string state, params BridgeClient[] clients)
    {
        server.SetCreatedState(state);
        server.PushGameOver(won: true);
        foreach (var client in clients) await client.ReceiveAsync<MatchOverMessage>();
    }

    private static async Task WaitForAsync(Func<bool> done, string what, double seconds = 12)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(seconds);
        while (!done())
        {
            if (DateTime.UtcNow > deadline) throw new Xunit.Sdk.XunitException($"timed out waiting for {what}");
            await Task.Delay(50);
        }
    }

    // ---------------------------------------------------------------- the host's next table

    [Fact]
    public async Task XmageNextTableIsTheSameTableAgainWithTheHostAndTheBotsInTheirSeats()
    {
        var (server, bridge) = await StartAsync(gameAi: true);
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge, HostName))
        {
            var id = await HostAsync(host, players: 3, botSeats: 2);
            await ImportAsync(host, BotDeck, "import-bot", id, targetSeat: 2);
            await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 1, IsBot = true }, "bot-1");
            var first = await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 2, IsBot = true }, "bot-2");
            await PlayAsync(host, id, "start-1");
            await EndAsync(server, "FINISHED", host);

            var next = await AnswerAsync(host, new RematchMessage { LobbyId = id }, "again-1");

            Assert.NotEqual(id, next.LobbyId);
            Assert.Equal(server.Created!.Id.ToString("N"), next.LobbyId);
            Assert.False(next.Started);
            Assert.Equal(host.SessionId, next.HostSessionId);
            Assert.Equal((first.Name, first.GameFormat, first.MaxPlayers, first.RequiresPassword, first.AllowSpectators),
                (next.Name, next.GameFormat, next.MaxPlayers, next.RequiresPassword, next.AllowSpectators));
            Assert.Equal(first.Seats.Select(seat => (seat.DisplayName, seat.Occupied, seat.IsBot, seat.DeckName)),
                next.Seats.Select(seat => (seat.DisplayName, seat.Occupied, seat.IsBot, seat.DeckName)));

            // And it plays: the bots are handed over again, each with its own deck.
            await PlayAsync(host, next.LobbyId, "start-2");
            Assert.Equal(new[] { "Host Deck", "Bot Deck", "Host Deck", "Bot Deck" },
                server.Joins.Where(join => join.PlayerType != "HUMAN").Select(join => join.DeckName));
        }
    }

    [Fact]
    public async Task XmageNextTableKeepsTheHostsOwnBotsAndTheirSessions()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge, HostName))
        {
            var id = await HostAsync(host, players: 3);
            await ImportAsync(host, BotDeck, "import-bot", id, targetSeat: 2);
            await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 1, IsBot = true }, "bot-1");
            var first = await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 2, IsBot = true }, "bot-2");
            await PlayAsync(host, id, "start-1");
            await EndAsync(server, "FINISHED", host);
            var signIns = server.CallsByUser.Count(call => call.EndsWith(":connectUser", StringComparison.Ordinal));

            var next = await AnswerAsync(host, new RematchMessage { LobbyId = id }, "again-1");
            while (next.Seats.Any(seat => !seat.Occupied))
                next = (await host.ReceiveAsync<LobbyStateMessage>(state => state.Lobby.LobbyId == next.LobbyId)).Lobby;

            Assert.Equal(first.Seats.Select(seat => (seat.DisplayName, seat.IsBot, seat.DeckName)),
                next.Seats.Select(seat => (seat.DisplayName, seat.IsBot, seat.DeckName)));
            Assert.Equal(signIns, server.CallsByUser.Count(call => call.EndsWith(":connectUser", StringComparison.Ordinal)));
            await PlayAsync(host, next.LobbyId, "start-2");
        }
    }

    [Fact]
    public async Task XmageNextTableThatRefusesTheHostsDeckLeavesThePlayerWhereTheyAre()
    {
        string? notice = null;
        var server = FakeXmageServer.Start(new FakeXmageServer.FakeOptions { StartGame = true, HumanJoinRefusal = _ => notice });
        using (server)
        await using (var bridge = await BridgeHost.StartAsync(new BridgeConfig
        {
            XmageHost = "127.0.0.1", XmagePort = server.InvokerPort, Port = 0, QuietLogs = true,
            JoinConfirmationWindow = TimeSpan.FromSeconds(4), RefusalNoticeWindow = TimeSpan.FromSeconds(1),
            GameStartWindow = TimeSpan.FromSeconds(6), KeepAliveInterval = TimeSpan.FromMinutes(5),
        }))
        await using (var host = await SignInAsync(bridge, HostName))
        {
            var id = await HostAsync(host, players: 2);
            await PlayAsync(host, id, "start-1");
            await EndAsync(server, "FINISHED", host);

            notice = "Deck is not legal";
            Assert.Contains(notice, await RefusalAsync(host, new RematchMessage { LobbyId = id }, "again-1"));

            // The refused table is given back, and the way out of the finished one still works.
            Assert.Contains($"{HostName}:{server.Created!.Id:N}", server.Leaves);
            Assert.Empty((await AnswerAsync(host, new LeaveLobbyMessage(), "leave-1")).LobbyId);
        }
    }

    // ---------------------------------------------------------------- the guest

    [Fact]
    public async Task XmageNextTableIsShownToTheGuestWhoTakesTheSeatThemselves()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge, HostName))
        {
            var id = await HostAsync(host, players: 2);
            await using var guest = await SignInAsync(bridge, "TCGBridgeGuest");
            var deck = await ImportAsync(guest, BotDeck, "import-guest");
            await AnswerAsync(guest, new JoinLobbyMessage { LobbyId = id, DeckId = deck, Password = "sesame" }, "guest-join");
            await PlayAsync(host, id, "start-1", guest);
            await EndAsync(server, "FINISHED", host, guest);
            Assert.Contains("only its host", await RefusalAsync(guest, new RematchMessage { LobbyId = id }, "guest-again"));

            var next = await AnswerAsync(host, new RematchMessage { LobbyId = id }, "again-1");

            var shown = (await guest.ReceiveAsync<LobbyStateMessage>(state => state.Lobby.LobbyId == next.LobbyId)).Lobby;
            Assert.False(shown.Started);
            Assert.NotEqual(guest.SessionId, shown.HostSessionId);
            Assert.DoesNotContain(shown.Seats, seat => seat.SessionId == guest.SessionId);
            Assert.DoesNotContain(server.Joins, join => join.Caller == "TCGBridgeGuest" && server.Joins.Count(other => other.Caller == join.Caller) > 1);

            // The seat is one press away, with the deck of the last match.
            var seated = await AnswerAsync(guest, new JoinLobbyMessage { LobbyId = next.LobbyId, Password = "sesame" }, "guest-sit");
            Assert.Contains(seated.Seats, seat => seat.SessionId == guest.SessionId && seat.DeckName == "Bot Deck");
            await PlayAsync(host, next.LobbyId, "start-2", guest);
        }
    }

    [Fact]
    public async Task XmageNextTableRoomFollowsItsSeatsAndCanBeLeftWithoutOne()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge, HostName))
        {
            var id = await HostAsync(host, players: 3);
            await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 1, IsBot = true }, "bot-1");
            await using var guest = await SignInAsync(bridge, "TCGBridgeGuest");
            var deck = await ImportAsync(guest, BotDeck, "import-guest");
            await AnswerAsync(guest, new JoinLobbyMessage { LobbyId = id, DeckId = deck, Password = "sesame" }, "guest-join");
            await PlayAsync(host, id, "start-1", guest);
            await EndAsync(server, "FINISHED", host, guest);
            var next = await AnswerAsync(host, new RematchMessage { LobbyId = id }, "again-1");
            await guest.ReceiveAsync<LobbyStateMessage>(state => state.Lobby.LobbyId == next.LobbyId);

            // Nobody pushes a room to a visitor; the bridge looks for them.
            var bot = (await host.ReceiveAsync<LobbyStateMessage>(state => state.Lobby.Seats.Count(seat => seat.Occupied) == 2)).Lobby.Seats[1];
            Assert.True(bot.IsBot);
            await AnswerAsync(host, new SetSeatBotMessage { LobbyId = next.LobbyId, Seat = 2, IsBot = true }, "bot-2");
            await guest.ReceiveAsync<LobbyStateMessage>(state => state.Lobby.LobbyId == next.LobbyId && state.Lobby.Seats.All(seat => seat.Occupied));

            var leaves = server.Leaves.Count;
            Assert.Empty((await AnswerAsync(guest, new LeaveLobbyMessage(), "guest-leave")).LobbyId);
            Assert.Equal(leaves, server.Leaves.Count); // no seat, nothing to give back
        }
    }

    // ---------------------------------------------------------------- between two games of a match

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task XmageNextGameTakesTheSameDeckOnceWhetherThePlayerPressesAgainOrNot(bool pressed)
    {
        var (server, bridge) = await StartAsync(pause: 1.5);
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge, HostName))
        {
            var id = await HostAsync(host, players: 2);
            await PlayAsync(host, id, "start-1");
            await EndAsync(server, "SIDEBOARDING", host);
            server.PushSideboard(server.Created!.Id);
            await host.ReceiveAsync<ErrorMessage>(message => message.Reason.StartsWith("The match goes on", StringComparison.Ordinal));
            Assert.DoesNotContain("deckSubmit", server.Called);

            if (pressed) Assert.Equal(id, (await AnswerAsync(host, new RematchMessage { LobbyId = id }, "again-1")).LobbyId);
            await WaitForAsync(() => server.Called.Contains("deckSubmit"), "the deck for the next game");
            await Task.Delay(2000); // longer than the pause
            Assert.Equal(1, server.Called.Count(call => call == "deckSubmit"));

            server.SetCreatedState("DUELING");
            server.PushStartGame(server.Created!.Id);
            await host.ReceiveAsync<ViewMessage>(message => message.View is { Outcome: null }, TimeSpan.FromSeconds(20));
        }
    }

    [Fact]
    public async Task XmageNextGameIsLeftByAPlayerWhoWentBetweenTheGames()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge, HostName))
        {
            var id = await HostAsync(host, players: 2);
            await PlayAsync(host, id, "start-1");
            await EndAsync(server, "SIDEBOARDING", host);
            server.PushSideboard(server.Created!.Id);
            await host.ReceiveAsync<ErrorMessage>(message => message.Reason.StartsWith("The match goes on", StringComparison.Ordinal));

            Assert.Empty((await AnswerAsync(host, new LeaveLobbyMessage(), "leave-1")).LobbyId);
            Assert.Contains("deckSubmit", server.Called); // nobody waits for this seat
            Assert.DoesNotContain("matchQuit", server.Called);

            var joins = server.Called.Count(call => call == "gameJoin");
            server.PushStartGame(server.Created!.Id);
            await WaitForAsync(() => server.Called.Contains("matchQuit"), "the goodbye in the next game");
            Assert.Equal(joins, server.Called.Count(call => call == "gameJoin"));
        }
    }

    /// <summary>A game somebody else started is not the answer to this player's own start, however long ago it was.</summary>
    [Fact]
    public async Task XmageHostWhoWasAGuestBeforeWaitsForTheGameOfTheirOwnTable()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge, HostName))
        {
            var id = await HostAsync(host, players: 2);
            await using var guest = await SignInAsync(bridge, "TCGBridgeGuest");
            var deck = await ImportAsync(guest, BotDeck, "import-guest");
            await AnswerAsync(guest, new JoinLobbyMessage { LobbyId = id, DeckId = deck, Password = "sesame" }, "guest-join");
            await PlayAsync(host, id, "start-1", guest);
            await EndAsync(server, "FINISHED", host, guest);
            await AnswerAsync(guest, new LeaveLobbyMessage(), "guest-leave");

            var own = await HostAsync(guest, players: 2);
            server.MuteStarts = true;
            Assert.Contains("never named a game", await RefusalAsync(guest, new StartMatchMessage { LobbyId = own }, "start-own"));

            server.MuteStarts = false;
            await PlayAsync(guest, own, "start-again");
        }
    }

    // ---------------------------------------------------------------- the way out before the start

    [Fact]
    public async Task XmageHostLeavesTheirOwnTableBeforeADeckTookTheirSeat()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge, HostName))
        {
            var id = (await AnswerAsync(host, Table(players: 2), "create-1")).LobbyId;

            Assert.Empty((await AnswerAsync(host, new LeaveLobbyMessage(), "leave-1")).LobbyId);

            // Its owner's goodbye is what makes XMage remove a waiting table.
            Assert.Contains($"{HostName}:{id}", server.Leaves);
            // A deck chosen in the lobby is for the next table, not for the one that is gone.
            var deck = await ImportAsync(host, HostDeck, "import-1");
            await AnswerAsync(host, new ChooseDeckMessage { DeckId = deck }, "choose-1");
            Assert.DoesNotContain("roomJoinTable", server.Called);
            Assert.Equal("You are not in a lobby.", await RefusalAsync(host, new LeaveLobbyMessage(), "leave-2"));
        }
    }

    /// <summary>
    /// XMage confirms a seat with a push, and the bridge has two readers for pushes. Whichever gets this one, the
    /// player sits at once: the window (four seconds here, eight for a player) is for a server that says nothing.
    /// </summary>
    [Fact]
    public async Task XmageSeatIsTakenWithoutWaitingForTheEndOfTheConfirmationWindow()
    {
        var (server, bridge) = await StartAsync(confirmAfter: 0.03);
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge, HostName))
        {
            var deck = await ImportAsync(host, HostDeck, "import-host");
            var slowest = TimeSpan.Zero;
            for (var turn = 0; turn < 10; turn++)
            {
                var id = (await AnswerAsync(host, Table(players: 2), $"create-{turn}")).LobbyId;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                await AnswerAsync(host, new ChooseDeckMessage { LobbyId = id, DeckId = deck }, $"sit-{turn}");
                if (clock.Elapsed > slowest) slowest = clock.Elapsed;
                await AnswerAsync(host, new LeaveLobbyMessage(), $"leave-{turn}");
            }

            Assert.True(slowest < TimeSpan.FromSeconds(2), $"one of ten seats took {slowest.TotalSeconds:0.0} s");
        }
    }
}
