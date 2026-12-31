// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Server;
using TCGEngine.XMage;
using TCGEngine.XMage.Bridge;
using Xunit.Abstractions;

namespace TCGEngine.Tests;

/// <summary>
/// Host bots on a server without a game AI, end to end through the bridge and the fake XMage server: each bot is a
/// guest connection of its own that sits down in a person's seat (a non-owner join), leaves again when the host
/// takes it back, and plays the game in-process through the bridge's own projection - answering every prompt kind
/// the bridge maps, never with a Pass where XMage waits on a mandatory question.
/// </summary>
public sealed class XmageBridgeHostBotTests
{
    private readonly ITestOutputHelper _output;

    public XmageBridgeHostBotTests(ITestOutputHelper output) => _output = output;

    private const string Host = "TCGBridgeHost";
    private const string Bot1 = "tcgbridgeho_h1";
    private const string Bot2 = "tcgbridgeho_h2";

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

    private static async Task<(FakeXmageServer Server, BridgeHost Bridge)> StartAsync(FakeXmageServer.FakeOptions options,
        bool ignoreGameAi = false)
    {
        var server = FakeXmageServer.Start(options);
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
            IgnoreGameAi = ignoreGameAi,
        });
        return (server, bridge);
    }

    private static async Task<(BridgeClient Client, WelcomeMessage Welcome)> SignInAsync(BridgeHost bridge, string name)
    {
        var client = await BridgeClient.ConnectAsync(bridge.Port);
        await client.SendAsync(new HelloMessage { DisplayName = name, RequestId = "hello-1" });
        var welcome = await client.ReceiveAsync<WelcomeMessage>();
        return (client, welcome);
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
                throw new Xunit.Sdk.XunitException($"{requestId} was answered with a lobby instead of a refusal");
        }
    }

    private static async Task<string> ImportAsync(BridgeClient client, string text, string requestId, string lobbyId = "",
        int? targetSeat = null)
    {
        await client.SendAsync(new ImportDeckMessage { Name = "deck", Text = text, LobbyId = lobbyId, TargetSeat = targetSeat },
            requestId);
        var imported = await client.ReceiveAsync<DeckImportedMessage>(message => message.RequestId == requestId);
        await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == requestId);
        return imported.DeckId;
    }

    private static async Task<LobbyView> CreateAndSitAsync(BridgeClient host, int players = 4)
    {
        await host.SendAsync(new CreateLobbyMessage
        {
            Name = "Host bot table", Format = LobbyFormat.FreeForAll, GameFormat = "constructed", MaxPlayers = players,
            AllowSpectators = true,
        }, "create-1");
        var lobby = (await host.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == "create-1")).Lobby;
        var deck = await ImportAsync(host, HostDeck, "import-host", lobby.LobbyId);
        return await AnswerAsync(host, new ChooseDeckMessage { LobbyId = lobby.LobbyId, DeckId = deck }, "host-sit");
    }

    private static async Task<T> WaitForAsync<T>(Func<T> read, Func<T, bool> done, string what, double seconds = 12)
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

    // ---------------------------------------------------------------- the welcome

    [Fact]
    public async Task XmageHostBotsWelcomeSaysAnyWithoutAGameAiAndReservedWithOneUnlessTheTestSwitchIgnoresIt()
    {
        foreach (var (options, ignore, expected) in new[]
                 {
                     (new FakeXmageServer.FakeOptions(), false, BotSeatModes.Any),
                     (new FakeXmageServer.FakeOptions { OfferComputerMad = true }, false, BotSeatModes.Reserved),
                     (new FakeXmageServer.FakeOptions { OfferComputerMad = true }, true, BotSeatModes.Any),
                 })
        {
            var (server, bridge) = await StartAsync(options, ignore);
            using (server)
            await using (bridge)
            {
                var (client, welcome) = await SignInAsync(bridge, Host);
                await using (client)
                {
                    Assert.Equal(expected, welcome.BotSeats);
                    if (expected != BotSeatModes.Any) continue;

                    // No seat is reserved where nothing can take it: BotSeats > 0 is still refused before any call.
                    var reason = await RefusalAsync(client, new CreateLobbyMessage
                    {
                        Name = "No AI", GameFormat = "constructed", MaxPlayers = 4, BotSeats = 1,
                    }, "create-ai");
                    Assert.Contains("no computer player that can play a game", reason);
                    Assert.DoesNotContain("roomCreateTable", server.Called);
                }
            }
        }
    }

    // ---------------------------------------------------------------- seating and taking back

    [Fact]
    public async Task XmageHostBotSitsInAPersonsSeatFromItsOwnSessionWithTheRightDeckAndLeavesWhenTakenBack()
    {
        var (server, bridge) = await StartAsync(new FakeXmageServer.FakeOptions { ConfirmJoin = true });
        using (server)
        await using (bridge)
        {
            var (host, _) = await SignInAsync(bridge, Host);
            await using (host)
            {
                var lobby = await CreateAndSitAsync(host);
                var id = lobby.LobbyId;

                // Seat 1: the host's own deck (the fallback), from a second connection that is not the owner.
                var one = await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 1, IsBot = true }, "bot-1");
                Assert.True(one.Seats[1].Occupied && one.Seats[1].IsBot && one.Seats[1].Ready);
                Assert.Equal(Bot1, one.Seats[1].DisplayName);
                Assert.Equal("Host Deck", one.Seats[1].DeckName);
                Assert.False(one.Seats[0].IsBot);
                var join = Assert.Single(server.Joins, call => call.Name == Bot1);
                Assert.Equal((Bot1, "HUMAN", "Host Deck", true), (join.Caller, join.PlayerType, join.DeckName, join.Seated));
                Assert.Contains($"{Bot1}:connectUser", server.CallsByUser);

                // Seat 2: a deck uploaded for that seat.
                await ImportAsync(host, BotDeck, "import-bot", id, targetSeat: 2);
                var two = await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 2, IsBot = true }, "bot-2");
                Assert.Equal(Bot2, two.Seats[2].DisplayName);
                Assert.Equal("Bot Deck", two.Seats[2].DeckName);
                Assert.Contains(server.Joins, call => call.Caller == Bot2 && call.DeckName == "Bot Deck" && call.Seated);

                // A new deck for a seated bot before the start: it leaves and sits down again with it.
                var botDeckId = two.Seats[2].DeckId;
                var redecked = await AnswerAsync(host, new ChooseDeckMessage { LobbyId = id, DeckId = botDeckId, Seat = 1 }, "redeck-1");
                Assert.Contains(server.Leaves, leave => leave.StartsWith($"{Bot1}:", StringComparison.Ordinal));
                Assert.Equal(2, server.Joins.Count(call => call.Caller == Bot1));
                Assert.Equal("Bot Deck", server.Joins.Last(call => call.Caller == Bot1).DeckName);
                Assert.Equal("Bot Deck", redecked.Seats[1].DeckName);

                // Taken back: SetSeatBot false and KickSeat. Each bot leaves its own seat and signs out.
                var removed = await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 2, IsBot = false }, "unbot-2");
                Assert.False(removed.Seats[2].Occupied);
                await WaitForAsync(() => server.CallsByUser, calls => calls.Contains($"{Bot2}:$DISCONNECT$"), "bot 2 signing out");
                var kicked = await AnswerAsync(host, new KickSeatMessage { LobbyId = id, Seat = 1 }, "kick-1");
                Assert.False(kicked.Seats[1].Occupied);
                await WaitForAsync(() => server.CallsByUser, calls => calls.Contains($"{Bot1}:$DISCONNECT$"), "bot 1 signing out");

                // Nobody else was touched: the host never left, kept seat 0, and no table call came from a bot.
                Assert.DoesNotContain(server.Leaves, leave => leave.StartsWith($"{Host}:", StringComparison.Ordinal));
                Assert.True(kicked.Seats[0].Occupied);
                Assert.Equal(Host, server.Created!.Seats[0].PlayerName);
                Assert.DoesNotContain(server.CallsByUser, call => call.StartsWith("tcgbridgeho_h", StringComparison.Ordinal)
                    && (call.EndsWith(":roomCreateTable", StringComparison.Ordinal) || call.EndsWith(":matchStart", StringComparison.Ordinal)));
            }
        }
    }

    [Fact]
    public async Task XmageHostBotRefusalsNameTheReasonAndTouchNobody()
    {
        var (server, bridge) = await StartAsync(new FakeXmageServer.FakeOptions());
        using (server)
        await using (bridge)
        {
            var (host, _) = await SignInAsync(bridge, Host);
            await using (host)
            {
                // No deck: the host has not sat down and chose none for the seat.
                await host.SendAsync(new CreateLobbyMessage
                {
                    Name = "Refusals", GameFormat = "constructed", MaxPlayers = 3, AllowSpectators = true,
                }, "create-1");
                var id = (await host.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == "create-1")).Lobby.LobbyId;
                var noDeck = await RefusalAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 1, IsBot = true }, "bot-nodeck");
                Assert.Contains("Choose a deck for the bot first", noDeck);
                var deck = await ImportAsync(host, HostDeck, "import-host", id);
                await AnswerAsync(host, new ChooseDeckMessage { LobbyId = id, DeckId = deck }, "host-sit");

                var taken = await RefusalAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 0, IsBot = true }, "bot-taken");
                Assert.Contains($"Seat 0 is taken by {Host}", taken);
                var range = await RefusalAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 9, IsBot = true }, "bot-range");
                Assert.Contains("This table has no seat 9", range);
                // Signed in only now: the fake fans every push out to every session, and the host's seat
                // confirmation should not wait for a second session's callback socket.
                var (guest, _) = await SignInAsync(bridge, "TCGBridgeGuest");
                await using var guestScope = guest;
                var foreign = await RefusalAsync(guest, new SetSeatBotMessage { LobbyId = id, Seat = 1, IsBot = true }, "bot-guest");
                Assert.Contains("Only the player who created this table", foreign);
                var kick = await RefusalAsync(host, new KickSeatMessage { LobbyId = id, Seat = 0 }, "kick-host");
                Assert.Contains("XMage has no kick", kick);
                var nothing = await RefusalAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 2, IsBot = false }, "unbot-empty");
                Assert.Contains("There is no bot at seat 2", nothing);
                var personDeck = await RefusalAsync(host, new ChooseDeckMessage { LobbyId = id, DeckId = deck, Seat = 0 }, "deck-host-seat");
                Assert.Contains($"Seat 0 is {Host}'s", personDeck);

                // Not one bot connection was opened, and nobody left or joined.
                Assert.DoesNotContain(server.CallsByUser, call => call.StartsWith("tcgbridgeho_h", StringComparison.Ordinal));
                Assert.Empty(server.Leaves);
                Assert.Single(server.Joins);
            }
        }
    }

    [Fact]
    public async Task XmageHostBotADeckXmageRefusesRefusesOnlyTheBotAndTheTableStays()
    {
        const string Notice = "You (tcgbridgeho_h1) have an invalid deck for the selected Constructed - Freeform format.";
        var (server, bridge) = await StartAsync(new FakeXmageServer.FakeOptions
        {
            HumanJoinRefusal = user => user.StartsWith("tcgbridgeho_h", StringComparison.Ordinal) ? Notice : null,
        });
        using (server)
        await using (bridge)
        {
            var (host, _) = await SignInAsync(bridge, Host);
            await using (host)
            {
                var lobby = await CreateAndSitAsync(host, players: 2);
                var reason = await RefusalAsync(host, new SetSeatBotMessage { LobbyId = lobby.LobbyId, Seat = 1, IsBot = true }, "bot-1");
                _output.WriteLine(reason);
                Assert.Contains($"{Bot1} was not seated at seat 1; nobody else at the table is affected", reason);
                Assert.Contains("invalid deck", reason);

                // The bot's session is gone, the table and the host are not.
                await WaitForAsync(() => server.CallsByUser, calls => calls.Contains($"{Bot1}:$DISCONNECT$"), "the bot signing out");
                Assert.Equal(Host, server.Created!.Seats[0].PlayerName);
                Assert.False(server.Created.Seats[1].IsTaken);
                Assert.Empty(server.Leaves.Where(leave => leave.StartsWith($"{Host}:", StringComparison.Ordinal)));
                var view = await AnswerAsync(host, new RequestViewMessage { LobbyId = lobby.LobbyId }, "view");
                Assert.False(view.Seats[1].Occupied);
            }
        }
    }

    [Fact]
    public async Task XmageHostBotAndTheHostGiveTheTablesPasswordWhenTheySitDown()
    {
        var (server, bridge) = await StartAsync(new FakeXmageServer.FakeOptions());
        using (server)
        await using (bridge)
        {
            var (host, _) = await SignInAsync(bridge, Host);
            await using (host)
            {
                await host.SendAsync(new CreateLobbyMessage
                {
                    Name = "Private", GameFormat = "constructed", MaxPlayers = 2, Password = "sesame",
                }, "create-1");
                var id = (await host.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == "create-1")).Lobby.LobbyId;
                var deck = await ImportAsync(host, HostDeck, "import-host", id);
                await AnswerAsync(host, new ChooseDeckMessage { LobbyId = id, DeckId = deck }, "host-sit");
                // XMage checks the password for the table's creator too: live, an empty one was "Wrong password".
                Assert.Equal("sesame", server.LastArguments("roomJoinTable")[7].AsText());
                await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 1, IsBot = true }, "bot-1");
                Assert.Equal("sesame", server.LastArguments("roomJoinTable")[7].AsText());
                Assert.Equal(Bot1, server.LastArguments("roomJoinTable")[3].AsText());
            }
        }
    }

    // ---------------------------------------------------------------- the game

    /// <summary>A host with one bot at a started table, the bot's room attached to the game.</summary>
    private async Task<(BridgeClient Host, string LobbyId)> StartWithBotAsync(BridgeHost bridge, FakeXmageServer server)
    {
        var (host, _) = await SignInAsync(bridge, Host);
        var lobby = await CreateAndSitAsync(host, players: 2);
        await AnswerAsync(host, new SetSeatBotMessage { LobbyId = lobby.LobbyId, Seat = 1, IsBot = true }, "bot-1");
        await AnswerAsync(host, new StartMatchMessage { LobbyId = lobby.LobbyId }, "start");
        await WaitForAsync(() => server.CallsByUser, calls => calls.Contains($"{Bot1}:gameJoin"), "the bot joining the game");
        // The board reaches the bot's room with the GAME_INIT its join asked for.
        await Task.Delay(500);
        return (host, lobby.LobbyId);
    }

    /// <summary>Pushes something and returns the bot's first answer after it.</summary>
    private async Task<string> BotAnswersAsync(FakeXmageServer server, Action push, string what, double seconds = 10)
    {
        var before = server.AnswersByUser.Count;
        push();
        var rows = await WaitForAsync(() => server.AnswersByUser,
            rows => rows.Skip(before).Any(row => row.StartsWith($"{Bot1}:", StringComparison.Ordinal)), what, seconds);
        var answer = rows.Skip(before).First(row => row.StartsWith($"{Bot1}:", StringComparison.Ordinal))[(Bot1.Length + 1)..];
        _output.WriteLine($"{what}: {answer}");
        return answer;
    }

    private static string N(Guid id) => id.ToString("N");

    [Fact]
    public async Task XmageHostBotAnswersEveryPromptKindTheBridgeMapsAndNeverPassesAMandatoryQuestion()
    {
        var (server, bridge) = await StartAsync(new FakeXmageServer.FakeOptions { StartGame = true });
        using (server)
        await using (bridge)
        {
            var (host, lobbyId) = await StartWithBotAsync(bridge, server);
            await using (host)
            {
                // Keep a one-card hand.
                Assert.Equal("sendPlayerBoolean:false", await BotAnswersAsync(server,
                    () => server.PushGameMulliganPrompt(), "mulligan"));

                // The priority window on its own main phase: cast the spell XMage offers, by naming it.
                Assert.Equal($"sendPlayerUUID:{N(XmageGameFixture.BoltId)}", await BotAnswersAsync(server,
                    () => server.PushGamePrompt("GAME_SELECT", XmageGameFixture.PriorityPrompt()), "priority"));

                // The mana payment: the Mountain whose ability makes {R}.
                Assert.Equal($"sendPlayerUUID:{N(XmageGameFixture.MountainId)}", await BotAnswersAsync(server,
                    () => server.PushGamePrompt("GAME_PLAY_MANA", XmageGameFixture.Dialog("Pay {R}")), "mana"));

                // A target: the opponent's creature, not its own land.
                Assert.Equal($"sendPlayerUUID:{N(XmageGameFixture.GoblinId)}", await BotAnswersAsync(server,
                    () => server.PushGameTargetPrompt(), "target"));

                // The cleanup discard: the card, never a pass - and no client is offered a Pass there.
                var hostSawDiscard = host.ReceiveAsync<ViewMessage>(view => view.View?.PendingDecisions
                    .Any(decision => decision.Prompt == "Select a card to discard") == true, TimeSpan.FromSeconds(10));
                Assert.Equal($"sendPlayerUUID:{N(XmageGameFixture.BoltId)}", await BotAnswersAsync(server,
                    () => server.PushGamePrompt("GAME_TARGET", XmageGameFixture.DiscardPrompt()), "discard"));
                var discardView = await hostSawDiscard;
                Assert.DoesNotContain(discardView.View!.LegalActions, offer => offer.Action is PassPriorityAction);
                await host.SendAsync(new SubmitActionMessage
                {
                    SessionId = host.SessionId, RequestId = "pass-discard", Action = new PassPriorityAction(),
                });
                var passRefused = await host.ReceiveAsync<ErrorMessage>(error => error.RequestId == "pass-discard",
                    TimeSpan.FromSeconds(10));
                Assert.Contains("Answer it instead of passing", passRefused.Reason);
                Assert.DoesNotContain(server.AnswersByUser, row => row.StartsWith($"{Host}:sendPlayerBoolean", StringComparison.Ordinal));

                // Attackers: the bear, and the OK after XMage asks again.
                Assert.Equal($"sendPlayerUUID:{N(XmageGameFixture.BearId)}", await BotAnswersAsync(server,
                    () => server.PushGamePrompt("GAME_SELECT", XmageGameFixture.AttackersPrompt()), "attackers"));
                Assert.Equal("sendPlayerInteger:0", await BotAnswersAsync(server,
                    () => server.PushGamePrompt("GAME_SELECT", XmageGameFixture.AttackersPrompt()), "attackers done"));

                // Blockers: the bear trades with the attacking goblin, then the OK.
                Assert.Equal($"sendPlayerUUID:{N(XmageGameFixture.BearId)}", await BotAnswersAsync(server,
                    () => server.PushGamePrompt("GAME_SELECT", XmageGameFixture.BlockersPrompt()), "blockers"));
                Assert.Equal("sendPlayerInteger:0", await BotAnswersAsync(server,
                    () => server.PushGamePrompt("GAME_SELECT", XmageGameFixture.BlockersPrompt()), "blockers done"));

                // Amounts, X, piles, abilities, optional effects.
                Assert.Equal("sendPlayerInteger:3", await BotAnswersAsync(server,
                    () => server.PushGamePrompt("GAME_GET_AMOUNT", XmageGameFixture.Dialog("Announce the value for X", min: 0, max: 3)), "amount"));
                Assert.Equal("sendPlayerBoolean:true", await BotAnswersAsync(server,
                    () => server.PushGamePrompt("GAME_PLAY_XMANA", XmageGameFixture.Dialog("Pay {X}{R}")), "x mana"));
                Assert.Equal("sendPlayerBoolean:true", await BotAnswersAsync(server,
                    () => server.PushGamePrompt("GAME_CHOOSE_PILE", XmageGameFixture.PilePrompt()), "pile"));
                var first = Guid.NewGuid();
                var second = Guid.NewGuid();
                var ability = await BotAnswersAsync(server, () => server.PushGameAbilityPrompt((first, "Draw a card"), (second, "Gain 3 life")), "ability");
                Assert.Contains(ability, new[] { $"sendPlayerUUID:{N(first)}", $"sendPlayerUUID:{N(second)}" });
                Assert.Equal("sendPlayerBoolean:true", await BotAnswersAsync(server,
                    () => server.PushGamePrompt("GAME_ASK", XmageGameFixture.Dialog("Use the optional ability?")), "optional"));

                // An opponent's rollback request: denied with XMage's own action.
                Assert.Equal("sendPlayerAction:DENY_PERMISSION_TO_ROLLBACK_TURN,null", await BotAnswersAsync(server,
                    () => server.PushRollbackPermission(), "permission"));

                // Several amounts at once: XMage's own suggested split, as a string of numbers.
                Assert.Equal("sendPlayerString:\"2 1\"", await BotAnswersAsync(server,
                    () => server.PushGamePrompt("GAME_GET_MULTI_AMOUNT", XmageGameFixture.MultiAmountPrompt()), "multi amount"));

                // A dialog the bridge cannot show: the bot concedes and says why, instead of waiting forever.
                Assert.Equal("sendPlayerAction:CONCEDE,null", await BotAnswersAsync(server,
                    () => server.PushGamePrompt("GAME_GET_MULTI_AMOUNT", XmageGameFixture.Dialog("Distribute 3 damage", min: 3, max: 3)),
                    "unmapped", seconds: 15));
                await host.ReceiveAsync<ErrorMessage>(error => error.Reason.Contains($"{Bot1} concedes", StringComparison.Ordinal),
                    TimeSpan.FromSeconds(10));

                // Not once did the bot answer with a pass while a mandatory question was open: its booleans are the
                // keep, the X confirm, the pile and the optional yes.
                var booleans = server.AnswersByUser.Where(row => row.StartsWith($"{Bot1}:sendPlayerBoolean", StringComparison.Ordinal)).ToList();
                Assert.Equal(new[] { "false", "true", "true", "true" }, booleans.Select(row => row.Split(':')[^1]));
            }
        }
    }

    [Fact]
    public async Task XmageHostBotConcedesLeavesAndSignsOutWhenTheHostsSocketCloses()
    {
        var (server, bridge) = await StartAsync(new FakeXmageServer.FakeOptions { StartGame = true });
        using (server)
        await using (bridge)
        {
            var (host, _) = await StartWithBotAsync(bridge, server);
            await host.DisposeAsync();

            await WaitForAsync(() => server.AnswersByUser, rows => rows.Contains($"{Bot1}:sendPlayerAction:CONCEDE,null"),
                "the bot conceding", 15);
            await WaitForAsync(() => server.CallsByUser, calls => calls.Contains($"{Bot1}:$DISCONNECT$"), "the bot signing out", 15);
            Assert.Contains($"{Bot1}:matchQuit", server.CallsByUser);
            Assert.Contains(server.Leaves, leave => leave.StartsWith($"{Bot1}:", StringComparison.Ordinal));
        }
    }
}
