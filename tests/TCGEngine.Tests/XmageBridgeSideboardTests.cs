// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Server;
using TCGEngine.XMage;
using TCGEngine.XMage.Bridge;

namespace TCGEngine.Tests;

/// <summary>
/// The sideboard step between two games of an XMage match: what the bridge shows of XMage's <c>SIDEBOARD</c> push, and
/// the deck it hands back with <c>deckSubmit</c> (<c>TableController.submitDeck</c>).
/// </summary>
public sealed class XmageBridgeSideboardTests
{
    private const string HostDeck = """
        #name Host Deck
        4 Lightning Bolt (M19) 123
        2 Mountain (M19) 261
        """;

    private static readonly Guid First = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid Second = Guid.Parse("a0000000-0000-0000-0000-000000000002");
    private static readonly Guid Third = Guid.Parse("a0000000-0000-0000-0000-000000000003");
    private static readonly Guid Spare = Guid.Parse("a0000000-0000-0000-0000-000000000004");

    private static async Task<(FakeXmageServer Server, BridgeHost Bridge)> StartAsync()
    {
        var server = FakeXmageServer.Start(new FakeXmageServer.FakeOptions { StartGame = true });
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
            NextGamePause = TimeSpan.FromSeconds(1),
        });
        return (server, bridge);
    }

    private static async Task<BridgeClient> SignInAsync(BridgeHost bridge, bool showsSideboard)
    {
        var client = await BridgeClient.ConnectAsync(bridge.Port);
        await client.SendAsync(new HelloMessage { DisplayName = "TCGBridgeHost", RequestId = "hello-1", SupportsSideboard = showsSideboard });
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

    /// <summary>A best-of-three table, the host's deck in it, the first game played and over.</summary>
    private static async Task<string> FirstGameOverAsync(FakeXmageServer server, BridgeClient host)
    {
        var id = (await AnswerAsync<LobbyStateMessage>(host, new CreateLobbyMessage
        {
            Name = "Best of three", Format = LobbyFormat.FreeForAll, GameFormat = "constructed", MaxPlayers = 2, WinsNeeded = 2,
        }, "create-1")).Lobby.LobbyId;
        await host.SendAsync(new ImportDeckMessage { Name = "deck", Text = HostDeck, LobbyId = id }, "import-1");
        var deck = (await host.ReceiveAsync<DeckImportedMessage>(message => message.RequestId == "import-1")).DeckId;
        await AnswerAsync<LobbyStateMessage>(host, new ChooseDeckMessage { LobbyId = id, DeckId = deck }, "sit-1");
        await host.SendAsync(new StartMatchMessage { LobbyId = id }, "start-1");
        await host.ReceiveAsync<ViewMessage>(message => message.View is not null, TimeSpan.FromSeconds(20));
        server.SetCreatedState("SIDEBOARDING");
        server.PushGameOver(won: true);
        await host.ReceiveAsync<MatchOverMessage>();
        return id;
    }

    private static JavaObject Card(Guid id, string set, string number) => JavaObject.WithDefaults(XmageGameClasses.SimpleCardView)
        .SetField("id", XmageCalls.Uuid(id))
        .SetField("expansionSetCode", JavaValue.Text(set))
        .SetField("cardNumber", JavaValue.Text(number));

    private static JavaObject Cards(params (Guid Id, string Set, string Number)[] cards)
        => XmageCalls.HashMap(cards.Select(card => (card.Id.ToString(), (JavaValue)Card(card.Id, card.Set, card.Number))).ToList());

    /// <summary>XMage's deck between the games: three cards in the deck, one in the sideboard.</summary>
    private static JavaObject Deck() => JavaObject.WithDefaults(XmageGameClasses.DeckView)
        .SetField("name", JavaValue.Text("Host Deck"))
        .SetField("cards", Cards((First, "M20", "1"), (Second, "M20", "1"), (Third, "M20", "3")))
        .SetField("sideboard", Cards((Spare, "M20", "2")));

    private static string N(Guid id) => id.ToString("N");

    /// <summary>The submitted deck as XMage reads it: (zone, set, number, amount) per DeckCardInfo.</summary>
    private static List<(string Zone, string Set, string Number, long Amount)> Submitted(FakeXmageServer server)
    {
        var lists = server.LastArguments("deckSubmit")[2].AsObject();
        return new[] { "cards", "sideboard" }
            .SelectMany(zone => lists.Field(zone).AsObject().ListItems().Select(item => item.AsObject())
                .Select(info => (zone, info.StringField("setCode"), info.StringField("cardNumber"), info.IntegerField("amount"))))
            .ToList();
    }

    [Fact]
    public async Task XmageSideboardStepShowsTheDeckByNameAndTheTimeXmageGives()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge, showsSideboard: true))
        {
            var id = await FirstGameOverAsync(server, host);
            Assert.Equal(2, WinsNeeded(server));
            server.PushSideboard(server.Created!.Id, Deck(), time: 170);

            var step = await host.ReceiveAsync<SideboardMessage>();
            Assert.Equal(id, step.LobbyId);
            Assert.Equal(4, step.Cards.Count);
            Assert.Equal(new[] { N(First), N(Second), N(Third) }, step.MainDeck);
            Assert.Equal(XmageCardIndex.Shared.Find("M20", "2")!.Value.Name, step.Cards.Single(card => card.CardId == N(Spare)).Name);
            Assert.Equal("Ajani, Strength of the Pride", step.Cards.Single(card => card.CardId == N(Spare)).Name);
            Assert.Equal("mythic", step.Cards.Single(card => card.CardId == N(Spare)).Rarity);
            Assert.InRange(step.SecondsLeft, 160, 170);
            Assert.False(step.AddBasicLands);
            Assert.False(step.Submitted);
            await Task.Delay(1500); // longer than the old pause: a client that shows the step decides
            Assert.DoesNotContain("deckSubmit", server.Called);
        }
    }

    private static long WinsNeeded(FakeXmageServer server)
        => server.LastArguments("roomCreateTable")[^1].AsObject().IntegerField("winsNeeded");

    [Fact]
    public async Task XmageSideboardStepHandsXmageTheChangedDeckOnce()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge, showsSideboard: true))
        {
            var id = await FirstGameOverAsync(server, host);
            server.PushSideboard(server.Created!.Id, Deck());
            await host.ReceiveAsync<SideboardMessage>();

            var done = await AnswerAsync<SideboardMessage>(host,
                new SubmitSideboardMessage { LobbyId = id, MainDeck = new[] { N(First), N(Second), N(Spare) } }, "side-1");
            Assert.True(done.Submitted);
            Assert.Equal(new[] { ("cards", "M20", "1", 2L), ("cards", "M20", "2", 1L), ("sideboard", "M20", "3", 1L) },
                Submitted(server).OrderBy(card => card.Zone).ThenBy(card => card.Number));

            // The rematch button after it is no second deck.
            await AnswerAsync<LobbyStateMessage>(host, new RematchMessage { LobbyId = id }, "again-1");
            Assert.Equal(1, server.Called.Count(call => call == "deckSubmit"));
            Assert.Contains("already in", await RefusalAsync(host,
                new SubmitSideboardMessage { LobbyId = id, MainDeck = new[] { N(First) } }, "side-2"));
        }
    }

    [Fact]
    public async Task XmageSideboardRematchKeepsTheDeckAsItIs()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge, showsSideboard: true))
        {
            var id = await FirstGameOverAsync(server, host);
            server.PushSideboard(server.Created!.Id, Deck());
            await host.ReceiveAsync<SideboardMessage>();
            await AnswerAsync<LobbyStateMessage>(host, new RematchMessage { LobbyId = id }, "again-1");
            Assert.Equal(new[] { ("cards", "M20", "1", 2L), ("cards", "M20", "3", 1L), ("sideboard", "M20", "2", 1L) },
                Submitted(server).OrderBy(card => card.Zone).ThenBy(card => card.Number));
        }
    }

    [Fact]
    public async Task XmageSideboardRefusesCardsThatAreNotThePlayersAndLandsOutsideLimited()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge, showsSideboard: true))
        {
            var id = await FirstGameOverAsync(server, host);
            server.PushSideboard(server.Created!.Id, Deck());
            await host.ReceiveAsync<SideboardMessage>();
            Assert.Contains("not among your cards", await RefusalAsync(host,
                new SubmitSideboardMessage { LobbyId = id, MainDeck = new[] { N(First), N(Guid.NewGuid()) } }, "side-1"));
            Assert.Contains("does not allow basic lands", await RefusalAsync(host, new SubmitSideboardMessage
            {
                LobbyId = id, MainDeck = new[] { N(First) }, BasicLands = new Dictionary<string, int> { ["Forest"] = 2 },
            }, "side-2"));
            Assert.DoesNotContain("deckSubmit", server.Called);
        }
    }

    [Fact]
    public async Task XmageSideboardOfALimitedDeckAddsBasicLandsAsPrintingsXmageKnows()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge, showsSideboard: true))
        {
            var id = await FirstGameOverAsync(server, host);
            server.PushSideboard(server.Created!.Id, Deck(), limited: true);
            Assert.True((await host.ReceiveAsync<SideboardMessage>()).AddBasicLands);
            await AnswerAsync<SideboardMessage>(host, new SubmitSideboardMessage
            {
                LobbyId = id, MainDeck = new[] { N(First) }, BasicLands = new Dictionary<string, int> { ["Forest"] = 3 },
            }, "side-1");
            var forest = XmageCardIndex.Shared.BasicLand("Forest", new[] { "M20" })!.Value;
            Assert.Equal("M20", forest.SetCode);
            Assert.Equal("Forest", XmageCardIndex.Shared.Find(forest.SetCode, forest.CardNumber)!.Value.Name);
            Assert.Contains(("cards", "M20", forest.CardNumber, 3L), Submitted(server));
        }
    }

    [Fact]
    public async Task XmageSideboardWaitsForNoStepAtAClientThatDoesNotShowIt()
    {
        var (server, bridge) = await StartAsync();
        using (server)
        await using (bridge)
        await using (var host = await SignInAsync(bridge, showsSideboard: false))
        {
            await FirstGameOverAsync(server, host);
            server.PushSideboard(server.Created!.Id, Deck());
            await host.ReceiveAsync<ErrorMessage>(message => message.Reason.StartsWith("The match goes on", StringComparison.Ordinal));
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (!server.Called.Contains("deckSubmit") && DateTime.UtcNow < deadline) await Task.Delay(50);
            Assert.Contains("deckSubmit", server.Called);
        }
    }

    [Fact]
    public void XmageCardIndexKnowsTheSetsWithPacksAndTheirBasicLands()
    {
        var index = XmageCardIndex.Shared;
        Assert.StartsWith("XMage 1.4.", index.Release);
        Assert.True(index.Sets.Count(set => set.Boosters) > 150);
        Assert.True(index.Set("M20") is { Boosters: true, BasicLands: true });
        foreach (var land in XmageCardIndex.BasicLandNames) Assert.NotNull(index.BasicLand(land, new[] { "M20" }));
        Assert.Null(index.Find("M20", "9999"));
    }
}
