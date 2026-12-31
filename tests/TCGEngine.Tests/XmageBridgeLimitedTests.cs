// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Server;
using TCGEngine.XMage;
using TCGEngine.XMage.Bridge;

namespace TCGEngine.Tests;

/// <summary>
/// XMage's booster drafts and sealed events through the Limited messages: what the bridge offers, the options it opens
/// an event with, the course of a draft (picks, the pool, the deck), the hand-off into a pairing's match and back.
/// </summary>
public sealed class XmageBridgeLimitedTests
{
    private static async Task<(FakeXmageServer Server, BridgeHost Bridge)> StartAsync(bool gameAi = false)
    {
        var server = FakeXmageServer.Start(new FakeXmageServer.FakeOptions { OfferComputerMad = gameAi, StartGame = true });
        var bridge = await BridgeHost.StartAsync(new BridgeConfig
        {
            XmageHost = "127.0.0.1",
            XmagePort = server.InvokerPort,
            Port = 0,
            QuietLogs = true,
            JoinConfirmationWindow = TimeSpan.FromSeconds(4),
            RefusalNoticeWindow = TimeSpan.FromSeconds(1),
            GameStartWindow = TimeSpan.FromSeconds(6),
            KeepAliveInterval = TimeSpan.FromMinutes(5),
        });
        return (server, bridge);
    }

    private static async Task<BridgeClient> SignInAsync(BridgeHost bridge, string name = "TCGBridgeHost")
    {
        var client = await BridgeClient.ConnectAsync(bridge.Port);
        await client.SendAsync(new HelloMessage { DisplayName = name, RequestId = "hello-1", SupportsSideboard = true });
        await client.ReceiveAsync<WelcomeMessage>();
        return client;
    }

    private static async Task<T> AnswerAsync<T>(BridgeClient client, ClientMessage message, string requestId) where T : ServerMessage
    {
        await client.SendAsync(message, requestId);
        while (true)
        {
            var next = await client.ReceiveAnyAsync(TimeSpan.FromSeconds(20));
            if (next is ErrorMessage error && error.RequestId == requestId)
                throw new Xunit.Sdk.XunitException($"{requestId} was refused: {error.Reason}");
            if (next is T answer && answer.RequestId == requestId) return answer;
        }
    }

    private static async Task<string> RefusalAsync(BridgeClient client, ClientMessage message, string requestId)
    {
        await client.SendAsync(message, requestId);
        while (true)
        {
            var next = await client.ReceiveAnyAsync(TimeSpan.FromSeconds(20));
            if (next is ErrorMessage error && error.RequestId == requestId) return error.Reason;
            if (next.RequestId == requestId) throw new Xunit.Sdk.XunitException($"{requestId} was answered with {next.GetType().Name}");
        }
    }

    private static Task<LimitedEventStateMessage> PushedAsync(BridgeClient client, Func<LimitedEventStateMessage, bool> accept)
        => client.ReceiveAsync<LimitedEventStateMessage>(state => state.RequestId.Length == 0 && accept(state), TimeSpan.FromSeconds(20));

    private static async Task WaitForAsync(Func<bool> done, string what)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(12);
        while (!done())
        {
            if (DateTime.UtcNow > deadline) throw new Xunit.Sdk.XunitException($"timed out waiting for {what}");
            await Task.Delay(50);
        }
    }

    private static CreateLimitedEventMessage Draft(int players = 4) => new()
    {
        Name = "Friday draft", Format = "Booster Draft Elimination", SetCode = "M20", MaxPlayers = players, PickSeconds = 75,
    };

    [Fact]
    public async Task XmageLimitedCatalogOffersDraftAndSealedOfOneSetAndNothingTheScreenCannotShow()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge))
        {
            var catalog = await AnswerAsync<LimitedCatalogMessage>(host, new RequestLimitedCatalogMessage(), "catalog-1");
            Assert.Contains(catalog.Formats, format => format is { Name: "Booster Draft Elimination", Kind: "booster-draft", PacksPerPlayer: 3, PicksPerPass: 1 });
            Assert.Contains(catalog.Formats, format => format is { Name: "Sealed Swiss", Kind: "sealed", PicksPerPass: 0 });
            Assert.DoesNotContain(catalog.Formats, format => format.Name.Contains("Cube", StringComparison.Ordinal)
                || format.Name.Contains("Random", StringComparison.Ordinal) || format.Name.Contains("Jumpstart", StringComparison.Ordinal)
                || format.Name.StartsWith("Constructed", StringComparison.Ordinal));
            Assert.Contains(catalog.Sets, set => set is { Code: "M20", Name: "Core Set 2020", Offered: true });
            Assert.StartsWith("XMage 1.4.", catalog.DataVersion);
        }
    }

    [Fact]
    public async Task XmageLimitedEventIsOpenedWithXmagesOwnOptionsAndKeepsItsIdWhenSeatsBecomeComputers()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge))
        {
            var created = await AnswerAsync<LimitedEventStateMessage>(host, Draft(), "create-1");
            var id = created.Event.EventId;
            Assert.Equal("lobby", created.Event.Phase);
            Assert.Equal(4, created.Event.Seats.Count);
            Assert.Equal("TCGBridgeHost", created.Event.Seats[0].DisplayName);

            for (var seat = 1; seat < 4; seat++)
            {
                var state = await AnswerAsync<LimitedEventStateMessage>(host,
                    new SetLimitedSeatBotMessage { EventId = id, Seat = seat, IsBot = true }, $"bot-{seat}");
                Assert.Equal(id, state.Event.EventId);
                Assert.True(state.Event.Seats[seat].IsBot);
            }

            Assert.Equal(4, server.Called.Count(call => call == "roomCreateTournament"));
            var options = server.LastArguments("roomCreateTournament")[2].AsObject();
            Assert.Equal("Booster Draft Elimination", options.StringField("tournamentType"));
            Assert.Equal(new[] { "HUMAN", "COMPUTER_DRAFT_BOT", "COMPUTER_DRAFT_BOT", "COMPUTER_DRAFT_BOT" },
                options.Field("playerTypes").AsObject().ListItems().Select(type => type.AsText()));
            var limited = options.Field("limitedOptions").AsObject();
            Assert.Equal("mage.game.draft.DraftOptions", limited.ClassName);
            Assert.Equal(new[] { "M20", "M20", "M20" }, limited.Field("sets").AsObject().ListItems().Select(set => set.AsText()));
            Assert.Equal("PROFESSIONAL", limited.Field("timing").AsText());
            var match = options.Field("matchOptions").AsObject();
            Assert.Equal(2, match.IntegerField("winsNeeded"));
            Assert.Equal("Limited", match.StringField("deckType"));
            Assert.True(match.BooleanField("limited"));
        }
    }

    [Theory]
    [InlineData("Dueling", false, false, false)]
    [InlineData("Eliminated", true, true, false)]
    [InlineData("Canceled (left the tournament)", true, true, true)]
    [InlineData("Finished", true, false, false)] // the winner; XMage's quit flag is set here too
    public void XmageLimitedTellsBeatenGoneAndFinishedPlayersApart(string state, bool quit, bool isOut, bool gone)
    {
        var player = new XmageTournamentPlayer("noa", state, "", 0, quit);
        Assert.Equal((isOut, gone), (XmageLimitedEvent.Out(player), XmageLimitedEvent.Gone(player)));
    }

    [Fact]
    public async Task XmageLimitedRefusesWhatTheScreenCannotExpressInASentence()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge))
        {
            Assert.Contains("cube", await RefusalAsync(host, Draft() with { Format = "Booster Draft Elimination (Cube)" }, "cube"));
            Assert.Contains("no packs", await RefusalAsync(host, Draft() with { SetCode = "XYZ" }, "set"));
            Assert.Contains("private", await RefusalAsync(host, Draft() with { Private = true }, "private"));
            Assert.Contains("4 to 16", await RefusalAsync(host, Draft(players: 2), "small"));
            Assert.Contains("constructed tournament", await RefusalAsync(host, Draft() with { Format = "Constructed Elimination" }, "constructed"));

            var sealedEvent = await AnswerAsync<LimitedEventStateMessage>(host,
                new CreateLimitedEventMessage { Name = "Sealed", Format = "Sealed Elimination", SetCode = "M20", MaxPlayers = 2 }, "sealed");
            Assert.Contains("no computer player that plays a sealed deck", await RefusalAsync(host,
                new SetLimitedSeatBotMessage { EventId = sealedEvent.Event.EventId, Seat = 1, IsBot = true }, "bot"));
            Assert.DoesNotContain("roomJoinTournament:Computer", server.Called);
        }
    }

    [Fact]
    public async Task XmageLimitedDraftGoesThroughPicksDeckAndIntoThePairingsMatchAndBack()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge))
        {
            var id = (await AnswerAsync<LimitedEventStateMessage>(host, Draft(), "create-1")).Event.EventId;
            for (var seat = 1; seat < 4; seat++)
                await AnswerAsync<LimitedEventStateMessage>(host, new SetLimitedSeatBotMessage { EventId = id, Seat = seat, IsBot = true }, $"bot-{seat}");
            await AnswerAsync<LimitedEventStateMessage>(host, new StartLimitedEventMessage { EventId = id }, "start-1");
            // Without a game AI the computers are draft bots, and the player hears now that no match will follow.
            await host.ReceiveAsync<ErrorMessage>(message => message.RequestId.Length == 0
                && message.Reason.StartsWith("The other seats are XMage's draft bots", StringComparison.Ordinal));
            Assert.Equal(new[] { ("TCGBridgeHost", "HUMAN"), ("Computer 2", "COMPUTER_DRAFT_BOT"), ("Computer 3", "COMPUTER_DRAFT_BOT"),
                ("Computer 4", "COMPUTER_DRAFT_BOT") }, server.TournamentJoins.TakeLast(4));
            Assert.Contains("tournamentStart", server.Called);

            server.PushTournamentStarted();
            await WaitForAsync(() => server.Called.Contains("tournamentJoin"), "tournamentJoin");
            server.PushDraftStarted();
            await WaitForAsync(() => server.Called.Contains("draftJoin"), "draftJoin");

            var first = Guid.NewGuid();
            var second = Guid.NewGuid();
            server.PushDraftPick(1, 1, 75, (first, "M20", "2"), (second, "M20", "3"));
            var pack = await PushedAsync(host, state => state.You!.Pack.Count == 2);
            Assert.Equal("drafting", pack.Event.Phase);
            Assert.Equal("Ajani, Strength of the Pride", pack.You!.Pack[0].Name);
            Assert.Equal("mythic", pack.You.Pack[0].Rarity);
            Assert.Equal(1, pack.You.PicksRequired);
            Assert.InRange(pack.You.PickSecondsLeft, 70, 75);
            Assert.Equal("left", pack.Event.PassDirection);
            await WaitForAsync(() => server.Called.Contains("draftSetBoosterLoaded"), "the booster confirmation");

            Assert.Contains("one card", await RefusalAsync(host,
                new MakeDraftPickMessage { EventId = id, CardIds = new[] { Guid.NewGuid().ToString("N") } }, "pick-0"));
            var picked = await AnswerAsync<LimitedEventStateMessage>(host,
                new MakeDraftPickMessage { EventId = id, CardIds = new[] { first.ToString("N") } }, "pick-1");
            Assert.Equal(new[] { first }, server.Picked);
            Assert.Empty(picked.You!.Pack);
            Assert.Single(picked.You.Pool);

            // A copy of the pack already picked from, then the next pack: only the next one is in front of the player.
            server.PushDraftPick(1, 1, 75, (first, "M20", "2"), (second, "M20", "3"));
            await Task.Delay(500);
            var copied = await AnswerAsync<LimitedEventStateMessage>(host, new RequestLimitedStateMessage { EventId = id }, "state-copy");
            Assert.Empty(copied.You!.Pack);
            var third = Guid.NewGuid();
            server.PushDraftPick(1, 2, 70, (third, "M20", "4"));
            var next = await PushedAsync(host, state => state.You!.Pack.Count > 0);
            Assert.Equal(new[] { third.ToString("N") }, next.You!.Pack.Select(card => card.CardId));
            Assert.Contains("one card", await RefusalAsync(host,
                new MakeDraftPickMessage { EventId = id, CardIds = new[] { second.ToString("N") } }, "pick-stale"));

            server.TournamentState = "Constructing";
            var pool = Enumerable.Range(1, 23).Select(n => (Guid.NewGuid(), "M20", n.ToString())).ToArray();
            server.PushConstruct(600, pool);
            var building = await PushedAsync(host, state => state.Event.Phase == "building" && state.You!.Pool.Count == 23);
            var main = building.You!.Pool.Select(card => card.CardId).ToList();
            await AnswerAsync<LimitedEventStateMessage>(host, new SubmitLimitedDeckMessage
            {
                EventId = id, MainDeck = main, BasicLands = new Dictionary<string, int> { ["Forest"] = 17 },
            }, "deck-1");
            var lists = server.LastArguments("deckSubmit")[2].AsObject();
            Assert.Equal(server.Created!.Id, server.LastArguments("deckSubmit")[1].AsObject().TryGetGuid(out var table) ? table : Guid.Empty);
            var cards = lists.Field("cards").AsObject().ListItems().Select(item => item.AsObject()).ToList();
            Assert.Equal(40, cards.Sum(card => card.IntegerField("amount")));
            Assert.Contains(cards, card => card.StringField("cardName") == "Forest" && card.IntegerField("amount") == 17);
            Assert.Contains("already in", await RefusalAsync(host, new SubmitLimitedDeckMessage { EventId = id, MainDeck = main }, "deck-2"));

            // The first pairing: the match's room is the event's, and its game is the normal one.
            server.TournamentState = "Dueling";
            var matchTable = Guid.NewGuid();
            server.TournamentGames.Add((1, "TCGBridgeHost - Computer 2", "Dueling (0:01)", matchTable));
            server.PushTournamentGame(matchTable);
            var room = await host.ReceiveAsync<LobbyStateMessage>(state => state.Lobby.Started, TimeSpan.FromSeconds(20));
            Assert.Equal("limited:" + id, room.Lobby.HostSessionId);
            Assert.Equal(new[] { "TCGBridgeHost", "Computer 2" }, room.Lobby.Seats.Select(seat => seat.DisplayName));
            Assert.Equal(matchTable.ToString("N"), room.Lobby.LobbyId);
            await WaitForAsync(() => server.Called.Contains("gameJoin"), "gameJoin");
            server.PushGameInit();
            await host.SendAsync(new RequestViewMessage { LobbyId = matchTable.ToString("N") }, "view-1");
            await host.ReceiveAsync<ViewMessage>(message => message.View is not null, TimeSpan.FromSeconds(20));
            var during = await AnswerAsync<LimitedEventStateMessage>(host, new RequestLimitedStateMessage { EventId = id }, "state-1");
            Assert.Equal(matchTable.ToString("N"), during.You!.CurrentRoomId);
            Assert.Equal("playing", during.Event.Phase);
            Assert.Equal((0, 1), (during.Event.Matches.Single().SeatA, during.Event.Matches.Single().SeatB));

            server.PushGameOver(won: true);
            await host.ReceiveAsync<MatchOverMessage>();
            server.TournamentGames[0] = (1, "TCGBridgeHost - Computer 2", "Finished (0:05)", matchTable);
            // The way XMage writes a match whose loser left: a Q after the quitter's wins.
            server.TournamentResults["TCGBridgeHost"] = ("R1 Computer 2 [2-0Q] ", 3);
            server.TournamentResults["Computer 2"] = ("R1 TCGBridgeHost [0Q-2] ", 0);
            var back = await AnswerAsync<LimitedEventStateMessage>(host, new RequestLimitedStateMessage { EventId = id }, "state-2");
            Assert.Empty(back.You!.CurrentRoomId);
            Assert.Equal("finished", back.Event.Matches.Single().Status);
            Assert.Equal((1, 0, 3), (back.Event.Standings[0].Wins, back.Event.Standings[0].Losses, back.Event.Standings[0].Points));
            Assert.Equal((0, 1), (back.Event.Standings[1].Wins, back.Event.Standings[1].Losses));

            await AnswerAsync<LimitedEventListMessage>(host, new LeaveLimitedEventMessage { EventId = id }, "leave-1");
            Assert.Contains("tournamentQuit", server.Called);
        }
    }

    [Theory]
    [InlineData("R1 Bob [2-1] ", 1, 0, 0)]
    [InlineData("R1 Bob [2-0Q] R2 Ann [0I-2] R3 Cid [1-1-1] ", 1, 1, 1)]
    [InlineData("R1 Bob [1T-2] R2 Bye ", 0, 1, 0)]
    public void XmageLimitedReadsEveryResultXmageWrites(string line, int wins, int losses, int draws)
        => Assert.Equal((wins, losses, draws), XmageLimitedEvent.Results(line));

    [Fact]
    public async Task XmageLimitedSealedSeatsXmagesComputerAndAnotherPlayerCanJoin()
    {
        var (server, bridge) = await StartAsync(gameAi: true);
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge))
        await using (var guest = await SignInAsync(bridge, "TCGBridgeGuest"))
        {
            var id = (await AnswerAsync<LimitedEventStateMessage>(host,
                new CreateLimitedEventMessage { Name = "Sealed", Format = "Sealed Swiss", SetCode = "M20", MaxPlayers = 3 }, "create-1")).Event.EventId;
            var bot = await AnswerAsync<LimitedEventStateMessage>(host, new SetLimitedSeatBotMessage { EventId = id, Seat = 2, IsBot = true }, "bot-2");
            Assert.True(bot.Event.Seats[2].IsBot);
            var types = server.LastArguments("roomCreateTournament")[2].AsObject().Field("playerTypes").AsObject().ListItems().Select(type => type.AsText());
            Assert.Equal(new[] { "HUMAN", "HUMAN", "COMPUTER_MAD" }, types);
            Assert.Equal("mage.game.tournament.LimitedOptions",
                server.LastArguments("roomCreateTournament")[2].AsObject().Field("limitedOptions").AsObject().ClassName);

            var listed = await AnswerAsync<LimitedEventListMessage>(guest, new ListLimitedEventsMessage(), "list-1");
            // The host's event keeps its id; the table XMage opened again with the computer seat is what others see.
            var current = server.Created!.Id.ToString("N");
            var row = Assert.Single(listed.Events, view => view.EventId == current);
            Assert.Equal("M20", row.SetCode);
            Assert.True(row.Seats[2].IsBot);
            var joined = await AnswerAsync<LimitedEventStateMessage>(guest, new JoinLimitedEventMessage { EventId = current }, "join-1");
            Assert.Equal("TCGBridgeGuest", joined.Event.Seats[1].DisplayName);
            Assert.Contains("can no longer change", await RefusalAsync(host,
                new SetLimitedSeatBotMessage { EventId = id, Seat = 2, IsBot = false }, "bot-off"));
        }
    }
}
