// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Buffers.Binary;
using TCGEngine.XMage;

namespace TCGEngine.Tests;

/// <summary>
/// A synthesized XMage game: the payloads a real server would push while a match runs.
/// </summary>
/// <remarks>
/// <para>
/// <b>These messages are synthesized from the class definitions, not captured from a server.</b> The
/// captures in <c>tests/fixtures/xmage/2026-12-11-beta/</c> hold a lobby visit and no game - no
/// <c>mage.view.GameView</c>, no <c>mage.view.PlayerView</c>, nothing from <c>mage.choices</c> - so what
/// this file builds agrees with the class contract in <c>XmageGameClasses</c> (checked against the Java
/// sources by <c>XmageJavaSourceContractTests</c>) and with nothing else. The same limit
/// <c>XmageJavaGameDecodeTests</c> states about itself applies to every test that pushes these bytes:
/// it proves the bridge and the readers agree with the source, and a real match capture is what would
/// prove they agree with a server.
/// </para>
/// <para>
/// <b>Why zones are built on <c>java.util.HashMap</c>.</b> Same reason as in
/// <c>XmageJavaGameDecodeTests</c>: a live server sends a zone as <c>mage.view.CardsView</c>, which extends
/// <c>java.util.LinkedHashMap</c> (<c>Mage.Common/src/main/java/mage/view/CardsView.java:25</c>), and this
/// machine cannot state that JDK class's descriptor - no Java to compute the UID the class never declares,
/// no JDK sources in the clone, no <c>LinkedHashMap</c> in the capture. The fixture therefore uses the one
/// map descriptor the capture proves byte for byte (<c>XmageClasses.HashMap</c>); the readers are written
/// against the chain (a Java map, list or array), so a real <c>CardsView</c> decodes the same way. What a
/// real <c>CardsView</c> descriptor is, and where an inherited <c>writeObject</c> payload sits inside it,
/// still needs a live capture.
/// </para>
/// <para>
/// The builders mirror <c>XmageJavaGameDecodeTests</c>' private ones on purpose: that test owns the readers
/// and may change its fixtures with them, and a shared fixture would tie a passing M3a proof to M3b's
/// needs. Where the two differ is said at the method.
/// </para>
/// </remarks>
internal static class XmageGameFixture
{
    internal static readonly Guid MyId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    internal static readonly Guid OpponentId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    internal static readonly Guid GameId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    internal static readonly Guid TableId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    internal static readonly Guid MountainId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    internal static readonly Guid GoblinId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    internal static readonly Guid BoltId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    internal static readonly Guid MountainAbilityId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    internal static readonly Guid BoltAbilityId = Guid.Parse("88888888-8888-8888-8888-888888888888");
    internal static readonly Guid BearId = Guid.Parse("99999999-9999-9999-9999-999999999999");
    internal static readonly Guid SecondBearId = Guid.Parse("99999999-9999-9999-9999-999999999998");

    /// <summary>
    /// A <c>mage.view.GameView</c>: my seat at <paramref name="myLife"/>, an opponent's goblin attacking me,
    /// a Mountain in play and a Lightning Bolt in hand, both offered as playable.
    /// </summary>
    internal static JavaObject TableView(int myLife = 20, int opponentLife = 20, int turn = 3, string step = "PRECOMBAT_MAIN",
        bool myBear = false, JavaObject? battlefield = null, JavaObject? hand = null, JavaObject? playable = null, JavaObject? stack = null,
        bool skipping = false, params (Guid Id, string Name)[] others)
        => JavaObject.WithDefaults(XmageGameClasses.GameView)
            .SetField("turn", JavaValue.Int(turn))
            .SetField("phase", new JavaEnum(XmageGameClasses.TurnPhase, "BEGIN_COMBAT"))
            .SetField("step", new JavaEnum(XmageGameClasses.PhaseStep, step))
            .SetField("myPlayerId", XmageCalls.Uuid(MyId))
            .SetField("activePlayerId", XmageCalls.Uuid(MyId))
            .SetField("activePlayerName", JavaValue.Text("Me"))
            .SetField("priorityPlayerName", JavaValue.Text("Me"))
            .SetField("priorityTime", JavaValue.Int(60))
            .SetField("bufferTime", JavaValue.Int(30))
            .SetField("special", JavaValue.Bool(false))
            .SetField("rollbackTurnsAllowed", JavaValue.Bool(true))
            .SetField("players", ListOf(new JavaValue[]
            {
                Player(MyId, "Me", controlled: true, life: myLife, priority: true, skipping: skipping,
                    battlefield: battlefield ?? (myBear
                        ? Zone((MountainId, Permanent(MountainId, "Mountain", tapped: false)),
                            (BearId, Permanent(BearId, "Grizzly Bears", tapped: false)))
                        : Zone((MountainId, Permanent(MountainId, "Mountain", tapped: false))))),
                Player(OpponentId, "Opponent", controlled: false, life: opponentLife, priority: false,
                    battlefield: Zone((GoblinId, Permanent(GoblinId, "Goblin Guide", tapped: false, controller: "Opponent")))),
            }.Concat(Others(others))))
            .SetField("myHand", hand ?? Zone((BoltId, Card(BoltId, "Lightning Bolt"))))
            .SetField("stack", stack ?? Zone())
            .SetField("myHelperEmblems", Map(XmageClasses.HashMap))
            .SetField("revealed", ListOf(JavaObject.WithDefaults(XmageGameClasses.RevealedView)
                .SetField("name", JavaValue.Text("Revealed cards"))
                .SetField("cards", Zone())))
            .SetField("lookedAt", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("companion", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("combat", ListOf(CombatGroup()))
            .SetField("canPlayObjects", playable ?? PlayableObjects())
            .SetField("opponentHands", Map(XmageClasses.HashMap))
            .SetField("watchedHands", Map(XmageClasses.HashMap));

    /// <summary>Wraps a view, or a view plus a dialog, in the <c>GameClientMessage</c> a push carries.</summary>
    internal static JavaObject Message(Action<JavaObject>? prompt, JavaObject? view = null)
    {
        var message = JavaObject.WithDefaults(XmageGameClasses.GameClientMessage)
            .SetField("gameView", view ?? TableView())
            .SetField("message", JavaValue.Text(string.Empty));
        prompt?.Invoke(message);
        return message;
    }

    /// <summary>
    /// The priority window: a select with no options and no cards (<c>GameImpl.firePriorityEvent</c>, whose sentence
    /// is this one while sorceries may be cast and "Play instants and activated abilities" otherwise).
    /// </summary>
    internal static JavaObject PriorityPrompt(JavaObject? view = null) => Dialog("Play spells and abilities", view);

    /// <summary>
    /// The keep-or-mulligan question, which XMage asks as an ask with its own two button labels and markup in the
    /// sentence (<c>HumanPlayer.chooseMulligan</c>).
    /// </summary>
    internal static JavaObject MulliganPrompt(JavaObject? view = null,
        string sentence = "Mulligan <font color='#FFFF00'>down to 6 cards</font>?") => Message(prompt => prompt
        .SetField("message", JavaValue.Text(sentence))
        .SetField("options", Options(
            ("UI.left.btn.text", (JavaValue)JavaValue.Text("Mulligan")),
            ("UI.right.btn.text", JavaValue.Text("Keep")))), view);

    /// <summary>A target dialog: the goblin in the window, the question XMage asks when a spell is cast.</summary>
    /// <param name="max">
    /// How many targets XMage will take before the dialog is satisfied. The <c>min</c>/<c>max</c> fields of
    /// <c>GameClientMessage</c> are what the reader takes them from
    /// (<c>src/TCGEngine.XMage/XmageGame.cs:857-858</c>), and <c>HumanPlayer.java:780-815</c> counts answered
    /// targets against <c>max</c>: one UUID per object, and the loop ends on a non-UUID answer or when
    /// <c>max</c> is reached.
    /// </param>
    internal static JavaObject TargetPrompt(JavaObject? view = null, int max = 1) => Message(prompt => prompt
        .SetField("cardsView1", Zone(
            (GoblinId, Permanent(GoblinId, "Goblin Guide", tapped: false, controller: "Opponent")),
            (MountainId, Permanent(MountainId, "Mountain", tapped: false))))
        .SetField("flag", JavaValue.Bool(true))
        .SetField("min", JavaValue.Int(1))
        .SetField("max", JavaValue.Int(max))
        .SetField("message", JavaValue.Text("Choose a target for Lightning Bolt"))
        .SetField("options", Options(
            ("queryType", (JavaValue)JavaValue.Text("TARGET")),
            ("possibleTargets", XmageCalls.ArrayList(new List<JavaValue>
            {
                XmageCalls.Uuid(GoblinId),
                XmageCalls.Uuid(MountainId),
            })))), view);

    /// <summary>
    /// Any dialog by its parts: XMage's question, whether it is forced, its bounds, its card windows and its
    /// options map - the fields <c>GameClientMessage</c> carries (<c>XmageGame.ReadMessage</c>).
    /// </summary>
    internal static JavaObject Dialog(string message, JavaObject? view = null, bool required = false, int? min = null,
        int? max = null, JavaObject? cards = null, JavaObject? secondCards = null, params (string Key, JavaValue Value)[] options)
        => Message(prompt =>
        {
            prompt.SetField("message", JavaValue.Text(message));
            prompt.SetField("flag", JavaValue.Bool(required));
            if (min is { } low) prompt.SetField("min", JavaValue.Int(low));
            if (max is { } high) prompt.SetField("max", JavaValue.Int(high));
            if (cards is not null) prompt.SetField("cardsView1", cards);
            if (secondCards is not null) prompt.SetField("cardsView2", secondCards);
            if (options.Length > 0) prompt.SetField("options", Options(options));
        }, view);

    /// <summary>XMage's cleanup discard: a forced target dialog over the hand (<c>HumanPlayer.choose</c> with cards).</summary>
    internal static JavaObject DiscardPrompt(JavaObject? view = null) => Dialog("Select a card to discard",
        view, required: true, min: 1, max: 1, cards: Zone((BoltId, Card(BoltId, "Lightning Bolt"))), secondCards: null,
        ("possibleTargets", XmageCalls.ArrayList(new List<JavaValue> { XmageCalls.Uuid(BoltId) })));

    /// <summary>The declare-attackers select: no card window, the creatures in <c>possibleAttackers</c>.</summary>
    internal static JavaObject AttackersPrompt(JavaObject? view = null, params Guid[] attackers) => Dialog("Select attackers",
        view ?? TableView(myBear: true, step: "DECLARE_ATTACKERS"), required: false, min: null, max: null, cards: null, secondCards: null,
        ("possibleAttackers", Ids(attackers.Length == 0 ? new[] { BearId } : attackers)),
        ("specialButton", JavaValue.Text("All attack")));

    /// <summary>
    /// A dialog that takes objects or players by id: the ids in the message's own <c>targets</c>, a set, and no card
    /// window (<c>GameSessionPlayer.target</c> without cards).
    /// </summary>
    internal static JavaObject ChooseIds(string message, JavaObject? view, params Guid[] ids)
        => Dialog(message, view, required: true).SetField("targets", UuidSet(ids));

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

    private static JavaValue Ids(IEnumerable<Guid> ids)
        => XmageCalls.ArrayList(ids.Select(id => (JavaValue)XmageCalls.Uuid(id)).ToList());

    /// <summary>The declare-blockers select: the creatures in <c>possibleBlockers</c>.</summary>
    internal static JavaObject BlockersPrompt(JavaObject? view = null) => Dialog("Select blockers",
        view ?? TableView(myBear: true, step: "DECLARE_BLOCKERS"), required: false, min: null, max: null, cards: null, secondCards: null,
        ("possibleBlockers", XmageCalls.ArrayList(new List<JavaValue> { XmageCalls.Uuid(BearId) })));

    /// <summary>A combat damage assignment: three damage over two blockers, XMage's defaults 2 and 1.</summary>
    internal static JavaObject MultiAmountPrompt() => Message(prompt => prompt
        .SetField("message", JavaValue.Text("Assign combat damage"))
        .SetField("min", JavaValue.Int(3))
        .SetField("max", JavaValue.Int(3))
        .SetField("messages", ListOf(
            JavaObject.WithDefaults(XmageGameClasses.MultiAmountMessage)
                .SetField("message", JavaValue.Text("Grizzly Bears"))
                .SetField("min", JavaValue.Int(0)).SetField("max", JavaValue.Int(3)).SetField("defaultValue", JavaValue.Int(2)),
            JavaObject.WithDefaults(XmageGameClasses.MultiAmountMessage)
                .SetField("message", JavaValue.Text("Goblin Guide"))
                .SetField("min", JavaValue.Int(0)).SetField("max", JavaValue.Int(3)).SetField("defaultValue", JavaValue.Int(1)))));

    /// <summary>Two piles, each one card.</summary>
    internal static JavaObject PilePrompt() => Dialog("Choose a pile", null, false, null, null,
        Zone((BoltId, Card(BoltId, "Lightning Bolt"))), Zone((MountainId, Permanent(MountainId, "Mountain", tapped: false))));

    /// <summary>An ability dialog, the one prompt whose payload is an <c>AbilityPickerView</c> with no view.</summary>
    internal static JavaObject AbilityPrompt(params (Guid Id, string Label)[] abilities)
    {
        var picker = JavaObject.WithDefaults(XmageGameClasses.AbilityPickerView)
            .SetField("message", JavaValue.Text("Choose an ability to activate"))
            .SetField("choices", Map(XmageClasses.HashMap,
                abilities.Select(ability => (ability.Id, (JavaValue)JavaValue.Text(ability.Label))).ToArray()));
        return picker;
    }

    /// <summary>The <c>END_GAME_INFO</c> payload, with XMage's own three result sentences.</summary>
    internal static JavaObject GameEnd(bool won, params (Guid Id, string Name)[] others) => JavaObject.WithDefaults(XmageGameClasses.GameEndView)
        .SetField("gameInfo", JavaValue.Text(won
            ? "You won the game on turn 7."
            : "You lost the game on turn 7."))
        .SetField("matchInfo", JavaValue.Text(won ? "You won the match!" : "You lost the match!"))
        .SetField("additionalInfo", JavaValue.Text(string.Empty))
        .SetField("won", JavaValue.Bool(won))
        .SetField("wins", JavaValue.Int(won ? 2 : 0))
        .SetField("loses", JavaValue.Int(won ? 0 : 2))
        .SetField("winsNeeded", JavaValue.Int(2))
        .SetField("players", ListOf(new JavaValue[]
        {
            Player(MyId, "Me", controlled: true, life: won ? 3 : 0, priority: false),
            Player(OpponentId, "Opponent", controlled: false, life: won ? 0 : 3, priority: false),
        }.Concat(Others(others))))
        .SetField("clientPlayer", Player(MyId, "Me", controlled: true, life: won ? 3 : 0, priority: false))
        .SetField("matchView", JavaValue.Null);

    /// <summary>The summary after one game of a longer match, with the games each side has won so far.</summary>
    internal static JavaObject GameEndInMatch(int mine, int theirs, int needed, string sentence) => GameEnd(mine > theirs)
        .SetField("matchInfo", JavaValue.Text(sentence))
        .SetField("winsNeeded", JavaValue.Int(needed))
        .SetField("players", ListOf(new JavaValue[]
        {
            Player(MyId, "Me", controlled: true, life: 3, priority: false).SetField("wins", JavaValue.Int(mine)),
            Player(OpponentId, "Opponent", controlled: false, life: 0, priority: false).SetField("wins", JavaValue.Int(theirs)),
        }));

    // ---- the builders, mirroring XmageJavaGameDecodeTests -----------------------------------------

    /// <summary>The seats after the first two, for a table of more than two players.</summary>
    /// <summary>A stack that holds a Lightning Bolt.</summary>
    internal static JavaObject BoltOnTheStack() => Zone((BoltId, Card(BoltId, "Lightning Bolt")));

    /// <summary>Only the Mountain's mana ability is playable.</summary>
    internal static JavaObject OnlyManaPlayable() => PlayableObjects((MountainId, new[] { (Guid.NewGuid(), "{T}: Add {R}.", "basicManaAbilities") }));

    private static IEnumerable<JavaValue> Others(IEnumerable<(Guid Id, string Name)> others)
        => others.Select(other => (JavaValue)Player(other.Id, other.Name, controlled: false, life: 20, priority: false));

    private static JavaObject Player(Guid id, string name, bool controlled, int life, bool priority,
        JavaObject? battlefield = null, bool skipping = false)
        => JavaObject.WithDefaults(XmageGameClasses.PlayerView)
            .SetField("playerId", XmageCalls.Uuid(id))
            .SetField("name", JavaValue.Text(name))
            .SetField("controlled", JavaValue.Bool(controlled))
            .SetField("passedUntilEndOfTurn", JavaValue.Bool(skipping))
            .SetField("isHuman", JavaValue.Bool(true))
            .SetField("life", JavaValue.Int(life))
            .SetField("counters", controlled
                ? ListOf(Counter("poison", 2))
                : XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("wins", JavaValue.Int(0))
            .SetField("winsNeeded", JavaValue.Int(2))
            .SetField("libraryCount", JavaValue.Int(22))
            .SetField("handCount", JavaValue.Int(controlled ? 1 : 5))
            .SetField("isActive", JavaValue.Bool(controlled))
            .SetField("hasPriority", JavaValue.Bool(priority))
            .SetField("timerActive", JavaValue.Bool(true))
            .SetField("hasLeft", JavaValue.Bool(false))
            .SetField("manaPool", JavaObject.WithDefaults(XmageGameClasses.ManaPoolView)
                .SetField("red", JavaValue.Int(controlled ? 1 : 0)))
            .SetField("graveyard", Map(XmageClasses.HashMap))
            .SetField("exile", Map(XmageClasses.HashMap))
            .SetField("sideboard", Map(XmageClasses.HashMap))
            .SetField("helperCards", Map(XmageClasses.HashMap))
            .SetField("battlefield", battlefield ?? Map(XmageClasses.HashMap))
            .SetField("commandList", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("attachments", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("designationNames", controlled ? ListOf(JavaValue.Text("Monarch")) : XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("monarch", JavaValue.Bool(controlled))
            .SetField("initiative", JavaValue.Bool(false))
            .SetField("statesSavedSize", JavaValue.Int(0))
            .SetField("priorityTimeLeftSecs", JavaValue.Int(controlled ? 57 : int.MaxValue))
            .SetField("bufferTimeLeft", JavaValue.Int(30))
            .SetField("userData", XmageCalls.GuestUserData(XmageWireVersion.Newest));

    internal static JavaObject Permanent(Guid id, string name, bool tapped, string controller = "Me")
        => (JavaObject)CardView(XmageGameClasses.PermanentView, id, name)
            .SetField("tapped", JavaValue.Bool(tapped))
            .SetField("phasedIn", JavaValue.Bool(true))
            .SetField("nameController", JavaValue.Text(controller))
            .SetField("manaCostLeftStr", ListOf(JavaValue.Text(name == "Mountain" ? "{R}" : "{1}{R}")))
            .SetField("canAttack", JavaValue.Bool(!tapped && name != "Mountain"))
            .SetField("canBlock", JavaValue.Bool(name == "Goblin Guide"))
            .SetField("cardTypes", ListOf(JavaValue.Text(name == "Mountain" ? "LAND" : "CREATURE")))
            .SetField("subTypes", name == "Mountain"
                ? ListOf(JavaValue.Text("Mountain"))
                : ListOf(JavaValue.Text("Goblin"), JavaValue.Text("Scout")));

    private static JavaObject CardView(JavaClassDesc cls, Guid id, string name)
        => JavaObject.WithDefaults(cls)
            .SetField("id", XmageCalls.Uuid(id))
            .SetField("expansionSetCode", JavaValue.Text("M19"))
            .SetField("cardNumber", JavaValue.Text(name == "Mountain" ? "261" : "129"))
            .SetField("name", JavaValue.Text(name))
            .SetField("displayName", JavaValue.Text(name))
            .SetField("displayFullName", JavaValue.Text(name))
            .SetField("rules", ListOf(JavaValue.Text(name == "Mountain"
                ? "{T}: Add {R}."
                : $"{name} does something.")))
            .SetField("cardTypes", ListOf(JavaValue.Text("LAND")))
            .SetField("subTypes", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("superTypes", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("targets", JavaValue.Null)
            .SetField("counters", XmageCalls.ArrayList(Array.Empty<JavaValue>()))
            .SetField("power", JavaValue.Text(name == "Mountain" ? "0" : "2"))
            .SetField("toughness", JavaValue.Text(name == "Mountain" ? "0" : "2"))
            .SetField("manaValue", JavaValue.Int(0))
            .SetField("playableStats", PlayableStats());

    internal static JavaObject Card(Guid id, string name)
        => (JavaObject)CardView(XmageGameClasses.CardView, id, name)
            .SetField("cardTypes", ListOf(JavaValue.Text("INSTANT")))
            .SetField("manaCostLeftStr", ListOf(JavaValue.Text("{X}{R}")))
            .SetField("manaValue", JavaValue.Int(1))
            .SetField("playableStats", PlayableStats((BoltAbilityId, $"Cast {name}", "basicCastAbilities")));

    private static JavaObject Counter(string name, int count)
        => JavaObject.WithDefaults(XmageGameClasses.CounterView)
            .SetField("name", JavaValue.Text(name))
            .SetField("count", JavaValue.Int(count));

    private static JavaObject CombatGroup()
        => JavaObject.WithDefaults(XmageGameClasses.CombatGroupView)
            .SetField("defenderId", XmageCalls.Uuid(MyId))
            .SetField("defenderName", JavaValue.Text("Me"))
            .SetField("attackers", Zone((GoblinId, Permanent(GoblinId, "Goblin Guide", tapped: false, controller: "Opponent"))))
            .SetField("blockers", Map(XmageClasses.HashMap))
            .SetField("isBlocked", JavaValue.Bool(false));

    /// <summary>What the server says this player may act on: the Mountain's tap ability and the Bolt's cast.</summary>
    private static JavaObject PlayableObjects() => PlayableObjects(
        (MountainId, new[] { (MountainAbilityId, "{T}: Add {R}.", "basicManaAbilities") }),
        (BoltId, new[] { (BoltAbilityId, "Cast Lightning Bolt", "basicCastAbilities") }));

    /// <summary>
    /// A <c>canPlayObjects</c> of one's own: per object its abilities, each with its text and the list of
    /// <c>PlayableObjectStats</c> the server sorts it into (<c>basicManaAbilities</c>, <c>basicPlayAbilities</c>,
    /// <c>basicCastAbilities</c>, <c>other</c>).
    /// </summary>
    internal static JavaObject PlayableObjects(params (Guid Object, (Guid Id, string Text, string List)[] Abilities)[] objects)
        => JavaObject.WithDefaults(XmageGameClasses.PlayableObjectsList)
            .SetField("objects", Map(XmageClasses.HashMap,
                objects.Select(entry => (entry.Object, (JavaValue)PlayableStats(entry.Abilities))).ToArray()));

    private static JavaObject PlayableStats(params (Guid Id, string Text, string List)[] abilities)
    {
        var stats = JavaObject.WithDefaults(XmageGameClasses.PlayableObjectStats);
        foreach (var list in new[] { "basicManaAbilities", "basicPlayAbilities", "basicCastAbilities", "other" })
            stats.SetField(list, ListOf(abilities.Where(ability => ability.List == list)
                .Select(ability => (JavaValue)Record(ability.Id, ability.Text))));
        return stats;
    }

    private static JavaObject Record(Guid id, string description)
        => JavaObject.WithDefaults(XmageGameClasses.PlayableObjectRecord)
            .SetField("id", XmageCalls.Uuid(id))
            .SetField("value", JavaValue.Text(description));

    /// <summary>A zone: <c>java.util.HashMap</c> standing in for a <c>mage.view.CardsView</c>.</summary>
    internal static JavaObject Zone(params (Guid Id, JavaObject Card)[] cards)
    {
        var map = JavaObject.WithDefaults(XmageClasses.HashMap)
            .SetField("loadFactor", JavaValue.Float(0.75f))
            .SetField("threshold", JavaValue.Int(cards.Length == 0 ? 0 : 12));
        var header = new byte[8];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0, 4), 16);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4, 4), cards.Length);
        map.AddCustom(JavaValue.Block(header));
        foreach (var card in cards)
        {
            map.AddCustom(XmageCalls.Uuid(card.Id));
            map.AddCustom(card.Card);
        }

        return map;
    }

    private static JavaObject Map(JavaClassDesc cls, params (Guid Id, JavaValue Value)[] entries)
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
            map.AddCustom(entry.Value);
        }

        return map;
    }

    /// <summary>The <c>options</c> map of a <c>GameClientMessage</c>, whose values are any serializable.</summary>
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

    internal static JavaObject ListOf(params JavaValue[] items) => XmageCalls.ArrayList(items.ToList());

    private static JavaObject ListOf(IEnumerable<JavaValue> items) => XmageCalls.ArrayList(items.ToList());
}
