// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Server;
using TCGEngine.XMage;
using TCGEngine.XMage.Bridge;
using Xunit.Abstractions;

namespace TCGEngine.Tests;

/// <summary>
/// Stage M3b end to end: a real bridge process, a real <c>ClientWebSocket</c> client, a fake XMage server
/// that starts a match and pushes a game, and the round trip from XMage's pushed state to the client's
/// screen and back to the typed call XMage would read.
/// </summary>
/// <remarks>
/// <para>
/// <b>The game bytes are synthesized from the class definitions, not captured from a server</b> - the same
/// honest label <c>XmageJavaGameDecodeTests</c> carries, and for the same reason: the fixtures hold a lobby
/// visit and no game. What these tests do prove is the thing M3b is made of: that a
/// <c>mage.view.GameView</c> decoded into an <c>XmageGameView</c> becomes a <see cref="PlayerView"/> the
/// client's own deserializer accepts, that the dialog in a <c>GameClientMessage</c> becomes a decision whose
/// option ids the client can answer, and that the answer leaves this machine as
/// <c>sendPlayerUUID</c>/<c>sendPlayerBoolean</c>/<c>sendPlayerAction</c> with the typed value a real XMage
/// server would put in its response slot. The bytes the fake received are asserted, not the bridge's
/// intention. A live match capture is still owed before "agrees with the source" becomes "agrees with the
/// server".
/// </para>
/// <para>
/// <b>Nothing here asserts that a card exists in this repository's card pool.</b> The plan's rule is that a
/// bridge owns no catalogue (<c>src/TCGEngine.XMage.Bridge/README.md</c>), and M3b is where that is tested:
/// the card that shows up on the client is the one XMage described, name, type line, rules text, set code and
/// collector number included.
/// </para>
/// </remarks>
public sealed class XmageBridgeGameTests
{
    private readonly ITestOutputHelper _output;

    public XmageBridgeGameTests(ITestOutputHelper output) => _output = output;

    private const string DeckText = """
        #name M3b Deck
        4 Lightning Bolt (M19) 123
        2 Mountain (M19) 261
        """;

    /// <summary>Starts the pair with a server that really starts the match it is asked to start.</summary>
    private static async Task<(FakeXmageServer Server, BridgeHost Bridge)> StartPlayingBridgeAsync(
        FakeXmageServer.FakeOptions? options = null)
    {
        var server = FakeXmageServer.Start(options ?? new FakeXmageServer.FakeOptions
        {
            StartGame = true,
            ConfirmJoin = true,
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
            KeepAliveInterval = TimeSpan.FromMinutes(5),
        });
        return (server, bridge);
    }

    /// <summary>
    /// Signs in, creates a table, hands over a deck and sits: the state M2 stopped at, which is where M3b
    /// starts.
    /// </summary>
    private static async Task<(BridgeClient Client, string LobbyId, string DeckId)> SitAtOwnTableAsync(
        BridgeHost bridge)
    {
        var client = await BridgeClient.ConnectAsync(bridge.Port);
        await client.SendAsync(new HelloMessage { DisplayName = "TCGBridgeGame", RequestId = "hello-1" });
        await client.ReceiveAsync<WelcomeMessage>();

        await client.SendAsync(new CreateLobbyMessage
        {
            SessionId = client.SessionId,
            RequestId = "create-1",
            Name = "M3b table",
            Format = LobbyFormat.Duel,
            GameFormat = "constructed",
            MaxPlayers = 2,
        });
        var state = await client.ReceiveAsync<LobbyStateMessage>(s => s.RequestId == "create-1");
        var lobbyId = state.Lobby.LobbyId;

        await client.SendAsync(new ImportDeckMessage
        {
            SessionId = client.SessionId, RequestId = "import-1", Name = "M3b Deck", Text = DeckText,
        });
        var imported = await client.ReceiveAsync<DeckImportedMessage>();
        await client.ReceiveAsync<LobbyStateMessage>();

        await client.SendAsync(new ChooseDeckMessage
        {
            SessionId = client.SessionId, RequestId = "choose-1", LobbyId = lobbyId, DeckId = imported.DeckId,
        });
        await client.ReceiveAsync<LobbyStateMessage>(s => s.Lobby.LobbyId == lobbyId);
        return (client, lobbyId, imported.DeckId);
    }

    /// <summary>
    /// Starts the match and waits for both answers: the view that carries the board and the correlated answer
    /// to the request. It takes them in either order on purpose - the board arrives as a push the moment XMage
    /// says GAME_INIT, which the bridge can see before it has answered the client's own request.
    /// </summary>
    private static async Task<ViewMessage> StartAndSeeBoardAsync(BridgeClient client, string lobbyId)
    {
        await client.SendAsync(new StartMatchMessage
        {
            SessionId = client.SessionId, RequestId = "start-1", LobbyId = lobbyId,
        });

        ViewMessage? board = null;
        LobbyStateMessage? answered = null;
        var seen = new List<string>();
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(12);
        while ((board is null || answered is null) && DateTime.UtcNow < deadline)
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

            seen.Add(message is ErrorMessage error ? $"Error({error.Reason})" : message.GetType().Name);
            if (message is LobbyStateMessage { RequestId: "start-1" } started) answered = started;
            if (message is ViewMessage { View: not null } view) board = view;
        }

        Assert.True(board is not null, $"no view with a board arrived; seen: {string.Join(",", seen)}");
        Assert.True(answered is not null,
            $"the request was never answered with its own room state; seen: {string.Join(",", seen)}");
        Assert.Equal(lobbyId, answered!.Lobby.LobbyId);
        return board!;
    }

    // ------------------------------------------------------------------ the board

    [Fact]
    public async Task XmageBridgeShowsTheBoardXmagePushedAsTheProtocolsOwnView()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await client.SendAsync(new StartMatchMessage
                {
                    SessionId = client.SessionId, RequestId = "start-1", LobbyId = lobbyId,
                });

                // The answer to the request is the room; the game arrives as pushes, because gameJoin answers
                // void and START_GAME/GAME_INIT are the only acknowledgement XMage gives.
                var seen = await StartAndSeeBoardAsync(client, lobbyId);
                Assert.Contains("matchStart", server.Called);
                Assert.Contains("gameJoin", server.Called);
                Assert.Contains("chatFindByGame", server.Called);
                var view = seen.View!;
                _output.WriteLine($"view: turn {view.TurnNumber} {view.Phase}/{view.PhaseStep}");

                Assert.Equal(lobbyId, seen.LobbyId);
                Assert.Equal(new PlayerId(0), view.Viewer);
                Assert.Equal(3, view.TurnNumber);
                // The step in the own Magic module's words: the client's turn guide and captions go by them.
                Assert.Equal("PrecombatMain", view.Phase);
                Assert.Null(view.PhaseStep);
                Assert.Equal(new PlayerId(0), view.ActivePlayer);
                Assert.Equal(new PlayerId(0), view.PriorityPlayer);

                // XMage's own rollback permission reaches the client's undo state; the request is
                // still sent to XMage and needs every opponent's permission dialog.
                Assert.NotNull(seen.Rollback);
                Assert.True(seen.Rollback!.Enabled);
                Assert.True(seen.Rollback.AvailablePoints > 0);

                // Two seats, named as XMage names them, with their life totals.
                Assert.Equal(2, view.Players.Count);
                Assert.Equal("Me", view.Players[0].DisplayName);
                Assert.Equal(20, view.Players[0].Life);
                Assert.Equal("Opponent", view.Players[1].DisplayName);
                Assert.False(view.Players[0].HasLost);
                Assert.Contains(new PlayerId(1), view.Opponents!);

                // The mana pool arrives as this protocol's Magic keys, and only for its owner.
                Assert.Contains(("mana:Red", 1), view.Players[0].PrivatePools!);
                Assert.Empty(view.Players[1].PrivatePools!);
                // Poison and the monarch come from XMage's own seat fields.
                Assert.Equal(2, view.Players[0].Resources["poison"]);
                Assert.Equal(1, view.Players[0].Resources["magic.designation.monarch"]);

                // Zones: the battlefield carries the mountain XMage described, the hand the bolt, and a
                // library and an opponent's hand stay counts.
                var battlefield = view.Zones.Single(zone => zone.Zone == ZoneId.Of(ZoneKind.Battlefield, new PlayerId(0)));
                Assert.Contains(battlefield.Cards, card => card.Name == "Mountain");
                var hand = view.Zones.Single(zone => zone.Zone == ZoneId.Of(ZoneKind.Hand, new PlayerId(0)));
                Assert.Contains(hand.Cards, card => card.Name == "Lightning Bolt");
                var library = view.Zones.Single(zone => zone.Zone == ZoneId.Of(ZoneKind.Library, new PlayerId(0)));
                Assert.Equal(22, library.Count);
                Assert.Empty(library.Cards);
                var foreign = view.Zones.Single(zone => zone.Zone == ZoneId.Of(ZoneKind.Hand, new PlayerId(1)));
                Assert.Equal(5, foreign.Count);
                Assert.Empty(foreign.Cards);

                // The card the client draws is XMage's card: printed identity and rules text included.
                var mountain = view.AllKnownCards.Single(card => card.Name == "Mountain");
                Assert.Equal("M19", mountain.SetCode);
                Assert.Equal("261", mountain.CollectorNumber);
                Assert.Equal("{T}: Add {R}.", mountain.OracleText);
                Assert.Contains("Land", mountain.Types);
                var bolt = view.AllKnownCards.Single(card => card.Name == "Lightning Bolt");
                Assert.Equal("{X}{R}", bolt.PrintedManaCost);
                Assert.Contains("Instant", bolt.Types);

                // Combat: XMage's attacker reads as an attacker, against this seat.
                var goblin = view.AllKnownCards.Single(card => card.Name == "Goblin Guide");
                Assert.Equal(new PlayerId(1), goblin.Controller);
                // AttackingPlayer is the player attacking with the card, so the goblin's own controller, and
                // DefendingPlayer is who it is attacking - read out of XMage's combat group.
                Assert.Equal(new PlayerId(1), goblin.AttackingPlayer);
                Assert.Equal(new PlayerId(0), goblin.DefendingPlayer);
                var foreignBattlefield = view.Zones.Single(zone =>
                    zone.Zone == ZoneId.Of(ZoneKind.Battlefield, new PlayerId(1)));
                Assert.Contains(foreignBattlefield.Cards, reference =>
                    reference.Id == goblin.Id && reference.IsAttacking);

                // This push asks nothing, so nothing is offered - although XMage's canPlayObjects is in it. An
                // answer sent now would wait on the server for a question nobody has seen.
                Assert.Empty(view.LegalActions);
                Assert.Empty(view.PendingDecisions);

                // The clock is XMage's numbers, not a guess.
                Assert.Equal(57, seen.TurnSecondsLeft);
                Assert.Equal(60, seen.TurnLimitSeconds);
                Assert.True(seen.TurnClockEligible);
                Assert.NotNull(seen.Presence);
                Assert.Equal(2, seen.Presence!.Players.Count);
                Assert.False(seen.Presence.CanChoose);

                // No id was invented: the card the client can name back is the object XMage named.
                Assert.True(mountain.Id.IsValid);
                Assert.NotEqual(mountain.Id, bolt.Id);
            }
        }
    }

    [Fact]
    public async Task XmageBridgePresentsPermissionButtonsAndSendsTheChosenPlayerAction()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await StartAndSeeBoardAsync(client, lobbyId);

                // XMage asks the opponent to allow a rollback with a UserRequestMessage, not a game
                // prompt. Its two buttons are PlayerAction constants and must come back that way.
                server.PushRollbackPermission();
                var asked = await client.ReceiveAsync<ViewMessage>(view =>
                    view.View?.PendingDecisions.Any(decision => decision.Prompt.Contains("rollback",
                        StringComparison.OrdinalIgnoreCase)) == true, TimeSpan.FromSeconds(10));
                var permission = Assert.Single(asked.View!.PendingDecisions);
                Assert.Contains("Request by Opponent", permission.Prompt, StringComparison.Ordinal);
                var accept = Assert.Single(permission.Options, option => option.Label == "Accept");
                Assert.Contains(permission.Options, option => option.Label == "Deny");

                await client.SendAsync(new SubmitDecisionMessage
                {
                    SessionId = client.SessionId,
                    RequestId = "permission-accept",
                    DecisionId = permission.Id,
                    SelectedOptionIds = new[] { accept.Id },
                });
                var answered = await WaitForAsync(() => server.PlayerAnswers.ToArray(),
                    rows => rows.Any(row => row == "sendPlayerAction:ADD_PERMISSION_TO_ROLLBACK_TURN,null"),
                    "the accepted permission as sendPlayerAction");

                // The requester's side goes out as ROLLBACK_TURNS with the step count; XMage then asks
                // the other players, which is the dialog tested above.
                await client.SendAsync(new RollbackMessage
                {
                    SessionId = client.SessionId,
                    RequestId = "rollback-1",
                    LobbyId = lobbyId,
                    Steps = 1,
                });
                var rolled = await WaitForAsync(() => server.PlayerAnswers.ToArray(),
                    rows => rows.Any(row => row == "sendPlayerAction:ROLLBACK_TURNS,1"),
                    "the rollback request as sendPlayerAction");
                Assert.Contains("sendPlayerAction:ROLLBACK_TURNS,1", rolled);
                Assert.Contains("sendPlayerAction:ADD_PERMISSION_TO_ROLLBACK_TURN,null", answered);
            }
        }
    }

    // ------------------------------------------------------------------ prompts

    [Fact]
    public async Task XmageBridgeShowsXmagesQuestionAndSendsTheKeepAnswerAsABoolean()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await StartAndSeeBoardAsync(client, lobbyId);
                server.PushGameMulliganPrompt();

                var asked = await client.ReceiveAsync<ViewMessage>(view =>
                    view.View?.PendingDecisions.Count == 1);
                var decision = asked.View!.PendingDecisions.Single();

                // The own server's opening-hand question, word for word: the client knows that one sentence in
                // every language and shows its opening-hand screen for it.
                Assert.Equal(DecisionKind.ChooseOne, decision.Kind);
                Assert.Equal("Opening hand: keep or mulligan? 1 cards; 0 counted mulligan(s).", decision.Prompt);
                Assert.Equal(1, decision.MinSelections);
                Assert.Equal(1, decision.MaxSelections);
                Assert.Equal(new[] { XmagePromptMap.KeepHand, XmagePromptMap.RedrawHand },
                    decision.Options.Select(option => option.Id).ToArray());
                Assert.True(asked.Presence!.CanChoose);
                Assert.True(asked.Presence.ChoiceRequired);

                await client.SendAsync(new SubmitDecisionMessage
                {
                    SessionId = client.SessionId,
                    RequestId = "answer-1",
                    DecisionId = decision.Id,
                    SelectedOptionIds = new[] { XmagePromptMap.KeepHand },
                });

                var answers = await WaitForAsync(() => server.PlayerAnswers.ToArray(),
                    sent => sent.Length == 1, "the keep answer");
                Assert.Equal("sendPlayerBoolean:false", answers.Single());

                // The dialog is over when XMage says it is: the next push without a prompt clears it.
                server.PushGameUpdate(myLife: 19, opponentLife: 20);
                var after = await client.ReceiveAsync<ViewMessage>(view =>
                    view.View?.PendingDecisions.Count == 0 && view.View.Players[0].Life == 19);
                Assert.Empty(after.View!.PendingDecisions);
                Assert.False(after.Presence!.ChoiceRequired);
            }
        }
    }

    [Fact]
    public async Task XmageBridgeSendsOneUuidPerTargetAndEndsTheDialogTheWayXmageReadsIt()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await StartAndSeeBoardAsync(client, lobbyId);
                server.PushGameTargetPrompt();

                var asked = await client.ReceiveAsync<ViewMessage>(view =>
                    view.View?.PendingDecisions.Count == 1);
                var decision = asked.View!.PendingDecisions.Single();

                Assert.Equal(DecisionKind.ChooseTarget, decision.Kind);
                Assert.Equal("Choose a target for Lightning Bolt", decision.Prompt);
                // Only what XMage listed as possible is offered: the mountain sits in the same card window and
                // is not a legal target, so it would be a button that can only be refused.
                Assert.Equal(new[] { "Goblin Guide", "Mountain" },
                    decision.Options.Select(option => option.Label).ToArray());
                Assert.Equal(1, decision.MinSelections);
                Assert.Equal(1, decision.MaxSelections);

                var goblin = decision.Options.Single(option => option.Label == "Goblin Guide");
                Assert.NotNull(goblin.Card);
                await client.SendAsync(new SubmitDecisionMessage
                {
                    SessionId = client.SessionId,
                    RequestId = "answer-1",
                    DecisionId = decision.Id,
                    SelectedOptionIds = new[] { goblin.Id },
                });

                var one = await WaitForAsync(() => server.PlayerAnswers.ToArray(),
                    sent => sent.Length == 1, "the one-target answer");
                // One object named, and nothing else: with max=1 the UUID IS the whole answer
                // (HumanPlayer.java:780-815 counts it and leaves the loop), so a closing call would be a call
                // XMage never asked for.
                Assert.Equal($"sendPlayerUUID:{XmageGameFixture.GoblinId:N}", one.Single());

                // The view that says the spell resolved closes the dialog, and no answer is sent again.
                server.PushGameUpdate(myLife: 17, opponentLife: 20);
                var cleared = await client.ReceiveAsync<ViewMessage>(view =>
                    view.View?.PendingDecisions.Count == 0);
                Assert.Empty(cleared.View!.PendingDecisions);
                Assert.Single(server.PlayerAnswers);

                // A dialog that takes two objects is answered one per push, in order, and ends the way XMage
                // ends one: with the non-UUID answer that leaves the target slot empty.
                server.PushGameTargetPrompt(max: 2);
                var twoTargets = await client.ReceiveAsync<ViewMessage>(view =>
                    view.View?.PendingDecisions.Count == 1 && view.View.PendingDecisions[0].MaxSelections == 2);
                var second = twoTargets.View!.PendingDecisions.Single();
                var mountain = second.Options.Single(option => option.Label == "Mountain");
                await client.SendAsync(new SubmitDecisionMessage
                {
                    SessionId = client.SessionId,
                    RequestId = "answer-2",
                    DecisionId = second.Id,
                    SelectedOptionIds = new[] { goblin.Id, mountain.Id },
                });

                var firstOfTwo = await WaitForAsync(() => server.PlayerAnswers.ToArray(),
                    sent => sent.Length == 2, "the first of two targets");
                Assert.Equal($"sendPlayerUUID:{XmageGameFixture.GoblinId:N}", firstOfTwo[1]);

                // XMage re-asks after each object it accepted. The bridge waits for that push instead of
                // firing all three answers into a response slot the server has opened only once.
                server.PushGameTargetPrompt(max: 2);
                var secondOfTwo = await WaitForAsync(() => server.PlayerAnswers.ToArray(),
                    sent => sent.Length == 3, "the second of two targets");
                Assert.Equal($"sendPlayerUUID:{XmageGameFixture.MountainId:N}", secondOfTwo[2]);

                server.PushGameTargetPrompt(max: 2);
                var closed = await WaitForAsync(() => server.PlayerAnswers.ToArray(),
                    sent => sent.Length == 4, "the closing answer");
                Assert.Equal("sendPlayerBoolean:false", closed[3]);

                server.PushGameUpdate(myLife: 14, opponentLife: 20);
                var done = await client.ReceiveAsync<ViewMessage>(view => view.View.Players[0].Life == 14);
                Assert.Empty(done.View!.PendingDecisions);
                Assert.Equal(4, server.PlayerAnswers.Count);
            }
        }
    }

    // ------------------------------------------------------------------ the player's own moves

    [Fact]
    public async Task XmageBridgeNamesTheObjectWhenThePlayerUsesAnOfferedAbility()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await StartAndSeeBoardAsync(client, lobbyId);
                var board = await OpenPriorityAsync(server, client);
                var tap = board.View!.LegalActions.Single(offer => offer.Label == "{T}: Add {R}.");

                await client.SendAsync(new SubmitActionMessage
                {
                    SessionId = client.SessionId, RequestId = "act-1", Action = tap.Action,
                });

                // HumanPlayer.priority reads a UUID answer as "use this object"; the object, not the ability,
                // is what goes out, and the bridge sends no made-up action of its own.
                var sent = await WaitForAsync(() => server.PlayerAnswers.ToArray(),
                    rows => rows.Length == 1, "the use call");
                Assert.Equal($"sendPlayerUUID:{XmageGameFixture.MountainId:N}", sent.Single());
                Assert.DoesNotContain("sendPlayerAction", server.Called);
            }
        }
    }

    [Fact]
    public async Task XmageBridgePassesPriorityConcedesAndQuitsTheMatchWithXmagesOwnCalls()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await StartAndSeeBoardAsync(client, lobbyId);
                var board = await OpenPriorityAsync(server, client);
                var pass = board.View!.LegalActions.Single(offer => offer.Action is PassPriorityAction);

                await client.SendAsync(new SubmitActionMessage
                {
                    SessionId = client.SessionId, RequestId = "pass-1", Action = pass.Action,
                });
                await WaitForAsync(() => server.PlayerAnswers.ToArray(),
                    rows => rows.Contains("sendPlayerBoolean:false"), "the pass");

                await client.SendAsync(new ConcedeMessage { SessionId = client.SessionId, RequestId = "concede-1" });
                var conceded = await WaitForAsync(() => server.PlayerAnswers.ToArray(),
                    rows => rows.Any(row => row.StartsWith("sendPlayerAction:", StringComparison.Ordinal)),
                    "the concede");
                Assert.Contains("sendPlayerAction:CONCEDE,null",
                    conceded.Where(row => row.StartsWith("sendPlayerAction:", StringComparison.Ordinal)));

                // Leaving a running match is matchQuit - XMage has no gameLeave to invent.
                await client.SendAsync(new LeaveLobbyMessage
                {
                    SessionId = client.SessionId, RequestId = "leave-1", LobbyId = lobbyId,
                });
                await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == "leave-1");
                Assert.Contains("matchQuit", server.Called);
                Assert.Contains("roomLeaveTableOrTournament", server.Called);
            }
        }
    }

    [Fact]
    public async Task XmageBridgeShowsThePriorityWindowAsOffersAndTakesOneAnswerForIt()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await StartAndSeeBoardAsync(client, lobbyId);

                // A move XMage did not ask for is not sent: it would sit in the server until the next question.
                await SubmitAsync(client, "early", new PassPriorityAction());
                var early = await client.ReceiveAsync<ErrorMessage>(error => error.RequestId == "early");
                Assert.Equal(XmageGameRoom.NotWaiting, early.Reason);

                var open = (await OpenPriorityAsync(server, client)).View!;
                // No decision: with one open the client lights no card at all.
                Assert.Empty(open.PendingDecisions);
                var bolt = open.AllKnownCards.Single(card => card.Name == "Lightning Bolt");
                var play = Assert.Single(open.LegalActions, offer => offer.Action is PlayCardAction);
                Assert.Equal(bolt.Id, ((PlayCardAction)play.Action).Card);
                Assert.Equal("Play Lightning Bolt", play.Label);
                var tap = Assert.Single(open.LegalActions, offer => offer.Action is ActivateAbilityAction);
                Assert.Equal("{R}", tap.DisplaySymbol);
                Assert.Equal(1, tap.ResourceGain!["mana:Red"]);
                Assert.Single(open.LegalActions, offer => offer.Action is PassPriorityAction);

                // Two quick presses are one answer. The second one has nothing left to answer.
                await SubmitAsync(client, "cast", play.Action);
                await SubmitAsync(client, "again", new PassPriorityAction());
                var again = await client.ReceiveAsync<ErrorMessage>(error => error.RequestId == "again");
                Assert.Equal(XmageGameRoom.NotWaiting, again.Reason);
                Assert.Equal(new[] { $"sendPlayerUUID:{XmageGameFixture.BoltId:N}" }, server.PlayerAnswers.ToArray());

                // XMage tells the table about the spell before it asks anything: still nothing to press.
                server.PushGameUpdate(myLife: 18, opponentLife: 20);
                var between = await client.ReceiveAsync<ViewMessage>(view => view.View?.Players[0].Life == 18);
                Assert.Empty(between.View!.LegalActions);
                Assert.Empty(between.View.PendingDecisions);

                // The next window is a new question and takes its own answer.
                await SubmitAsync(client, "pass", (await OpenPriorityAsync(server, client)).View!
                    .LegalActions.Single(offer => offer.Action is PassPriorityAction).Action);
                var sent = await WaitForAsync(() => server.PlayerAnswers.ToArray(), rows => rows.Length == 2, "the pass");
                Assert.Equal("sendPlayerBoolean:false", sent[1]);
            }
        }
    }

    [Fact]
    public async Task XmageBridgePaysWithTheLandsOnTheTableAndCancelsWithTheDecision()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await StartAndSeeBoardAsync(client, lobbyId);

                var asked = (await PromptAsync(server, client, "GAME_PLAY_MANA", XmageGameFixture.Dialog("Pay {R}"))).View!;
                var payment = Assert.Single(asked.PendingDecisions);
                Assert.Equal(DecisionKind.PayMana, payment.Kind);
                Assert.Equal("Pay {R}", payment.Prompt);
                Assert.Equal(new[] { DecisionOptions.AutoPay, DecisionOptions.Decline }, payment.Options.Select(option => option.Id).ToArray());
                // The mana sources, and nothing that pays nothing: XMage still lists the Bolt as castable here.
                var tap = Assert.Single(asked.LegalActions);
                Assert.IsType<ActivateAbilityAction>(tap.Action);
                Assert.Equal("{R}", tap.DisplaySymbol);

                // A pass is not the way out of a payment, and says so instead of cancelling the spell.
                await SubmitAsync(client, "pass", new PassPriorityAction());
                var refused = await client.ReceiveAsync<ErrorMessage>(error => error.RequestId == "pass");
                Assert.Contains("waiting for a payment", refused.Reason);
                Assert.Empty(server.PlayerAnswers);

                await SubmitAsync(client, "tap", tap.Action);
                await WaitForAsync(() => server.PlayerAnswers.ToArray(),
                    rows => rows.SequenceEqual(new[] { $"sendPlayerUUID:{XmageGameFixture.MountainId:N}" }), "the land");

                var second = (await PromptAsync(server, client, "GAME_PLAY_MANA", XmageGameFixture.Dialog("Pay {R}{R}"))).View!;
                await DecideAsync(client, "cancel", second.PendingDecisions.Single(), DecisionOptions.Decline);
                var sent = await WaitForAsync(() => server.PlayerAnswers.ToArray(), rows => rows.Length == 2, "the cancel");
                Assert.Equal("sendPlayerBoolean:false", sent[1]);
            }
        }
    }

    [Fact]
    public async Task XmageBridgePaysTheWholeCostByItselfWhenThePlayerLeavesItToTheBridge()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await StartAndSeeBoardAsync(client, lobbyId);
                var second = Guid.Parse("44444444-4444-4444-4444-444444444445");
                var red = Guid.NewGuid();
                var green = Guid.NewGuid();
                JavaObject Table(params Guid[] untapped) => XmageGameFixture.TableView(
                    battlefield: XmageGameFixture.Zone(new[] { XmageGameFixture.MountainId, second }
                        .Select(id => (id, XmageGameFixture.Permanent(id, "Mountain", tapped: !untapped.Contains(id)))).ToArray()),
                    playable: XmageGameFixture.PlayableObjects(untapped.Select(id => (id, id == second
                        ? new[] { (green, "{T}: Add {G}.", "basicManaAbilities"), (red, "{T}: Add {R}.", "basicManaAbilities") }
                        : new[] { (XmageGameFixture.MountainAbilityId, "{T}: Add {R}.", "basicManaAbilities") })).ToArray()));

                var asked = (await PromptAsync(server, client, "GAME_PLAY_MANA",
                    XmageGameFixture.Dialog("Pay {1}{R}<div style='font-size:11pt'>Goblin Piker [a1b]</div>", Table(XmageGameFixture.MountainId, second)))).View!;
                var payment = asked.PendingDecisions.Single();
                Assert.Equal("Pay {1}{R}\nGoblin Piker", payment.Prompt);
                Assert.Equal("Pay automatically", payment.Options[0].Label);
                await DecideAsync(client, "auto", payment, DecisionOptions.AutoPay);
                await WaitForAsync(() => server.PlayerAnswers.ToArray(), rows => rows.Length == 1, "the first land");
                var first = server.PlayerAnswers.Single();

                // The rest of the cost is the same payment: no question reaches the player, whichever land is left,
                // and XMage's "which ability" is part of it.
                var left = first.EndsWith(XmageGameFixture.MountainId.ToString("N"), StringComparison.Ordinal) ? second : XmageGameFixture.MountainId;
                server.PushGamePrompt("GAME_PLAY_MANA", XmageGameFixture.Dialog("Pay {1}<div style='font-size:11pt'>Goblin Piker [a1b]</div>", Table(left)));
                await WaitForAsync(() => server.PlayerAnswers.ToArray(), rows => rows.Length == 2, "the second land");
                Assert.Equal($"sendPlayerUUID:{left:N}", server.PlayerAnswers.Last());
                if (left == second)
                {
                    server.PushGameAbilityPrompt((green, "{T}: Add {G}."), (red, "{T}: Add {R}."));
                    await WaitForAsync(() => server.PlayerAnswers.ToArray(), rows => rows.Length == 3, "the ability");
                }

                // The next cost is a new question of its own.
                var sent = server.PlayerAnswers.Count;
                await OpenPriorityAsync(server, client);
                var next = (await PromptAsync(server, client, "GAME_PLAY_MANA", XmageGameFixture.Dialog("Pay {R}"))).View!;
                Assert.Equal(DecisionKind.PayMana, Assert.Single(next.PendingDecisions).Kind);
                Assert.Equal(sent, server.PlayerAnswers.Count);

                // A source that paid nothing is not tried again: XMage asks the same thing, and the player takes over.
                await DecideAsync(client, "auto-2", next.PendingDecisions[0], DecisionOptions.AutoPay);
                await WaitForAsync(() => server.PlayerAnswers.ToArray(), rows => rows.Length == sent + 1, "the land that pays nothing");
                var stuck = (await PromptAsync(server, client, "GAME_PLAY_MANA", XmageGameFixture.Dialog("Pay {R}"))).View!;
                Assert.Equal(DecisionKind.PayMana, Assert.Single(stuck.PendingDecisions).Kind);
                Assert.Equal(sent + 1, server.PlayerAnswers.Count);
            }
        }
    }

    [Fact]
    public async Task XmageBridgeWritesXmagesGameLogIntoTheMatchHistoryAndKeepsTheChatForTalk()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                // Nobody opened the chat before the game: both of the table's chats are heard all the same.
                await StartAndSeeBoardAsync(client, lobbyId);
                await WaitForAsync(() => server.JoinedChats, chats => chats.Contains(server.TableChatId) && chats.Contains(FakeXmageServer.GameChat),
                    "the table's and the game's chat");

                const string Cast = "<font color='#20B2AA'>Opponent</font> casts <font color='#FF6347' object_id='"
                    + "66666666-6666-6666-6666-666666666666'>Lightning Bolt</font> [666] from hand";
                // XMage sends its log to the game's own chat, talk to either of the two.
                for (var turn = 0; turn < 140; turn++) server.PushChat(FakeXmageServer.GameChat, string.Empty, $"turn {turn}", kind: "GAME");
                server.PushChat(FakeXmageServer.GameChat, string.Empty, Cast, kind: "GAME");
                server.PushChat(server.TableChatId, "Opponent", "still at the table");
                server.PushChat(FakeXmageServer.GameChat, "Opponent", "good luck");

                var talk = await client.ReceiveAsync<ChatStateMessage>(chat => chat.Entries.Any(entry => entry.Text == "good luck"));
                Assert.Contains(talk.Entries, entry => entry.Text == "still at the table");
                Assert.DoesNotContain(talk.Entries, entry => entry.Text.StartsWith("turn ", StringComparison.Ordinal) || entry.Text.Contains("casts"));

                server.PushGamePrompt("GAME_UPDATE", XmageGameFixture.TableView(myLife: 11, stack: XmageGameFixture.Zone(
                    (XmageGameFixture.BoltId, XmageGameFixture.Card(XmageGameFixture.BoltId, "Lightning Bolt")))));
                var view = (await client.ReceiveAsync<ViewMessage>(message => message.View?.Players[0].Life == 11)).View!;
                Assert.Equal("Opponent casts Lightning Bolt from hand", view.Log[^1]);
                Assert.Equal(new PlayerId(1), Assert.Single(view.Stack).Controller);
                // The window is bounded, and its lines keep their number in the match.
                Assert.Equal(128, view.Log.Count);
                Assert.True(view.LogOffset + view.Log.Count >= 141, $"{view.LogOffset} + {view.Log.Count}");

                // The others listen to the game's chat while it runs (XMage's own client shows no other), so that is
                // where the player speaks; the table's is left for afterwards.
                await client.SendAsync(new SendChatMessage { SessionId = client.SessionId, RequestId = "say", RoomId = lobbyId, Text = "you too" });
                await client.ReceiveAsync<ChatAcceptedMessage>(accepted => accepted.RequestId == "say");
                Assert.Equal("you too", server.SentChat[^1]);
                Assert.Equal(FakeXmageServer.GameChat, server.SentChatTo[^1]);
            }
        }
    }

    [Fact]
    public async Task XmageBridgeDeclaresEveryChosenAttackerThroughXmagesQuestionsInBetween()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await StartAndSeeBoardAsync(client, lobbyId);
                var board = XmageGameFixture.TableView(step: "DECLARE_ATTACKERS", battlefield: XmageGameFixture.Zone(
                    (XmageGameFixture.BearId, XmageGameFixture.Permanent(XmageGameFixture.BearId, "Grizzly Bears", tapped: false)),
                    (XmageGameFixture.SecondBearId, XmageGameFixture.Permanent(XmageGameFixture.SecondBearId, "Runeclaw Bear", tapped: false))));
                JavaObject Declare() => XmageGameFixture.AttackersPrompt(board, XmageGameFixture.BearId, XmageGameFixture.SecondBearId);
                JavaObject Defender() => XmageGameFixture.ChooseIds("Select a player, planeswalker, or battle to attack", board,
                    XmageGameFixture.OpponentId);

                var asked = (await PromptAsync(server, client, "GAME_SELECT", Declare())).View!;
                Assert.Equal("Combat", asked.Phase);
                Assert.Equal("DeclareAttackers", asked.PhaseStep);
                var attack = Assert.Single(asked.PendingDecisions);
                Assert.Equal(DecisionKind.SelectAttackers, attack.Kind);
                Assert.Equal((0, 2), (attack.MinSelections, attack.MaxSelections));
                Assert.Equal(new[] { "Grizzly Bears", "Runeclaw Bear", "All attack" }, attack.Options.Select(option => option.Label).ToArray());
                Assert.Empty(asked.LegalActions);

                await DecideAsync(client, "attack", attack, attack.Options.Where(option => option.Card is not null).Select(option => option.Id).ToArray());
                await WaitForAsync(() => server.PlayerAnswers.ToArray(), rows => rows.Length == 1, "the first attacker");

                // XMage asks who the bear attacks and does not say which bear: the bridge does. The player is a seat.
                foreach (var name in new[] { "Grizzly Bears", "Runeclaw Bear" })
                {
                    var before = server.PlayerAnswers.Count;
                    var question = (await PromptAsync(server, client, "GAME_TARGET", Defender())).View!.PendingDecisions.Single();
                    Assert.Equal($"Select a player, planeswalker, or battle to attack ({name})", question.Prompt);
                    var opponent = Assert.Single(question.Options);
                    Assert.Equal("player:1", opponent.Id);
                    Assert.Equal("Opponent", opponent.Label);
                    Assert.Null(opponent.Card);
                    await DecideAsync(client, "defend-" + name, question, opponent.Id);
                    await WaitForAsync(() => server.PlayerAnswers.ToArray(), rows => rows.Length == before + 1, "the defender");

                    // XMage asks the declaration again, and the rest of the first answer goes on by itself.
                    server.PushGamePrompt("GAME_SELECT", Declare());
                    await WaitForAsync(() => server.PlayerAnswers.ToArray(), rows => rows.Length == before + 2, "the next attacker");
                }

                Assert.Equal(new[]
                {
                    $"sendPlayerUUID:{XmageGameFixture.BearId:N}", $"sendPlayerUUID:{XmageGameFixture.OpponentId:N}",
                    $"sendPlayerUUID:{XmageGameFixture.SecondBearId:N}", $"sendPlayerUUID:{XmageGameFixture.OpponentId:N}",
                    "sendPlayerInteger:0",
                }, server.PlayerAnswers.ToArray());
            }
        }
    }

    [Fact]
    public async Task XmageBridgeEndsADeclarationWithNobodyAndNeverCallsItAPriorityWindow()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await StartAndSeeBoardAsync(client, lobbyId);

                var asked = (await PromptAsync(server, client, "GAME_SELECT", XmageGameFixture.BlockersPrompt())).View!;
                var block = Assert.Single(asked.PendingDecisions);
                Assert.Equal(DecisionKind.SelectBlockers, block.Kind);
                Assert.Equal("DeclareBlockers", asked.PhaseStep);
                await DecideAsync(client, "no-block", block);
                await WaitForAsync(() => server.PlayerAnswers.ToArray(), rows => rows.SequenceEqual(new[] { "sendPlayerInteger:0" }),
                    "the empty declaration");

                // A declaration whose list has run empty is still that question, not a chance to cast something.
                var empty = (await PromptAsync(server, client, "GAME_SELECT", XmageGameFixture.Dialog("Select attackers"))).View!;
                Assert.Equal(DecisionKind.SelectAttackers, Assert.Single(empty.PendingDecisions).Kind);
                Assert.Empty(empty.LegalActions);
            }
        }
    }

    [Fact]
    public async Task XmageBridgeAnswersWhichAbilityWithTheOneThePlayerPressed()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await StartAndSeeBoardAsync(client, lobbyId);
                var red = Guid.NewGuid();
                var green = Guid.NewGuid();
                var table = XmageGameFixture.TableView(playable: XmageGameFixture.PlayableObjects((XmageGameFixture.MountainId, new[]
                {
                    (red, "{T}: Add {R}.", "basicManaAbilities"), (green, "{T}: Add {G}.", "basicManaAbilities"),
                })));

                var open = (await PromptAsync(server, client, "GAME_SELECT", XmageGameFixture.PriorityPrompt(table))).View!;
                await SubmitAsync(client, "green", open.LegalActions.Single(offer => offer.DisplaySymbol == "{G}").Action);
                await WaitForAsync(() => server.PlayerAnswers.ToArray(),
                    rows => rows.SequenceEqual(new[] { $"sendPlayerUUID:{XmageGameFixture.MountainId:N}" }), "the land");

                // XMage takes the object and asks which of its abilities. That was the button the player pressed.
                server.PushGameAbilityPrompt((red, "{T}: Add {R}."), (green, "{T}: Add {G}."));
                var sent = await WaitForAsync(() => server.PlayerAnswers.ToArray(), rows => rows.Length == 2, "the ability");
                Assert.Equal($"sendPlayerUUID:{green:N}", sent[1]);

                // Asked without a press of its own, the same question is the player's to answer.
                server.PushGameUpdate(myLife: 16, opponentLife: 20);
                server.PushGameAbilityPrompt((red, "{T}: Add {R}."), (green, "{T}: Add {G}."));
                var asked = await client.ReceiveAsync<ViewMessage>(view => view.View?.PendingDecisions.Count == 1);
                Assert.Equal(2, asked.View!.PendingDecisions[0].Options.Count);
                Assert.Equal(2, server.PlayerAnswers.Count);
            }
        }
    }

    [Fact]
    public async Task XmageBridgeNeverAnswersTheNextQuestionWithTheRestOfTheLastAnswer()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await StartAndSeeBoardAsync(client, lobbyId);
                var two = (await PromptAsync(server, client, "GAME_TARGET", XmageGameFixture.TargetPrompt(max: 2))).View!
                    .PendingDecisions.Single();
                await DecideAsync(client, "two", two, two.Options.Select(option => option.Id).ToArray());
                await WaitForAsync(() => server.PlayerAnswers.ToArray(), rows => rows.Length == 1, "the first target");

                // The spell was countered, or the second target was not needed: XMage asks something else. The
                // queue still holds an object and "that is all", whose boolean would have answered this with no.
                var optional = (await PromptAsync(server, client, "GAME_ASK", XmageGameFixture.Dialog("Draw a card?"))).View!
                    .PendingDecisions.Single();
                Assert.Equal("Draw a card?", optional.Prompt);
                await Task.Delay(200);
                Assert.Single(server.PlayerAnswers);

                await DecideAsync(client, "yes", optional, XmagePromptMap.Yes);
                var sent = await WaitForAsync(() => server.PlayerAnswers.ToArray(), rows => rows.Length == 2, "the yes");
                Assert.Equal("sendPlayerBoolean:true", sent[1]);
            }
        }
    }

    // ------------------------------------------------------------------ the end, and the refusals

    [Fact]
    public async Task XmageBridgeEndsTheGameWithXmagesOwnSentenceAndWinner()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await StartAndSeeBoardAsync(client, lobbyId);

                // The log line is XMage's own sentence, markup removed and nothing added.
                server.PushGameInform(20, "Opponent has been dealt 3 damage.");
                var informed = await client.ReceiveAsync<ViewMessage>(view =>
                    view.View?.Log.Any(line => line.Contains("Opponent has been dealt 3 damage.")) == true);
                Assert.Contains(informed.View!.Log, line => line.Contains("Opponent has been dealt 3 damage."));

                server.PushGameOver(won: true);

                // The bridge sends the final view and the result message together, and the view is the first of
                // the two - the client needs the finished table on screen as well as the sentence - so the test
                // takes them in whichever order they come.
                ViewMessage? final = null;
                MatchOverMessage? over = null;
                var until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                while ((final is null || over is null) && DateTime.UtcNow < until)
                {
                    var arrived = await client.ReceiveAnyAsync(TimeSpan.FromSeconds(2));
                    if (arrived is ViewMessage { View.Outcome: not null } settled) final = settled;
                    if (arrived is MatchOverMessage end) over = end;
                }

                Assert.NotNull(final);
                Assert.NotNull(over);
                Assert.Equal(MatchOutcome.PlayerAWin, final!.View!.Outcome);
                Assert.Equal(lobbyId, over!.LobbyId);
                Assert.Contains("You won the game on turn 7.", over.Detail);
                Assert.Contains("You won the match!", over.Detail);
                Assert.Equal(MatchOutcomeKinds.SeatWins, over.Kind);
                Assert.Equal(new[] { 0 }, over.WinnerSeats);
                Assert.Equal(new[] { "Me" }, over.Winners);

            }
        }
    }

    [Theory]
    [InlineData(1, 0, "You need one more win to win the match.", true)]
    [InlineData(2, 1, "You won the match!", false)]
    // The opponent left: nobody has the wins, and the match is over all the same.
    [InlineData(1, 0, "Me won the match!", false)]
    public async Task XmageBridgeSaysWhereALongerMatchStandsAfterOneGame(int mine, int theirs, string sentence, bool goesOn)
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await StartAndSeeBoardAsync(client, lobbyId);
                server.PushGameOver(won: true, XmageGameFixture.GameEndInMatch(mine, theirs, needed: 2, sentence));

                var over = await client.ReceiveAsync<MatchOverMessage>(_ => true);
                Assert.Equal(2, over.Series!.WinsNeeded);
                Assert.Equal(new[] { mine, theirs }, over.Series.Wins);
                Assert.Equal(goesOn, over.Series.Continues);
            }
        }
    }

    [Fact]
    public async Task XmageBridgeRefusesByNameWhatItDoesNotModelAndKeepsThePlayerTold()
    {
        var (server, bridge) = await StartPlayingBridgeAsync();
        using (server)
        await using (bridge)
        {
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                // A guest may not start somebody else's match; the bridge says who may, before the server does.
                // The seat has to be taken while the table is still waiting, which is when XMage gives one.
                var (other, otherLobby) = await JoinForeignTableAsync(bridge, lobbyId);
                await using (other)
                {
                    await other.SendAsync(new StartMatchMessage
                    {
                        SessionId = other.SessionId, RequestId = "start-2", LobbyId = otherLobby,
                    });
                    var denied = await other.ReceiveAsync<ErrorMessage>(message => message.RequestId == "start-2");
                    Assert.Contains("Only the player who created this table", denied.Reason);
                }

                await StartAndSeeBoardAsync(client, lobbyId);

                // The deck screen of a limited event is a screen this bridge does not model.
                server.PushUnsupportedGameDialog();
                var refusal = await client.ReceiveAsync<ErrorMessage>();
                Assert.Contains("VIEW_LIMITED_DECK", refusal.Reason);
                Assert.Contains("is not supported here", refusal.Reason);
                Assert.Empty(server.PlayerAnswers);

                // A replay is XMage's to keep, and the bridge says so by name.
                await client.SendAsync(new SaveReplayMessage
                {
                    SessionId = client.SessionId, RequestId = "replay-1", LobbyId = lobbyId,
                });
                var noReplay = await client.ReceiveAsync<ErrorMessage>(message => message.RequestId == "replay-1");
                Assert.Contains("replay", noReplay.Reason, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public async Task XmageBridgeRefusesToStartAMatchForAGuestAndNeverSendsTheCall()
    {
        var (server, bridge) = await StartPlayingBridgeAsync(new FakeXmageServer.FakeOptions
        {
            StartGame = false,
        });
        using (server)
        await using (bridge)
        {
            // The M2 stage's line, moved one step on: a seated guest still may not start, and now the reason
            // is XMage's rule and not this bridge's silence.
            var (client, lobbyId, _) = await SitAtOwnTableAsync(bridge);
            await using (client)
            {
                await client.SendAsync(new StartMatchMessage
                {
                    SessionId = client.SessionId, RequestId = "start-1", LobbyId = lobbyId,
                });

                // Joining a table this client did not create is possible over the list; the refusal below is
                // the one XMage's host rule produces. Here the client hosts, so the game simply never starts
                // and the bridge says it never got a game - which is the truth, and not a table it made up.
                var answer = await client.ReceiveAsync<ErrorMessage>(message => message.RequestId == "start-1");
                Assert.Contains("never named a game", answer.Reason);
                Assert.Contains("matchStart", server.Called);
                Assert.DoesNotContain("gameJoin", server.Called);
            }
        }
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Pushes a dialog and returns the first view that shows it: a decision, or offers to act on.</summary>
    private static async Task<ViewMessage> PromptAsync(FakeXmageServer server, BridgeClient client, string method, JavaObject payload)
    {
        server.PushGamePrompt(method, payload);
        return await client.ReceiveAsync<ViewMessage>(message =>
            message.View is { } view && (view.PendingDecisions.Count > 0 || view.LegalActions.Count > 0));
    }

    /// <summary>Opens XMage's priority window for this seat: the moment the view offers anything at all.</summary>
    private static Task<ViewMessage> OpenPriorityAsync(FakeXmageServer server, BridgeClient client)
        => PromptAsync(server, client, "GAME_SELECT", XmageGameFixture.PriorityPrompt());

    private static Task SubmitAsync(BridgeClient client, string request, GameAction action)
        => client.SendAsync(new SubmitActionMessage { SessionId = client.SessionId, RequestId = request, Action = action });

    private static Task DecideAsync(BridgeClient client, string request, DecisionView decision, params string[] options)
        => client.SendAsync(new SubmitDecisionMessage
        {
            SessionId = client.SessionId, RequestId = request, DecisionId = decision.Id, SelectedOptionIds = options,
        });

    /// <summary>Sits a second client at the table the first one created, as a guest.</summary>
    private static async Task<(BridgeClient Client, string LobbyId)> JoinForeignTableAsync(BridgeHost bridge,
        string lobbyId)
    {
        var client = await BridgeClient.ConnectAsync(bridge.Port);
        await client.SendAsync(new HelloMessage { DisplayName = "TCGBridgeGuest", RequestId = "hello-2" });
        await client.ReceiveAsync<WelcomeMessage>();

        await client.SendAsync(new ImportDeckMessage
        {
            SessionId = client.SessionId, RequestId = "import-2", Name = "Guest Deck", Text = DeckText,
        });
        var imported = await client.ReceiveAsync<DeckImportedMessage>();
        await client.ReceiveAsync<LobbyStateMessage>();

        await client.SendAsync(new JoinLobbyMessage
        {
            SessionId = client.SessionId, RequestId = "join-2", LobbyId = lobbyId, DeckId = imported.DeckId,
        });
        await client.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == "join-2");
        return (client, lobbyId);
    }

    /// <summary>
    /// Waits for the fake server to have received what the test expects. The bridge answers XMage from its
    /// own pump and socket threads, so "the client got its message" is not yet "the server got the bytes".
    /// </summary>
    private static async Task<T> WaitForAsync<T>(Func<T> read, Func<T, bool> ready, string what)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(8);
        while (DateTime.UtcNow < deadline)
        {
            var value = read();
            if (ready(value)) return value;
            await Task.Delay(25);
        }

        throw new Xunit.Sdk.XunitException($"timed out waiting for {what}; last seen: "
            + (read() is string[] rows ? string.Join(" / ", rows) : read()?.ToString() ?? "null"));
    }
}
