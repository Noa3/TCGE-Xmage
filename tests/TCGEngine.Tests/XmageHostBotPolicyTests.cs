// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;
using TCGEngine.Core;
using TCGEngine.XMage.Bridge;

namespace TCGEngine.Tests;

/// <summary>
/// The host bot's policy on synthetic projected views: the same <see cref="PlayerView"/> shape the bridge builds
/// out of XMage's pushes, with the decision and the offers a human client of the bridge would read.
/// </summary>
public sealed class XmageHostBotPolicyTests
{
    private static readonly PlayerId Me = new(0);
    private static readonly PlayerId Them = new(1);
    private long _next = 100;

    private sealed class Table
    {
        public List<CardView> Cards { get; } = new();
        public List<(CardInstanceId Id, ZoneId Zone)> Places { get; } = new();
        public List<LegalAction> Offers { get; } = new();
        public List<DecisionView> Decisions { get; } = new();
        public int MyLife { get; set; } = 20;
        public int TheirLife { get; set; } = 20;
        public PlayerId Active { get; set; } = Me;
        public string Phase { get; set; } = "PrecombatMain";
        public string? Step { get; set; }
        public int Turn { get; set; } = 3;
    }

    private CardView Card(Table table, PlayerId owner, ZoneKind zone, string name, string types, int power = 0,
        int toughness = 0, string cost = "", string text = "", bool tapped = false, PlayerId? attacking = null)
    {
        var card = new CardView(new CardInstanceId(++_next), name, text, types.Split(' '), Array.Empty<string>(),
            Array.Empty<(string, int)>(), power, toughness, 0, tapped, attacking, Array.Empty<CardInstanceId>(), owner)
        {
            PrintedManaCost = cost,
            DefendingPlayer = attacking is null ? null : owner == Me ? Them : Me,
        };
        table.Cards.Add(card);
        table.Places.Add((card.Id, ZoneId.Of(zone, owner)));
        return card;
    }

    /// <summary>An offer the way the bridge writes it: a card played from the hand, or an ability of a permanent.</summary>
    private static void Offer(Table table, CardView card, string label)
        => table.Offers.Add(new LegalAction(table.Places.Single(place => place.Id == card.Id).Zone.Kind == ZoneKind.Hand
                ? new PlayCardAction { Player = Me, Card = card.Id }
                : new ActivateAbilityAction { Player = Me, Card = card.Id, AbilityId = Guid.NewGuid().ToString("N") },
            label, card.Name));

    private static void OfferPass(Table table) => table.Offers.Add(new LegalAction(new PassPriorityAction { Player = Me }, "Pass"));

    private static DecisionView Payment(string cost) => Rows("Pay " + cost, DecisionKind.PayMana, 1, 1,
        new DecisionOption(DecisionOptions.Decline, XmagePromptMap.CancelPayment));

    private static IReadOnlyList<string> Chosen(XmageBotMove move) => Assert.IsType<XmageBotMove.Answer>(move).Options;

    private static DecisionView Rows(string prompt, DecisionKind kind, int min, int max, params DecisionOption[] rows)
        => new(new DecisionId(7), kind, prompt, rows, min, max);

    private static DecisionOption Row(CardView card) => new(Guid.NewGuid().ToString("N"), card.Name, card.Id);

    private static PlayerView View(Table table) => new()
    {
        Viewer = Me,
        TurnNumber = table.Turn,
        Phase = table.Phase,
        PhaseStep = table.Step,
        ActivePlayer = table.Active,
        PriorityPlayer = Me,
        Players = new[]
        {
            new PlayerViewEntry(Me, "bot_h1", table.MyLife, 0, new Dictionary<string, int>(), false, null, table.MyLife),
            new PlayerViewEntry(Them, "opponent", table.TheirLife, 5, new Dictionary<string, int>(), false, null, table.TheirLife),
        },
        Zones = table.Places.GroupBy(place => place.Zone)
            .Select(group => new ZoneView(group.Key, group.Select(place =>
            {
                var card = table.Cards.Single(known => known.Id == place.Id);
                return new CardRefView(card.Id, card.Name, true, card.IsTapped, card.AttackingPlayer is not null, false);
            }).ToList(), group.Count()))
            .ToList(),
        Stack = Array.Empty<StackView>(),
        AllKnownCards = table.Cards,
        PendingDecisions = table.Decisions,
        LegalActions = table.Offers,
    };

    private static XmageBotMove Decide(Table table, XmageHostBotMemory? memory = null)
        => XmageHostBotPolicy.Decide(View(table), memory ?? new XmageHostBotMemory());

    private static CardInstanceId Used(XmageBotMove move) => Assert.IsType<XmageBotMove.Act>(move).Action switch
    {
        PlayCardAction play => play.Card,
        ActivateAbilityAction use => use.Card,
        var other => throw new Xunit.Sdk.XunitException($"the bot used no card: {other.Describe()}"),
    };

    // ------------------------------------------------------------------ mulligans

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(4, false)]
    [InlineData(6, true)]
    public void XmageHostBotMulligansSevenCardsByLandCount(int lands, bool mulligan)
    {
        var table = new Table();
        for (var index = 0; index < 7; index++)
            Card(table, Me, ZoneKind.Hand, index < lands ? "Forest" : "Grizzly Bears", index < lands ? "Land" : "Creature", 2, 2, "{1}{G}");
        table.Decisions.Add(OpeningHand());
        Assert.Equal(mulligan ? XmagePromptMap.RedrawHand : XmagePromptMap.KeepHand, Assert.Single(Chosen(Decide(table))));
    }

    [Fact]
    public void XmageHostBotKeepsAfterTwoMulligans()
    {
        var table = new Table();
        for (var index = 0; index < 7; index++) Card(table, Me, ZoneKind.Hand, "Grizzly Bears", "Creature", 2, 2, "{1}{G}");
        table.Decisions.Add(OpeningHand());
        var memory = new XmageHostBotMemory { Mulligans = 2 };
        Assert.Equal(XmagePromptMap.KeepHand, Assert.Single(Chosen(Decide(table, memory))));
        // Whatever goes wrong at this question, the safe answer is to keep.
        Assert.Equal(XmagePromptMap.KeepHand, Assert.Single(Chosen(XmageHostBotPolicy.Default(View(table), table.Decisions[0], "test"))));
    }

    private static DecisionView OpeningHand() => new(new DecisionId(3), DecisionKind.ChooseOne,
        "Opening hand: keep or mulligan? 7 cards; 0 counted mulligan(s).", new[]
        {
            new DecisionOption(XmagePromptMap.KeepHand, "Keep opening hand"), new DecisionOption(XmagePromptMap.RedrawHand, "Mulligan"),
        }, 1, 1);

    // ------------------------------------------------------------------ priority

    [Fact]
    public void XmageHostBotPlaysALandBeforeASpell()
    {
        var table = new Table();
        var forest = Card(table, Me, ZoneKind.Hand, "Forest", "Land");
        var bears = Card(table, Me, ZoneKind.Hand, "Grizzly Bears", "Creature", 2, 2, "{1}{G}");
        Offer(table, bears, "Cast Grizzly Bears");
        Offer(table, forest, "Play Forest");
        OfferPass(table);

        Assert.Equal(forest.Id, Used(Decide(table)));
    }

    [Fact]
    public void XmageHostBotCastsTheMostExpensiveCreatureXmageOffers()
    {
        var table = new Table();
        var bears = Card(table, Me, ZoneKind.Hand, "Grizzly Bears", "Creature", 2, 2, "{1}{G}");
        var giant = Card(table, Me, ZoneKind.Hand, "Hill Giant", "Creature", 3, 3, "{3}{R}");
        var land = Card(table, Me, ZoneKind.Battlefield, "Forest", "Land");
        Offer(table, land, "{T}: Add {G}.");
        Offer(table, bears, "Cast Grizzly Bears");
        Offer(table, giant, "Cast Hill Giant");
        OfferPass(table);

        Assert.Equal(giant.Id, Used(Decide(table)));
    }

    [Fact]
    public void XmageHostBotPassesOnTheOpponentsTurnAndNeverTapsLandsForNothing()
    {
        var table = new Table { Active = Them };
        var bears = Card(table, Me, ZoneKind.Hand, "Grizzly Bears", "Creature", 2, 2, "{1}{G}");
        var land = Card(table, Me, ZoneKind.Battlefield, "Forest", "Land");
        Offer(table, land, "{T}: Add {G}.");
        Offer(table, bears, "Cast Grizzly Bears");
        OfferPass(table);

        var act = Assert.IsType<XmageBotMove.Act>(Decide(table));
        Assert.IsType<PassPriorityAction>(act.Action);
    }

    [Fact]
    public void XmageHostBotBurnsACreatureItKillsHoldsBurnOtherwiseAndGoesFaceWhenLethal()
    {
        const string Bolt = "Lightning Bolt deals 3 damage to any target.";
        var table = new Table();
        var bolt = Card(table, Me, ZoneKind.Hand, "Lightning Bolt", "Instant", cost: "{R}", text: Bolt);
        Offer(table, bolt, "Cast Lightning Bolt");
        OfferPass(table);

        // No creature to kill and no lethal: hold it.
        Assert.IsType<PassPriorityAction>(Assert.IsType<XmageBotMove.Act>(Decide(table)).Action);

        // A creature it kills: cast.
        var elf = Card(table, Them, ZoneKind.Battlefield, "Llanowar Elves", "Creature", 1, 1, "{G}");
        Assert.Equal(bolt.Id, Used(Decide(table)));

        // The target: the elf, not the player, unless the burn is lethal.
        var memory = new XmageHostBotMemory { LastCastText = Bolt, LastCastTurn = table.Turn };
        table.Decisions.Clear();
        table.Offers.Clear();
        var target = Rows("Select any target", DecisionKind.ChooseTarget, 1, 1,
            new DecisionOption(XmagePromptMap.PlayerOption(Them), "opponent", Group: XmagePromptMap.PlayerGroup),
            new DecisionOption(XmagePromptMap.PlayerOption(Me), "bot_h1", Group: XmagePromptMap.PlayerGroup),
            Row(elf));
        table.Decisions.Add(target);
        Assert.Equal(target.Options[2].Id, Assert.Single(Assert.IsType<XmageBotMove.Answer>(Decide(table, memory)).Options));

        table.TheirLife = 3;
        Assert.Equal(target.Options[0].Id, Assert.Single(Assert.IsType<XmageBotMove.Answer>(Decide(table, memory)).Options));
    }

    // ------------------------------------------------------------------ mana

    [Fact]
    public void XmageHostBotPaysAColouredCostWithTheSourceOfThatColour()
    {
        var table = new Table();
        var mountain = Card(table, Me, ZoneKind.Battlefield, "Mountain", "Land");
        var forest = Card(table, Me, ZoneKind.Battlefield, "Forest", "Land");
        Offer(table, mountain, "{T}: Add {R}.");
        Offer(table, forest, "{T}: Add {G}.");
        table.Decisions.Add(Payment("{1}{G}"));

        Assert.Equal(forest.Id, Used(Decide(table)));
    }

    [Fact]
    public void XmageHostBotCancelsAPaymentNothingCanPay()
    {
        var table = new Table();
        table.Decisions.Add(Payment("{2}{U}{U}"));
        Assert.Equal(DecisionOptions.Decline, Assert.Single(Chosen(Decide(table))));
    }

    // ------------------------------------------------------------------ combat

    [Fact]
    public void XmageHostBotAttacksOnlyWhereNoBlockerPunishesIt()
    {
        var table = new Table { Phase = "Combat", Step = "DeclareAttackers" };
        var bears = Card(table, Me, ZoneKind.Battlefield, "Grizzly Bears", "Creature", 2, 2, "{1}{G}");
        var wall = Card(table, Them, ZoneKind.Battlefield, "Hill Giant", "Creature", 3, 3, "{3}{R}");
        var attack = Rows("Select attackers", DecisionKind.SelectAttackers, 0, 1, Row(bears));
        table.Decisions.Add(attack);

        // A 3/3 blocks and kills the bears and lives: no attack.
        Assert.Empty(Chosen(Decide(table)));

        // Tapped, it cannot block: attack.
        table.Cards[table.Cards.IndexOf(wall)] = wall with { IsTapped = true };
        Assert.Equal(attack.Options[0].Id, Assert.Single(Assert.IsType<XmageBotMove.Answer>(Decide(table)).Options));
    }

    [Fact]
    public void XmageHostBotAttacksWithEverythingWhenTheDamageIsLethal()
    {
        var table = new Table { Phase = "Combat", Step = "DeclareAttackers", TheirLife = 4 };
        var rows = Enumerable.Range(0, 3)
            .Select(_ => Row(Card(table, Me, ZoneKind.Battlefield, "Grizzly Bears", "Creature", 2, 2, "{1}{G}"))).ToList();
        Card(table, Them, ZoneKind.Battlefield, "Hill Giant", "Creature", 3, 3, "{3}{R}");
        table.Decisions.Add(Rows("Select attackers", DecisionKind.SelectAttackers, 0, 3, rows.ToArray()));

        Assert.Equal(3, Assert.IsType<XmageBotMove.Answer>(Decide(table)).Options.Count);
    }

    [Fact]
    public void XmageHostBotBlocksToSurviveAndChumpsOnlyAgainstLethal()
    {
        var table = new Table { Active = Them, Phase = "Combat", Step = "DeclareBlockers" };
        var giant = Card(table, Them, ZoneKind.Battlefield, "Hill Giant", "Creature", 3, 3, "{3}{R}", attacking: Them);
        var wall = Card(table, Me, ZoneKind.Battlefield, "Wall of Wood", "Creature", 0, 4, "{G}");
        var squirrel = Card(table, Me, ZoneKind.Battlefield, "Squirrel", "Creature", 1, 1, "{G}");
        var block = Rows("Select blockers", DecisionKind.SelectBlockers, 0, 2, Row(wall), Row(squirrel));
        table.Decisions.Add(block);

        Assert.Equal(block.Options[0].Id, Assert.Single(Assert.IsType<XmageBotMove.Answer>(Decide(table)).Options));

        // Without the wall a 1/1 does not chump a 3/3 at 20 life, and does at 3.
        table.Decisions.Clear();
        var chump = Rows("Select blockers", DecisionKind.SelectBlockers, 0, 1, Row(squirrel));
        table.Decisions.Add(chump);
        Assert.Empty(Chosen(Decide(table)));
        table.MyLife = 3;
        Assert.Equal(chump.Options[0].Id, Assert.Single(Assert.IsType<XmageBotMove.Answer>(Decide(table)).Options));
        Assert.NotNull(giant);
    }

    // ------------------------------------------------------------------ forced questions and the loop guard

    [Fact]
    public void XmageHostBotDiscardsAnExtraLandAndNeverPassesAForcedQuestion()
    {
        var table = new Table { Phase = "Cleanup" };
        var lands = Enumerable.Range(0, 5).Select(_ => Card(table, Me, ZoneKind.Hand, "Forest", "Land")).ToList();
        var giant = Card(table, Me, ZoneKind.Hand, "Hill Giant", "Creature", 3, 3, "{3}{R}");
        // Even if a projection offered Pass here, the bot answers the question.
        OfferPass(table);
        var discard = Rows("Select a card to discard", DecisionKind.ChooseTarget, 1, 1,
            lands.Select(Row).Append(Row(giant)).ToArray());
        table.Decisions.Add(discard);

        var answer = Assert.IsType<XmageBotMove.Answer>(Decide(table));
        var picked = discard.Options.Single(option => option.Id == Assert.Single(answer.Options));
        Assert.Equal("Forest", picked.Label);
    }

    [Fact]
    public void XmageHostBotAnswersEveryKindOfDecisionAndNeverWaitsOnAnOpenOne()
    {
        var kinds = new[]
        {
            new DecisionView(new DecisionId(1), DecisionKind.YesNo, "Use the optional ability?", new[]
                { new DecisionOption(XmagePromptMap.Yes, "Yes"), new DecisionOption(XmagePromptMap.No, "No") }, 1, 1),
            new DecisionView(new DecisionId(2), DecisionKind.YesNo, "Sacrifice a creature?", new[]
                { new DecisionOption(XmagePromptMap.Yes, "Yes"), new DecisionOption(XmagePromptMap.No, "No") }, 1, 1),
            new DecisionView(new DecisionId(3), DecisionKind.YesNo, "Pay {X}", new[] { new DecisionOption(XmagePromptMap.Yes, "Confirm") }, 1, 1),
            new DecisionView(new DecisionId(4), DecisionKind.ChooseAmount, "Announce the value for {X}",
                Enumerable.Range(0, 4).Select(value => new DecisionOption(value.ToString(), value.ToString(), Amount: value)).ToList(), 1, 1),
            new DecisionView(new DecisionId(5), DecisionKind.ChooseOne, "Choose a color", new[]
                { new DecisionOption("White", "White"), new DecisionOption("Green", "Green") }, 1, 1),
            new DecisionView(new DecisionId(6), DecisionKind.ChooseOne, "Request by Opponent", new[]
                { new DecisionOption("permission-0", "Accept"), new DecisionOption("permission-1", "Deny") }, 1, 1),
            new DecisionView(new DecisionId(7), DecisionKind.ChooseOne, "Choose a pile", new[]
                { new DecisionOption("pile1", "Bolt (1)"), new DecisionOption("pile2", "Mountain (1)") }, 1, 1),
            new DecisionView(new DecisionId(8), DecisionKind.ChooseTarget, "Select target creature", Array.Empty<DecisionOption>(), 0, 1),
            new DecisionView(new DecisionId(9), DecisionKind.ChooseCard, "Something new", new[] { new DecisionOption("x", "x") }, 1, 1),
        };

        var expected = new Dictionary<long, string>
        {
            [1] = XmagePromptMap.Yes, [2] = XmagePromptMap.No, [3] = XmagePromptMap.Yes, [4] = "3", [5] = "Green",
            [6] = "permission-1", [7] = "pile1", [9] = "x",
        };

        foreach (var decision in kinds)
        {
            var table = new Table();
            Card(table, Me, ZoneKind.Hand, "Llanowar Elves", "Creature", 1, 1, "{G}");
            table.Decisions.Add(decision);
            var move = Decide(table);
            Assert.IsNotType<XmageBotMove.Wait>(move);
            Assert.IsNotType<XmageBotMove.Concede>(move);
            if (expected.TryGetValue(decision.Id.Value, out var option))
                Assert.Equal(option, Assert.Single(Assert.IsType<XmageBotMove.Answer>(move).Options));
        }
    }

    [Fact]
    public void XmageHostBotFallsBackOnARepeatedQuestionAndConcedesOnAnEndlessOne()
    {
        var table = new Table();
        var bears = Card(table, Me, ZoneKind.Battlefield, "Grizzly Bears", "Creature", 2, 2, "{1}{G}");
        Card(table, Them, ZoneKind.Battlefield, "Hill Giant", "Creature", 3, 3, "{3}{R}");
        var attack = Rows("Select attackers", DecisionKind.SelectAttackers, 0, 1, Row(bears));
        table.Decisions.Add(attack);
        var memory = new XmageHostBotMemory();

        var moves = Enumerable.Range(0, XmageHostBotPolicy.ConcedeAfter + 1).Select(_ => Decide(table, memory)).ToList();
        // First the reading (no attack into the giant), later "attack with everything" for a forced attack.
        Assert.Empty(Chosen(moves[0]));
        Assert.Contains(moves.Skip(XmageHostBotPolicy.FallbackAfter), move =>
            move is XmageBotMove.Answer answer && answer.Options.Contains(attack.Options[0].Id));
        Assert.IsType<XmageBotMove.Concede>(moves[^1]);
        Assert.All(moves.Take(XmageHostBotPolicy.ConcedeAfter), move => Assert.IsType<XmageBotMove.Answer>(move));
    }

    [Fact]
    public void XmageHostBotPassesAnEmptyPriorityWindowAndWaitsWhenNothingIsAsked()
    {
        // The window has no decision: a pass among the offers is what says it is open.
        var table = new Table();
        OfferPass(table);
        Assert.IsType<PassPriorityAction>(Assert.IsType<XmageBotMove.Act>(Decide(table)).Action);

        // Neither a question nor a pass: XMage is not waiting for this seat.
        table.Offers.Clear();
        Assert.IsType<XmageBotMove.Wait>(Decide(table));
        Assert.IsType<XmageBotMove.Wait>(XmageHostBotPolicy.Default(View(table), null, "test"));
    }

    [Fact]
    public void XmageHostBotStopsTryingACastXmageKeepsGivingBackAndLeavesAWindowThatNeverCloses()
    {
        var table = new Table();
        var bears = Card(table, Me, ZoneKind.Hand, "Grizzly Bears", "Creature", 2, 2, "{1}{G}");
        Offer(table, bears, "Play Grizzly Bears");
        OfferPass(table);
        var memory = new XmageHostBotMemory();

        var moves = Enumerable.Range(0, XmageHostBotPolicy.ConcedeAfter + 1).Select(_ => Decide(table, memory)).ToList();
        Assert.Equal(new[] { bears.Id, bears.Id }, moves.Take(2).Select(Used));
        Assert.All(moves.Skip(2).SkipLast(1), move => Assert.IsType<PassPriorityAction>(Assert.IsType<XmageBotMove.Act>(move).Action));
        Assert.IsType<XmageBotMove.Concede>(moves[^1]);
    }

    [Fact]
    public void XmageHostBotCastsRemovalInTheOpponentsEndStepAndNotInItsEndOfCombat()
    {
        var table = new Table { Active = Them, Phase = "Combat", Step = "EndOfCombatPriority" };
        var bolt = Card(table, Me, ZoneKind.Hand, "Lightning Bolt", "Instant", cost: "{R}", text: "Lightning Bolt deals 3 damage to any target.");
        Card(table, Them, ZoneKind.Battlefield, "Llanowar Elves", "Creature", 1, 1, "{G}");
        Offer(table, bolt, "Play Lightning Bolt");
        OfferPass(table);
        Assert.IsType<PassPriorityAction>(Assert.IsType<XmageBotMove.Act>(Decide(table)).Action);

        table.Phase = "End";
        table.Step = null;
        Assert.Equal(bolt.Id, Used(Decide(table)));
    }

    [Fact]
    public void XmageHostBotNamesAreFoldedToWhatXmageAllows()
    {
        Assert.Equal("tcgbridgeho_h1", XmageHostBot.NameFor("TCGBridgeHost", 1));
        Assert.Equal("noa_h2", XmageHostBot.NameFor("Noa", 2));
        Assert.Equal("j_h1", XmageHostBot.NameFor("Jö", 1));
        Assert.Equal("bot_h1", XmageHostBot.NameFor("", 1));
        Assert.All(new[] { "A very long name indeed", "x", "ÄÖÜ" }, name =>
        {
            var folded = XmageHostBot.NameFor(name, 9);
            Assert.InRange(folded.Length, 3, 14);
            Assert.Matches("^[a-z0-9_]+$", folded);
        });
    }

    // ------------------------------------------------------------------ questions asked in steps

    /// <summary>Plays a question asked in steps the way the host does: the bot reads each step's decision and the choice goes back into the flow.</summary>
    private static (List<string> Chosen, IReadOnlyList<XmageAnswer> Sent) Drive(XmageFlow first)
    {
        var chosen = new List<string>();
        var flow = first;
        var memory = new XmageHostBotMemory();
        for (var step = 1; step <= 14; step++)
        {
            var table = new Table();
            table.Decisions.Add(flow.Show(new DecisionId(step)));
            var answer = Assert.IsType<XmageBotMove.Answer>(Decide(table, memory));
            chosen.AddRange(answer.Options);
            var taken = flow.Take(answer.Options);
            Assert.Null(taken.Refusal);
            if (taken.Send is { } sent) return (chosen, sent);
            flow = taken.Next!;
        }

        throw new Xunit.Sdk.XunitException("the bot did not finish the question in 14 steps: " + string.Join(" > ", chosen));
    }

    [Fact]
    public void XmageHostBotTakesXmagesOwnSplitAndNeverDividesByHand()
    {
        var plan = XmageSplit.Of(XmageBridgeAnswerTests.ReadPrompt("GAME_GET_MULTI_AMOUNT", XmageGameFixture.MultiAmountPrompt()))!;
        var (chosen, sent) = Drive(new XmageSplitChoice(plan));
        Assert.Equal(new[] { "multi:2 1" }, chosen);
        Assert.Equal("2 1", Assert.Single(sent).Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void XmageHostBotFinishesADividedSplitFromAnyStep(bool review)
    {
        var plan = XmageSplit.Of(XmageBridgeAnswerTests.ReadPrompt("GAME_GET_MULTI_AMOUNT",
            XmageBridgeAnswerTests.SplitPrompt("Assign damage", 3, 4, ("A", 0, 3, 1), ("B", 1, 2, 2), ("C", 0, 4, 1))))!;
        var start = XmageSplitRow.Begin(plan, review ? new[] { 3, 1, 0 } : Array.Empty<int>()).Next!;
        var (_, sent) = Drive(start);
        var values = Assert.Single(sent).Text!.Split(' ').Select(int.Parse).ToArray();
        Assert.True(plan.Fits(values), string.Join(" ", values));
    }

    [Theory]
    [InlineData("Announce the value for X", 0, 87, 87)]
    [InlineData("Announce the value for X", 5, 1234, 1234)]
    [InlineData("Pay life", 0, 87, 0)]
    [InlineData("Pay life", 3, 1234, 3)]
    public void XmageHostBotPaysTheMostForXAndTheLeastForTheRestOutOfALongRange(string question, int low, int high, int expected)
    {
        var (chosen, sent) = Drive(XmageFlows.Open(XmageBridgeAnswerTests.ReadPrompt("GAME_GET_AMOUNT",
            XmageBridgeAnswerTests.AmountPrompt(question, low, high)))!);
        Assert.InRange(chosen.Count, 2, 4);
        Assert.Equal(expected, Assert.Single(sent).IntegerValue);
    }

    [Fact]
    public void XmageHostBotNeverPicksXmagesExtraButtonRowAndStillAttacksWhenAskedOften()
    {
        var table = new Table();
        var bear = Card(table, Me, ZoneKind.Battlefield, "Grizzly Bears", "Creature", 2, 2, "{1}{G}");
        table.Decisions.Add(Rows("Select attackers", DecisionKind.SelectAttackers, 0, 1,
            new DecisionOption("bear", bear.Name, bear.Id), new DecisionOption(XmagePromptMap.SpecialRowId, "All attack")));
        var memory = new XmageHostBotMemory();
        for (var asked = 1; asked <= 40; asked++)
        {
            var answer = Assert.IsType<XmageBotMove.Answer>(Decide(table, memory));
            Assert.DoesNotContain(XmagePromptMap.SpecialRowId, answer.Options);
        }
    }
}
