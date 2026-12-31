// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Server;
using TCGEngine.XMage.Bridge;
using Xunit.Abstractions;

namespace TCGEngine.Tests;

/// <summary>
/// Reserved bot seats on an XMage table, end to end through the bridge and the fake XMage server: the welcome
/// says whether the server has a game AI, a created table types its last seats for XMage's computer, the host
/// sets bots up without any XMage call, and the start seats them through a second, short-lived connection
/// before <c>matchStart</c> - so a bot deck XMage refuses can never remove the table.
/// </summary>
public sealed class XmageBridgeBotSeatTests
{
    private readonly ITestOutputHelper _output;

    public XmageBridgeBotSeatTests(ITestOutputHelper output) => _output = output;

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

    private const string OtherBotDeck = """
        #name Other Bot Deck
        4 Counterspell
        2 Island (M19) 265
        """;

    private static async Task<(FakeXmageServer Server, BridgeHost Bridge)> StartAsync(FakeXmageServer.FakeOptions options)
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
        });
        return (server, bridge);
    }

    private static FakeXmageServer.FakeOptions WithAi(string? computerJoinNotice = null, IReadOnlyList<string>? taken = null)
        => new()
        {
            OfferComputerMad = true,
            StartGame = true,
            ConfirmJoin = true,
            ComputerJoinNotice = computerJoinNotice,
            TakenNames = taken ?? Array.Empty<string>(),
        };

    private static async Task<(BridgeClient Client, WelcomeMessage Welcome)> SignInAsync(BridgeHost bridge, string name)
    {
        var client = await BridgeClient.ConnectAsync(bridge.Port);
        await client.SendAsync(new HelloMessage { DisplayName = name, RequestId = "hello-1" });
        var welcome = await client.ReceiveAsync<WelcomeMessage>();
        return (client, welcome);
    }

    private static async Task<LobbyView> CreateAsync(BridgeClient client, int players, int botSeats, string requestId = "create-1")
    {
        await client.SendAsync(new CreateLobbyMessage
        {
            Name = "Bot seat table", Format = LobbyFormat.FreeForAll, GameFormat = "constructed",
            MaxPlayers = players, BotSeats = botSeats, AllowSpectators = true,
        }, requestId);
        return (await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == requestId)).Lobby;
    }

    private static async Task<string> ImportAsync(BridgeClient client, string text, string requestId,
        string lobbyId = "", int? targetSeat = null)
    {
        await client.SendAsync(new ImportDeckMessage
        {
            Name = "deck", Text = text, LobbyId = lobbyId, TargetSeat = targetSeat,
        }, requestId);
        var imported = await client.ReceiveAsync<DeckImportedMessage>(message => message.RequestId == requestId);
        await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == requestId);
        return imported.DeckId;
    }

    private static async Task<LobbyView> AnswerAsync(BridgeClient client, ClientMessage message, string requestId)
    {
        await client.SendAsync(message, requestId);
        while (true)
        {
            var next = await client.ReceiveAnyAsync();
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
            var next = await client.ReceiveAnyAsync();
            if (next is ErrorMessage error && error.RequestId == requestId) return error.Reason;
            if (next is LobbyStateMessage state && state.RequestId == requestId)
                throw new Xunit.Sdk.XunitException($"{requestId} was answered with a lobby instead of a refusal");
        }
    }

    // ---------------------------------------------------------------- the welcome and the create

    [Fact]
    public async Task XmageBridgeBotSeatsWelcomeSaysAnyOnTheBetaCaptureAndRefusesBotSeatsBeforeAnyCall()
    {
        var (server, bridge) = await StartAsync(new FakeXmageServer.FakeOptions());
        using (server)
        await using (bridge)
        {
            var (client, welcome) = await SignInAsync(bridge, "TCGBridgeHost");
            await using (client)
            {
                // beta.xmage.today offers HUMAN and COMPUTER_DRAFT_BOT; a draft bot cannot play a game, so the
                // host's bots are the bridge's own there ("any" free seat), and no seat is reserved for XMage's.
                Assert.Equal(BotSeatModes.Any, welcome.BotSeats);

                var reason = await RefusalAsync(client, new CreateLobbyMessage
                {
                    Name = "No AI", GameFormat = "constructed", MaxPlayers = 4, BotSeats = 2,
                }, "create-ai");
                Assert.Contains("no computer player that can play a game", reason);
                Assert.Contains("COMPUTER_DRAFT_BOT", reason);
                Assert.DoesNotContain("roomCreateTable", server.Called);
            }
        }
    }

    [Fact]
    public async Task XmageBridgeBotSeatsCreateTypesTheLastSeatsForXmagesComputer()
    {
        var (server, bridge) = await StartAsync(WithAi());
        using (server)
        await using (bridge)
        {
            var (client, welcome) = await SignInAsync(bridge, "TCGBridgeHost");
            await using (client)
            {
                Assert.Equal(BotSeatModes.Reserved, welcome.BotSeats);

                // Every seat but one may be a bot's; more is refused before any call.
                var tooMany = await RefusalAsync(client, new CreateLobbyMessage
                {
                    Name = "Too many", GameFormat = "constructed", MaxPlayers = 4, BotSeats = 4,
                }, "create-too-many");
                Assert.Contains("0 to 3", tooMany);
                Assert.DoesNotContain("roomCreateTable", server.Called);

                var lobby = await CreateAsync(client, players: 4, botSeats: 2);
                var options = server.LastArguments("roomCreateTable")[2].AsObject();
                Assert.Equal(new[] { "HUMAN", "HUMAN", "COMPUTER_MAD", "COMPUTER_MAD" },
                    options.Field("playerTypes").AsObject().ListItems().Select(type => type.AsText()));

                Assert.Equal(4, lobby.Seats.Count);
                Assert.Equal(new[] { false, false, true, true }, lobby.Seats.Select(seat => seat.BotSeat));
                // An empty bot seat is kept for a bot; it is not a bot yet.
                Assert.All(lobby.Seats, seat => Assert.False(seat.IsBot || seat.Occupied));
            }
        }
    }

    // ---------------------------------------------------------------- setting bots up

    [Fact]
    public async Task XmageBridgeBotSeatsRefuseWhatXmageCannotDoAndSendNothing()
    {
        var (server, bridge) = await StartAsync(WithAi());
        using (server)
        await using (bridge)
        {
            var (host, _) = await SignInAsync(bridge, "TCGBridgeHost");
            var (guest, _) = await SignInAsync(bridge, "TCGBridgeGuest");
            await using (host)
            await using (guest)
            {
                var lobby = await CreateAsync(host, players: 4, botSeats: 2);
                var id = lobby.LobbyId;

                // A person's seat stays a person's: XMage typed it when the table was created.
                var human = await RefusalAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 1, IsBot = true }, "bot-human");
                Assert.Contains("Seat 1 is for a person", human);

                // No deck anywhere: the host is not seated and chose none for the seat.
                var noDeck = await RefusalAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 2, IsBot = true }, "bot-nodeck");
                Assert.Contains("Choose a deck for the bot first", noDeck);

                var outOfRange = await RefusalAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 7, IsBot = true }, "bot-range");
                Assert.Contains("no seat 7", outOfRange);

                var nothing = await RefusalAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 3, IsBot = false }, "bot-none");
                Assert.Contains("There is no bot at seat 3", nothing);

                var kick = await RefusalAsync(host, new KickSeatMessage { LobbyId = id, Seat = 0 }, "kick-human");
                Assert.Contains("XMage has no kick", kick);

                // Somebody else's table: only its creator sets up bots, and only the creator picks their decks.
                var foreign = await RefusalAsync(guest, new SetSeatBotMessage { LobbyId = id, Seat = 2, IsBot = true }, "bot-foreign");
                Assert.Contains("Only the player who created this table", foreign);
                var foreignDeck = await ImportRefusalAsync(guest, id, 2);
                Assert.Contains("is not yours: every player brings their own deck", foreignDeck);

                var asBot = await RefusalAsync(guest, new JoinLobbyMessage { LobbyId = id, AsBot = true, DeckId = await ImportAsync(guest, HostDeck, "g-import") }, "join-bot");
                Assert.Contains("The table's host adds it", asBot);

                Assert.DoesNotContain("roomJoinTable", server.Called);
                Assert.Equal(2, server.Called.Count(call => call == "connectUser"));
            }
        }
    }

    private static Task<string> ImportRefusalAsync(BridgeClient client, string lobbyId, int seat)
        => RefusalAsync(client, new ImportDeckMessage
        {
            Name = "deck", Text = BotDeck, LobbyId = lobbyId, TargetSeat = seat,
        }, "import-foreign");

    [Fact]
    public async Task XmageBridgeBotSeatsAddChangeAndRemovePendingBotsWithoutAnyXmageCall()
    {
        var (server, bridge) = await StartAsync(WithAi());
        using (server)
        await using (bridge)
        {
            var (host, _) = await SignInAsync(bridge, "TCGBridgeHost");
            await using (host)
            {
                var lobby = await CreateAsync(host, players: 4, botSeats: 2);
                var id = lobby.LobbyId;
                var botDeck = await ImportAsync(host, BotDeck, "import-bot", id, targetSeat: 2);
                var otherDeck = await ImportAsync(host, OtherBotDeck, "import-other");

                var added = await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 2, IsBot = true }, "bot-add");
                var seat = added.Seats[2];
                Assert.True(seat.Occupied && seat.IsBot && seat.Ready && seat.BotSeat);
                Assert.Equal("Bot 3", seat.DisplayName);
                Assert.Equal("Bot Deck", seat.DeckName);
                Assert.Equal(botDeck, seat.DeckId);

                var changed = await AnswerAsync(host, new ChooseDeckMessage { LobbyId = id, DeckId = otherDeck, Seat = 2 }, "bot-deck");
                Assert.Equal("Other Bot Deck", changed.Seats[2].DeckName);

                var removed = await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 2, IsBot = false }, "bot-remove");
                Assert.False(removed.Seats[2].Occupied);
                Assert.True(removed.Seats[2].BotSeat);

                // Added again it keeps the seat's chosen deck; a kick removes a pending bot the same way.
                var again = await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 2, IsBot = true }, "bot-again");
                Assert.Equal("Other Bot Deck", again.Seats[2].DeckName);
                var kicked = await AnswerAsync(host, new KickSeatMessage { LobbyId = id, Seat = 2 }, "bot-kick");
                Assert.False(kicked.Seats[2].Occupied);

                // The host's own deck is the fallback once the host sits.
                await AnswerAsync(host, new ChooseDeckMessage { LobbyId = id, DeckId = await ImportAsync(host, HostDeck, "import-host") }, "host-sit");
                var fallback = await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 3, IsBot = true }, "bot-host-deck");
                Assert.Equal("Host Deck", fallback.Seats[3].DeckName);

                // Not one computer join and not one extra session: all of that was the bridge's own notes.
                Assert.DoesNotContain(server.Joins, join => join.PlayerType != "HUMAN");
                Assert.Single(server.Joins);
                Assert.Equal(1, server.Called.Count(call => call == "connectUser"));
            }
        }
    }

    // ---------------------------------------------------------------- the start

    [Fact]
    public async Task XmageBridgeBotSeatsStartSeatsTheBotsThroughASecondConnectionBeforeMatchStart()
    {
        // The first helper name is taken, so the fallback with a digit is used.
        var (server, bridge) = await StartAsync(WithAi(taken: new[] { "tcgbridgehos_b" }));
        using (server)
        await using (bridge)
        {
            // The guest signs in after the host sits: the fake asks for a callback socket on the newest
            // control channel only, so sessions are opened in the order their first push needs them.
            var (host, _) = await SignInAsync(bridge, "TCGBridgeHost");
            await using (host)
            {
                var lobby = await CreateAsync(host, players: 4, botSeats: 2);
                var id = lobby.LobbyId;
                await AnswerAsync(host, new ChooseDeckMessage { LobbyId = id, DeckId = await ImportAsync(host, HostDeck, "import-host") }, "host-sit");
                var (guest, _) = await SignInAsync(bridge, "TCGBridgeGuest");
                await using var guestScope = guest;
                await ImportAsync(host, BotDeck, "import-bot", id, targetSeat: 3);
                await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 2, IsBot = true }, "bot-2");
                await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 3, IsBot = true }, "bot-3");

                var guestDeck = await ImportAsync(guest, HostDeck, "guest-import");
                await guest.SendAsync(new JoinLobbyMessage { LobbyId = id, DeckId = guestDeck }, "guest-join");
                await guest.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == "guest-join");

                await host.SendAsync(new StartMatchMessage { LobbyId = id }, "start-1");
                var board = await host.ReceiveAsync<ViewMessage>(message => message.View is not null, TimeSpan.FromSeconds(20));
                Assert.NotNull(board.View);

                var bots = server.Joins.Where(join => join.PlayerType != "HUMAN").ToList();
                foreach (var join in server.Joins) _output.WriteLine(join.ToString());
                Assert.Equal(2, bots.Count);
                Assert.All(bots, join =>
                {
                    Assert.Equal("COMPUTER_MAD", join.PlayerType);
                    Assert.Equal(BridgeConfig.DefaultAiSkill, join.Skill);
                    Assert.Equal("tcgbridgeho_b2", join.Caller);
                    Assert.True(join.Seated);
                });
                Assert.Equal(new[] { "Bot 3", "Bot 4" }, bots.Select(join => join.Name));
                Assert.Equal(new[] { "Host Deck", "Bot Deck" }, bots.Select(join => join.DeckName));
                Assert.Equal(6, bots[1].Cards);

                // The helper is a different sign-in from the host's, and every bot join came before matchStart.
                var calls = server.CallsByUser.ToList();
                var lastBotJoin = calls.FindLastIndex(call => call == "tcgbridgeho_b2:roomJoinTable");
                var start = calls.FindIndex(call => call.EndsWith(":matchStart", StringComparison.Ordinal));
                Assert.True(lastBotJoin >= 0 && start > lastBotJoin, string.Join(", ", calls));
                Assert.StartsWith("TCGBridgeHost:", calls[start]);
                Assert.Contains("tcgbridgehos_b:connectUser", calls);
                Assert.Equal(new[] { "TCGBridgeHost", "TCGBridgeGuest", "Bot 3", "Bot 4" },
                    server.Created!.Seats.Select(seat => seat.PlayerName));
            }
        }
    }

    [Fact]
    public async Task XmageBridgeBotSeatsAFailedBotJoinRefusesTheStartAndKeepsTheTable()
    {
        const string Invalid = "You (Bot 2) have an invalid deck for the selected Constructed - Freeform Unlimited Format.";
        var (server, bridge) = await StartAsync(WithAi(computerJoinNotice: Invalid));
        using (server)
        await using (bridge)
        {
            var (host, _) = await SignInAsync(bridge, "TCGBridgeHost");
            await using (host)
            {
                var lobby = await CreateAsync(host, players: 2, botSeats: 1);
                var id = lobby.LobbyId;
                await AnswerAsync(host, new ChooseDeckMessage { LobbyId = id, DeckId = await ImportAsync(host, HostDeck, "import-host") }, "host-sit");
                await AnswerAsync(host, new SetSeatBotMessage { LobbyId = id, Seat = 1, IsBot = true }, "bot-1");

                var reason = await RefusalAsync(host, new StartMatchMessage { LobbyId = id }, "start-1");
                _output.WriteLine(reason);
                Assert.Contains("Bot 2 (seat 1) was not seated, so the match was not started", reason);
                Assert.Contains(Invalid, reason);
                Assert.Contains("Give the bot another deck or remove it, then start again.", reason);

                Assert.DoesNotContain("matchStart", server.Called);
                Assert.DoesNotContain(server.Called, call => call.Contains("remove", StringComparison.OrdinalIgnoreCase)
                    && call.Contains("Table", StringComparison.Ordinal));
                Assert.Equal("WAITING", server.Created!.State);
                Assert.Equal("TCGBridgeHost", server.Created.Seats[0].PlayerName);

                // The bot is still pending, so the host can change it and try again.
                var view = await AnswerAsync(host, new RequestViewMessage { LobbyId = id }, "view-1");
                Assert.True(view.Seats[1].IsBot && view.Seats[1].Occupied);
            }
        }
    }
}
