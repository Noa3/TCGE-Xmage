// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Server;
using TCGEngine.XMage;
using TCGEngine.XMage.Bridge;
using Xunit.Abstractions;

namespace TCGEngine.Tests;

/// <summary>
/// Coming back to a running XMage match, against the fake server: a line to XMage cut while the match runs (the
/// bridge restores it with the old line's session id and XMage gives the seat back), and a program that ended (a new
/// bridge takes the seat back with the client's return ticket). What XMage does on such a sign-in is the fake's
/// <c>User.onReconnect</c> (<c>XmageBridgeFakeServer.Return.cs</c>); the assertions are on what the client reads and
/// on the calls the fake received.
/// </summary>
public sealed class XmageBridgeReturnTests
{
    private readonly ITestOutputHelper _output;

    public XmageBridgeReturnTests(ITestOutputHelper output) => _output = output;

    private const string DeckText = """
        #name Return Deck
        4 Lightning Bolt (M19) 123
        2 Mountain (M19) 261
        """;

    private const string Broke = "The line to the XMage server broke. The bridge is restoring it, and XMage holds your seat meanwhile.";
    private const string Back = "The line to the XMage server is back.";
    private const string Restoring = "The line to the XMage server is being restored. Try again when it is back.";

    private static BridgeConfig Config(FakeXmageServer server, TimeSpan? returnWindow = null) => new()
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
        ReturnWindow = returnWindow ?? TimeSpan.FromSeconds(60),
    };

    private static FakeXmageServer.FakeOptions Playing => new() { StartGame = true, ConfirmJoin = true };

    /// <summary>Signs in, creates a table, sits with a deck. Returns the client, the room and XMage's name for the player.</summary>
    private static async Task<(BridgeClient Client, string LobbyId, string Guest)> SitAsync(BridgeHost bridge, string name = "TCGBridgeBack")
    {
        var client = await BridgeClient.ConnectAsync(bridge.Port);
        await client.SendAsync(new HelloMessage { DisplayName = name, RequestId = "hello-1" });
        var welcome = await client.ReceiveAsync<WelcomeMessage>();
        await client.SendAsync(new CreateLobbyMessage
        {
            Name = "Return table", Format = LobbyFormat.Duel, GameFormat = "constructed", MaxPlayers = 2,
        }, "create-1");
        var lobbyId = (await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == "create-1")).Lobby.LobbyId;
        await client.SendAsync(new ImportDeckMessage { Name = "Return Deck", Text = DeckText }, "import-1");
        var deck = await client.ReceiveAsync<DeckImportedMessage>(message => message.RequestId == "import-1");
        await client.SendAsync(new ChooseDeckMessage { LobbyId = lobbyId, DeckId = deck.DeckId }, "choose-1");
        await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == "choose-1");
        return (client, lobbyId, welcome.DisplayName);
    }

    /// <summary><see cref="SitAsync"/>, then the start and the board.</summary>
    private static async Task<(BridgeClient Client, string LobbyId, string Guest)> PlayAsync(BridgeHost bridge, string name = "TCGBridgeBack")
    {
        var (client, lobbyId, guest) = await SitAsync(bridge, name);
        await client.SendAsync(new StartMatchMessage { LobbyId = lobbyId }, "start-1");
        await UntilAsync(client, "the start",
            message => message is LobbyStateMessage { RequestId: "start-1" },
            message => message is ViewMessage { View: not null });
        return (client, lobbyId, guest);
    }

    /// <summary>Reads until every condition was met by some message, and returns what was read. Fails naming what was seen.</summary>
    private static async Task<List<ServerMessage>> UntilAsync(BridgeClient client, string what, params Func<ServerMessage, bool>[] wanted)
    {
        var seen = new List<ServerMessage>();
        var open = wanted.ToList();
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (open.Count > 0 && DateTime.UtcNow < deadline)
        {
            ServerMessage message;
            try
            {
                // One read for the whole remaining time: a timed-out read cancels the WebSocket receive, which aborts
                // the socket for every later read.
                message = await client.ReceiveAnyAsync(deadline - DateTime.UtcNow);
            }
            catch (Xunit.Sdk.XunitException)
            {
                break;
            }

            seen.Add(message);
            open.RemoveAll(condition => condition(message));
        }

        if (open.Count > 0)
            throw new Xunit.Sdk.XunitException($"waiting for {what}, {open.Count} of {wanted.Length} never came; seen: "
                + string.Join(" | ", seen.Select(Describe)));
        return seen;
    }

    private static string Describe(ServerMessage message) => message switch
    {
        ErrorMessage error => $"Error[{error.RequestId}]({error.Reason})",
        LobbyStateMessage state => $"Lobby[{state.RequestId}]({state.Lobby.LobbyId},{state.CloseReason})",
        ViewMessage view => $"View({view.View?.PendingDecisions.Count ?? -1} decisions)",
        _ => message.GetType().Name,
    };

    private static async Task<T> WaitForAsync<T>(Func<T> read, Func<T, bool> done, string what, double seconds = 20)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(seconds);
        while (true)
        {
            var value = read();
            if (done(value)) return value;
            if (DateTime.UtcNow > deadline) throw new Xunit.Sdk.XunitException($"timed out waiting for {what}");
            await Task.Delay(50);
        }
    }

    private static bool Asks(ServerMessage message) => message is ViewMessage { View.PendingDecisions.Count: > 0 };

    private static async Task<string> TokenAsync(BridgeClient client, string lobbyId)
    {
        await client.SendAsync(new RejoinTokenMessage { SessionId = client.SessionId, RequestId = "token-1", LobbyId = lobbyId });
        var issued = await client.ReceiveAsync<RejoinTokenIssuedMessage>(message => message.RequestId == "token-1");
        Assert.Equal(lobbyId, issued.LobbyId);
        // A credential, like the own server's: no text of the message carries it.
        Assert.DoesNotContain(issued.RejoinToken, issued.ToString(), StringComparison.Ordinal);
        return issued.RejoinToken;
    }

    /// <summary>Answers the open keep-or-mulligan question with "keep" and waits for the answer XMage gets.</summary>
    private static async Task KeepAsync(BridgeClient client, FakeXmageServer server, ViewMessage asked, string guest, string requestId)
    {
        var before = server.AnswersByUser.Count;
        await client.SendAsync(new SubmitDecisionMessage
        {
            SessionId = client.SessionId, RequestId = requestId,
            DecisionId = asked.View!.PendingDecisions.Single().Id, SelectedOptionIds = new[] { XmagePromptMap.KeepHand },
        });
        await WaitForAsync(() => server.AnswersByUser, rows => rows.Skip(before).Contains($"{guest}:sendPlayerBoolean:false"),
            "the keep answer on the new line");
    }

    // ------------------------------------------------------------------ the parts

    [Fact]
    public void XmageReturnPausesStartAtOnceAndGrowToThirtySeconds()
    {
        var pauses = Enumerable.Range(0, 9).Select(attempt => (int)XmageLines.PauseBefore(attempt).TotalSeconds).ToArray();
        Assert.Equal(new[] { 0, 1, 2, 4, 8, 15, 30, 30, 30 }, pauses);
        // Inside the default window XMage's three minutes are never reached.
        Assert.True(new BridgeConfig().ReturnWindow < TimeSpan.FromMinutes(3) - new BridgeConfig().KeepAliveInterval);
    }

    [Fact]
    public void XmageReturnTicketCarriesTheSeatAndKeepsTheRestoreIdOutOfItsText()
    {
        var table = Guid.NewGuid();
        var game = Guid.NewGuid();
        var ticket = new XmageReturnTicket("127.0.0.1:17164", "noa", "11111111-2222-3333-4444-555555555555", table, game,
            new[] { "noa_h1" });
        var token = ticket.Encode();
        Assert.True(XmageReturnTicket.TryDecode(token, out var read));
        Assert.Equal(("127.0.0.1:17164", "noa", "11111111-2222-3333-4444-555555555555", table, (Guid?)game),
            (read!.Endpoint, read.Guest, read.RestoreSessionId, read.TableId, read.GameId));
        Assert.Equal(new[] { "noa_h1" }, read.Bots);
        Assert.DoesNotContain("11111111", ticket.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(token, new RejoinLobbyMessage { RejoinToken = token }.ToString(), StringComparison.Ordinal);

        Assert.False(XmageReturnTicket.TryDecode("own-server-token", out _));
        Assert.False(XmageReturnTicket.TryDecode(token[..^6] + "!!!!!!", out _));
    }

    [Theory]
    [InlineData(4)] // the greeting alone
    [InlineData(5)] // the greeting and the first byte of the message
    public async Task XmageCallbackSocketWaitsForAMessageThatComesAWhileAfterItsGreeting(int together)
    {
        var message = FakeXmageServer.NoticePush("later");
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var dialed = new System.Net.Sockets.TcpClient();
            await dialed.ConnectAsync(System.Net.IPAddress.Loopback, ((System.Net.IPEndPoint)listener.LocalEndpoint).Port);
            using var server = await listener.AcceptTcpClientAsync();
            server.NoDelay = true;
            using var channel = RemotingChannel.Open(dialed, "push", RemotingSocketKind.Callback, writeStreamHeader: false);
            var bytes = new byte[] { 0xAC, 0xED, 0x00, 0x05 }.Concat(message).ToArray();
            await server.GetStream().WriteAsync(bytes.AsMemory(0, together));
            var writing = Task.Run(async () =>
            {
                await Task.Delay(900); // more than three poll windows
                await server.GetStream().WriteAsync(bytes.AsMemory(together));
            });

            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
            JavaValue read;
            while (!channel.TryReadMessage(out read)) Assert.True(DateTime.UtcNow < deadline, "the message never arrived");
            await writing;
            Assert.Equal("SHOW_USERMESSAGE", XmageCallbacks.Read(read).Method);
        }
        finally
        {
            listener.Stop();
        }
    }

    // ------------------------------------------------------------------ a cut line

    [Fact]
    public async Task XmageBridgeRestoresACutLineAndThePlayerGetsSeatBoardAndQuestionBack()
    {
        using var server = FakeXmageServer.Start(Playing);
        await using var bridge = await BridgeHost.StartAsync(Config(server));
        var (client, lobbyId, guest) = await PlayAsync(bridge);
        await using (client)
        {
            server.PushGameMulliganPrompt();
            var asked = (ViewMessage)(await UntilAsync(client, "the question", Asks)).Last(Asks);
            var first = server.SignIns.Single(signIn => signIn.User == guest);

            server.Unreachable = true;
            server.Cut(guest);
            await UntilAsync(client, "the notice of the broken line", message => message is ErrorMessage { Reason: Broke },
                message => message is GameServerLineMessage { Lost: true });

            // An answer sent while the line is down is refused in words: the player gives it again later.
            await client.SendAsync(new SubmitDecisionMessage
            {
                SessionId = client.SessionId, RequestId = "while-down",
                DecisionId = asked.View!.PendingDecisions.Single().Id, SelectedOptionIds = new[] { XmagePromptMap.KeepHand },
            });
            var refused = await client.ReceiveAsync<ErrorMessage>(error => error.RequestId == "while-down");
            Assert.Equal(Restoring, refused.Reason);

            // First quickly, then with pauses: two tries against a server nobody reaches, then it is back.
            await WaitForAsync(() => server.RefusedDials, dials => dials >= 2, "two tries while the server is unreachable");
            server.Unreachable = false;
            var seen = await UntilAsync(client, "the seat, the board and the question again",
                message => message is ErrorMessage { Reason: Back },
                message => message is GameServerLineMessage { Lost: false },
                message => message is ViewMessage { View: not null } view && view.LobbyId == lobbyId,
                Asks);

            var restore = server.SignIns.Last(signIn => signIn.User == guest);
            Assert.Equal(first.SessionId, restore.RestoreId);
            Assert.Equal(1, server.Reconnects);
            // No goodbye on the broken line: XMage reads removeListener as leaving the table.
            Assert.DoesNotContain($"{guest}:removeListener", server.CallsByUser);
            // The chats are joined again on the new line, the game's among them.
            var calls = server.CallsByUser.ToList();
            var signedInAgain = calls.LastIndexOf($"{guest}:connectUser");
            Assert.Contains($"{guest}:chatJoin", calls.Skip(signedInAgain));
            Assert.Contains($"{guest}:gameJoin", calls.Skip(signedInAgain));
            Assert.Contains(FakeXmageServer.GameChat, server.JoinedChats);

            // The question XMage asked again is answered on the new line.
            await KeepAsync(client, server, (ViewMessage)seen.Last(Asks), guest, "after-return");
            _output.WriteLine(string.Join(" | ", seen.Select(Describe)));
        }
    }

    [Fact]
    public async Task XmageBridgeRestoresTheLineOfAPlayerSeatedAtAWaitingTable()
    {
        using var server = FakeXmageServer.Start(Playing);
        await using var bridge = await BridgeHost.StartAsync(Config(server));
        var (client, lobbyId, guest) = await SitAsync(bridge);
        await using (client)
        {
            server.Cut(guest);
            var seen = await UntilAsync(client, "the waiting room again",
                message => message is ErrorMessage { Reason: Broke },
                message => message is ErrorMessage { Reason: Back });
            Assert.Equal(server.SignIns.First(signIn => signIn.User == guest).SessionId, server.SignIns.Last().RestoreId);
            Assert.Contains("JOINED_TABLE", server.PushedMethods);

            // Still seated, as XMage has it.
            await client.SendAsync(new RequestViewMessage { LobbyId = lobbyId }, "view-1");
            var room = await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == "view-1");
            Assert.Contains(room.Lobby.Seats, seat => seat.SessionId == client.SessionId);
            Assert.DoesNotContain(seen, message => message is LobbyStateMessage { CloseReason: not null });
        }
    }

    [Fact]
    public async Task XmageBridgeEndsWithItsReasonWhenXmageNoLongerHoldsTheSeat()
    {
        using var server = FakeXmageServer.Start(Playing with { ForgetLostUsers = true });
        await using var bridge = await BridgeHost.StartAsync(Config(server));
        var (client, _, guest) = await PlayAsync(bridge);
        await using (client)
        {
            server.Cut(guest);
            var seen = await UntilAsync(client, "the end",
                message => message is ErrorMessage error && error.Reason.Contains("XMage did not give this seat back", StringComparison.Ordinal),
                message => message is LobbyStateMessage { CloseReason: LobbyStateMessage.ServerFaultCloseReason });
            Assert.Equal(2, server.SignIns.Count(signIn => signIn.User == guest));
            Assert.Equal(0, server.Reconnects);
            _output.WriteLine(string.Join(" | ", seen.Select(Describe)));
        }
    }

    [Fact]
    public async Task XmageBridgeGivesUpAfterItsReturnWindowWithTheReason()
    {
        using var server = FakeXmageServer.Start(Playing);
        await using var bridge = await BridgeHost.StartAsync(Config(server, TimeSpan.FromSeconds(4)));
        var (client, _, guest) = await PlayAsync(bridge);
        await using (client)
        {
            server.Unreachable = true;
            server.Cut(guest);
            await UntilAsync(client, "the end after the window",
                message => message is ErrorMessage { Reason: Broke },
                message => message is ErrorMessage error && error.Reason.Contains("could not be restored within 4 seconds", StringComparison.Ordinal),
                message => message is LobbyStateMessage { CloseReason: LobbyStateMessage.ServerFaultCloseReason });
            Assert.InRange(server.RefusedDials, 2, 4);
        }
    }

    [Fact]
    public async Task XmageBridgeNamesTheVersionWhenANewerServerDropsTheLineRightAfterACall()
    {
        using var server = FakeXmageServer.Start(Playing with { Version = "1.4.99-V1" });
        await using var bridge = await BridgeHost.StartAsync(Config(server));
        var (client, _, guest) = await PlayAsync(bridge);
        await using (client)
        {
            server.PushGameMulliganPrompt();
            var asked = (ViewMessage)(await UntilAsync(client, "the question", Asks)).Last(Asks);
            server.DropOn = "sendPlayerBoolean";
            await client.SendAsync(new SubmitDecisionMessage
            {
                SessionId = client.SessionId, RequestId = "keep",
                DecisionId = asked.View!.PendingDecisions.Single().Id, SelectedOptionIds = new[] { XmagePromptMap.KeepHand },
            });
            var seen = await UntilAsync(client, "the end naming the version",
                message => message is ErrorMessage error && error.Reason.Contains("runs version 1.4.99-V1, which is newer than this game", StringComparison.Ordinal)
                    && error.Reason.Contains("sendPlayerBoolean", StringComparison.Ordinal),
                message => message is LobbyStateMessage { CloseReason: LobbyStateMessage.ServerFaultCloseReason });
            // The same answer would only meet the same refusal: no second line is opened.
            Assert.Single(server.SignIns, signIn => signIn.User == guest);
            _output.WriteLine(string.Join(" | ", seen.Select(Describe)));
        }
    }

    [Fact]
    public async Task XmageMessageNobodyCanReadCostsTheLineAndNotTheSeatUntilItComesWithEveryNewLine()
    {
        using var server = FakeXmageServer.Start(Playing);
        await using var bridge = await BridgeHost.StartAsync(Config(server));
        var (client, _, guest) = await PlayAsync(bridge);
        await using (client)
        {
            for (var line = 1; line <= 2; line++)
            {
                server.PushUnreadable();
                await UntilAsync(client, $"line {line} back after the unreadable message", message => message is GameServerLineMessage { Lost: true },
                    message => message is GameServerLineMessage { Lost: false }, message => message is ViewMessage { View: not null });
                Assert.Equal(line, server.Reconnects);
            }

            server.PushUnreadable();
            await UntilAsync(client, "the end in a sentence",
                message => message is ErrorMessage error && error.Reason.Contains("An XMage message could not be read, so this session stopped", StringComparison.Ordinal));
            Assert.Equal(3, server.SignIns.Count(signIn => signIn.User == guest));
        }
    }

    // ------------------------------------------------------------------ host bots

    /// <summary>A host at a started two-seat table whose other seat is a host bot (a guest session of its own).</summary>
    private static async Task<(BridgeClient Client, string LobbyId, string Guest, string Bot)> PlayWithBotAsync(BridgeHost bridge, FakeXmageServer server)
    {
        var (client, lobbyId, guest) = await SitAsync(bridge);
        await client.SendAsync(new SetSeatBotMessage { LobbyId = lobbyId, Seat = 1, IsBot = true }, "bot-1");
        await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == "bot-1", TimeSpan.FromSeconds(20));
        await client.SendAsync(new StartMatchMessage { LobbyId = lobbyId }, "start-1");
        await UntilAsync(client, "the start", message => message is LobbyStateMessage { RequestId: "start-1" },
            message => message is ViewMessage { View: not null });
        var bot = server.SignIns.Select(signIn => signIn.User).First(user => user != guest);
        await WaitForAsync(() => server.CallsByUser, calls => calls.Contains($"{bot}:gameJoin"), "the bot joining the game");
        await Task.Delay(500);
        return (client, lobbyId, guest, bot);
    }

    [Fact]
    public async Task XmageHostBotGetsItsCutLineBackAndAnswersTheQuestionOnTheNewOne()
    {
        using var server = FakeXmageServer.Start(Playing);
        await using var bridge = await BridgeHost.StartAsync(Config(server));
        var (client, _, guest, bot) = await PlayWithBotAsync(bridge, server);
        await using (client)
        {
            var first = server.SignIns.Single(signIn => signIn.User == bot);
            server.Cut(bot);
            await WaitForAsync(() => server.SignIns, signIns => signIns.Count(signIn => signIn.User == bot) == 2, "the bot signing in again");
            Assert.Equal(first.SessionId, server.SignIns.Last(signIn => signIn.User == bot).RestoreId);
            Assert.Equal(1, server.Reconnects);
            // The player's own line was not touched, and the player was not told anything about the bot's.
            Assert.Single(server.SignIns, signIn => signIn.User == guest);

            await Task.Delay(800);
            var before = server.AnswersByUser.Count;
            server.PushGameMulliganPrompt();
            await WaitForAsync(() => server.AnswersByUser, rows => rows.Skip(before).Contains($"{bot}:sendPlayerBoolean:false"),
                "the bot keeping its hand on the new line");
        }
    }

    [Fact]
    public async Task XmageBridgeTellsThePlayerTheirBotsDidNotComeBackAfterTheProgramEnded()
    {
        using var server = FakeXmageServer.Start(Playing);
        string lobbyId, token, bot;
        await using (var first = await BridgeHost.StartAsync(Config(server)))
        {
            BridgeClient client;
            (client, lobbyId, _, bot) = await PlayWithBotAsync(first, server);
            token = await TokenAsync(client, lobbyId);
            Assert.True(XmageReturnTicket.TryDecode(token, out var ticket));
            Assert.Equal(new[] { bot }, ticket!.Bots);
            await client.DisposeAsync();
        }

        await using var second = await BridgeHost.StartAsync(Config(server));
        await using var back = await BridgeClient.ConnectAsync(second.Port);
        await back.SendAsync(new HelloMessage { DisplayName = "TCGBridgeBack", RequestId = "hello-back", ReturnLobbyId = lobbyId, RejoinToken = token });
        await back.ReceiveAsync<WelcomeMessage>();
        await back.SendAsync(new RejoinLobbyMessage { SessionId = back.SessionId, RequestId = "rejoin-1", LobbyId = lobbyId, RejoinToken = token });
        await UntilAsync(back, "the seat and the notice about the bot",
            message => message is LobbyStateMessage { RequestId: "rejoin-1" },
            message => message is ErrorMessage error && error.Reason == $"Your bots at this table ({bot}) ended with the program and do not "
                + "come back: XMage counts their seats as given up.");
    }

    // ------------------------------------------------------------------ a program that ended

    [Fact]
    public async Task XmageBridgeKeepsTheSeatWhenTheProgramClosesAndANewBridgeTakesItBackWithTheTicket()
    {
        using var server = FakeXmageServer.Start(Playing);
        string lobbyId, guest, token;
        await using (var first = await BridgeHost.StartAsync(Config(server)))
        {
            BridgeClient client;
            (client, lobbyId, guest) = await PlayAsync(first);
            token = await TokenAsync(client, lobbyId);
            Assert.True(XmageReturnTicket.TryDecode(token, out var ticket));
            Assert.Equal((guest, server.SignIns.Single().SessionId, lobbyId), (ticket!.Guest, ticket.RestoreSessionId, ticket.LobbyId));
            await client.DisposeAsync();
            await WaitForAsync(() => server.CallsByUser, calls => calls.Contains($"{guest}:$DISCONNECT$"), "the line's goodbye");
        }

        // The goodbye ended the lease and kept the seat: no removeListener, which would have taken the user off the table.
        Assert.DoesNotContain($"{guest}:removeListener", server.CallsByUser);

        await using var second = await BridgeHost.StartAsync(Config(server));
        await using var back = await BridgeClient.ConnectAsync(second.Port);
        var initsBefore = server.PushedMethods.Count(method => method == "GAME_INIT");
        await back.SendAsync(new HelloMessage { DisplayName = "TCGBridgeBack", RequestId = "hello-back", ReturnLobbyId = lobbyId, RejoinToken = token });
        var welcome = await back.ReceiveAsync<WelcomeMessage>();
        Assert.Equal(guest, welcome.DisplayName);
        Assert.Equal(server.SignIns.First().SessionId, server.SignIns.Last().RestoreId);

        await back.SendAsync(new RejoinLobbyMessage { SessionId = back.SessionId, RequestId = "rejoin-1", LobbyId = lobbyId, RejoinToken = token });
        await UntilAsync(back, "the seat and the board",
            message => message is LobbyStateMessage { RequestId: "rejoin-1", Lobby.Started: true } state
                && state.Lobby.LobbyId == lobbyId && state.Lobby.Seats.Any(seat => seat.SessionId == back.SessionId),
            message => message is ViewMessage { View: not null });

        // The fake answers gameJoin with one more GAME_INIT (XMage does not), which would close a question pushed before it.
        await WaitForAsync(() => server.PushedMethods.Count(method => method == "GAME_INIT"), inits => inits >= initsBefore + 2,
            "the board from the sign-in and from the join");
        await Task.Delay(300);
        server.PushGameMulliganPrompt();
        var asked = (ViewMessage)(await UntilAsync(back, "the question on the new bridge", Asks)).Last(Asks);
        await KeepAsync(back, server, asked, guest, "keep-back");

        // The next ticket names the new line.
        Assert.True(XmageReturnTicket.TryDecode(await TokenAsync(back, lobbyId), out var next));
        Assert.Equal(server.SignIns.Last().SessionId, next!.RestoreSessionId);
    }

    [Fact]
    public async Task XmageBridgeTakesTheSeatBackAfterAKilledProgramFromAPlainHelloAndTheReturnButton()
    {
        using var server = FakeXmageServer.Start(Playing);
        string lobbyId, guest, token;
        // A bridge that does not restore lines by itself, so the cut is the end of the program: no goodbye at all.
        await using (var first = await BridgeHost.StartAsync(Config(server, TimeSpan.Zero)))
        {
            BridgeClient client;
            (client, lobbyId, guest) = await PlayAsync(first);
            await using (client)
            {
                token = await TokenAsync(client, lobbyId);
                server.Cut(guest);
                await UntilAsync(client, "the end of the first bridge",
                    message => message is LobbyStateMessage { CloseReason: LobbyStateMessage.ServerFaultCloseReason });
            }
        }

        Assert.DoesNotContain($"{guest}:$DISCONNECT$", server.CallsByUser);
        // The server lets the cut line go in its own time; a new line of the same user signs in after that.
        await WaitForAsync(() => server.OpenLines(guest), lines => lines == 0, "the fake letting the cut line go");
        await using var second = await BridgeHost.StartAsync(Config(server));
        await using var back = await BridgeClient.ConnectAsync(second.Port);
        var initsBefore = server.PushedMethods.Count(method => method == "GAME_INIT");
        await back.SendAsync(new HelloMessage { DisplayName = "TCGBridgeBack", RequestId = "hello-plain" });
        await back.ReceiveAsync<WelcomeMessage>();
        await back.SendAsync(new RejoinLobbyMessage { SessionId = back.SessionId, RequestId = "rejoin-1", LobbyId = lobbyId, RejoinToken = token });
        await UntilAsync(back, "the seat and the board",
            message => message is LobbyStateMessage { RequestId: "rejoin-1", Lobby.Started: true } state
                && state.Lobby.Seats.Any(seat => seat.SessionId == back.SessionId),
            message => message is ViewMessage { View: not null });
        Assert.Equal(server.SignIns.First().SessionId, server.SignIns.Last().RestoreId);

        // The fake answers gameJoin with one more GAME_INIT (XMage does not), which would close a question pushed before it.
        await WaitForAsync(() => server.PushedMethods.Count(method => method == "GAME_INIT"), inits => inits >= initsBefore + 2,
            "the board from the sign-in and from the join");
        await Task.Delay(300);
        server.PushGameMulliganPrompt();
        var asked = (ViewMessage)(await UntilAsync(back, "the question", Asks)).Last(Asks);
        await KeepAsync(back, server, asked, guest, "keep-back");
    }

    [Fact]
    public async Task XmageBridgeRefusesATicketForNothingOrForAnotherServerInTheOwnServersWords()
    {
        using var server = FakeXmageServer.Start(Playing);
        await using var bridge = await BridgeHost.StartAsync(Config(server));

        await using (var stranger = await BridgeClient.ConnectAsync(bridge.Port))
        {
            await stranger.SendAsync(new HelloMessage { DisplayName = "TCGBridgeBack", RequestId = "hello-1", RejoinToken = "made-up" });
            var refused = await stranger.ReceiveAsync<ErrorMessage>(error => error.RequestId == "hello-1");
            Assert.Equal("The match you want to return to no longer exists.", refused.Reason);
        }

        var elsewhere = new XmageReturnTicket("elsewhere.example:17171", "tcgbridgeback", Guid.NewGuid().ToString(), Guid.NewGuid(), null,
            Array.Empty<string>());
        await using (var traveller = await BridgeClient.ConnectAsync(bridge.Port))
        {
            await traveller.SendAsync(new HelloMessage { DisplayName = "TCGBridgeBack", RequestId = "hello-2", RejoinToken = elsewhere.Encode() });
            var refused = await traveller.ReceiveAsync<ErrorMessage>(error => error.RequestId == "hello-2");
            Assert.Equal($"That seat is on the XMage server at elsewhere.example:17171, and this bridge serves 127.0.0.1:{server.InvokerPort}.",
                refused.Reason);
        }

        var (client, lobbyId, _) = await SitAsync(bridge);
        await using (client)
        {
            // Before the start there is no running game to come back to.
            await client.SendAsync(new RejoinTokenMessage { SessionId = client.SessionId, RequestId = "token-early", LobbyId = lobbyId });
            var early = await client.ReceiveAsync<ErrorMessage>(error => error.RequestId == "token-early");
            Assert.Equal("You are not seated in this game - ask for the token before you lose the connection.", early.Reason);
        }

        // A ticket XMage holds nothing for: refused at the hello, and nothing is taken off any table.
        var gone = new XmageReturnTicket($"127.0.0.1:{server.InvokerPort}", "tcgbridgegone", Guid.NewGuid().ToString(), Guid.NewGuid(),
            Guid.NewGuid(), Array.Empty<string>());
        await using (var late = await BridgeClient.ConnectAsync(bridge.Port))
        {
            await late.SendAsync(new HelloMessage { DisplayName = "TCGBridgeGone", RequestId = "hello-3", RejoinToken = gone.Encode() });
            var refused = await late.ReceiveAsync<ErrorMessage>(error => error.RequestId == "hello-3", TimeSpan.FromSeconds(15));
            Assert.Equal("The match you want to return to no longer exists.", refused.Reason);
            Assert.DoesNotContain("tcgbridgegone:removeListener", server.CallsByUser);
        }
    }
}
