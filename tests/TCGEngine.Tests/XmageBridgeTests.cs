// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Net.WebSockets;
using TCGEngine.Server;
using TCGEngine.XMage;
using TCGEngine.XMage.Bridge;
using Xunit.Abstractions;

namespace TCGEngine.Tests;

/// <summary>
/// The M2 lobby bridge, end to end: a real bridge process on a loopback port, a real
/// <c>ClientWebSocket</c> client, and a fake XMage server whose lobby answers are a live server's bytes.
/// </summary>
/// <remarks>
/// <para>
/// <b>What each test is for.</b> The plan's acceptance for this stage is that a player can sign in as a
/// guest on an XMage server, see its tables as lobbies, pick a deck and sit at a table
/// (<c>execplan/xmage-bridge.md</c>, M2). So the tests walk exactly that sequence over the socket and
/// assert on message contents - a lobby with the capture's seat names in it, a <c>DeckCardLists</c> that
/// carries the cards the player typed - rather than on the absence of an exception.
/// </para>
/// <para>
/// <b>Refusals are tested as loudly as the happy path.</b> A bridge that quietly answered something it
/// cannot do would be worse than one that says no, so each refusal the stage gives is asserted with its
/// words: no deck at sit-down time, a name XMage will not hand over, a table that is full, a card XMage
/// does not know, and a match nobody may start yet.
/// </para>
/// <para>
/// <b>Concurrency.</b> <c>xunit.runner.json</c> serialises collections in this assembly, and each test
/// starts its own pair of loopback listeners, so no two runs share a port or a fixture cache entry.
/// </para>
/// </remarks>
public sealed class XmageBridgeTests
{
    private readonly ITestOutputHelper _output;

    public XmageBridgeTests(ITestOutputHelper output) => _output = output;

    /// <summary>A deck in three notations at once, because the client writes and reads all of them.</summary>
    private const string DeckText = """
        #name Test Deck
        4 Lightning Bolt (LEA) 161
        2 Counterspell
        1 [LEA:269] Sol Ring

        Sideboard:
        SB: 2 Nature's Claim
        """;

    /// <summary>Starts the pair: the fake XMage server, then the bridge pointed at it.</summary>
    private static async Task<(FakeXmageServer Server, BridgeHost Bridge)> StartBridgeAsync(
        FakeXmageServer.FakeOptions? options = null,
        TimeSpan? keepAlive = null)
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
            KeepAliveInterval = keepAlive ?? TimeSpan.FromMinutes(5),
        });
        return (server, bridge);
    }

    /// <summary>
    /// Uploads a deck and returns its id. The own server answers an import with the deck AND with the
    /// room's state, and a client that is not in a room yet gets an empty one - so the test takes both,
    /// or the next assertion would read that empty state as the answer to its own request.
    /// </summary>
    private static async Task<string> UploadDeckAsync(
        BridgeClient client, string requestId = "import-1", string? expectLobbyId = null)
    {
        await client.SendAsync(new ImportDeckMessage
        {
            SessionId = client.SessionId, RequestId = requestId, Name = "From the workshop", Text = DeckText,
        });
        var imported = await client.ReceiveAsync<DeckImportedMessage>();
        var state = await client.ReceiveAsync<LobbyStateMessage>();
        Assert.Equal(requestId, state.RequestId);
        if (expectLobbyId is not null) Assert.Equal(expectLobbyId, state.Lobby.LobbyId);
        return imported.DeckId;
    }

    /// <summary>Signs one client in and hands back the welcome it was given.</summary>
    [Fact]
    public async Task XmageBridgeKeepsOneConnectionToOneXmageSignIn()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            // A second hello would open a second XMage guest session behind the first and leave it signed in
            // with no socket left to sign it out, so it is refused rather than honoured.
            await client.SendAsync(new HelloMessage { DisplayName = "SomebodyElse", RequestId = "hello-2" });
            var refusal = Assert.IsType<ErrorMessage>(await client.ReceiveAnyAsync());
            Assert.Equal("hello-2", refusal.RequestId);
            Assert.Contains("already signed in", refusal.Reason);
            Assert.Equal(1, server.Called.Count(call => call == "connectUser"));
        }
    }

    private static async Task<BridgeClient> SignInAsync(BridgeHost bridge, string name = "TCGBridgeTest")
    {
        var client = await BridgeClient.ConnectAsync(bridge.Port);
        await client.SendAsync(new HelloMessage { DisplayName = name, RequestId = "hello-1" });
        await client.ReceiveAsync<WelcomeMessage>();
        return client;
    }

    // ---------------------------------------------------------------- the handshake

    [Fact]
    public async Task XmageBridgeHelloAnswersAWelcomeThatSaysWhatThisServerIs()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await BridgeClient.ConnectAsync(bridge.Port))
        {
            await client.SendAsync(new HelloMessage { DisplayName = "TCGBridgeTest", RequestId = "hello-1" });
            var welcome = await client.ReceiveAsync<WelcomeMessage>();

            Assert.NotEmpty(welcome.SessionId);
            Assert.Equal("TCGBridgeTest", welcome.DisplayName);
            // A guest, said as null and not as an empty string: an empty string is a name, and the client
            // would draw a signed-in account with no name.
            Assert.Null(welcome.AuthenticatedAccount);
            Assert.Null(welcome.ReplayToken);
            // The bridge serves no card backs, and the welcome has to say so - a client that offered them
            // against a server that never confirms one is left staring at a dialog with no way out.
            Assert.False(welcome.SupportsCardBacks);
            Assert.Contains("1.4.63-V2", welcome.ServerVersion);
            // The formats are what this XMage server's own deck-type list maps onto, so the list is the
            // server's and not the bridge's opinion.
            Assert.Contains("commander", welcome.AvailableGameFormats);
            Assert.Contains("constructed", welcome.AvailableGameFormats);
            // Exact XMage names are offered too, so a player can pick Modern, Vintage or Freeform
            // instead of accepting the bridge's permissive default.
            Assert.Contains("Constructed - Freeform Unlimited", welcome.AvailableGameFormats);
            Assert.Contains("Constructed - Modern", welcome.AvailableGameFormats);
            Assert.Empty(welcome.AvailableDecks);
            Assert.Equal(new[] { "magic" }, welcome.AvailableDecksByGame.Keys);

            Assert.Contains("connectUser", server.Called);
            Assert.Contains("getServerState", server.Called);
            Assert.Contains("connectSetUserData", server.Called);
            Assert.Contains("serverGetMainRoomId", server.Called);
        }
    }

    [Fact]
    public async Task XmageBridgeHelloRefusesANameTheServerAlreadyHas()
    {
        var (server, bridge) = await StartBridgeAsync(new FakeXmageServer.FakeOptions { DeclineSignIn = true });
        using (server)
        await using (bridge)
        await using (var client = await BridgeClient.ConnectAsync(bridge.Port))
        {
            await client.SendAsync(new HelloMessage { DisplayName = "Taken", RequestId = "hello-1" });
            var error = await client.ReceiveAnyAsync();

            var refusal = Assert.IsType<ErrorMessage>(error);
            // The player has to learn which of the two reasons it was, in words they can act on.
            Assert.Contains("Taken", refusal.Reason);
            Assert.Contains("declined", refusal.Reason, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("hello-1", refusal.RequestId);
            Assert.DoesNotContain("connectSetUserData", server.Called);
        }
    }

    /// <summary>
    /// The server's version is asked before the login and then spoken: XMage refuses every other one, and it is the
    /// refusal that used to read as "that name is taken".
    /// </summary>
    [Theory]
    [InlineData("1.4.63-V2", 0x5018EBBCBF54A116UL)]
    [InlineData("1.4.64-V1", 1UL)]
    [InlineData("1.4.99-V1", 1UL)]
    public async Task XmageBridgeSpeaksTheVersionTheServerReports(string version, ulong settingsNumber)
    {
        var (server, bridge) = await StartBridgeAsync(new FakeXmageServer.FakeOptions { Version = version });
        using (server)
        await using (bridge)
        await using (var client = await BridgeClient.ConnectAsync(bridge.Port))
        {
            await client.SendAsync(new HelloMessage { DisplayName = "Alice", RequestId = "hello-1" });
            var welcome = await client.ReceiveAsync<WelcomeMessage>();
            Assert.Contains(version, welcome.ServerVersion);
            Assert.True(server.Called.ToList().IndexOf("getServerState") < server.Called.ToList().IndexOf("connectUser"));
            var spoken = server.LastArguments("connectUser")[4].AsObject();
            Assert.Equal(XmageWireVersion.Parse(version), new XmageWireVersion((int)spoken.IntegerField("major"),
                (int)spoken.IntegerField("minor"), (int)spoken.IntegerField("release"), spoken.StringField("releaseInfo")));
            var settings = server.LastArguments("connectSetUserData");
            Assert.Equal(settingsNumber, settings[1].AsObject().Class.SerialVersionUid);
            Assert.Equal(version, settings[2].AsText());
        }
    }

    [Theory]
    [InlineData("1.4.62-V1", false, "too old")]
    [InlineData("1.4.99-V1", true, "newer than this game")]
    public async Task XmageBridgeSaysWhenTheServersVersionIsTheReason(string version, bool drops, string words)
    {
        var (server, bridge) = await StartBridgeAsync(new FakeXmageServer.FakeOptions { Version = version, DropOnUserData = drops });
        using (server)
        await using (bridge)
        await using (var client = await BridgeClient.ConnectAsync(bridge.Port))
        {
            await client.SendAsync(new HelloMessage { DisplayName = "Alice", RequestId = "hello-1" });
            var refusal = await client.ReceiveAsync<ErrorMessage>();
            Assert.Contains(version, refusal.Reason);
            Assert.Contains(words, refusal.Reason);
            Assert.Equal(drops, server.Called.Contains("connectUser"));
        }
    }

    [Fact]
    public async Task XmageBridgeRefusesARequestBeforeTheHelloAndAForeignSessionIdAfterIt()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await BridgeClient.ConnectAsync(bridge.Port))
        {
            // The own server's two identity rules, because a client that can tell a bridge from a server
            // here is a client that has to be changed, and changing the client is not this stage's plan.
            await client.SendAsync(new ListLobbiesMessage { RequestId = "early" });
            var early = Assert.IsType<ErrorMessage>(await client.ReceiveAnyAsync());
            Assert.Equal("Say hello first.", early.Reason);

            var welcomed = await SignInAsync(bridge);
            await welcomed.SendAsync(new ListLobbiesMessage { SessionId = "someone-elses-session", RequestId = "wrong" });
            var foreign = Assert.IsType<ErrorMessage>(await welcomed.ReceiveAnyAsync());
            Assert.Equal("The session id does not match this connection.", foreign.Reason);
            await welcomed.DisposeAsync();
        }
    }

    // ---------------------------------------------------------------- the lobby list

    [Fact]
    public async Task XmageBridgeLobbyListIsTheCapturedTablesAndNeedsOneRoundTrip()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new ListLobbiesMessage { SessionId = client.SessionId, RequestId = "list-1" });
            var list = await client.ReceiveAsync<LobbyListMessage>();
            _output.WriteLine($"lobbies: {list.Lobbies.Count}");

            // The capture's 22 tables, in one answer: roomGetAllTables already carries every table and every
            // seat, so the list must not become one call per row.
            Assert.Equal(server.Tables.Count, list.Lobbies.Count);
            Assert.Equal(22, list.Lobbies.Count);
            Assert.Equal(new[] { "roomGetAllTables" },
                server.Called.Where(call => call.StartsWith("room", StringComparison.Ordinal)));

            var bracke = list.Lobbies.Single(lobby => lobby.Name == "Bracke 3");
            var table = server.Tables.Single(row => row.Name == "Bracke 3");
            Assert.Equal(table.Id.ToString("N"), bracke.LobbyId);
            Assert.Equal("magic", bracke.GameId);
            Assert.Equal("commander", bracke.GameFormat);
            Assert.True(bracke.Commander);
            Assert.Equal(LobbyFormat.FreeForAll, bracke.Format);
            Assert.Equal(4, bracke.MaxPlayers);
            Assert.Equal(4, bracke.Seats.Count);
            Assert.Equal(new[] { "Fluxient", "Angelic", "", "" }, bracke.Seats.Select(seat => seat.DisplayName));
            Assert.Equal(new[] { true, true, false, false }, bracke.Seats.Select(seat => seat.Occupied));
            Assert.Equal(new[] { 0, 1, 2, 3 }, bracke.Seats.Select(seat => seat.Index));
            // The table's own state decides whether the lobby reads as started; the bridge does not decide it.
            Assert.Equal(!table.IsWaiting, bracke.Started);

            // A field with no XMage equivalent stays at its default rather than being invented.
            Assert.Equal(0UL, bracke.Seed);
            Assert.Equal(0, bracke.TurnLimitSeconds);
            // Somebody else's table: XMage names its controller by player name, and a player name is not a
            // session id, so the bridge does not claim a host.
            Assert.Empty(bracke.HostSessionId);
            // XMage seats only after a deck, so an occupied seat is ready; the client's own
            // "every seat has a deck id" gate would block Start for a table whose other seats it
            // cannot inspect.
            Assert.False(bracke.RequiresDeckAssignments);
            Assert.Equal(new[] { true, true, false, false }, bracke.Seats.Select(seat => seat.Ready));
        }
    }

    [Fact]
    public async Task XmageBridgePushesARefreshedLobbyListWhenXmageSaysATableChanged()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new ListLobbiesMessage { SessionId = client.SessionId, RequestId = "list-1" });
            await client.ReceiveAsync<LobbyListMessage>();

            // Nothing is requested here. XMage pushes TABLE_INFO for a table whose row changed, and a lobby
            // that keeps showing the old seat counts is a lobby a player clicks on an empty room.
            server.PushTableInfo(server.Tables[0].Id);
            var pushed = await client.ReceiveAsync<LobbyListMessage>(TimeSpan.FromSeconds(10));
            Assert.Equal(22, pushed.Lobbies.Count);
            Assert.Equal(string.Empty, pushed.RequestId);
        }
    }

    // ---------------------------------------------------------------- decks

    [Fact]
    public async Task XmageBridgeUploadsADeckAndReportsWhatItRead()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new ImportDeckMessage
            {
                SessionId = client.SessionId,
                RequestId = "import-1",
                Name = "From the workshop",
                Text = DeckText,
            });
            var imported = await client.ReceiveAsync<DeckImportedMessage>();

            // The header's own name wins over the message's, because the player wrote it into the file.
            Assert.Equal("Test Deck", imported.Name);
            Assert.Equal(7, imported.Cards);
            Assert.NotEmpty(imported.DeckId);
            Assert.Contains(imported.DeckId, imported.AvailableDecks);
            Assert.Equal("Test Deck", imported.DeckNames[imported.DeckId]);
            // The bridge owns no catalogue, so it does not claim to know which names XMage has; that answer
            // comes from XMage on the join, and naming cards here would be the bridge guessing.
            Assert.Empty(imported.Unresolved);
            Assert.Equal(string.Empty, imported.Error);
        }
    }

    [Fact]
    public async Task XmageBridgeRefusesDeckTextItCannotReadInsteadOfLosingALine()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            // A line whose count is not a count is refused by name. A line that is only text is NOT refused
            // here - it is a card name, which is how every tool writes one copy - and the refusal for a name
            // XMage has never heard of comes from XMage, quoting that name (see the deckSubmit test).
            await client.SendAsync(new ImportDeckMessage
            {
                SessionId = client.SessionId,
                RequestId = "import-1",
                Name = "Broken",
                Text = "4 Lightning Bolt\n0 Counterspell\n",
            });
            var refusal = Assert.IsType<ErrorMessage>(await client.ReceiveAnyAsync());
            Assert.Contains("not cards", refusal.Reason);
            Assert.Equal("import-1", refusal.RequestId);

            await client.SendAsync(new ImportDeckMessage
            {
                SessionId = client.SessionId,
                RequestId = "import-2",
                Name = "Maybeboard",
                Text = "4 Lightning Bolt\nMaybeboard:\n1 Sol Ring\n",
            });
            var dropped = Assert.IsType<ErrorMessage>(await client.ReceiveAnyAsync());
            Assert.Contains("maybeboard", dropped.Reason, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task XmageBridgeDeckInventoryListsOnlyWhatThisClientUploaded()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            var deckId = await UploadDeckAsync(client);

            // A room the client is not in has no inventory, exactly as on the own server.
            await client.SendAsync(new RefreshDeckInventoryMessage
            {
                SessionId = client.SessionId, RequestId = "refresh-0", LobbyId = Guid.NewGuid().ToString("N"),
            });
            Assert.IsType<ErrorMessage>(await client.ReceiveAnyAsync());

            // No room at all is the case the bridge allows, because XMage needs a deck before a seat exists:
            // a player has to be able to see and pick a deck before there is a room to be in.
            await client.SendAsync(new RefreshDeckInventoryMessage
            { SessionId = client.SessionId, RequestId = "refresh-1", LobbyId = string.Empty });
            var inventory = await client.ReceiveAsync<DeckInventoryMessage>();
            Assert.Equal(new[] { deckId }, inventory.Decks);
            Assert.Equal("Test Deck", inventory.DeckNames[deckId]);
        }
    }

    [Fact]
    public async Task XmageBridgePublishesAnImportedDeckForThePictureDialog()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            var deckId = await UploadDeckAsync(client);

            // The client's /decks/details request is plain HTTP and carries no session id; the catalog
            // is how a deck imported over the socket reaches the picture dialog's download plan.
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var json = await http.GetStringAsync($"http://127.0.0.1:{bridge.Port}/decks/details");
            var infos = System.Text.Json.JsonSerializer.Deserialize<List<BridgeDeckInfo>>(json,
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            var info = Assert.Single(infos!, entry => entry.DeckId == deckId);
            Assert.Equal(7, info.CardCount);
            Assert.Equal(4, info.DistinctCards);
            // Printing identity travels with the name, so the provider can address the exact card.
            Assert.Contains(info.Cards, card => card is { Name: "Lightning Bolt", SetCode: "LEA", CollectorNumber: "161", Count: 4 });
            Assert.Contains(info.Cards, card => card is { Name: "Counterspell", SetCode: "7ED", CollectorNumber: "67", Count: 2 });
            // The sideboard is part of the deck a download must fetch, not a second list.
            Assert.Contains(info.Cards, card => card is { Name: "Nature's Claim", Count: 2 });
        }
    }

    // ---------------------------------------------------------------- sitting down

    [Fact]
    public async Task XmageBridgeSitsAtATableWithTheChosenDeckAndConfirmsTheSeat()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new ListLobbiesMessage { SessionId = client.SessionId, RequestId = "list-1" });
            var list = await client.ReceiveAsync<LobbyListMessage>();
            var table = list.Lobbies.First(lobby => !lobby.Started && lobby.Seats.Any(seat => !seat.Occupied));

            var deckId = await UploadDeckAsync(client);

            await client.SendAsync(new JoinLobbyMessage
            {
                SessionId = client.SessionId,
                RequestId = "join-1",
                LobbyId = table.LobbyId,
                DeckId = deckId,
            });
            var state = await client.ReceiveAsync<LobbyStateMessage>();
            _output.WriteLine($"joined {table.Name}: {state.Lobby.Seats.Count} seats");

            // Seated, at the right table, with the deck the player chose on the seat.
            Assert.Equal(table.LobbyId, state.Lobby.LobbyId);
            var mine = Assert.Single(state.Lobby.Seats.Where(seat => seat.Occupied
                && seat.SessionId == client.SessionId));
            Assert.Equal("TCGBridgeTest", mine.DisplayName);
            Assert.Equal(deckId, mine.DeckId);
            Assert.Equal("Test Deck", mine.DeckName);

            // What XMage was actually asked to do.
            var arguments = server.LastArguments("roomJoinTable");
            Assert.Equal(table.LobbyId, ((JavaObject)arguments[2]).TryGetGuid(out var id) ? id.ToString("N") : null);
            Assert.Equal("TCGBridgeTest", arguments[3].AsText());
            Assert.Equal("HUMAN", Assert.IsType<JavaEnum>(arguments[4]).Name);
            Assert.Equal(1, arguments[5].AsObject().IntegerField("value"));
            Assert.Equal(string.Empty, arguments[7].AsText());

            // The deck in the shape XMage reads: DeckCardInfo entries, capped at 99 copies each by the
            // reference's own builder, with the printing the deck text named.
            var deck = arguments[6].AsObject();
            Assert.Equal("mage.cards.decks.DeckCardLists", deck.ClassName);
            Assert.Equal("Test Deck", deck.StringField("name"));
            var cards = deck.Field("cards").AsObject().ListItems().ToList();
            Assert.Equal(3, cards.Count);
            Assert.Equal(
                new[] { ("Lightning Bolt", 4, "LEA", "161"), ("Counterspell", 2, "7ED", "67"), ("Sol Ring", 1, "LEA", "269") },
                cards.Select(card => (card.AsObject().StringField("cardName"),
                    (int)card.AsObject().IntegerField("amount"),
                    card.AsObject().StringField("setCode"),
                    card.AsObject().StringField("cardNumber"))));
            var sideboard = deck.Field("sideboard").AsObject().ListItems().ToList();
            Assert.Equal(("Nature's Claim", 2), (sideboard[0].AsObject().StringField("cardName"),
                (int)sideboard[0].AsObject().IntegerField("amount")));

            // The seat is only confirmed by XMage's JOINED_TABLE push, and the bridge waits for it.
            Assert.Contains("JOINED_TABLE", server.PushedMethods);
        }
    }

    [Fact]
    public async Task XmageBridgeRefusesToSitWithoutADeckBecauseXmageSeatsYouHoldingOne()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new ListLobbiesMessage { SessionId = client.SessionId, RequestId = "list-1" });
            var list = await client.ReceiveAsync<LobbyListMessage>();
            var table = list.Lobbies.First(lobby => !lobby.Started);

            await client.SendAsync(new JoinLobbyMessage
            { SessionId = client.SessionId, RequestId = "join-1", LobbyId = table.LobbyId });
            var refusal = Assert.IsType<ErrorMessage>(await client.ReceiveAnyAsync());

            // The one place where a TCGEngine lobby and an XMage table genuinely differ, said as such.
            Assert.Contains("deck", refusal.Reason, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("roomJoinTable", server.Called);
        }
    }

    [Fact]
    public async Task XmageBridgeReportsARefusedSeatInXmagesOwnWords()
    {
        var (server, bridge) = await StartBridgeAsync(new FakeXmageServer.FakeOptions { JoinTableNotice = "Table is full" });
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new ListLobbiesMessage { SessionId = client.SessionId, RequestId = "list-1" });
            var list = await client.ReceiveAsync<LobbyListMessage>();
            var deckId = await UploadDeckAsync(client);

            var target = list.Lobbies.First(lobby => !lobby.Started);
            await client.SendAsync(new JoinLobbyMessage
            {
                SessionId = client.SessionId, RequestId = "join-1", LobbyId = target.LobbyId, DeckId = deckId,
            });
            var refusal = Assert.IsType<ErrorMessage>(await client.ReceiveAnyAsync());

            // The server's notice, title and all: "Table management: Table is full" is the answer, and a
            // generic "join failed" would send the player back to the same full table.
            Assert.Contains("Table is full", refusal.Reason);
            Assert.Equal("join-1", refusal.RequestId);
        }
    }

    [Fact]
    public async Task XmageBridgeNamesTheCardsXmageDoesNotKnow()
    {
        var (server, bridge) = await StartBridgeAsync(new FakeXmageServer.FakeOptions
            {
                DeckSubmitNotice = "Deck validation: unknown card Mox the Unknown",
            });
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new ListLobbiesMessage { SessionId = client.SessionId, RequestId = "list-1" });
            var list = await client.ReceiveAsync<LobbyListMessage>();
            var deckId = await UploadDeckAsync(client);
            var target = list.Lobbies.First(lobby => !lobby.Started);
            await client.SendAsync(new JoinLobbyMessage
            {
                SessionId = client.SessionId, RequestId = "join-1", LobbyId = target.LobbyId, DeckId = deckId,
            });

            await client.SendAsync(new ChooseDeckMessage
            {
                SessionId = client.SessionId, RequestId = "choose-1", LobbyId = target.LobbyId, DeckId = deckId,
            });
            var refusal = Assert.IsType<ErrorMessage>(await client.ReceiveAsync<ErrorMessage>(
                error => error.RequestId == "choose-1"));

            // Not silently dropped: the player reads which cards XMage has never heard of.
            Assert.Contains("Mox the Unknown", refusal.Reason);
            Assert.Contains("deckSubmit", server.Called);
        }
    }

    [Fact]
    public async Task XmageBridgeReadsItsOwnSeatBackAfterSayingItIsReady()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new ListLobbiesMessage { SessionId = client.SessionId, RequestId = "list-1" });
            var list = await client.ReceiveAsync<LobbyListMessage>();
            var deckId = await UploadDeckAsync(client);
            var target = list.Lobbies.First(lobby => !lobby.Started);
            await client.SendAsync(new JoinLobbyMessage
            {
                SessionId = client.SessionId, RequestId = "join-1", LobbyId = target.LobbyId, DeckId = deckId,
            });
            await client.ReceiveAsync<LobbyStateMessage>();

            await client.SendAsync(new SetReadyMessage
            {
                SessionId = client.SessionId, RequestId = "ready-1", LobbyId = target.LobbyId, Ready = true,
            });
            var state = await client.ReceiveAsync<LobbyStateMessage>(lobby => lobby.RequestId == "ready-1");

            // XMage has no per-seat ready flag in a waiting table, so no call goes out and only the reader's
            // own readiness is claimed.
            Assert.True(state.Lobby.Seats.Single(seat => seat.SessionId == client.SessionId).Ready);
            Assert.DoesNotContain("tableSetReady", server.Called);
            Assert.Contains("roomJoinTable", server.Called);
        }
    }

    [Fact]
    public async Task XmageBridgeLetsOnlyTheTableHostStartAMatchAndSendsNothingForTheOther()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new ListLobbiesMessage { SessionId = client.SessionId, RequestId = "list-1" });
            var list = await client.ReceiveAsync<LobbyListMessage>();
            var deckId = await UploadDeckAsync(client);
            // A table taken from the room's own list: the bridge sits at it, but it did not create it, and in
            // XMage starting the match belongs to whoever created the table.
            var target = list.Lobbies.First(lobby => !lobby.Started);
            await client.SendAsync(new JoinLobbyMessage
            {
                SessionId = client.SessionId, RequestId = "join-1", LobbyId = target.LobbyId, DeckId = deckId,
            });
            await client.ReceiveAsync<LobbyStateMessage>();

            await client.SendAsync(new StartMatchMessage
            { SessionId = client.SessionId, RequestId = "start-1", LobbyId = target.LobbyId });
            var refusal = Assert.IsType<ErrorMessage>(await client.ReceiveAnyAsync());
            Assert.Equal("start-1", refusal.RequestId);
            Assert.Contains("Only the player who created this table", refusal.Reason);
            // The line the stage keeps: the bridge refused before asking XMage, so no match was started.
            Assert.DoesNotContain("matchStart", server.Called);
            Assert.DoesNotContain("gameJoin", server.Called);

            // With no game running an action has nowhere to go, and a request that carries no action at all is
            // answered the same way rather than ignored.
            await client.SendAsync(new SubmitActionMessage { SessionId = client.SessionId, RequestId = "act-1" });
            Assert.Contains("carried no action",
                Assert.IsType<ErrorMessage>(await client.ReceiveAnyAsync()).Reason);
        }
    }

    [Fact]
    public async Task XmageBridgeCreatesATableFromXmagesOwnModesAndSeatsTheHostOnTheDeck()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new CreateLobbyMessage
            {
                SessionId = client.SessionId,
                RequestId = "create-1",
                Name = "Bridge test table",
                Format = LobbyFormat.Duel,
                GameFormat = "constructed",
                MaxPlayers = 2,
                AllowSpectators = true,
            });
            var state = await client.ReceiveAsync<LobbyStateMessage>();

            Assert.Equal("Bridge test table", state.Lobby.Name);
            Assert.Equal("magic", state.Lobby.GameId);
            // A table this bridge created has a host the bridge can name; a table it merely lists does not.
            Assert.Equal(client.SessionId, state.Lobby.HostSessionId);
            Assert.Equal(2, state.Lobby.MaxPlayers);
            Assert.False(state.Lobby.Started);
            Assert.All(state.Lobby.Seats, seat => Assert.False(seat.Occupied));

            // The MatchOptions the server was handed name a mode and a format it actually offers.
            var options = server.LastArguments("roomCreateTable")[2].AsObject();
            Assert.Contains(options.StringField("gameType"), server.GameModes);
            Assert.Contains(options.StringField("deckType"), server.DeckTypes);
            // Canonical "constructed" means XMage's no-ban-list variant, not whichever block happened
            // to sort first. The old alphabetical choice was Block Constructed - Amonkhet.
            Assert.Equal("Constructed - Freeform Unlimited", options.StringField("deckType"));
            Assert.Equal(2, options.Field("playerTypes").AsObject().ListItems().Count());

            // XMage needs a deck for a seat, so the host sits down at the moment a deck arrives.
            var deckId = await UploadDeckAsync(client, expectLobbyId: state.Lobby.LobbyId);
            await client.SendAsync(new ChooseDeckMessage
            {
                SessionId = client.SessionId, RequestId = "choose-1", LobbyId = state.Lobby.LobbyId,
                DeckId = deckId,
            });
            var seated = await client.ReceiveAsync<LobbyStateMessage>();
            Assert.Contains(seated.Lobby.Seats, seat => seat.SessionId == client.SessionId && seat.Occupied);
        }
    }

    [Fact]
    public async Task XmageBridgeCreatesAThreeSeatCommanderTable()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new CreateLobbyMessage
            {
                SessionId = client.SessionId,
                RequestId = "create-commander-3",
                Name = "Three-player Commander",
                Format = LobbyFormat.Commander,
                GameFormat = "commander",
                MaxPlayers = 3,
                AllowSpectators = true,
            });
            var state = await client.ReceiveAsync<LobbyStateMessage>(
                value => value.RequestId == "create-commander-3");

            Assert.Equal(3, state.Lobby.MaxPlayers);
            Assert.True(state.Lobby.Commander);
            // Three-player Commander is a free-for-all in XMage's own vocabulary; the Commander
            // flag carries the deck/identity rules and the arrangement carries the seat model.
            Assert.Equal(LobbyFormat.FreeForAll, state.Lobby.Format);
            Assert.Equal(3, state.Lobby.Seats.Count);
            Assert.False(state.Lobby.RequiresDeckAssignments);

            var options = server.LastArguments("roomCreateTable")[2].AsObject();
            Assert.Equal("Commander Free For All", options.StringField("gameType"));
            Assert.Equal("Variant Magic - Freeform Unlimited Commander", options.StringField("deckType"));
            Assert.Equal(3, options.Field("playerTypes").AsObject().ListItems().Count());
        }
    }

    [Fact]
    public async Task XmageBridgeUsesAnExactXmageFormatWhenThePlayerChoseOne()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new CreateLobbyMessage
            {
                SessionId = client.SessionId,
                RequestId = "create-modern",
                Name = "Modern table",
                Format = LobbyFormat.Duel,
                GameFormat = "Constructed - Modern",
                MaxPlayers = 2,
                AllowSpectators = true,
            });
            await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == "create-modern");
            var options = server.LastArguments("roomCreateTable")[2].AsObject();
            Assert.Equal("Constructed - Modern", options.StringField("deckType"));
        }
    }

    [Fact]
    public async Task XmageBridgeKeepsAFullTableThatTheRoomListOmits()
    {
        // The live gate measured a full table disappearing from roomGetAllTables while XMage still
        // held it. The old reader treated the omission as "your seat is gone"; this pins the by-id
        // confirmation that keeps a seated player in their room.
        var (server, bridge) = await StartBridgeAsync(new FakeXmageServer.FakeOptions
        {
            OmitCreatedTableFromList = true,
        });
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new CreateLobbyMessage
            {
                SessionId = client.SessionId,
                RequestId = "create-1",
                Name = "Full table",
                Format = LobbyFormat.Duel,
                GameFormat = "constructed",
                MaxPlayers = 2,
            });
            var created = await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == "create-1");
            var lobbyId = created.Lobby.LobbyId;

            var deckId = await UploadDeckAsync(client, expectLobbyId: lobbyId);
            await client.SendAsync(new ChooseDeckMessage
            {
                SessionId = client.SessionId, RequestId = "choose-1", LobbyId = lobbyId, DeckId = deckId,
            });

            // A JOINED_TABLE push schedules the list refresh while the choose answer is still on its
            // way. Read both orders and fail if the bridge announces a closed room.
            LobbyStateMessage? refreshed = null;
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
            while (refreshed is null && DateTime.UtcNow < deadline)
            {
                ServerMessage message;
                try
                {
                    message = await client.ReceiveAnyAsync(TimeSpan.FromSeconds(2));
                }
                catch (Xunit.Sdk.XunitException)
                {
                    continue;
                }

                if (message is LobbyStateMessage { ClosedLobbyId: { Length: > 0 } closed })
                    Assert.Fail($"The bridge closed {closed} although roomGetTableById still had it.");
                if (message is LobbyStateMessage { RequestId: "", Lobby.LobbyId: var listed } state
                    && listed == lobbyId)
                    refreshed = state;
            }

            Assert.NotNull(refreshed);
            Assert.Contains("roomGetTableById", server.Called);
            Assert.Contains(refreshed!.Lobby.Seats, seat => seat.Occupied);
        }
    }

    [Fact]
    public async Task XmageBridgeLeavesTheTableAndSaysSo()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new ListLobbiesMessage { SessionId = client.SessionId, RequestId = "list-1" });
            var list = await client.ReceiveAsync<LobbyListMessage>();
            var deckId = await UploadDeckAsync(client);
            var target = list.Lobbies.First(lobby => !lobby.Started);
            await client.SendAsync(new JoinLobbyMessage
            {
                SessionId = client.SessionId, RequestId = "join-1", LobbyId = target.LobbyId, DeckId = deckId,
            });
            await client.ReceiveAsync<LobbyStateMessage>();

            await client.SendAsync(new LeaveLobbyMessage
            { SessionId = client.SessionId, RequestId = "leave-1", LobbyId = target.LobbyId });
            var left = await client.ReceiveAsync<LobbyStateMessage>();

            // The own server's answer to leaving: an empty lobby, correlated with the request.
            Assert.Equal(LobbyView.Empty.LobbyId, left.Lobby.LobbyId);
            Assert.Equal("leave-1", left.RequestId);
            Assert.Contains("roomLeaveTableOrTournament", server.Called);
        }
    }

    [Fact]
    public async Task XmageBridgeWatchesARunningTableWithoutTakingASeat()
    {
        var (server, bridge) = await StartBridgeAsync(new FakeXmageServer.FakeOptions { StartGame = true });
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            var table = server.Tables.First(candidate => !candidate.IsWaiting && candidate.SpectatorsAllowed);
            await client.SendAsync(new JoinLobbyMessage
            {
                SessionId = client.SessionId,
                RequestId = "watch-1",
                LobbyId = table.Id.ToString("N"),
            });

            // The join reply and the board race: the board can arrive first. Both are collected in
            // one loop, so neither order makes the test lose the message it is waiting for.
            LobbyStateMessage? lobby = null;
            ViewMessage? view = null;
            var watchDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(45);
            while ((lobby is null || view is null) && DateTime.UtcNow < watchDeadline)
            {
                var message = await client.ReceiveAnyAsync(TimeSpan.FromSeconds(30));
                if (message is ErrorMessage error) Assert.Fail($"The watch failed: {error.Reason}");
                if (message is LobbyStateMessage { RequestId: "watch-1" } state) lobby = state;
                if (message is ViewMessage { View: not null } board) view = board;
            }

            Assert.NotNull(lobby);
            Assert.NotNull(view);
            Assert.True(lobby!.Lobby.Started);
            Assert.DoesNotContain(lobby.Lobby.Seats, seat => seat.SessionId == client.SessionId);
            Assert.Equal(table.Id.ToString("N"), view!.LobbyId);
            Assert.Equal(2, view.View!.Players.Count);
            Assert.Contains("roomWatchTable", server.Called);
            Assert.Contains("gameWatchStart", server.Called);

            // A watcher has no seat, so a move must be refused before it reaches XMage.
            await client.SendAsync(new ConcedeMessage
            {
                SessionId = client.SessionId, RequestId = "concede-1",
            });
            var refusal = await client.ReceiveAsync<ErrorMessage>(error => error.RequestId == "concede-1");
            Assert.Equal(XmageGameRoom.WatcherRefusal, refusal.Reason);
            Assert.DoesNotContain("sendPlayerAction", server.Called);
        }
    }

    // ---------------------------------------------------------------- chat

    [Fact]
    public async Task XmageBridgeJoinsTheLobbyChatAndCarriesItsLines()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            // The lobby's chat is asked for with no room at all, and the bridge answers with no room at all:
            // the client matches a ChatStateMessage by comparing RoomId.
            await client.SendAsync(new ReadChatMessage { SessionId = client.SessionId, RequestId = "read-1" });
            var history = await client.ReceiveAsync<ChatStateMessage>();
            Assert.Null(history.RoomId);
            Assert.Empty(history.Entries);
            Assert.Contains("chatFindByRoom", server.Called);
            Assert.Contains("chatJoin", server.Called);

            // A chat push's objectId is the chat session id, not the room's; the line has to be routed by it.
            server.PushChat(server.RoomChatId, "OtherPlayer", "hello from xmage");
            var pushed = await client.ReceiveAsync<ChatStateMessage>(TimeSpan.FromSeconds(10));
            Assert.Null(pushed.RoomId);
            var entry = Assert.Single(pushed.Entries, line => line.Text == "hello from xmage");
            Assert.Equal("OtherPlayer", entry.SenderName);
            Assert.Equal(ChatKinds.Talk, entry.Kind);

            // XMage marks a private line with its own type and colour. The bridge has to keep both
            // or the recipient cannot tell a whisper from table talk.
            server.PushChat(server.RoomChatId, "OtherPlayer", "just between us",
                "WHISPER_FROM", "YELLOW", "T3");
            var whispered = await client.ReceiveAsync<ChatStateMessage>(
                state => state.Entries.Any(line => line.Text == "just between us"),
                TimeSpan.FromSeconds(10));
            var privateLine = Assert.Single(whispered.Entries, line => line.Text == "just between us");
            Assert.Equal(ChatKinds.WhisperFrom, privateLine.Kind);
            Assert.Equal("YELLOW", privateLine.Color);
            Assert.Equal("T3", privateLine.Turn);

            // Who comes and goes, without the reader's own arrival in every chat they open.
            server.PushChat(server.RoomChatId, "", server.CallsByUser[^1].Split(':')[0] + " has joined", "STATUS", "BLUE");
            server.PushChat(server.RoomChatId, "", "OtherPlayer has lost connection", "STATUS", "BLUE");
            var gone = await client.ReceiveAsync<ChatStateMessage>(
                state => state.Entries.Any(line => line.Kind == ChatKinds.Status), TimeSpan.FromSeconds(10));
            Assert.Equal("OtherPlayer lost the connection.", Assert.Single(gone.Entries, line => line.Kind == ChatKinds.Status).Text);

            await client.SendAsync(new SendChatMessage
            {
                SessionId = client.SessionId, RequestId = "send-1", RoomId = null, Text = "hi back",
            });
            var accepted = await client.ReceiveAsync<ChatAcceptedMessage>();
            Assert.Null(accepted.RoomId);
            Assert.Equal("send-1", accepted.RequestId);
            Assert.Contains("hi back", server.SentChat);
        }
    }

    [Fact]
    public async Task XmageBridgeListsTheMainRoomsPlayersForWhispering()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new ListLobbyUsersMessage
            {
                SessionId = client.SessionId, RequestId = "users-1",
            });
            var users = await client.ReceiveAsync<LobbyUsersMessage>(state => state.RequestId == "users-1");
            Assert.Equal(new[] { "OtherPlayer", "TCGBridgeTest" }, users.Users);
            // XMage's server parses /w itself, so the button is backed by a real private channel.
            Assert.True(users.SupportsWhispers);
            Assert.Contains("roomGetUsers", server.Called);
        }
    }

    [Fact]
    public async Task XmageBridgeRefusesAChatForARoomThePlayerIsNotIn()
    {
        var (server, bridge) = await StartBridgeAsync();
        using (server)
        await using (bridge)
        await using (var client = await SignInAsync(bridge))
        {
            await client.SendAsync(new ReadChatMessage
            {
                SessionId = client.SessionId, RequestId = "read-1", RoomId = Guid.NewGuid().ToString("N"),
            });
            var refusal = Assert.IsType<ErrorMessage>(await client.ReceiveAnyAsync());
            Assert.Equal("read-1", refusal.RequestId);
            Assert.DoesNotContain("chatFindByTable", server.Called);
        }
    }

    // ---------------------------------------------------------------- the upstream going away

    [Fact]
    public async Task XmageBridgeTellsTheClientWhenXmageGoesAwayInsteadOfFreezing()
    {
        var (server, bridge) = await StartBridgeAsync(keepAlive: TimeSpan.FromMilliseconds(300));
        await using (bridge)
        {
            var client = await SignInAsync(bridge);
            await using (client)
            {
                await client.SendAsync(new ListLobbiesMessage { SessionId = client.SessionId, RequestId = "list-1" });
                await client.ReceiveAsync<LobbyListMessage>();

                // The upstream dies with nobody asking anything. BisocketConnection.Fault and IsClosed are
                // what says so, and the bridge has to turn that into a message and a closed socket rather
                // than a lobby that never moves again.
                server.Dispose();
                var error = await client.ReceiveAsync<ErrorMessage>(TimeSpan.FromSeconds(20));
                Assert.Contains("XMage", error.Reason);
                var closed = await client.ReceiveAsync<LobbyStateMessage>(TimeSpan.FromSeconds(10));
                Assert.Equal(LobbyStateMessage.ServerFaultCloseReason, closed.CloseReason);
            }
        }
    }

    // ---------------------------------------------------------------- the deck reader, on its own

    [Fact]
    public void XmageBridgeDeckReaderTakesTheNotationsTheClientWrites()
    {
        Assert.True(XmageDeck.TryRead("fallback", DeckText, out var deck, out var error));
        Assert.Null(error);
        Assert.Equal("Test Deck", deck!.Name);
        Assert.Equal(7, deck.MainCards);
        Assert.Equal(2, deck.SideboardCards);
        Assert.Equal(new[] { "Lightning Bolt", "Counterspell", "Sol Ring" }, deck.Main.Select(entry => entry.Name));
        Assert.Equal(("LEA", "161"), (deck.Main[0].SetCode, deck.Main[0].CardNumber));
        Assert.Equal(("", ""), (deck.Main[1].SetCode, deck.Main[1].CardNumber));

        // A count above what XMage ships per entry is split rather than truncated - the reference caps an
        // entry at 99 copies, and 100 copies of a card must still be 100 copies on the wire.
        Assert.True(XmageDeck.TryRead("many", "120 Mountain\n", out var big, out _));
        var payload = big!.ToDeckCardLists().Field("cards").AsObject().ListItems().ToList();
        Assert.Equal(new[] { 99, 21 }, payload.Select(entry => (int)entry.AsObject().IntegerField("amount")));

        // A trailing (SET) marker is the printing, which is what XMage's own setCode field means, and the
        // name goes to the server without it. A group that cannot be a set code stays part of the name.
        Assert.True(XmageDeck.TryRead("names", "1 Bottle Gnomes (MPS)\n1 Heart of Kiran (planar)\n", out var names, out _));
        Assert.Equal(("Bottle Gnomes", "MPS"), (names!.Main[0].Name, names.Main[0].SetCode));
        Assert.Equal("Heart of Kiran (planar)", names.Main[1].Name);
    }

    [Fact]
    public void XmageBridgeReadsTheOptionsItWasGivenAndRefusesTheOnesItWasNot()
    {
        Assert.True(BridgeConfig.TryParse(
            new[] { "--xmage", "example.org:17171", "--port", "5399", "--listen", "0.0.0.0", "--guest", "TCGBot" },
            out var config, out var error));
        Assert.Null(error);
        // Host and port apart, not the raw argument: everything that dials or prints uses them separately.
        Assert.Equal("example.org", config!.XmageHost);
        Assert.Equal(17171, config.XmagePort);
        Assert.Equal("example.org:17171", config.XmageEndpoint);
        Assert.Equal(5399, config.Port);
        Assert.Equal("0.0.0.0", config.Host.ToString());
        Assert.Equal("TCGBot", config.Guest);

        // Defaults, because the plan records which server answers from this machine.
        Assert.Equal("beta.xmage.today:17171", new BridgeConfig().XmageEndpoint);
        Assert.Equal(BridgeConfig.DefaultPort, new BridgeConfig().Port);

        Assert.False(BridgeConfig.TryParse(new[] { "--xmage", "example.org" }, out _, out var bare));
        Assert.Contains("host:port", bare);
        Assert.False(BridgeConfig.TryParse(new[] { "--port", "nonsense" }, out _, out var port));
        Assert.Contains("--port", port);
        Assert.False(BridgeConfig.TryParse(new[] { "--xmage" }, out _, out var _));
        Assert.False(BridgeConfig.TryParse(new[] { "--unknown" }, out _, out var unknown));
        Assert.Contains("--help", unknown);
    }

    [Theory]
    // XMage writes the mulligan into the table's description, and only when it is not the game's default.
    [InlineData("Two Player Duel<br>Time: 25 minutes", "auto")]
    [InlineData("Two Player Duel<br>Time: 25 minutes<br>Mulligan: \"Paris\"<br>Starting Life: 20", "paris")]
    [InlineData("Commander Free For All<br>Mulligan: \"Smoothed London\"", "smoothed london")]
    [InlineData(null, "auto")]
    public void XmageBridgeShowsTheMulliganOfTheTable(string? description, string rule)
    {
        var table = new XmageTable(Guid.NewGuid(), "table", "0/2", "WAITING", "Waiting", "Two Player Duel", "Constructed - Freeform", "host",
            Array.Empty<XmageSeat>(), false, false, false, false, true, null, null, null, null, description, null);
        Assert.Equal(rule, table.ToLobby(LobbySelf.Browsing("session", "me")).MulliganRule);
    }

    [Theory]
    [InlineData(2, 0L)]
    [InlineData(3, 1L)]
    [InlineData(4, 1L)]
    public void XmageBridgeGivesTheFreeFirstMulliganOfAMultiplayerGame(int players, long free)
        => Assert.Equal(free, XmageTableMap.MatchOptions("table", "Free For All", "Constructed - Freeform", players,
            spectatorsAllowed: true, rated: false, password: string.Empty).IntegerField("freeMulligans"));

    [Theory]
    [InlineData(2, 50, "paris", 2L, "MIN__50", "PARIS")]
    [InlineData(3, 0, "vancouver", 3L, "NONE", "VANCOUVER")]
    [InlineData(1, 120, "auto", 1L, "MIN_120", "GAME_DEFAULT")]
    [InlineData(0, null, "none", 1L, "MIN__25", "GAME_DEFAULT")]
    [InlineData(99, 5, "london", 5L, "MIN___5", "LONDON")]
    [InlineData(1, 61, "auto", 1L, "MIN__90", "GAME_DEFAULT")]
    [InlineData(1, 999, "auto", 1L, "MIN_120", "GAME_DEFAULT")]
    public void XmageBridgeCreatesTheTableWithTheLengthTheClockAndTheMulliganTheHostChose(
        int wins, int? clock, string mulligan, long needed, string limit, string type)
    {
        var options = XmageTableMap.MatchOptions("table", "Two Player Duel", "Constructed - Freeform", 2,
            spectatorsAllowed: true, rated: false, password: string.Empty, winsNeeded: wins, clockMinutes: clock, mulligan: mulligan);
        Assert.Equal(needed, options.IntegerField("winsNeeded"));
        Assert.Equal(limit, options.Field("matchTimeLimit").AsText());
        Assert.Equal(type, options.Field("mulliganType").AsText());
    }

    [Theory]
    [InlineData("Wins required: 2 (Best of 3)<br>Time: 40 Minutes<br>Rollbacks allowed (RB)<br>Seats: 1/2", 2, 40)]
    [InlineData("Wins required: 1 (Best of 1)<br>Time: None<br>Seats: 1/2", 1, 0)]
    [InlineData("Wins required: 2 Score: 1-0<br>Seats: 2/2", 2, null)]
    [InlineData(null, 0, null)]
    public void XmageBridgeSaysTheLengthOfTheMatchAndTheClock(string? description, int wins, int? clock)
    {
        var table = new XmageTable(Guid.NewGuid(), "table", "1/2", "WAITING", "Waiting", "Two Player Duel", "Constructed - Modern", "someone",
            Array.Empty<XmageSeat>(), false, false, false, false, true, null, null, null, null, description, null);
        var lobby = table.ToLobby(LobbySelf.Browsing("session", "me"));
        Assert.Equal(wins, lobby.WinsNeeded);
        Assert.Equal(clock, lobby.PlayerClockMinutes);
    }

    [Fact]
    public void XmageBridgeNameFoldingKeepsWhatXmageCanStore()
    {
        // An accent is not something XMage can store, so it becomes an underscore rather than a surprise.
        Assert.Equal("J_ran", XmageTableMap.FoldToXmageName("Jöran"));
        Assert.Equal("a_b", XmageTableMap.FoldToXmageName("a b"));
        Assert.Equal(string.Empty, XmageTableMap.FoldToXmageName("…"));
        Assert.Equal(40, XmageTableMap.FoldToXmageName(new string('x', 90)).Length);
    }
}
