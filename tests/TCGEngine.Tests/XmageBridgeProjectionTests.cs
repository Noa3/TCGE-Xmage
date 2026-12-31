// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;
using TCGEngine.XMage;
using TCGEngine.XMage.Bridge;

namespace TCGEngine.Tests;

/// <summary>
/// The two halves of stage M3b joined without a socket in the way: a synthesized push is read into an
/// <c>XmageGameView</c>, and that view is projected into the protocol's own <see cref="PlayerView"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>The bytes are synthesized from the class definitions, not captured from a server</b> - see
/// <see cref="XmageGameFixture"/> for what that costs and what it proves. This test exists next to
/// <c>XmageBridgeGameTests</c>, not under it, because the end-to-end run reports one failure for the whole
/// chain: when the board stops appearing, that test cannot say whether the reader, the projection or the
/// socket is at fault. These two steps are the ones the answer is usually in.
/// </para>
/// <para>
/// It also pins one field the class definitions are easy to get wrong from memory: a card's mana cost is not
/// a string on XMage's card views but a <c>List&lt;String&gt;</c> of symbols, so reading it as prose would
/// throw on the first real card and leave the table frozen.
/// </para>
/// </remarks>
public sealed class XmageBridgeProjectionTests
{
    [Fact]
    public void XmageBridgeProjectionTurnsAPushedGameViewIntoTheProtocolsOwnPlayerView()
    {
        var game = XmageGame.Read(Callback("GAME_INIT", XmageGameFixture.TableView()));
        Assert.NotNull(game.View);

        var projection = new XmageGameProjection(XmageGameFixture.GameId);
        var message = projection.View("lobby-1", game.View!, Array.Empty<DecisionView>(), Array.Empty<string>(),
            presenceRevision: 1, promptPending: false);

        var view = message.View;
        Assert.NotNull(view);
        Assert.Equal(new PlayerId(0), view!.Viewer);
        Assert.Equal("Me", view.Players[0].DisplayName);
        Assert.Equal(2, view.Players.Count);

        // The mana cost is a list of symbols on the wire and one cost string here.
        var mountain = view.AllKnownCards.Single(card => card.Name == "Mountain");
        Assert.Equal("{R}", mountain.PrintedManaCost);
        Assert.Equal("{T}: Add {R}.", mountain.OracleText);

        // The offers are XMage's, including the ability's own identifier.
        Assert.Contains(view.LegalActions, offer => offer.Label == "{T}: Add {R}."
            && offer.Action is ActivateAbilityAction ability
            && ability.AbilityId == XmageGameFixture.MountainAbilityId.ToString("N"));
        Assert.Contains(view.LegalActions, offer => offer.Action is PassPriorityAction);
    }

    /// <summary>
    /// A dialog whose payload is only a dialog - <c>GAME_CHOOSE_ABILITY</c>, the one prompt XMage sends with
    /// no view at all - still reaches the client as a decision, and the offer list survives the missing view
    /// because the last board is kept.
    /// </summary>
    [Fact]
    public void XmageBridgeProjectionKeepsTheBoardWhenAPromptArrivesWithoutOne()
    {
        var projection = new XmageGameProjection(XmageGameFixture.GameId);
        var board = XmageGame.Read(Callback("GAME_INIT", XmageGameFixture.TableView())).View!;
        var first = projection.View("lobby-1", board, Array.Empty<DecisionView>(), Array.Empty<string>(), 1, false);
        Assert.NotNull(first.View);

        var prompt = XmageGame.Read(Callback("GAME_CHOOSE_ABILITY", XmageGameFixture.AbilityPrompt(
            new[] { (XmageGameFixture.BoltAbilityId, "Cast Lightning Bolt") })));
        Assert.NotNull(prompt.Prompt);

        // A dialog XMage sends with no view at all. The room's rule is what is being pinned here: the dialog
        // is shown on top of the board the bridge already holds, because a client that was told "choose an
        // ability" with no table on screen has nothing to choose from.
        Assert.Null(prompt.View);
        var decisions = new[] { XmagePromptMap.Decision(prompt.Prompt!, new DecisionId(1), projection)! };
        var second = projection.View("lobby-1", board, decisions, Array.Empty<string>(), 2, true);

        var shown = Assert.Single(second.View!.PendingDecisions);
        Assert.Equal(decisions[0].Id, shown.Id);
        Assert.Equal(DecisionKind.ChooseOne, shown.Kind);
        Assert.Contains("Cast Lightning Bolt", shown.Options.Select(option => option.Label));
        // The ability's own identifier is the option id, so the answer names the ability XMage offered.
        Assert.Equal(XmageGameFixture.BoltAbilityId.ToString("N"), Assert.Single(shown.Options).Id);
    }

    [Theory]
    [InlineData("Pay {2}<div style='font-size:11pt'>Colossal Dreadmaw [eb3]</div>", "Pay {2}\nColossal Dreadmaw")]
    [InlineData("Select attacker to block<br>Grizzly Bears [0f1]", "Select attacker to block\nGrizzly Bears")]
    [InlineData("Me casts <font color='#FF0000'>Shock [a1b]</font> targeting Craw Wurm [471]", "Me casts Shock targeting Craw Wurm")]
    [InlineData("[+1]: Draw a card. [2] and [abcd] stay", "[+1]: Draw a card. [2] and [abcd] stay")]
    public void XmageBridgeShowsASentenceWithoutItsMarkupAndObjectIds(string marked, string shown)
        => Assert.Equal(shown, XmageText.Plain(marked));

    /// <summary>The two ways XMage writes it: the name inside the text (ChatSession), or as the line's sender (GameController).</summary>
    [Theory]
    [InlineData("", "Ann has joined", "Ann", "Ann joined the chat.")]
    [InlineData("", "Ann has lost connection", "Ann", "Ann lost the connection.")]
    [InlineData("", "Ann has left XMage for app restart/reconnect", "Ann", "Ann left XMage.")]
    [InlineData("Ann", " has started watching", "Ann", "Ann is watching the game.")]
    [InlineData("Ann", "has left the table", "Ann", "Ann left the table.")]
    [InlineData("", "has joined", null, null)]
    [InlineData("", "Ann has joined the tournament", null, null)]
    [InlineData("", "Turn 3 begins", null, null)]
    public void XmageBridgeSaysWhoCameAndWentInOneSentence(string sender, string text, string? name, string? sentence)
    {
        var read = XmageText.ComingOrGoing(sender, text);
        Assert.Equal(name, read?.Name);
        Assert.Equal(sentence, read?.Sentence);
    }

    // ------------------------------------------------------------------ what a player may do

    private static readonly Guid SourceId = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001");

    /// <summary>The offers for one permanent with the abilities XMage would list for it.</summary>
    private static IReadOnlyList<LegalAction> Offers(XmageWindow window, string name, string[] rules,
        params (string Text, string List)[] abilities)
    {
        var permanent = XmageGameFixture.Permanent(SourceId, name, tapped: false)
            .SetField("rules", XmageGameFixture.ListOf(rules.Select(rule => (JavaValue)JavaValue.Text(rule)).ToArray()));
        var view = XmageGame.Read(Callback("GAME_INIT", XmageGameFixture.TableView(
            battlefield: XmageGameFixture.Zone((SourceId, permanent)),
            playable: XmageGameFixture.PlayableObjects((SourceId,
                abilities.Select(ability => (Guid.NewGuid(), ability.Text, ability.List)).ToArray()))))).View!;
        return new XmageGameProjection(XmageGameFixture.GameId)
            .Project(view, Array.Empty<DecisionView>(), Array.Empty<string>(), window: window).LegalActions;
    }

    [Theory]
    [InlineData("{T}: Add {G}{G}.", "{G}{G}", 2, true)]
    [InlineData("{1}, {T}: Add {U}{B}.", "{U}{B}", null, true)] // a filter land costs mana: no free gain
    [InlineData("{T}: Add one mana of any color.", null, null, true)]
    [InlineData("{T}: Add {R} or {G}.", null, null, true)]
    [InlineData("{T}: Add {C}. Activate only if you control a Desert.", null, null, true)]
    [InlineData("{T}: Draw a card.", null, null, false)]
    [InlineData("{2}: Put an additional +1/+1 counter on {this}.", null, null, false)]
    public void XmageBridgeShowsWhatAnAbilityMakesAndPaysOnlyWithMana(string text, string? symbols, int? gain, bool pays)
    {
        var offer = Offers(XmageWindow.Priority, "Strange Relic", new[] { text }, (text, "other"))
            .Single(candidate => candidate.Action is ActivateAbilityAction);
        Assert.Equal(symbols, offer.DisplaySymbol);
        Assert.Equal(gain, offer.ResourceGain?.Values.Sum());
        Assert.Equal(text.Replace("{this}", "Strange Relic"), offer.Label);

        var payment = Offers(XmageWindow.Payment, "Strange Relic", new[] { text }, (text, "other"));
        Assert.Equal(pays ? 1 : 0, payment.Count);
        Assert.Empty(Offers(XmageWindow.None, "Strange Relic", new[] { text }, (text, "other")));
    }

    [Theory]
    // XMage cuts an ability's text at fifty characters (PlayableObjectStats.load); the rules line has all of it.
    [InlineData("{1}{G}, Sacrifice {this}: Search your library for a...",
        "{1}{G}, Sacrifice Strange Relic: Search your library for a basic land card, put it onto the battlefield, then shuffle.")]
    // Cut in the middle of a symbol.
    [InlineData("{1}{G}, Sacrifice {th...",
        "{1}{G}, Sacrifice Strange Relic: Search your library for a basic land card, put it onto the battlefield, then shuffle.")]
    // No rules line begins like that: what the server sent stays, and nothing is made up.
    [InlineData("Something else entirely that is cut off somewhere...", "Something else entirely that is cut off somewhere...")]
    public void XmageBridgeWritesACutAbilityOutFromTheCardsOwnRules(string sent, string shown)
    {
        var offer = Offers(XmageWindow.Priority, "Strange Relic", new[]
        {
            "Trample", "{1}{G}, Sacrifice {this}: Search your library for a basic land card, put it onto the battlefield, then shuffle.",
        }, (sent, "other")).Single(candidate => candidate.Action is ActivateAbilityAction);
        Assert.Equal(shown, offer.Label);
    }

    // ------------------------------------------------------------------ paying

    /// <summary>A payer's view: named sources, each with one ability, and a hand of cards by their cost.</summary>
    private static PlayerView Payer(string question, string sources, string hand = "")
    {
        var lands = sources.Split('|').Select((source, index) =>
        {
            var parts = source.Split('=');
            var id = new Guid(index + 1, 0, 0, new byte[8]);
            return (Id: id, Card: XmageGameFixture.Permanent(id, parts[0], tapped: false)
                .SetField("cardTypes", XmageGameFixture.ListOf(JavaValue.Text(parts[0].EndsWith("Elves", StringComparison.Ordinal) ? "CREATURE" : "LAND")))
                .SetField("rules", XmageGameFixture.ListOf(JavaValue.Text(parts[1]))), Text: parts[1]);
        }).ToList();
        var cards = hand.Split('|', StringSplitOptions.RemoveEmptyEntries).Select((cost, index) =>
        {
            var id = new Guid(index + 100, 0, 0, new byte[8]);
            return (id, XmageGameFixture.Card(id, "Spell " + index).SetField("manaCostLeftStr", XmageGameFixture.ListOf(JavaValue.Text(cost))));
        }).ToArray();
        var read = XmageGame.Read(Callback("GAME_PLAY_MANA", XmageGameFixture.Dialog(question, XmageGameFixture.TableView(
            battlefield: XmageGameFixture.Zone(lands.Select(land => (land.Id, land.Card)).ToArray()),
            hand: XmageGameFixture.Zone(cards),
            playable: XmageGameFixture.PlayableObjects(lands.Select(land => (land.Id, new[] { (Guid.NewGuid(), land.Text, "other") })).ToArray())))));
        return new XmageGameProjection(XmageGameFixture.GameId).Project(read.View!, Array.Empty<DecisionView>(), Array.Empty<string>(),
            window: XmageWindow.Payment, dialog: read.Prompt);
    }

    private const string Forest = "Forest={T}: Add {G}.";
    private const string Mountain = "Mountain={T}: Add {R}.";
    private const string Taiga = "Taiga={T}: Add {R} or {G}.";
    private const string Elves = "Llanowar Elves={T}: Add {G}.";
    private const string Ring = "Sol Ring={T}: Add {C}{C}.";
    private const string Tower = "Command Tower={T}: Add one mana of any color in your commander's color identity.";
    private const string Treasure = "Treasure={T}, Sacrifice this artifact: Add one mana of any color.";
    private const string Brass = "City of Brass={T}: Add one mana of any color. City of Brass deals 1 damage to you.";

    [Theory]
    // Only what can pay is lit: a Mountain tapped for {G} is gone for nothing.
    [InlineData("Pay {G}<div>Llanowar Elves [cd7]</div>", Mountain + "|" + Forest + "|" + Mountain, "Forest")]
    [InlineData("Pay {1}{G}", Mountain + "|" + Forest, "Mountain Forest")]
    [InlineData("Pay {C}", Forest + "|" + Ring + "|" + Tower, "Sol Ring")]
    [InlineData("Pay {G/W}", Mountain + "|" + Taiga, "Taiga")]
    [InlineData("Pay {2/W}", Mountain + "|" + Forest, "Mountain Forest")]
    [InlineData("Pay {R/P}", Mountain + "|" + Forest, "Mountain")]
    [InlineData("Pay {R}", Forest + "|" + Treasure + "|" + Brass, "Treasure City of Brass")]
    // Nothing seems to fit: an effect may let any mana pay, and XMage knows it. Everything stays.
    [InlineData("Pay {W}", Forest + "|" + Mountain, "Forest Mountain")]
    public void XmageBridgeOffersTheSourcesThatCanPayAndAllOfThemWhenNoneSeemsTo(string question, string sources, string offered)
        => Assert.Equal(offered.Split(' ').OrderBy(word => word, StringComparer.Ordinal), string.Join(' ',
            Payer(question, sources).LegalActions.Select(offer => offer.CardName)).Split(' ').OrderBy(word => word, StringComparer.Ordinal));

    [Theory]
    // The coloured symbol before the generic one, or the Forest is gone when {G} is due.
    [InlineData("Pay {1}{G}", Forest + "|" + Mountain, "", "Forest")]
    // The colour with the fewest sources first, and the land that makes nothing else for it.
    [InlineData("Pay {R}{G}", Forest + "|" + Forest + "|" + Taiga, "", "Taiga")]
    [InlineData("Pay {G}", Taiga + "|" + Forest, "", "Forest")]
    // A land before the creature that could attack.
    [InlineData("Pay {G}", Elves + "|" + Forest, "", "Forest")]
    [InlineData("Pay {G}", Elves + "|" + Mountain, "", "Llanowar Elves")]
    // Generic: keep the colour the hand still wants, spend the one there is plenty of.
    [InlineData("Pay {1}", Forest + "|" + Mountain, "{G}|{1}{G}", "Mountain")]
    [InlineData("Pay {1}", Forest + "|" + Mountain, "{R}", "Forest")]
    [InlineData("Pay {1}", Mountain + "|" + Forest + "|" + Forest, "", "Forest")]
    // One mana is due: not the ring's two while a land does.
    [InlineData("Pay {1}", Ring + "|" + Mountain, "", "Mountain")]
    // A wound before a sacrifice.
    [InlineData("Pay {R}", Treasure + "|" + Brass, "", "City of Brass")]
    public void XmageBridgePaysWithTheSourceThatIsMissedLeast(string question, string sources, string hand, string chosen)
    {
        var view = Payer(question, sources, hand);
        Assert.Equal(chosen, XmagePayment.Choose(question, view, careful: true)?.CardName);
        Assert.Equal(chosen, XmagePayment.Choose(question, view, careful: false)?.CardName);
    }

    [Theory]
    [InlineData(Treasure, "Treasure")]
    [InlineData("Mana Confluence={T}, Pay 1 life: Add one mana of any color.", "Mana Confluence")]
    [InlineData("Shadowblood Ridge={1}, {T}: Add {B}{R}.", "Shadowblood Ridge")]
    [InlineData("Cavern={T}: Add one mana of any color. Spend this mana only to cast a creature spell.", "Cavern")]
    public void XmageBridgeSpendsNothingDearWithoutAskingThePlayer(string source, string name)
    {
        var view = Payer("Pay {R}", source);
        Assert.Equal(name, Assert.Single(view.LegalActions).CardName);
        Assert.Null(XmagePayment.Choose("Pay {R}", view, careful: true));
        Assert.Equal(name, XmagePayment.Choose("Pay {R}", view, careful: false)?.CardName);
    }

    // ------------------------------------------------------------------ the stack

    [Fact]
    public void XmageBridgeSaysWhoseSpellIsOnTheStack()
    {
        var mine = Guid.NewGuid();
        var theirs = Guid.NewGuid();
        var trigger = Guid.NewGuid();
        var projection = new XmageGameProjection(XmageGameFixture.GameId);
        // XMage sends the stack from the top, so the entries are written that way here; the view counts from the bottom.
        PlayerId[] Controllers(params (Guid Id, JavaObject Card)[] stack)
        {
            var view = XmageGame.Read(Callback("GAME_UPDATE", XmageGameFixture.TableView(stack: XmageGameFixture.Zone(stack)))).View!;
            return projection.Project(view, Array.Empty<DecisionView>(), Array.Empty<string>()).Stack.Select(entry => entry.Controller).Reverse().ToArray();
        }

        // Nobody has said it yet: unknown, not a guess.
        Assert.Equal(new[] { PlayerId.None }, Controllers((mine, XmageGameFixture.Card(mine, "Shock"))));

        projection.Announced("<font color='#20B2AA'>Me</font> casts <font color='#FF6347' object_id='" + mine + "'>Shock</font> [a1b] from hand");
        Assert.Equal(new[] { new PlayerId(0) }, Controllers((mine, XmageGameFixture.Card(mine, "Shock"))));

        // The opponent answers with a Shock of their own; the first one stays mine.
        projection.Announced("<font color='#20B2AA'>Opponent</font> casts <font color='#FF6347' object_id='" + theirs + "'>Shock</font> [c2d] from hand");
        Assert.Equal(new[] { new PlayerId(1), new PlayerId(0) },
            Controllers((theirs, XmageGameFixture.Card(theirs, "Shock")), (mine, XmageGameFixture.Card(mine, "Shock"))));

        // An ability belongs to whoever controls the permanent it comes from, whoever cast it.
        var ability = JavaObject.WithDefaults(XmageGameClasses.StackAbilityView)
            .SetField("id", XmageCalls.Uuid(trigger)).SetField("name", JavaValue.Text("Ability")).SetField("displayName", JavaValue.Text("Ability"))
            .SetField("rules", XmageGameFixture.ListOf(JavaValue.Text("Whenever Goblin Guide attacks, look.")))
            .SetField("sourceCard", XmageGameFixture.Permanent(XmageGameFixture.GoblinId, "Goblin Guide", tapped: false, controller: "Opponent"));
        Assert.Equal(new[] { new PlayerId(1) }, Controllers((trigger, ability)));

        // XMage calls it "Ability"; the player reads what it comes from.
        var stack = XmageGameFixture.TableView(stack: XmageGameFixture.Zone(new[] { (trigger, ability) }));
        Assert.Equal("Ability of Goblin Guide", projection.Project(XmageGame.Read(Callback("GAME_UPDATE", stack)).View!,
            Array.Empty<DecisionView>(), Array.Empty<string>()).Stack.Single().Description);
    }

    [Fact]
    public void XmageBridgeKnowsTheSpellThisSideIsStillPayingForAndNoOlderAnnouncementRenamesIt()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var third = Guid.NewGuid();
        var projection = new XmageGameProjection(XmageGameFixture.GameId);
        (string Name, PlayerId Controller)[] Stack(string method, JavaObject payload, XmageWindow window)
        {
            var read = XmageGame.Read(Callback(method, payload));
            return projection.Project(read.View!, Array.Empty<DecisionView>(), Array.Empty<string>(), window: window, dialog: read.Prompt)
                .Stack.Select(entry => (entry.Description, entry.Controller)).ToArray();
        }

        JavaObject Table(params (Guid Id, string Name)[] topFirst) => XmageGameFixture.TableView(stack: XmageGameFixture.Zone(
            topFirst.Select(entry => (entry.Id, XmageGameFixture.Card(entry.Id, entry.Name))).ToArray()));

        // A Shock of the opponent that never showed on the stack left its line behind; this one is mine, and unpaid.
        projection.Announced("<font color='#20B2AA'>Opponent</font> casts <font color='#FF6347' object_id='x'>Shock</font> [c2d] from hand");
        Assert.Equal(new[] { ("Shock", new PlayerId(0)) },
            Stack("GAME_PLAY_MANA", XmageGameFixture.Dialog("Pay {R}", Table((first, "Shock"))), XmageWindow.Payment));

        // Its own line comes when it is paid and is used up by it. The opponent's answer lies above it.
        projection.Announced("<font color='#20B2AA'>Me</font> casts <font color='#FF6347' object_id='y'>Shock</font> [a1b] from hand");
        projection.Announced("<font color='#20B2AA'>Opponent</font> casts <font color='#FF6347' object_id='z'>Counterspell</font> [e4f] from hand");
        Assert.Equal(new[] { ("Shock", new PlayerId(0)), ("Counterspell", new PlayerId(1)) },
            Stack("GAME_UPDATE", Table((second, "Counterspell"), (first, "Shock")), XmageWindow.None));

        // A copy nobody announced: unknown, whoever cast the last one.
        projection.Announced("<font color='#20B2AA'>Opponent</font> casts <font color='#FF6347' object_id='q'>Fork</font> [aaa] from hand");
        Assert.Equal(new[] { new PlayerId(0), new PlayerId(1), PlayerId.None },
            Stack("GAME_UPDATE", Table((third, "Counterspell"), (second, "Counterspell"), (first, "Shock")), XmageWindow.None)
                .Select(entry => entry.Controller).ToArray());
    }

    [Fact]
    public void XmageBridgeCallsAnAttackStepWithoutAttackersTheEndOfCombatOnceItIsAWindow()
    {
        var quiet = XmageGameFixture.TableView(step: "DECLARE_ATTACKERS").SetField("combat", XmageCalls.ArrayList(Array.Empty<JavaValue>()));
        var view = XmageGame.Read(Callback("GAME_INIT", quiet)).View!;
        string? Step(XmageWindow window, bool asked) => new XmageGameProjection(XmageGameFixture.GameId)
            .Project(view, Array.Empty<DecisionView>(), Array.Empty<string>(), promptPending: asked, window: window).PhaseStep;

        Assert.Equal(nameof(CombatStep.EndOfCombatPriority), Step(XmageWindow.Priority, asked: false));
        // Before the window it is still the declaration: somebody may be choosing right now.
        Assert.Equal(nameof(CombatStep.DeclareAttackers), Step(XmageWindow.None, asked: true));
        Assert.Equal(nameof(CombatStep.DeclareAttackers), Step(XmageWindow.None, asked: false));
    }

    [Fact]
    public void XmageBridgeOffersACardOncePerWayToPlayItAndNamesTheWay()
    {
        var card = Guid.NewGuid();
        var half = Guid.NewGuid();
        var (land, cast, flashback) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var view = XmageGame.Read(Callback("GAME_INIT", XmageGameFixture.TableView(
            hand: XmageGameFixture.Zone((card, XmageGameFixture.Card(card, "Shatterskull Smashing"))),
            playable: XmageGameFixture.PlayableObjects(
                (card, new[]
                {
                    (land, "Play Shatterskull, the Hammer Pass", "basicPlayAbilities"),
                    (cast, "Cast Shatterskull Smashing", "basicCastAbilities"),
                }),
                // The half is not a card on the table, and what it can do stands at the whole card already.
                (half, new[] { (land, "Play Shatterskull, the Hammer Pass", "basicPlayAbilities") }),
                (XmageGameFixture.MountainId, new[] { (flashback, "Flashback {2}{R}", "other") }))))).View!;
        var projection = new XmageGameProjection(XmageGameFixture.GameId);
        var offers = projection.Project(view, Array.Empty<DecisionView>(), Array.Empty<string>()).LegalActions;

        var plays = offers.Where(offer => offer.Action is PlayCardAction).ToList();
        Assert.Equal(new[] { "Play Shatterskull Smashing", "Play Shatterskull, the Hammer Pass" },
            plays.Select(offer => offer.Label).OrderBy(label => label, StringComparer.Ordinal).ToArray());
        // Two ways are two different actions, and each one leads back to its own ability.
        Assert.Equal(new[] { cast, land }.OrderBy(id => id).ToArray(),
            plays.Select(offer => projection.AbilityOf(offer.Action, view)!.Value).OrderBy(id => id).ToArray());
        Assert.Equal(flashback, projection.AbilityOf(offers.Single(offer => offer.Action is ActivateAbilityAction).Action, view));

        // One way to play a card needs no name of its own, and still leads to its ability.
        var bolt = XmageGame.Read(Callback("GAME_INIT", XmageGameFixture.TableView())).View!;
        var plain = projection.Project(bolt, Array.Empty<DecisionView>(), Array.Empty<string>()).LegalActions
            .Select(offer => offer.Action).OfType<PlayCardAction>().Single();
        Assert.Empty(plain.ChosenModes);
        Assert.Equal(XmageGameFixture.BoltAbilityId, projection.AbilityOf(plain, bolt));
    }

    // ------------------------------------------------------------------ the turn, in the own module's words

    [Theory]
    [InlineData("UNTAP", XmageWindow.None, false, MagicPhase.Untap, CombatStep.None)]
    [InlineData("UPKEEP", XmageWindow.Priority, false, MagicPhase.Upkeep, CombatStep.None)]
    [InlineData("DRAW", XmageWindow.Priority, false, MagicPhase.Draw, CombatStep.None)]
    [InlineData("PRECOMBAT_MAIN", XmageWindow.Priority, false, MagicPhase.PrecombatMain, CombatStep.None)]
    [InlineData("BEGIN_COMBAT", XmageWindow.Priority, false, MagicPhase.Combat, CombatStep.BeginningOfCombatPriority)]
    [InlineData("DECLARE_ATTACKERS", XmageWindow.None, true, MagicPhase.Combat, CombatStep.DeclareAttackers)]
    // The fixture's goblin attacks: XMage's one step is past the declaration once nobody asks for it any more.
    [InlineData("DECLARE_ATTACKERS", XmageWindow.None, false, MagicPhase.Combat, CombatStep.BeforeBlockersPriority)]
    [InlineData("DECLARE_ATTACKERS", XmageWindow.Priority, false, MagicPhase.Combat, CombatStep.BeforeBlockersPriority)]
    [InlineData("DECLARE_BLOCKERS", XmageWindow.None, true, MagicPhase.Combat, CombatStep.DeclareBlockers)]
    [InlineData("DECLARE_BLOCKERS", XmageWindow.None, false, MagicPhase.Combat, CombatStep.DeclareBlockers)]
    [InlineData("DECLARE_BLOCKERS", XmageWindow.Priority, false, MagicPhase.Combat, CombatStep.BeforeDamagePriority)]
    [InlineData("FIRST_COMBAT_DAMAGE", XmageWindow.None, true, MagicPhase.Combat, CombatStep.AssignDamage)]
    [InlineData("COMBAT_DAMAGE", XmageWindow.Priority, false, MagicPhase.Combat, CombatStep.AfterDamagePriority)]
    [InlineData("END_COMBAT", XmageWindow.Priority, false, MagicPhase.Combat, CombatStep.EndOfCombatPriority)]
    [InlineData("POSTCOMBAT_MAIN", XmageWindow.Priority, false, MagicPhase.PostcombatMain, CombatStep.None)]
    [InlineData("END_TURN", XmageWindow.Priority, false, MagicPhase.End, CombatStep.None)]
    [InlineData("CLEANUP", XmageWindow.None, true, MagicPhase.Cleanup, CombatStep.None)]
    public void XmageBridgeNamesTheTurnTheWayTheOwnMagicModuleDoes(string step, XmageWindow window, bool asked,
        MagicPhase phase, CombatStep combat)
    {
        var view = XmageGame.Read(Callback("GAME_INIT", XmageGameFixture.TableView(step: step))).View!;
        var projected = new XmageGameProjection(XmageGameFixture.GameId)
            .Project(view, Array.Empty<DecisionView>(), Array.Empty<string>(), promptPending: asked, window: window);
        Assert.Equal(phase.ToString(), projected.Phase);
        Assert.Equal(combat == CombatStep.None ? null : combat.ToString(), projected.PhaseStep);
    }

    [Fact]
    public void XmageBridgeCallsTheOpeningHandsTurnOneAndKeepsHelperEmblemsOffTheTable()
    {
        // GameImpl.initGameDefaultHelperEmblems gives every player of every game a few carriers of rules hints.
        // They are no emblems of the game, and as a pile they read "Command zone 3" in a game without one.
        var helpers = XmageGameFixture.Zone(
            (Guid.NewGuid(), XmageGameFixture.Card(Guid.NewGuid(), "Radiation")),
            (Guid.NewGuid(), XmageGameFixture.Card(Guid.NewGuid(), "Speed")));
        var view = XmageGame.Read(Callback("GAME_INIT", XmageGameFixture.TableView(turn: 0)
            .SetField("myHelperEmblems", helpers))).View!;
        Assert.Equal(2, view.HelperEmblems.Count);

        var projected = new XmageGameProjection(XmageGameFixture.GameId)
            .Project(view, Array.Empty<DecisionView>(), Array.Empty<string>());
        Assert.Equal(1, projected.TurnNumber);
        Assert.DoesNotContain(projected.Zones, zone => zone.Zone.Kind == ZoneKind.CommandZone && zone.Count > 0);
        Assert.DoesNotContain(projected.AllKnownCards, card => card.Name is "Radiation" or "Speed");
    }

    // ------------------------------------------------------------------ questions in the own server's form

    [Theory]
    [InlineData("Mulligan <font color='#FFFF00'>down to 6 cards</font>?", 0)]
    [InlineData("Mulligan <font color='#FFFF00'>down to 5 cards</font>?", 1)]
    [InlineData("Mulligan <font color='#00FF00'>for free</font>, draw another 7 cards?", 0)]
    [InlineData("Mulligan <font color='#FFFF00'>down to 1 card</font>?", 5)]
    public void XmageBridgeAsksForTheOpeningHandInTheOwnServersSentence(string xmage, int counted)
    {
        var read = XmageGame.Read(Callback("GAME_ASK", XmageGameFixture.MulliganPrompt(sentence: xmage)));
        var decision = XmagePromptMap.Decision(read.Prompt!, new DecisionId(1), new XmageGameProjection(XmageGameFixture.GameId), read.View)!;
        Assert.Equal($"Opening hand: keep or mulligan? 1 cards; {counted} counted mulligan(s).", decision.Prompt);
        Assert.Equal(new[] { XmagePromptMap.KeepHand, XmagePromptMap.RedrawHand }, decision.Options.Select(option => option.Id).ToArray());
    }

    [Fact]
    public void XmageBridgeKeepsAnyOtherYesNoQuestionInXmagesOwnWords()
    {
        // The same two buttons under another sentence, and another sentence with other buttons: neither is the hand.
        foreach (var payload in new[]
                 {
                     XmageGameFixture.MulliganPrompt(sentence: "Mulligan the whole table?"),
                     XmageGameFixture.Dialog("Mulligan down to 6 cards?"),
                 })
        {
            var read = XmageGame.Read(Callback("GAME_ASK", payload));
            var decision = XmagePromptMap.Decision(read.Prompt!, new DecisionId(1), new XmageGameProjection(XmageGameFixture.GameId), read.View)!;
            Assert.Equal(DecisionKind.YesNo, decision.Kind);
            Assert.StartsWith("Mulligan", decision.Prompt);
        }
    }

    [Fact]
    public void XmageBridgeLetsTheClientReadTheCardsOfASearchThatLieNowhereOnTheTable()
    {
        var found = Guid.NewGuid();
        var hidden = Guid.NewGuid();
        var search = XmageGameFixture.Dialog("Select a basic land card", null, false, 0, 1, XmageGameFixture.Zone(
                (found, XmageGameFixture.Card(found, "Forest")),
                (hidden, XmageGameFixture.Card(hidden, "Island").SetField("faceDown", JavaValue.Bool(true))),
                (XmageGameFixture.MountainId, XmageGameFixture.Permanent(XmageGameFixture.MountainId, "Mountain", tapped: false))),
            null, ("UI.right.btn.text", JavaValue.Text("Done")));
        var read = XmageGame.Read(Callback("GAME_TARGET", search));
        var projection = new XmageGameProjection(XmageGameFixture.GameId);
        var decision = XmagePromptMap.Decision(read.Prompt!, new DecisionId(1), projection, read.View)!;
        var view = projection.Project(read.View!, new[] { decision }, Array.Empty<string>(), promptPending: true,
            window: XmageWindow.None, dialog: read.Prompt);

        // The row points at a card the view describes, so the client can show the face and not only the name.
        var row = decision.Options.Single(option => option.Label == "Forest");
        var forest = Assert.Single(view.InspectableCards, card => card.Id == row.Card);
        Assert.Equal("Forest", forest.Name);
        Assert.Equal(ZoneKind.Library, forest.Zone.Kind);
        // What lies on the table is described there, and a face-down card stays face down.
        Assert.DoesNotContain(view.InspectableCards, card => card.Name is "Mountain" or "Island");

        // Nothing has to be found: finishing without a card is confirming the question empty.
        Assert.Equal(0, decision.MinSelections);
        Assert.DoesNotContain(decision.Options, option => option.Label == "Done");
        Assert.Equal(XmageAnswerKind.Boolean, Assert.Single(
            XmagePromptMap.Answers(read.Prompt!, decision, Array.Empty<string>(), projection)).Kind);
    }

    [Fact]
    public void XmageBridgeNamesTakingASpellBackInsteadOfLettingAnEmptyAnswerDoIt()
    {
        // HumanPlayer.chooseTarget: not required, and no "Done" on the button while the minimum is not reached.
        var read = XmageGame.Read(Callback("GAME_TARGET", XmageGameFixture.Dialog("Select any target", required: false,
            cards: XmageGameFixture.Zone((XmageGameFixture.GoblinId, XmageGameFixture.Card(XmageGameFixture.GoblinId, "Goblin Piker"))))));
        var projection = new XmageGameProjection(XmageGameFixture.GameId);
        var decision = XmagePromptMap.Decision(read.Prompt!, new DecisionId(1), projection, read.View)!;
        Assert.Equal((1, 1), (decision.MinSelections, decision.MaxSelections));
        Assert.Equal(new[] { "Goblin Piker", XmagePromptMap.CancelChoice }, decision.Options.Select(option => option.Label).ToArray());

        var back = Assert.Single(XmagePromptMap.Answers(read.Prompt!, decision, new[] { DecisionOptions.Decline }, projection));
        Assert.Equal((XmageAnswerKind.Boolean, (bool?)false), (back.Kind, back.BooleanValue));
        Assert.Equal(XmageAnswerKind.Uuid, Assert.Single(
            XmagePromptMap.Answers(read.Prompt!, decision, new[] { decision.Options[0].Id }, projection)).Kind);
    }

    [Fact]
    public void XmageBridgeKnowsADialogAgainWhenOnlyItsCountsChanged()
    {
        XmagePrompt Ask(string method, string message)
            => XmageGame.Read(Callback(method, XmageGameFixture.Dialog(message, required: true, min: 1, max: 2))).Prompt!;
        var first = XmagePromptMap.QuestionKey(Ask("GAME_TARGET", "Select two targets (selected 0 of 2, min 2)"));
        Assert.Equal(first, XmagePromptMap.QuestionKey(Ask("GAME_TARGET", "Select two targets (selected 1 of 2, min 2)")));
        Assert.NotEqual(first, XmagePromptMap.QuestionKey(Ask("GAME_TARGET", "Select a card to discard (selected 1 of 2, min 2)")));
        Assert.NotEqual(first, XmagePromptMap.QuestionKey(Ask("GAME_SELECT", "Select two targets (selected 0 of 2, min 2)")));
    }

    /// <summary>One pushed message, as the pump hands it to the reader.</summary>
    private static XmageCallback Callback(string method, JavaObject payload) => new(
        method, 1L, XmageGameFixture.GameId, Write(payload), "session+listener",
        OnewayInvocation: true, OnewayPayload: true);

    private static JavaValue Write(JavaObject value)
    {
        var bytes = new MemoryStream();
        var writer = new JavaStreamWriter(bytes);
        writer.WriteStreamHeader();
        writer.WriteValue(value);
        var stream = new MemoryStream(bytes.ToArray(), writable: false);
        return new JavaStreamReader(stream).ReadObject();
    }
}
