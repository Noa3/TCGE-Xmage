// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;
using TCGEngine.Server;
using TCGEngine.XMage;
using TCGEngine.XMage.Bridge;
using Xunit;

namespace TCGEngine.Tests;

/// <summary>
/// What a person can answer at an XMage table and what the bridge sends for it: a split of damage or counters among
/// rows, a number out of a long range, XMage's extra buttons, and the ways to pass through a turn.
/// </summary>
/// <remarks>
/// A room is fed the pushes a server would send, and every call it makes on the XMage connection is kept. The pushes
/// are synthesized (<see cref="XmageGameFixture"/>), so these tests prove that the bridge's answers agree with
/// XMage's source (<c>HumanPlayer</c>, <c>MultiAmountType</c>), and the live gates prove it against a server.
/// </remarks>
public sealed class XmageBridgeAnswerTests
{
    /// <summary>A room, what it sent to the client and every call it made on XMage's connection.</summary>
    private sealed class Table
    {
        public XmageGameRoom Room { get; }
        public List<ServerMessage> Sent { get; } = new();
        public List<string> Calls { get; } = new();

        public Table(JavaObject? view = null)
        {
            Room = new XmageGameRoom("table", Guid.NewGuid(), XmageGameFixture.GameId, XmageGameFixture.MyId, call =>
            {
                Calls.Add(Render(call));
                return JavaValue.Null;
            }, Sent.Add);
            Push("GAME_INIT", view ?? XmageGameFixture.TableView());
        }

        public PlayerView Last => Sent.OfType<ViewMessage>().Last().View!;

        public DecisionView Asked => Last.PendingDecisions.Single();

        public void Push(string method, JavaObject payload)
        {
            var bytes = new MemoryStream();
            var writer = new JavaStreamWriter(bytes);
            writer.WriteStreamHeader();
            writer.WriteValue(payload);
            Room.Handle(XmageGame.Read(new XmageCallback(method, 1L, XmageGameFixture.GameId,
                new JavaStreamReader(new MemoryStream(bytes.ToArray(), writable: false)).ReadObject(), "session+listener",
                OnewayInvocation: true, OnewayPayload: true)));
        }

        /// <summary>Answers the open decision; the sentence the client is told when it is refused.</summary>
        public string? Answer(params string[] ids) => Room.Answer(Asked.Id, ids);

        /// <summary>Answers with the option whose label starts with this text.</summary>
        public string? Pick(string label) => Answer(Asked.Options.Single(option => option.Label.StartsWith(label, StringComparison.Ordinal)).Id);
    }

    private static string Render(XmageGameCall call)
        => $"{call.Method}:{(call.Method == "sendPlayerAction" ? ((JavaEnum)call.Arguments[0].Value).Name : Show(call.Arguments[^1].Value))}";

    private static string Show(JavaValue value) => value switch
    {
        JavaString text => $"\"{text.Value}\"",
        JavaInteger number => number.Value.ToString(CultureInfo.InvariantCulture),
        JavaBoolean flag => flag.Value ? "true" : "false",
        JavaObject box when box.TryField("value", out var inner) => Show(inner),
        JavaObject id when id.TryGetGuid(out var guid) => guid.ToString("N"),
        _ => value.AsText(),
    };

    internal static JavaObject SplitPrompt(string message, int min, int max, params (string Label, int Min, int Max, int Default)[] rows)
        => XmageGameFixture.Message(prompt => prompt
            .SetField("message", JavaValue.Text(message))
            .SetField("min", JavaValue.Int(min))
            .SetField("max", JavaValue.Int(max))
            .SetField("messages", XmageGameFixture.ListOf(rows.Select(row => (JavaValue)JavaObject
                .WithDefaults(XmageGameClasses.MultiAmountMessage)
                .SetField("message", JavaValue.Text(row.Label))
                .SetField("min", JavaValue.Int(row.Min))
                .SetField("max", JavaValue.Int(row.Max))
                .SetField("defaultValue", JavaValue.Int(row.Default))).ToArray())));

    internal static JavaObject AmountPrompt(string message, int min, int max)
        => XmageGameFixture.Dialog(message, min: min, max: max);

    // ------------------------------------------------------------------ dividing damage

    [Theory]
    [InlineData("Dawnstrike Paladin, P/T: 2/4", "Dawnstrike Paladin (2/4)")]
    [InlineData("Borborygmos, Enraged, P/T: 7/6", "Borborygmos, Enraged (7/6)")]
    [InlineData("noa", "noa")]
    public void XmageSplitNamesACreatureWithItsStatsBesideTheNumberItGets(string label, string name)
        => Assert.Equal(name, XmageSplit.RowName(label));

    [Fact]
    public void XmageSplitFirstOffersXmagesOwnSplitOrDividingItByHand()
    {
        var table = new Table();
        table.Push("GAME_GET_MULTI_AMOUNT", XmageGameFixture.MultiAmountPrompt());

        var asked = table.Asked;
        Assert.Equal(DecisionKind.ChooseOne, asked.Kind);
        Assert.Equal(new[] { "XMage's split: Grizzly Bears 2, Goblin Guide 1", "Divide it myself" }, asked.Options.Select(option => option.Label));
        Assert.Empty(table.Calls);

        Assert.Null(table.Pick("XMage's split"));
        Assert.Equal(new[] { "sendPlayerString:\"2 1\"" }, table.Calls);
    }

    [Fact]
    public void XmageSplitDividedByHandIsAskedRowByRowAndSentOnceAfterTheReview()
    {
        var table = new Table();
        table.Push("GAME_GET_MULTI_AMOUNT", XmageGameFixture.MultiAmountPrompt());
        Assert.Null(table.Pick("Divide it myself"));

        // Row one: what is still left is named, and so are the object and the total.
        var row = table.Asked;
        Assert.Equal(DecisionKind.ChooseAmount, row.Kind);
        Assert.Equal("Assign combat damage: how many for Grizzly Bears? 0 of 3 given so far", row.Prompt);
        Assert.Equal(new[] { 0, 1, 2, 3 }, row.Options.Select(option => option.Amount));

        // Three to the bears leaves nothing for the second row, which is therefore not asked.
        Assert.Null(table.Answer("3"));
        var review = table.Asked;
        Assert.Equal(DecisionKind.ChooseOne, review.Kind);
        Assert.Equal("Assign combat damage: Grizzly Bears 3, Goblin Guide 0", review.Prompt);
        Assert.Empty(table.Calls);

        Assert.Null(table.Pick("Send this split"));
        Assert.Equal(new[] { "sendPlayerString:\"3 0\"" }, table.Calls);
    }

    [Fact]
    public void XmageSplitCanBeStartedOverBeforeItIsSent()
    {
        var table = new Table();
        table.Push("GAME_GET_MULTI_AMOUNT", XmageGameFixture.MultiAmountPrompt());
        table.Pick("Divide it myself");
        table.Answer("3");
        Assert.Null(table.Pick("Start over"));

        Assert.Equal("Assign combat damage: how many for Grizzly Bears? 0 of 3 given so far", table.Asked.Prompt);
        Assert.Null(table.Answer("1"));
        Assert.Equal("Assign combat damage: Grizzly Bears 1, Goblin Guide 2", table.Asked.Prompt);
        Assert.Empty(table.Calls);
        table.Pick("Send this split");
        Assert.Equal(new[] { "sendPlayerString:\"1 2\"" }, table.Calls);
    }

    [Fact]
    public void XmageSplitRowsAreBoundedByWhatTheOtherRowsStillNeed()
    {
        // Three or four to give over three rows that take 0 to 3, 1 to 2 and 0 to 4.
        var table = new Table();
        table.Push("GAME_GET_MULTI_AMOUNT", SplitPrompt("Assign damage", 3, 4, ("A", 0, 3, 1), ("B", 1, 2, 2), ("C", 0, 4, 1)));
        table.Pick("Divide it myself");
        Assert.Equal(new[] { 0, 1, 2, 3 }, table.Asked.Options.Select(option => option.Amount));
        table.Answer("3");

        // Three given: B needs one and the total may be four at most, so B is one and C nothing; nothing more is asked.
        Assert.Equal("Assign damage: A 3, B 1, C 0", table.Asked.Prompt);
        table.Pick("Start over");
        table.Answer("0");
        Assert.Equal(new[] { 1, 2 }, table.Asked.Options.Select(option => option.Amount));
        Assert.Equal("Assign damage: how many for B? 0 of 3-4 given so far", table.Asked.Prompt);
        table.Answer("1");

        // C has to bring the total to three or four.
        Assert.Equal(new[] { 2, 3 }, table.Asked.Options.Select(option => option.Amount));
        Assert.Equal("Assign damage: how many for C? 1 of 3-4 given so far", table.Asked.Prompt);
    }

    [Fact]
    public void XmageSplitOfALimitedTotalOffersTheLimitsInsteadOfOneNumber()
    {
        // Distribute up to five counters: at least none, at most five.
        var table = new Table();
        table.Push("GAME_GET_MULTI_AMOUNT", SplitPrompt("Add +1/+1 counters", 0, 5, ("Bears", 0, 5, 0), ("Goblin", 0, 5, 0)));
        table.Pick("Divide it myself");
        Assert.Contains("0 of 0-5 given so far", table.Asked.Prompt);
        table.Answer("2");
        Assert.Equal(new[] { 0, 1, 2, 3 }, table.Asked.Options.Select(option => option.Amount));
        table.Answer("3");
        table.Pick("Send this split");
        Assert.Equal(new[] { "sendPlayerString:\"2 3\"" }, table.Calls);
    }

    [Fact]
    public void XmageSplitWithOnlyOneLegalAnswerIsNotAsked()
    {
        var table = new Table();
        // Two rows of 0 to 3 and a total of exactly six: three and three.
        table.Push("GAME_GET_MULTI_AMOUNT", SplitPrompt("Assign damage", 6, 6, ("A", 0, 3, 0), ("B", 0, 3, 0)));
        Assert.Equal(new[] { "sendPlayerString:\"3 3\"" }, table.Calls);
        Assert.Empty(table.Last.PendingDecisions);
    }

    [Theory]
    [InlineData(3, 3, new[] { 0, 0 }, new[] { 3, 3 })]
    [InlineData(6, 6, new[] { 0, 0 }, new[] { 3, 3 })]
    [InlineData(3, 3, new[] { 1, 1 }, new[] { 2, 2 })]
    [InlineData(0, 6, new[] { 0, 0 }, new[] { 3, 3 })]
    [InlineData(1, 1, new[] { 0, 0, 0 }, new[] { 4, 4, 4 })]
    [InlineData(0, 0, new[] { 0, 0 }, new[] { 4, 4 })]
    [InlineData(2, 9, new[] { 0 }, new[] { 4 })]
    [InlineData(2, 2, new[] { 0 }, new[] { 4 })]
    [InlineData(4, 4, new[] { 2, 2, 0 }, new[] { 2, 2, 5 })]
    [InlineData(0, 3, new[] { 1, 2 }, new[] { 1, 2 })]
    public void XmageSplitUniquenessAgreesWithCountingEverySplit(int low, int high, int[] least, int[] most)
    {
        var rows = least.Select((min, index) => ($"R{index}", min, most[index], min)).ToArray();
        var message = SplitPrompt("Split", low, high, rows);
        var prompt = ReadPrompt("GAME_GET_MULTI_AMOUNT", message);

        long count = 0;
        void Walk(int index, long sum)
        {
            if (index == rows.Length) { if (sum >= low && sum <= high) count++; return; }
            for (var value = rows[index].Item2; value <= rows[index].Item3; value++) Walk(index + 1, sum + value);
        }

        Walk(0, 0);
        var plan = XmageSplit.Of(prompt);
        if (count == 0) Assert.Null(plan);
        else Assert.Equal(count == 1, plan!.IsUnique);
    }

    internal static XmagePrompt ReadPrompt(string method, JavaObject payload)
    {
        var bytes = new MemoryStream();
        var writer = new JavaStreamWriter(bytes);
        writer.WriteStreamHeader();
        writer.WriteValue(payload);
        return XmageGame.Read(new XmageCallback(method, 1L, XmageGameFixture.GameId,
            new JavaStreamReader(new MemoryStream(bytes.ToArray(), writable: false)).ReadObject(), "session+listener",
            OnewayInvocation: true, OnewayPayload: true)).Prompt!;
    }

    [Fact]
    public void XmageSplitTotalOutsideTheLimitsIsNeverSent()
    {
        var prompt = ReadPrompt("GAME_GET_MULTI_AMOUNT", XmageGameFixture.MultiAmountPrompt());
        Assert.True(XmageChoices.Accepts(prompt, XmageAnswer.Items(new[] { 1, 2 })));
        Assert.False(XmageChoices.Accepts(prompt, XmageAnswer.Items(new[] { 3, 3 })));
        Assert.False(XmageChoices.Accepts(prompt, XmageAnswer.Items(new[] { 1, 1 })));
        Assert.False(XmageChoices.Accepts(prompt, XmageAnswer.Items(new[] { 4, -1 })));
    }

    [Fact]
    public void XmageSplitAnswerThatIsNotAnOptionOfTheStepIsRefusedAndSendsNothing()
    {
        var table = new Table();
        table.Push("GAME_GET_MULTI_AMOUNT", XmageGameFixture.MultiAmountPrompt());
        table.Pick("Divide it myself");
        var before = table.Asked.Id;

        Assert.Equal("That is not one of the answers to this question.", table.Answer("4"));
        Assert.Equal("That is not one of the answers to this question.", table.Answer("1", "2"));
        Assert.Empty(table.Calls);
        Assert.Equal(before, table.Asked.Id);
    }

    // ------------------------------------------------------------------ an amount out of a long range

    [Theory]
    [InlineData(0, 87, 0)]
    [InlineData(0, 87, 9)]
    [InlineData(0, 87, 10)]
    [InlineData(0, 87, 86)]
    [InlineData(0, 87, 87)]
    [InlineData(5, 1234, 777)]
    [InlineData(5, 1234, 1234)]
    [InlineData(-3, 100, -3)]
    [InlineData(-3, 100, 100)]
    [InlineData(0, 41, 40)]
    [InlineData(0, int.MaxValue, 1234567890)]
    public void XmageAmountOutOfALongRangeIsAnsweredGroupFirstThenNumber(int low, int high, int wanted)
    {
        var table = new Table();
        table.Push("GAME_GET_AMOUNT", AmountPrompt("Announce the value for X", low, high));

        var steps = 0;
        while (table.Calls.Count == 0)
        {
            var asked = table.Asked;
            Assert.Equal(DecisionKind.ChooseAmount, asked.Kind);
            Assert.InRange(asked.Options.Count, 1, XmageAmountRange.Rows);
            Assert.StartsWith("Announce the value for X", asked.Prompt);
            // The step names its range, so a person knows where in the numbers they are.
            if (asked.Prompt.Contains('(')) Assert.Matches(@"\(between -?\d+ and -?\d+\)$", asked.Prompt);

            // The row whose numbers hold the wanted one: a number itself, or a group "a to b".
            var row = asked.Options.Single(option =>
            {
                var parts = option.Label.Split('\u2013');
                return parts.Length == 2
                    ? long.Parse(parts[0], CultureInfo.InvariantCulture) <= wanted && wanted <= long.Parse(parts[1], CultureInfo.InvariantCulture)
                    : long.Parse(option.Label, CultureInfo.InvariantCulture) == wanted;
            });
            Assert.Null(table.Answer(row.Id));
            Assert.True(++steps < 12, "the amount takes too many steps");
        }

        Assert.Equal(new[] { $"sendPlayerInteger:{wanted}" }, table.Calls);
    }

    [Fact]
    public void XmageAmountThatFitsAListStaysOneStep()
    {
        var table = new Table();
        table.Push("GAME_GET_AMOUNT", AmountPrompt("Announce the value for X", 0, 12));
        Assert.Equal(13, table.Asked.Options.Count);
        Assert.Null(table.Answer("7"));
        Assert.Equal(new[] { "sendPlayerInteger:7" }, table.Calls);
    }

    [Fact]
    public void XmageAmountOfALongRangeNamesTheRangeAndRefusesWhatIsNotOffered()
    {
        var table = new Table();
        table.Push("GAME_GET_AMOUNT", AmountPrompt("Pay life", 0, 87));
        Assert.Equal("Pay life (between 0 and 87)", table.Asked.Prompt);
        Assert.Equal("That is not one of the answers to this question.", table.Answer("88"));
        Assert.Empty(table.Calls);
        table.Answer("range:80:87");
        Assert.Equal("Pay life (between 80 and 87)", table.Asked.Prompt);
        Assert.Equal("That is not one of the answers to this question.", table.Answer("79"));
    }

    // ------------------------------------------------------------------ XMage's extra buttons

    [Fact]
    public void XmageAllAttackIsOfferedWhereXmageOffersItAndSentAsItsOwnWord()
    {
        var table = new Table();
        table.Push("GAME_SELECT", XmageGameFixture.AttackersPrompt());

        var asked = table.Asked;
        Assert.Equal(DecisionKind.SelectAttackers, asked.Kind);
        Assert.Equal(new[] { "Grizzly Bears", "All attack" }, asked.Options.Select(option => option.Label));
        Assert.Equal(1, asked.MaxSelections);

        Assert.Null(table.Answer(XmagePromptMap.SpecialRowId));
        // XMage declares every attacker itself and asks the question again; there is no OK sent behind it.
        Assert.Equal(new[] { "sendPlayerString:\"special\"" }, table.Calls);
    }

    [Fact]
    public void XmageAttackersWithoutAnExtraButtonGetNoSuchRowAndANamedCreatureIsStillAnswered()
    {
        var table = new Table();
        table.Push("GAME_SELECT", XmageGameFixture.Dialog("Select attackers",
            XmageGameFixture.TableView(myBear: true, step: "DECLARE_ATTACKERS"), false, null, null, null, null,
            ("possibleAttackers", (JavaValue)XmageGameFixture.ListOf(XmageCalls.Uuid(XmageGameFixture.BearId)))));
        Assert.Equal(new[] { "Grizzly Bears" }, table.Asked.Options.Select(option => option.Label));

        Assert.Null(table.Answer(table.Asked.Options.Single().Id));
        Assert.Equal(new[] { $"sendPlayerUUID:{XmageGameFixture.BearId:N}" }, table.Calls);
    }

    [Fact]
    public void XmageSpecialPaymentIsOfferedOnlyWhileXmageHasASpecialActionForIt()
    {
        var view = XmageGameFixture.TableView().SetField("special", JavaValue.Bool(true));
        var table = new Table(view);
        table.Push("GAME_PLAY_MANA", XmageGameFixture.Dialog("Pay {1}{R}", view));
        var special = Assert.Single(table.Last.LegalActions, offer => offer.Action is TakeSpecialAction);
        Assert.Equal(XmageGameCalls.SpecialAction, ((TakeSpecialAction)special.Action).PermissionId);

        // XMage reads "special" in a payment as convoke, delve, improvise and the like, and asks which one.
        Assert.Null(table.Room.Submit(special.Action));
        Assert.Equal(new[] { "sendPlayerString:\"special\"" }, table.Calls);
        var convoke = Guid.NewGuid();
        table.Push("GAME_CHOOSE_ABILITY", XmageGameFixture.AbilityPrompt((convoke, "Convoke")));
        Assert.Null(table.Pick("Convoke"));
        Assert.Equal($"sendPlayerUUID:{convoke:N}", table.Calls[^1]);

        var plain = new Table();
        plain.Push("GAME_PLAY_MANA", XmageGameFixture.Dialog("Pay {1}{R}"));
        Assert.DoesNotContain(plain.Last.LegalActions, offer => offer.Action is TakeSpecialAction);
    }

    [Fact]
    public void XmageSpecialActionIsRefusedWhileAQuestionNeedsItsOwnAnswer()
    {
        var view = XmageGameFixture.TableView().SetField("special", JavaValue.Bool(true));
        var table = new Table(view);
        table.Push("GAME_TARGET", XmageGameFixture.TargetPrompt(view));
        var refusal = table.Room.Submit(new TakeSpecialAction { Player = table.Last.Viewer, PermissionId = XmageGameCalls.SpecialAction });
        Assert.NotNull(refusal);
        Assert.Empty(table.Calls);
    }

    // ------------------------------------------------------------------ moving through a turn

    private static Table PriorityTable(string step = "PRECOMBAT_MAIN", JavaObject? stack = null, JavaObject? playable = null, bool skipping = false, bool attacked = false)
    {
        var view = XmageGameFixture.TableView(step: step, stack: stack, playable: playable, skipping: skipping);
        if (!attacked) view = view.SetField("combat", XmageCalls.ArrayList(Array.Empty<JavaValue>()));
        var table = new Table(view);
        table.Push("GAME_SELECT", XmageGameFixture.PriorityPrompt(view));
        return table;
    }

    private static bool IsSkip(LegalAction offer) => offer.Action is TakeSpecialAction special && special.PermissionId.StartsWith("xmage:skip:", StringComparison.Ordinal);

    private static string[] Labels(Table table) => table.Last.LegalActions.Select(offer => offer.Label).ToArray();

    [Fact]
    public void XmageSkipsAreSpecialActionsBesideThePlainPassAndThePassStaysFirst()
    {
        var table = PriorityTable();
        Assert.IsType<PassPriorityAction>(table.Last.LegalActions.First(offer => offer.Action is PassPriorityAction || IsSkip(offer)).Action);
        Assert.Contains("Pass until my next turn", Labels(table));
        Assert.Contains("Pass until the end of this turn", Labels(table));
        // The stack is empty, so there is nothing to wait for; and nothing runs, so nothing to stop.
        Assert.DoesNotContain("Pass until the stack is resolved", Labels(table));
        Assert.DoesNotContain("Stop passing", Labels(table));
        Assert.All(table.Last.LegalActions.Where(IsSkip),
            offer => Assert.Null(offer.CardName));
    }

    [Fact]
    public void XmageStackSkipIsOfferedOnlyWhileTheStackHoldsSomething()
    {
        Assert.Contains("Pass until the stack is resolved", Labels(PriorityTable(stack: XmageGameFixture.BoltOnTheStack())));
        Assert.DoesNotContain("Pass until the end of this turn", Labels(PriorityTable(step: "END_TURN")));
    }

    [Theory]
    [InlineData("xmage:skip:my-turn", "PASS_PRIORITY_UNTIL_MY_NEXT_TURN")]
    [InlineData("xmage:skip:end-of-turn", "PASS_PRIORITY_UNTIL_TURN_END_STEP")]
    public void XmageSkipSendsXmagesOwnPlayerActionAndClosesTheWindow(string id, string action)
    {
        var table = PriorityTable();
        Assert.Null(table.Room.Submit(new TakeSpecialAction { Player = table.Last.Viewer, PermissionId = id }));
        Assert.Equal(new[] { $"sendPlayerAction:{action}" }, table.Calls);
        // The window is answered: a second press does not send a second skip.
        Assert.NotNull(table.Room.Submit(new TakeSpecialAction { Player = table.Last.Viewer, PermissionId = id }));
        Assert.Single(table.Calls);
    }

    [Fact]
    public void XmageStackSkipOfAnEmptyStackIsRefusedAndSendsNothing()
    {
        var table = PriorityTable();
        Assert.NotNull(table.Room.Submit(new TakeSpecialAction { Player = table.Last.Viewer, PermissionId = "xmage:skip:stack" }));
        Assert.Empty(table.Calls);
    }

    [Fact]
    public void XmageRunningSkipCanBeStoppedAndStoppingSendsCancelAllActions()
    {
        var view = XmageGameFixture.TableView(skipping: true);
        var table = new Table(view);
        Assert.Contains("Stop passing", Labels(table));
        Assert.Null(table.Room.Submit(new TakeSpecialAction { Player = table.Last.Viewer, PermissionId = "xmage:skip:cancel" }));
        Assert.Equal(new[] { "sendPlayerAction:PASS_PRIORITY_CANCEL_ALL_ACTIONS" }, table.Calls);
    }

    [Fact]
    public void XmageStoppingIsRefusedInFrontOfAQuestionThatNeedsItsOwnAnswer()
    {
        var view = XmageGameFixture.TableView(skipping: true);
        var table = new Table(view);
        table.Push("GAME_TARGET", XmageGameFixture.TargetPrompt(view));
        Assert.DoesNotContain("Stop passing", Labels(table));
        Assert.NotNull(table.Room.Submit(new TakeSpecialAction { Player = table.Last.Viewer, PermissionId = "xmage:skip:cancel" }));
        Assert.Empty(table.Calls);
    }

    [Fact]
    public void XmageEmptyDeclareAttackersWindowIsPassedWhenNothingCouldBeDoneInIt()
    {
        var table = PriorityTable(step: "DECLARE_ATTACKERS", playable: XmageGameFixture.OnlyManaPlayable());
        Assert.Single(table.Calls);
        Assert.Equal("sendPlayerBoolean:false", table.Calls[0]);
    }

    [Theory]
    [InlineData(false, false)] // a spell is playable
    [InlineData(true, true)]   // something is on the stack
    public void XmageDeclareAttackersWindowIsKeptWhenAnythingCouldBeDoneInIt(bool manaOnly, bool stacked)
    {
        var table = PriorityTable(step: "DECLARE_ATTACKERS", stack: stacked ? XmageGameFixture.BoltOnTheStack() : null,
            playable: manaOnly ? XmageGameFixture.OnlyManaPlayable() : null);
        Assert.Empty(table.Calls);
        Assert.Contains(table.Last.LegalActions, offer => offer.Action is PassPriorityAction);
    }

    [Fact]
    public void XmageDeclareAttackersWindowAfterAnAttackIsKept()
    {
        var table = PriorityTable(step: "DECLARE_ATTACKERS", playable: XmageGameFixture.OnlyManaPlayable(), attacked: true);
        Assert.Empty(table.Calls);
    }

    // ------------------------------------------------------------------ a dialog this client cannot show

    [Fact]
    public void XmageSplitWithoutRowsOffersXmagesDefaultAnswerInsteadOfLeavingThePlayerWithNone()
    {
        var table = new Table();
        table.Push("GAME_GET_MULTI_AMOUNT", XmageGameFixture.Dialog("Distribute 0 damage", min: 0, max: 0));

        var asked = table.Asked;
        Assert.Equal("Distribute 0 damage This client cannot show this question; XMage's own default answer can be sent.", asked.Prompt);
        Assert.Equal(new[] { "Send XMage's default answer" }, asked.Options.Select(option => option.Label));
        Assert.Null(table.Answer(XmagePromptMap.DefaultAnswerId));
        Assert.Equal(new[] { "sendPlayerString:\"\"" }, table.Calls);
    }

    [Fact]
    public void XmageSplitThatNoDefaultCanSatisfyIsStillRefusedBecauseXmageWouldTakeNoAnswerFromThisClient()
    {
        var table = new Table();
        table.Push("GAME_GET_MULTI_AMOUNT", XmageGameFixture.Dialog("Distribute 3 damage", min: 3, max: 3));
        Assert.Empty(table.Last.PendingDecisions);
        Assert.Contains(table.Sent.OfType<ErrorMessage>(), error => error.Reason.Contains("no split of them fits"));
    }
}
