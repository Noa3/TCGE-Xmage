// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Buffers.Binary;
using TCGEngine.XMage;

namespace TCGEngine.Tests;

/// <summary>
/// The game readers, proved against a message built with the writer.
/// </summary>
/// <remarks>
/// <para>
/// <b>These messages are synthesized from the class definitions, not captured from a server.</b> The
/// captures in <c>tests/fixtures/xmage/2026-12-11-beta/</c> cover a lobby visit and never a game: no
/// <c>mage.view.GameView</c>, no <c>mage.view.PlayerView</c>, nothing from <c>mage.choices</c> appears
/// in those bytes. So this is a weaker proof than the M1 replay tests, which read bytes a live server
/// actually wrote. What it does show is that the reader agrees with the class definitions it was
/// written against - independently re-checked by <c>XmageJavaSourceContractTests</c> - and that
/// encode-then-decode is faithful for every field the reader claims to fill. What it cannot show is
/// that a live server sends these shapes; a real game capture is still owed, by M3b or the live gate.
/// </para>
/// <para>
/// <b>Why zones are built on <c>java.util.HashMap</c>.</b> A real server sends a zone as
/// <c>mage.view.CardsView</c>, which extends <c>java.util.LinkedHashMap</c>
/// (<c>Mage.Common/src/main/java/mage/view/CardsView.java:25</c>). This machine cannot state that
/// class's descriptor: the clone carries no JDK sources, there is no Java to compute the
/// <c>serialVersionUID</c> the class never declares, and the lobby capture holds no LinkedHashMap. The
/// fixture therefore uses that one map descriptor the capture proves byte for byte
/// (<c>XmageClasses.HashMap</c>), see <see cref="Zone"/>, and the reader is written against the
/// <em>chain</em> - a Java map, list or array - so the real <c>CardsView</c> decodes the same way.
/// What this fixture deliberately does NOT claim: the descriptor of a <c>CardsView</c> over a JDK
/// collection, and where in such a chain an inherited <c>writeObject</c> payload sits relative to the
/// subclass's own fields. Both need a live capture, which is M3b's to take.
/// </para>
/// </remarks>
public sealed class XmageJavaGameDecodeTests
{
    private static readonly Guid MyId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OpponentId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid GameId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid MountainId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid GoblinId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid BoltId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid RatId = Guid.Parse("88888888-8888-8888-8888-888888888888");
    private static readonly Guid EmblemId = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly Guid AbilityId = Guid.Parse("77777777-7777-7777-7777-777777777777");

    [Fact]
    public void ASynthesizedGameViewDecodesIntoSeatsZonesAndSelectableObjects()
    {
        var view = XmageGame.ReadView(Write(TableView()));

        Assert.Equal(4, view.Turn);
        Assert.Equal("COMBAT", view.Phase);
        Assert.Equal("DECLARE_BLOCKERS", view.Step);
        Assert.Equal(MyId, view.MyPlayerId);
        Assert.Equal(OpponentId, view.ActivePlayerId);
        Assert.Equal("Opponent", view.ActivePlayerName);
        Assert.Equal("Me", view.PriorityHolderName);
        Assert.Equal(60, view.PrioritySeconds);
        Assert.False(view.Special);

        // Two seats, mine marked as mine, with life, poison as a counter and the mana pool.
        Assert.Equal(2, view.Players.Count);
        var me = view.MySeat!;
        Assert.Equal("Me", me.Name);
        Assert.True(me.IsThisClient);
        Assert.True(me.HasPriority);
        Assert.Equal(17, me.Life);
        Assert.Equal(7, me.Poison);
        Assert.Equal(2, me.Counters.Count);
        Assert.Equal(60, me.ClockSeconds);
        Assert.True(me.Monarch);
        Assert.Equal(new[] { "Monarch" }, me.Designations);
        Assert.Equal(2, me.ManaPool.Red);
        Assert.Equal("world", me.Flag); // GuestUserData().flagName, carried in the seat
        Assert.False(view.Players.Single(seat => seat.Id == OpponentId).IsThisClient);

        // Zones. The battlefield is a map of permanents; the phased-out one is kept and separated
        // instead of being dropped.
        var mountain = Assert.Single(me.InPlay);
        Assert.Equal(MountainId, mountain.Id);
        Assert.Equal("Mountain", mountain.Name);
        Assert.Equal("M19", mountain.SetCode);
        Assert.True(mountain.Tapped);
        Assert.Equal("mage.view.PermanentView", mountain.ViewClass);
        Assert.Contains("LAND", mountain.CardTypes);
        Assert.Equal("Rancid Rats", Assert.Single(me.PhasedOut).Name);
        Assert.Equal("K'rrik, Son of Yth", Assert.Single(me.CommandZone).Name);
        Assert.Equal("Lightning Bolt", Assert.Single(view.Hand).Name);
        Assert.Equal("Revealed cards", Assert.Single(view.Zones).Label);

        // The stack carries the spell and what it targets.
        var bolt = view.Stack.Single(card => card.Id == BoltId);
        Assert.Equal(BoltId, bolt.Id);
        Assert.True(bolt.OnStack);
        Assert.Equal("mage.view.StackAbilityView", bolt.ViewClass);
        Assert.Equal(new[] { MountainId }, bolt.Targets);
        Assert.Equal("Mountain", bolt.SourceName); // StackAbilityView has no sourceName; the card it carries says it, AbilityView has one
        var trigger = view.Stack.Single(card => card.ViewClass == "mage.view.AbilityView");
        Assert.Equal("Goblin Guide", trigger.SourceName);

        // Combat: who is attacked, who attacks, who blocks - the two states XMage's own filter
        // predicates name "Attacking" and "Blocking".
        var group = Assert.Single(view.Combat);
        Assert.Equal(OpponentId, group.DefenderId);
        Assert.Equal("Opponent", group.DefenderName);
        Assert.Equal(GoblinId, Assert.Single(group.Attackers).Id);
        Assert.True(view.IsAttacking(GoblinId));
        Assert.False(view.IsBlocking(GoblinId));
        Assert.False(group.Blocked);

        // Selectable objects: the server's own "what may this player act on", with the description text
        // XMage wrote for each ability.
        var selectable = view.SelectableObjects().ToList();
        Assert.Equal(2, selectable.Count);
        Assert.Equal("Tap: Add {R}", Assert.Single(selectable.Single(entry => entry.Id == MountainId).Actions));
        var boltChoice = selectable.Single(entry => entry.Id == BoltId);
        Assert.Equal("Cast Lightning Bolt", Assert.Single(boltChoice.Actions));
        Assert.NotNull(boltChoice.Card);
        Assert.Equal("Lightning Bolt", view.FindCard(BoltId)!.Name);
    }

    [Fact]
    public void ATargetPromptDecodesItsWindowItsChosenTargetsAndItsBounds()
    {
        var possible = new List<JavaValue> { XmageCalls.Uuid(GoblinId) };
        var message = Message(prompt =>
        {
            prompt.SetField("cardsView1", Zone(
                (GoblinId, Permanent(GoblinId, "Goblin Guide", tapped: false)),
                (MountainId, Permanent(MountainId, "Mountain", tapped: true))));
            prompt.SetField("targets", UuidSet(GoblinId));
            prompt.SetField("flag", JavaValue.Bool(true));
            prompt.SetField("message", JavaValue.Text("Choose a target for Lightning Bolt"));
            prompt.SetField("options", Options(
                ("queryType", (JavaValue)JavaValue.Text("TARGET")),
                ("possibleTargets", XmageCalls.ArrayList(possible))));
        });

        var game = XmageGame.Read(Callback("GAME_TARGET", message));
        var prompt = game.Prompt!;

        Assert.Equal(XmageGameEventKind.Prompt, game.Kind);
        Assert.Equal(GameId, game.GameId);
        Assert.Equal(42L, game.MessageId);
        Assert.Equal(XmagePromptKind.Target, prompt.Kind);
        Assert.Equal("GAME_TARGET", prompt.Method);
        Assert.Equal("Choose a target for Lightning Bolt", prompt.Message);
        Assert.True(prompt.Required);
        Assert.Equal(2, prompt.Cards.Count);
        Assert.Equal(new[] { GoblinId }, prompt.Targets);
        Assert.Equal("TARGET", prompt.Option("queryType"));
        Assert.Equal(new[] { GoblinId }, prompt.OptionIds("possibleTargets"));
        Assert.NotNull(game.View);
    }

    [Fact]
    public void AQuestionOverABoardThatCannotBeReadStillReachesThePlayer()
    {
        // A field of a class nobody has seen yet: the board is lost for this step, the question is not, because XMage
        // waits for its answer and never asks again.
        var board = TableView();
        board.SetField("combat", JavaValue.Text("not a list"));
        JavaObject Asked() => Message(prompt =>
        {
            prompt.SetField("gameView", board);
            prompt.SetField("message", JavaValue.Text("Choose a target"));
            prompt.SetField("targets", UuidSet(GoblinId));
            prompt.SetField("flag", JavaValue.Bool(true));
        });

        var faults = new List<Exception>();
        var game = XmageGame.Read(Callback("GAME_TARGET", Asked()), faults.Add);

        Assert.Single(faults);
        Assert.Null(game.View);
        Assert.Equal("Choose a target", game.Prompt!.Message);
        Assert.Equal(new[] { GoblinId }, game.Prompt.Targets);
        Assert.Throws<XmageProtocolException>(() => XmageGame.Read(Callback("GAME_TARGET", Asked())));
    }

    [Fact]
    public void AChoicePromptDecodesItsKeyRowsAndItsSpecialButton()
    {
        var choice = JavaObject.WithDefaults(XmageGameClasses.ChoiceImpl)
            .SetField("message", JavaValue.Text("Choose a card type"))
            .SetField("subMessage", JavaValue.Text("for the trigger"))
            .SetField("required", JavaValue.Bool(true))
            .SetField("hintType", new JavaEnum(XmageGameClasses.ChoiceHintType, "TEXT"))
            .SetField("keyChoices", TextMap(("cr", "Creature"), ("an", "Artifact")))
            .SetField("sortData", TextMap(("an", "0"), ("cr", "1")))
            .SetField("specialEnabled", JavaValue.Bool(true))
            .SetField("specialText", JavaValue.Text("Reveal instead"))
            .SetField("specialCanBeEmpty", JavaValue.Bool(false));
        var message = Message(prompt => prompt.SetField("choice", choice));

        var prompt = XmageGame.Read(Callback("GAME_CHOOSE_CHOICE", message)).Prompt!;

        Assert.Equal(XmagePromptKind.ChooseChoice, prompt.Kind);
        var decoded = prompt.Choice!;
        Assert.Equal("mage.choices.ChoiceImpl", decoded.ViewClass);
        Assert.Equal("Choose a card type", decoded.Message);
        Assert.Equal("for the trigger", decoded.SubMessage);
        Assert.False(decoded.UsesBareChoices);
        Assert.Equal(new[] { "cr", "an" }, decoded.Items.Select(item => item.Key));
        Assert.Equal("Artifact", decoded.Items.Single(item => item.Key == "an").Label);
        Assert.True(decoded.Required);
        Assert.True(decoded.SpecialEnabled);
        Assert.Equal("Reveal instead", decoded.SpecialText);
        Assert.Equal("TEXT", decoded.HintType);
        // The server's own sort order wins over the order it sent the rows in.
        Assert.Equal(new[] { "an", "cr" }, decoded.OrderedItems().Select(item => item.Key));
    }

    [Fact]
    public void AnAmountPromptKeepsTheBoundsTheServerGave()
    {
        var message = Message(prompt =>
        {
            prompt.SetField("message", JavaValue.Text("How many cards to discard?"));
            prompt.SetField("min", JavaValue.Int(0));
            prompt.SetField("max", JavaValue.Int(3));
        });

        var prompt = XmageGame.Read(Callback("GAME_GET_AMOUNT", message)).Prompt!;
        var amount = prompt.Amount!;

        Assert.Equal(XmagePromptKind.GetAmount, prompt.Kind);
        Assert.Equal(0, amount.Min);
        Assert.Equal(3, amount.Max);
        Assert.Equal(0, amount.Initial);
        Assert.True(amount.Contains(2));
        Assert.False(amount.Contains(4));
    }

    [Fact]
    public void AChosenAbilityPromptDecodesWithoutAViewWrappedAroundIt()
    {
        // GAME_CHOOSE_ABILITY is the one prompt whose payload is an AbilityPickerView, with no view in
        // front of it (Mage.Server/src/main/java/mage/server/game/GameSessionPlayer.java:83-88).
        var picker = JavaObject.WithDefaults(XmageGameClasses.AbilityPickerView)
            .SetField("choices", Map(XmageClasses.HashMap, (AbilityId, (JavaValue)JavaValue.Text("Discard a card"))));

        var game = XmageGame.Read(Callback("GAME_CHOOSE_ABILITY", picker));

        Assert.Equal(XmageGameEventKind.Prompt, game.Kind);
        Assert.Null(game.View);
        var ability = Assert.Single(game.Prompt!.Abilities);
        Assert.Equal(AbilityId, ability.Key);
        Assert.Equal("Discard a card", ability.Value);
    }

    [Fact]
    public void AnEndOfGameSummaryDecodesTheScoreTheServerBuilt()
    {
        var end = JavaObject.WithDefaults(XmageGameClasses.GameEndView)
            .SetField("gameInfo", JavaValue.Text("You won the game on turn 7."))
            .SetField("matchInfo", JavaValue.Text("You won the match!"))
            .SetField("additionalInfo", JavaValue.Text(""))
            .SetField("won", JavaValue.Bool(true))
            .SetField("wins", JavaValue.Int(2))
            .SetField("loses", JavaValue.Int(1))
            .SetField("winsNeeded", JavaValue.Int(2))
            .SetField("players", ListOf(Player(MyId, "Me", controlled: true, life: 3), Player(OpponentId, "Opponent", controlled: false, life: 0)))
            .SetField("clientPlayer", Player(MyId, "Me", controlled: true, life: 3))
            .SetField("matchView", JavaValue.Null);

        var game = XmageGame.Read(Callback("END_GAME_INFO", end));

        Assert.Equal(XmageGameEventKind.End, game.Kind);
        Assert.True(game.End!.Won);
        Assert.Equal(2, game.End.Wins);
        Assert.Equal("You won the match!", game.End.MatchInfo);
        Assert.Equal(MyId, game.End.ClientPlayerId);
        Assert.Equal(2, game.End.Players.Count);
    }

    [Fact]
    public void APlainUpdateCarriesItsViewAndNoPrompt()
    {
        var game = XmageGame.Read(Callback("GAME_UPDATE", TableView()));

        Assert.Equal(XmageGameEventKind.View, game.Kind);
        Assert.Null(game.Prompt);
        Assert.Equal(4, game.View!.Turn);
    }

    // ---- robustness ------------------------------------------------------------------------

    [Fact]
    public void APromptKindThisBuildDoesNotModelIsReportedAndNeverGuessed()
    {
        // A server that has gained a dialog this build has never seen: the message carries a choice, so
        // it is clearly a question, and the only honest answer is "I do not know this one".
        var message = Message(prompt => prompt.SetField("choice",
            JavaObject.WithDefaults(XmageGameClasses.ChoiceImpl).SetField("message", JavaValue.Text("Pick one"))));

        var game = XmageGame.Read(Callback("GAME_CHOOSE_SOMETHING_NEW", message));

        Assert.Equal(XmageGameEventKind.Unmapped, game.Kind);
        Assert.Equal(XmagePromptKind.Unmapped, game.Prompt!.Kind);
        Assert.Equal("GAME_CHOOSE_SOMETHING_NEW", game.Prompt.Method);
        // What the server said still arrives; what it asked with is NOT decoded into a shape this
        // build has no definition for, so nobody can act on a guess.
        Assert.Equal("a line the server said", game.Prompt.Message);
        Assert.Null(game.Prompt.Choice);
        Assert.NotNull(game.View);
        Assert.False(XmageChoices.IsAnswerable("GAME_CHOOSE_SOMETHING_NEW"));

        // And answering it is refused, in words, rather than answered with something plausible.
        var refusal = Assert.Throws<XmageUnmappedPromptException>(
            () => XmageChoices.Answer(game.Prompt, XmageAnswer.Item("Pick one"), GameId, "session"));
        Assert.Contains("GAME_CHOOSE_SOMETHING_NEW", refusal.Message);
        Assert.Throws<XmageUnmappedPromptException>(() => XmageChoices.MethodFor(XmagePromptKind.Unmapped));
    }

    [Fact]
    public void AViewThatIsNotAViewIsRefusedInsteadOfReadAsAnEmptyTable()
    {
        var wrong = JavaObject.WithDefaults(XmageGameClasses.GameEndView)
            .SetField("gameInfo", JavaValue.Text("no view here"));
        var refusal = Assert.Throws<XmageProtocolException>(() => XmageGame.ReadView(wrong));
        Assert.Contains("mage.view.GameView", refusal.Message);

        // A payload class that is neither a view nor a message is a protocol change, not a quiet update.
        var push = Assert.Throws<XmageProtocolException>(() => XmageGame.Read(Callback("GAME_UPDATE", wrong)));
        Assert.Contains("neither", push.Message);
    }

    // ---- the fixture: messages built from the class definitions, never captured -------------

    /// <summary>
    /// A zone as the shape the capture proves: a <c>java.util.HashMap</c> keyed by object id. A real
    /// server sends the same content as a <c>mage.view.CardsView</c>, which extends
    /// <c>java.util.LinkedHashMap</c>; neither that class's JDK half nor the position of an inherited
    /// <c>writeObject</c> payload inside such a chain can be settled on this machine, so the fixture
    /// does not pretend to know either. The reader is keyed on the chain - map, list or array - which
    /// the list case below also shows.
    /// </summary>
    private static JavaObject Zone(params (Guid Id, JavaValue Card)[] cards)
        => Map(XmageClasses.HashMap, cards);

    /// <summary>Writes one object into a stream and reads it back, so the reader is tested on real bytes.</summary>
    private static JavaValue Write(JavaObject value)
    {
        var bytes = new MemoryStream();
        var writer = new JavaStreamWriter(bytes);
        writer.WriteStreamHeader();
        writer.WriteValue(value);
        var stream = new MemoryStream(bytes.ToArray(), writable: false);
        var read = new JavaStreamReader(stream).ReadObject();
        Assert.Equal(stream.Length, stream.Position);
        return read;
    }

    private static XmageCallback Callback(string method, JavaObject payload)
        => new(method, 42L, GameId, Write(payload), "session+listener", OnewayInvocation: true, OnewayPayload: true);

    /// <summary>A <c>GameClientMessage</c> carrying the standard view, with the prompt fields set by <paramref name="build"/>.</summary>
    private static JavaObject Message(Action<JavaObject> build)
    {
        var message = JavaObject.WithDefaults(XmageGameClasses.GameClientMessage)
            .SetField("gameView", TableView())
            .SetField("message", JavaValue.Text("a line the server said"));
        build(message);
        return message;
    }

    private static JavaObject TableView(JavaObject? graveyard = null)
        => JavaObject.WithDefaults(XmageGameClasses.GameView)
            .SetField("turn", JavaValue.Int(4))
            .SetField("phase", new JavaEnum(XmageGameClasses.TurnPhase, "COMBAT"))
            .SetField("step", new JavaEnum(XmageGameClasses.PhaseStep, "DECLARE_BLOCKERS"))
            .SetField("myPlayerId", XmageCalls.Uuid(MyId))
            .SetField("activePlayerId", XmageCalls.Uuid(OpponentId))
            .SetField("activePlayerName", JavaValue.Text("Opponent"))
            .SetField("priorityPlayerName", JavaValue.Text("Me"))
            .SetField("priorityTime", JavaValue.Int(60))
            .SetField("bufferTime", JavaValue.Int(30))
            .SetField("special", JavaValue.Bool(false))
            .SetField("rollbackTurnsAllowed", JavaValue.Bool(false))
            .SetField("players", ListOf(Player(MyId, "Me", controlled: true, life: 17, graveyard: graveyard),
                Player(OpponentId, "Opponent", controlled: false, life: 12)))
            .SetField("myHand", Zone((BoltId, Card(BoltId, "Lightning Bolt"))))
            .SetField("stack", Zone((BoltId, StackAbility()), (AbilityId, TriggerAbility())))
            .SetField("myHelperEmblems", Map(XmageClasses.HashMap))
            // An ExileView is a CardsView with a name, so it carries the same JDK-chain problem as every
            // other zone; the labelled zone this fixture can state is a RevealedView below.
            .SetField("revealed", ListOf(JavaObject.WithDefaults(XmageGameClasses.RevealedView)
                .SetField("name", JavaValue.Text("Revealed cards"))
                .SetField("cards", Zone((BoltId, Card(BoltId, "Lightning Bolt"))))))
            .SetField("lookedAt", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("companion", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("combat", ListOf(CombatGroup()))
            .SetField("canPlayObjects", PlayableObjects())
            .SetField("opponentHands", Map(XmageClasses.HashMap))
            .SetField("watchedHands", Map(XmageClasses.HashMap));

    private static JavaObject Player(Guid id, string name, bool controlled, int life, JavaObject? graveyard = null)
        => JavaObject.WithDefaults(XmageGameClasses.PlayerView)
            .SetField("playerId", XmageCalls.Uuid(id))
            .SetField("name", JavaValue.Text(name))
            .SetField("controlled", JavaValue.Bool(controlled))
            .SetField("isHuman", JavaValue.Bool(true))
            .SetField("life", JavaValue.Int(life))
            .SetField("counters", controlled
                ? ListOf(Counter("poison", 7), Counter("+1/+1", 1))
                : XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("wins", JavaValue.Int(1))
            .SetField("winsNeeded", JavaValue.Int(2))
            .SetField("libraryCount", JavaValue.Int(22))
            .SetField("handCount", JavaValue.Int(1))
            .SetField("isActive", JavaValue.Bool(!controlled))
            .SetField("hasPriority", JavaValue.Bool(controlled))
            .SetField("timerActive", JavaValue.Bool(true))
            .SetField("hasLeft", JavaValue.Bool(false))
            .SetField("manaPool", JavaObject.WithDefaults(XmageGameClasses.ManaPoolView)
                .SetField("red", JavaValue.Int(controlled ? 2 : 0)))
            .SetField("graveyard", graveyard ?? Map(XmageClasses.HashMap))
            .SetField("exile", Map(XmageClasses.HashMap))
            .SetField("sideboard", Map(XmageClasses.HashMap))
            .SetField("helperCards", Map(XmageClasses.HashMap))
            .SetField("battlefield", controlled
                ? Zone(
                    (MountainId, Permanent(MountainId, "Mountain", tapped: true)),
                    (RatId, (JavaObject)CardView(XmageGameClasses.PermanentView, RatId, "Rancid Rats")
                        .SetField("phasedIn", JavaValue.Bool(false))))
                : Map(XmageClasses.HashMap))
            .SetField("commandList", controlled ? ListOf(Emblem(EmblemId, "K'rrik, Son of Yth")) : XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("attachments", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("designationNames", controlled ? ListOf(JavaValue.Text("Monarch")) : XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("monarch", JavaValue.Bool(controlled))
            .SetField("initiative", JavaValue.Bool(false))
            .SetField("statesSavedSize", JavaValue.Int(2))
            .SetField("priorityTimeLeftSecs", JavaValue.Int(controlled ? 60 : int.MaxValue))
            .SetField("bufferTimeLeft", JavaValue.Int(28))
            .SetField("userData", XmageCalls.GuestUserData(XmageWireVersion.Newest));

    private static JavaObject Permanent(Guid id, string name, bool tapped)
        => (JavaObject)CardView(XmageGameClasses.PermanentView, id, name)
            .SetField("tapped", JavaValue.Bool(tapped))
            .SetField("phasedIn", JavaValue.Bool(true))
            .SetField("nameController", JavaValue.Text("Me"))
            .SetField("canAttack", JavaValue.Bool(!tapped))
            .SetField("canBlock", JavaValue.Bool(!tapped));

    private static JavaObject StackAbility()
        => (JavaObject)CardView(XmageGameClasses.StackAbilityView, BoltId, "Lightning Bolt")
            .SetField("isAbility", JavaValue.Bool(true))
            .SetField("targets", ListOf(XmageCalls.Uuid(MountainId)))
            .SetField("sourceCard", Card(MountainId, "Mountain"));

    private static JavaObject Emblem(Guid id, string name)
        => (JavaObject)JavaObject.WithDefaults(XmageGameClasses.EmblemView)
            .SetField("id", XmageCalls.Uuid(id))
            .SetField("name", JavaValue.Text(name))
            .SetField("rules", XmageCalls.ArrayList(Array.Empty<JavaValue>()));

    private static JavaObject CardView(JavaClassDesc cls, Guid id, string name)
        => JavaObject.WithDefaults(cls)
            .SetField("id", XmageCalls.Uuid(id))
            .SetField("expansionSetCode", JavaValue.Text("M19"))
            .SetField("cardNumber", JavaValue.Text("12"))
            .SetField("name", JavaValue.Text(name))
            .SetField("displayName", JavaValue.Text(name))
            .SetField("displayFullName", JavaValue.Text(name))
            .SetField("rules", ListOf(JavaValue.Text($"{name} does something.")))
            .SetField("cardTypes", ListOf(JavaValue.Text("LAND")))
            .SetField("subTypes", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("superTypes", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("targets", JavaValue.Null)
            .SetField("counters", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("power", JavaValue.Text("0"))
            .SetField("toughness", JavaValue.Text("1"))
            .SetField("manaValue", JavaValue.Int(0))
            .SetField("playableStats", PlayableStats());

    private static JavaObject Card(Guid id, string name)
        => (JavaObject)CardView(XmageGameClasses.CardView, id, name)
            .SetField("cardTypes", ListOf(JavaValue.Text("INSTANT")))
            .SetField("manaValue", JavaValue.Int(1))
            .SetField("playableStats", PlayableStats($"Cast {name}"));

    /// <summary>A triggered ability on the stack: the <c>AbilityView</c>, the only card view with a <c>sourceName</c>.</summary>
    private static JavaObject TriggerAbility()
        => (JavaObject)CardView(XmageGameClasses.AbilityView, AbilityId, "Exploit")
            .SetField("sourceName", JavaValue.Text("Goblin Guide"))
            .SetField("isAbility", JavaValue.Bool(true));

    private static JavaObject Counter(string name, int count)
        => JavaObject.WithDefaults(XmageGameClasses.CounterView)
            .SetField("name", JavaValue.Text(name))
            .SetField("count", JavaValue.Int(count));

    private static JavaObject CombatGroup()
        => JavaObject.WithDefaults(XmageGameClasses.CombatGroupView)
            .SetField("defenderId", XmageCalls.Uuid(OpponentId))
            .SetField("defenderName", JavaValue.Text("Opponent"))
            .SetField("attackers", Zone((GoblinId, Permanent(GoblinId, "Goblin Guide", tapped: false))))
            .SetField("blockers", Map(XmageClasses.HashMap))
            .SetField("isBlocked", JavaValue.Bool(false));

    /// <summary>The server's <c>canPlayObjects</c>: object id to its playable abilities, each with the text XMage shows.</summary>
    private static JavaObject PlayableObjects()
        => JavaObject.WithDefaults(XmageGameClasses.PlayableObjectsList)
            .SetField("objects", Map(XmageClasses.HashMap,
                (MountainId, (JavaValue)PlayableStats("Tap: Add {{R}}")),
                (BoltId, PlayableStats("Cast Lightning Bolt"))));

    private static JavaObject PlayableStats(params string[] abilities)
    {
        var cast = abilities.FirstOrDefault(ability => ability.StartsWith("Cast", StringComparison.Ordinal));
        return JavaObject.WithDefaults(XmageGameClasses.PlayableObjectStats)
            .SetField("basicManaAbilities", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("basicPlayAbilities", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("basicCastAbilities", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("other", ListOf(abilities.Select(ability => Record(
                ability == cast ? AbilityId : Guid.Empty, ability.Replace("{{R}}", "{R}"))).ToArray()));
    }

    private static JavaObject Record(Guid id, string description)
        => JavaObject.WithDefaults(XmageGameClasses.PlayableObjectRecord)
            .SetField("id", XmageCalls.Uuid(id))
            .SetField("value", JavaValue.Text(description));

    private static JavaObject Map(JavaClassDesc cls, params (Guid Id, JavaValue Card)[] entries)
    {
        var map = JavaObject.WithDefaults(cls)
            .SetField("loadFactor", JavaValue.Float(0.75f))
            .SetField("threshold", JavaValue.Int(entries.Length == 0 ? 0 : 12));
        var header = new byte[8];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0, 4), 16);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4, 4), entries.Length);
        map.AddCustom(JavaValue.Block(header));
        foreach (var entry in entries)
        {
            map.AddCustom(XmageCalls.Uuid(entry.Id));
            map.AddCustom(entry.Card);
        }

        return map;
    }

    private static JavaObject TextMap(params (string Key, string Value)[] entries)
    {
        var map = JavaObject.WithDefaults(XmageClasses.HashMap)
            .SetField("loadFactor", JavaValue.Float(0.75f))
            .SetField("threshold", JavaValue.Int(entries.Length == 0 ? 0 : 12));
        var header = new byte[8];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0, 4), 16);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4, 4), entries.Length);
        map.AddCustom(JavaValue.Block(header));
        foreach (var entry in entries)
        {
            map.AddCustom(JavaValue.Text(entry.Key));
            map.AddCustom(JavaValue.Text(entry.Value));
        }

        return map;
    }

    /// <summary>The <c>options</c> map, whose values are any serializable - text, a boxed flag, a list of ids.</summary>
    private static JavaObject Options(params (string Key, JavaValue Value)[] entries)
    {
        var map = JavaObject.WithDefaults(XmageClasses.HashMap)
            .SetField("loadFactor", JavaValue.Float(0.75f))
            .SetField("threshold", JavaValue.Int(entries.Length == 0 ? 0 : 12));
        var header = new byte[8];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0, 4), 16);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4, 4), entries.Length);
        map.AddCustom(JavaValue.Block(header));
        foreach (var entry in entries)
        {
            map.AddCustom(JavaValue.Text(entry.Key));
            map.AddCustom(entry.Value);
        }

        return map;
    }

    /// <summary>A <c>java.util.HashSet</c> of UUIDs, the shape of <c>GameClientMessage.targets</c>.</summary>
    private static JavaObject UuidSet(params Guid[] ids)
    {
        var set = JavaObject.WithDefaults(XmageClasses.HashSet);
        var header = new byte[12];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0, 4), 16);
        BinaryPrimitives.WriteSingleBigEndian(header.AsSpan(4, 4), 0.75f);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(8, 4), ids.Length);
        set.AddCustom(JavaValue.Block(header));
        foreach (var id in ids) set.AddCustom(XmageCalls.Uuid(id));
        return set;
    }

    private static JavaObject ListOf(params JavaValue[] items) => XmageCalls.ArrayList(items);

    private static JavaObject ListOf(IEnumerable<JavaValue> items) => XmageCalls.ArrayList(items.ToList());
}
