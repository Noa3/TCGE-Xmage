// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>When a planar ability triggers (CR 311.7, 312.5, 901.8, 901.11).</summary>
internal enum PlanarTrigger
{
    /// <summary>"When you planeswalk to ~" (CR 901.11).</summary>
    PlaneswalkTo,

    /// <summary>"When you encounter ~" (CR 312.5).</summary>
    Encounter,

    /// <summary>"At the beginning of your upkeep".</summary>
    Upkeep,

    /// <summary>"At the beginning of your draw step".</summary>
    DrawStep,

    /// <summary>"At the beginning of your end step".</summary>
    EndStep,

    /// <summary>"Whenever chaos ensues" (CR 311.7).</summary>
    Chaos,

    /// <summary>The source-less planeswalking ability (CR 901.8).</summary>
    Planeswalking,

    /// <summary>"When you planeswalk away from ~" (CR 901.11b): the card turned face down, or that left the game.</summary>
    PlaneswalkAway,

    /// <summary>"Whenever you roll the planar die" (CR 901.9d).</summary>
    Roll,
}

/// <summary>
/// How one planar ability applies when the planar controller's team shares its turns (CR 901.12c: "any ability of
/// that plane or phenomenon that refers to 'you' applies to both members of the planar controller's team").
/// </summary>
/// <remarks>
/// <para>
/// The rule says what "you" means, not how an instruction that names "you" is carried out for two players, and the
/// Comprehensive Rules give no example. The reading run here (<see cref="EachMember"/>): "you" in a trigger
/// condition is the team (its step, its planeswalk), and an instruction that a single player carries out for
/// themselves - an English imperative is addressed to "you" (CR 608.2c: "apply the rules of English to the text") -
/// is carried out by each member of the team: choices first, in seat order, then the actions (CR 805.6, 805.6a).
/// </para>
/// <para>
/// An ability for which the readings still disagree is <see cref="Refused"/>: an intervening "if" about "your" hand
/// (one member's or both?), a "you may" about one shared target, an instruction that changes the plane itself once
/// per member, or one that counts "you control" while each member acts. A card with such an ability is not dealt or
/// accepted when teams share their turns.
/// </para>
/// </remarks>
internal enum PlanarTeamUse
{
    /// <summary>Not exact with a team; the card is refused where teams share their turns.</summary>
    Refused,

    /// <summary>No "you" in the ability (or no source, like the planeswalking ability): it resolves once.</summary>
    Once,

    /// <summary>Each instruction is one a player carries out for themselves; each member of the team carries it out.</summary>
    EachMember,
}

/// <summary>
/// One printed triggered ability of a plane or phenomenon, or the inherent planeswalking ability (CR 901.8).
/// </summary>
/// <remarks>
/// A rule ability like <see cref="UndercityRules.RoomAbility"/>: never part of a card definition, so the
/// battlefield trigger machinery cannot collect it. <see cref="MagicRules"/> queues it when its event happens
/// and puts it on the stack with the targets its controller chooses (CR 603.3d).
/// </remarks>
internal sealed class PlanarAbility : ICardAbility
{
    internal PlanarAbility(string card, PlanarTrigger trigger, string text, ITargetSpec[] targets, params IEffect[] effects)
    {
        Card = card;
        Trigger = trigger;
        Text = text;
        Targets = targets;
        Effects = effects;
    }

    /// <summary>The printed card's English name; empty for the planeswalking ability.</summary>
    internal string Card { get; }

    internal PlanarTrigger Trigger { get; }

    /// <summary>CR 603.4: an intervening "if" checked when the event happens and again on resolution.</summary>
    internal Func<MatchState, PlayerId, bool>? Condition { get; init; }

    /// <summary>
    /// How the ability applies when the planar controller's team shares its turns (CR 901.12c). Unset means
    /// <see cref="PlanarTeamUse.Refused"/>, so an ability nobody classified is never played with a team.
    /// </summary>
    internal PlanarTeamUse Team { get; init; } = PlanarTeamUse.Refused;

    public string Id => PlanechaseRules.AbilityPrefix + (Card.Length == 0 ? "planeswalking" : Card + ":" + Trigger.ToString().ToLowerInvariant());
    public string Name => Card.Length == 0 ? "Planeswalking ability" : Card;
    public string Text { get; }
    public IReadOnlyList<ICost> Costs => [];
    public IReadOnlyList<ITargetSpec> Targets { get; }
    public IReadOnlyList<IEffect> Effects { get; }
}

/// <summary>
/// The Planechase casual variant's data (CR 901): the plane and phenomenon cards the rules run, their printed
/// abilities, and the static abilities that change other objects (CR 311.4, 901.7).
/// </summary>
/// <remarks>
/// <para>
/// Every implemented card is listed in <see cref="PlanechaseImplementation.Names"/> and nowhere else; the
/// abilities below are written from the card's Oracle text in <see cref="PlanechaseCatalogue"/>, and
/// <see cref="TextMatchesCatalogue"/> proves each printed sentence is the one the catalogue holds.
/// </para>
/// <para>
/// "You" in a plane's ability is its controller, the planar controller (CR 311.5, 901.6), which is how every
/// queued ability gets its controller.
/// </para>
/// </remarks>
internal static partial class PlanechaseRules
{
    internal const string AbilityPrefix = "magic.planechase:";

    /// <summary>The step name of a waiting planar trigger in its controller's delayed list.</summary>
    internal const string Waiting = AbilityPrefix + "waiting";

    /// <summary>Decision keys: a target chosen when a planar trigger is put on the stack (CR 603.3d).</summary>
    internal const string TargetQuestion = AbilityPrefix + "target:";

    /// <summary>Decision keys: a choice a resolving planar ability asks ("you may").</summary>
    internal const string ChoiceQuestion = AbilityPrefix + "choice:";

    /// <summary>Decision keys: how to pay the planar die's mana cost (CR 901.9).</summary>
    internal const string PaymentQuestion = AbilityPrefix + "pay:";

    /// <summary>Public player resource: 1 on the planar controller (CR 311.5, 901.6).</summary>
    internal const string ControllerKey = PlanechaseRolls.ControllerKey;

    /// <summary>Public player resource: times this player rolled the planar die as a special action this turn.</summary>
    internal const string RollsKey = PlanechaseRolls.RollsKey;

    /// <summary>Public player resource: the turn <see cref="RollsKey"/> counts.</summary>
    internal const string RollTurnKey = PlanechaseRolls.RollTurnKey;

    /// <summary>The counter Naar Isle puts on itself.</summary>
    internal const string FlameCounter = "flame";

    /// <summary>Plane and phenomenon definition ids: <c>planechase:&lt;English name&gt;</c>.</summary>
    internal const string DefinitionPrefix = "planechase:";

    internal const string PlaneType = "Plane";
    internal const string PhenomenonType = "Phenomenon";

    internal const string Krosa = "Krosa";
    internal const string MegafloraJungle = "Megaflora Jungle";
    internal const string TheHippodrome = "The Hippodrome";
    internal const string TheZephyrMaze = "The Zephyr Maze";
    internal const string Gavony = "Gavony";
    internal const string Tazeem = "Tazeem";
    internal const string Panopticon = "Panopticon";
    internal const string LetheLake = "Lethe Lake";
    internal const string NaarIsle = "Naar Isle";
    internal const string UnitHeadquarters = "UNIT Headquarters";
    internal const string SpectroxMines = "Spectrox Mines";
    internal const string AcademyAtTolariaWest = "Academy at Tolaria West";
    internal const string TheFourthSphere = "The Fourth Sphere";
    internal const string MutualEpiphany = "Mutual Epiphany";
    internal const string PlanewideDisaster = "Planewide Disaster";

    // ------------------------------------------------------------------ tokens

    internal static readonly TokenDefinitionSpec Butterfly = new(1, 1, ["green"], [MagicCardTypes.Creature, "Insect"], "Butterfly")
        { Keywords = [MagicKeywords.Flying] };

    internal static readonly TokenDefinitionSpec HumanRogue = new(2, 2, ["black"], [MagicCardTypes.Creature, "Human", "Rogue"], "Human Rogue")
        { UseDefaultCreatureName = true };

    internal static readonly TokenDefinitionSpec Soldier = new(1, 1, ["white"], [MagicCardTypes.Creature, "Soldier"], "Soldier")
        { UseDefaultCreatureName = true };

    internal static readonly TokenDefinitionSpec Zombie = new(2, 2, ["black"], [MagicCardTypes.Creature, "Zombie"], "Zombie")
        { UseDefaultCreatureName = true };

    // ------------------------------------------------------------------ abilities

    /// <summary>CR 901.8: "Whenever you roll the Planeswalker symbol on the planar die, planeswalk."</summary>
    /// <remarks>It has no source, so CR 901.12c does not reach it: only its controller planeswalks, and only as the planar controller (CR 701.31a).</remarks>
    internal static readonly PlanarAbility Planeswalking = new(string.Empty, PlanarTrigger.Planeswalking,
        "Whenever you roll the Planeswalker symbol on the planar die, planeswalk.", [], new PlaneswalkEffect()) { Team = PlanarTeamUse.Once };

    private static TargetSpec TargetCreature() => new("target creature", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));

    private static readonly PlanarAbility[] Original =
    [
        // Team: refused - "if you have no cards in hand" can be one member's hand or the whole team's.
        new(AcademyAtTolariaWest, PlanarTrigger.EndStep,
            "At the beginning of your end step, if you have no cards in hand, draw seven cards.", [], new EmptyHandDrawEffect(7))
            { Condition = HandIsEmpty },
        new(AcademyAtTolariaWest, PlanarTrigger.Chaos, "Whenever chaos ensues, discard your hand.", [], new DiscardHandEffect())
            { Team = PlanarTeamUse.EachMember },

        new(Gavony, PlanarTrigger.Chaos, "Whenever chaos ensues, creatures you control gain indestructible until end of turn.", [],
            new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.ControlledCreatures, 0, MagicKeywords.Indestructible))
            { Team = PlanarTeamUse.EachMember },

        new(Krosa, PlanarTrigger.Chaos, "Whenever chaos ensues, you may add {W}{U}{B}{R}{G}.", [], new MayAddFiveColorsEffect())
            { Team = PlanarTeamUse.EachMember },

        new(LetheLake, PlanarTrigger.Upkeep, "At the beginning of your upkeep, mill ten cards.", [], new MillSelfEffect(10))
            { Team = PlanarTeamUse.EachMember },
        new(LetheLake, PlanarTrigger.Chaos, "Whenever chaos ensues, target player mills ten cards.", [new PlayerTargetSpec()],
            new PlayersMillEffect(10, PlayersMillEffect.Target)) { Team = PlanarTeamUse.Once },

        new(MegafloraJungle, PlanarTrigger.Chaos,
            "Whenever chaos ensues, create a 1/1 green Insect creature token with flying named Butterfly.", [],
            new CreateTokenEffect(Butterfly.DefinitionId)) { Team = PlanarTeamUse.EachMember },

        // Team: refused - "put a flame counter on Naar Isle" once or once per member changes the damage.
        new(NaarIsle, PlanarTrigger.Upkeep,
            "At the beginning of your upkeep, put a flame counter on Naar Isle, then Naar Isle deals damage to you equal to the number of flame counters on it.",
            [], new FlameCounterEffect()),
        new(NaarIsle, PlanarTrigger.Chaos, "Whenever chaos ensues, Naar Isle deals 3 damage to target player or planeswalker.",
            [new DamageTargetSpec { PlaneswalkersOnly = true }], new DamageTargetEffect(3, sourceName: NaarIsle)) { Team = PlanarTeamUse.Once },

        new(Panopticon, PlanarTrigger.PlaneswalkTo, "When you planeswalk to Panopticon, draw a card.", [], new DrawCardsEffect(1))
            { Team = PlanarTeamUse.EachMember },
        new(Panopticon, PlanarTrigger.DrawStep, "At the beginning of your draw step, draw an additional card.", [], new DrawCardsEffect(1))
            { Team = PlanarTeamUse.EachMember },
        new(Panopticon, PlanarTrigger.Chaos, "Whenever chaos ensues, draw a card.", [], new DrawCardsEffect(1))
            { Team = PlanarTeamUse.EachMember },

        new(SpectroxMines, PlanarTrigger.PlaneswalkTo,
            "When you planeswalk to Spectrox Mines and at the beginning of your upkeep, you lose 3 life and create a Treasure token.", [],
            new LoseLifeYouEffect(3), new CreateTokenEffect(TreasureSpellRecipe.Treasure.DefinitionId)) { Team = PlanarTeamUse.EachMember },
        new(SpectroxMines, PlanarTrigger.Upkeep,
            "When you planeswalk to Spectrox Mines and at the beginning of your upkeep, you lose 3 life and create a Treasure token.", [],
            new LoseLifeYouEffect(3), new CreateTokenEffect(TreasureSpellRecipe.Treasure.DefinitionId)) { Team = PlanarTeamUse.EachMember },
        new(SpectroxMines, PlanarTrigger.Chaos, "Whenever chaos ensues, create a Food token and a 2/2 black Human Rogue creature token.", [],
            new CreateTokenEffect(FoodTokenRecipe.Token.DefinitionId), new CreateTokenEffect(HumanRogue.DefinitionId))
            { Team = PlanarTeamUse.EachMember },

        // Team: refused - each member drawing "for each land you control" counts their own lands or the team's.
        new(Tazeem, PlanarTrigger.Chaos, "Whenever chaos ensues, draw a card for each land you control.", [], new DrawPerLandEffect()),

        // Team: refused - "you may destroy target creature": one shared target, one or two members deciding.
        new(TheHippodrome, PlanarTrigger.Chaos, "Whenever chaos ensues, you may destroy target creature if its power is 0 or less.",
            [TargetCreature()], new MayDestroyPowerlessEffect()),

        new(TheFourthSphere, PlanarTrigger.Upkeep, "At the beginning of your upkeep, sacrifice a nonblack creature.", [],
            new SacrificeNonblackEffect()) { Team = PlanarTeamUse.EachMember },
        new(TheFourthSphere, PlanarTrigger.Chaos, "Whenever chaos ensues, create a 2/2 black Zombie creature token.", [],
            new CreateTokenEffect(Zombie.DefinitionId)) { Team = PlanarTeamUse.EachMember },

        new(TheZephyrMaze, PlanarTrigger.Chaos, "Whenever chaos ensues, target creature gains flying until end of turn.",
            [TargetCreature()], new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Flying))
            { Team = PlanarTeamUse.Once },

        new(UnitHeadquarters, PlanarTrigger.PlaneswalkTo,
            "When you planeswalk to UNIT Headquarters and at the beginning of your upkeep, create a tapped 1/1 white Soldier creature token.", [],
            new CreateTokenEffect(Soldier.DefinitionId, 1, tapped: true)) { Team = PlanarTeamUse.EachMember },
        new(UnitHeadquarters, PlanarTrigger.Upkeep,
            "When you planeswalk to UNIT Headquarters and at the beginning of your upkeep, create a tapped 1/1 white Soldier creature token.", [],
            new CreateTokenEffect(Soldier.DefinitionId, 1, tapped: true)) { Team = PlanarTeamUse.EachMember },
        new(UnitHeadquarters, PlanarTrigger.Chaos, "Whenever chaos ensues, put a +1/+1 counter on each creature you control.", [],
            new CountersOnYourCreaturesEffect()) { Team = PlanarTeamUse.EachMember },

        new(MutualEpiphany, PlanarTrigger.Encounter,
            "When you encounter Mutual Epiphany, each player draws four cards. (Then planeswalk away from this phenomenon.)", [],
            new DrawEachPlayerEffect(4)) { Team = PlanarTeamUse.Once },
        new(PlanewideDisaster, PlanarTrigger.Encounter,
            "When you encounter Planewide Disaster, destroy all creatures. (Then planeswalk away from this phenomenon.)", [],
            new SweepCreaturesEffect(BoardSweepMode.Destroy)) { Team = PlanarTeamUse.Once },
    ];

    /// <summary>Every implemented ability: the first fifteen cards and the ones added since (<see cref="Added"/>).</summary>
    /// <remarks>
    /// Built on first use: <see cref="Added"/> is a static field of another file of this partial class, and the order in
    /// which static fields of different files are initialized is not defined.
    /// </remarks>
    private static PlanarAbility[] All => _all ??= [.. Original, .. Added];

    private static PlanarAbility[]? _all;

    /// <summary>Every printed triggered ability of a card, in printed order.</summary>
    internal static IEnumerable<PlanarAbility> AbilitiesOf(string card, PlanarTrigger trigger) =>
        All.Where(ability => ability.Card == card && ability.Trigger == trigger);

    internal static IReadOnlyList<PlanarAbility> AllAbilities => All;

    /// <summary>
    /// The printed static abilities the rules run, verbatim per card (CR 311.4): <see cref="StatBonus"/>,
    /// <see cref="GrantsKeyword"/>, <see cref="CreaturesCantBlock"/> and <see cref="NoMaximumHandSize"/> implement exactly
    /// these sentences.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string[]> StaticTexts = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [Krosa] = ["All creatures get +2/+2."],
        [MegafloraJungle] = ["Each creature with mana value 2 or less gets +2/+2."],
        [TheHippodrome] = ["All creatures get -5/-0."],
        [TheZephyrMaze] = ["Creatures with flying get +2/+0.", "Creatures without flying get -2/-0."],
        [Gavony] = ["All creatures have vigilance."],
        [Tazeem] = ["Creatures can't block."],
        [StairsToInfinity] = ["Players have no maximum hand size."],
    };

    /// <summary>The stack entry's ability, rebuilt from its id and printed text (snapshots, CR 113.7a).</summary>
    internal static ICardAbility? Parse(string id, string text) =>
        id == Planeswalking.Id && text == Planeswalking.Text ? Planeswalking
            : All.FirstOrDefault(ability => ability.Id == id && ability.Text == text);

    internal static PlanarAbility? Find(string id) =>
        id == Planeswalking.Id ? Planeswalking : All.FirstOrDefault(ability => ability.Id == id);

    internal static bool IsQuestion(DecisionRequest request) =>
        request.AbilityId?.StartsWith(AbilityPrefix, StringComparison.Ordinal) == true;

    /// <summary>
    /// The sentences an ability prints, compared against the catalogue's Oracle text: an ability written here
    /// that the card does not print verbatim is a test failure, never a shipped approximation.
    /// </summary>
    internal static bool TextMatchesCatalogue(PlanarAbility ability) =>
        PlanechaseCatalogue.Find(ability.Card) is { } card
        && card.OracleText.Split('\n').Contains(ability.Text, StringComparer.Ordinal);

    // ------------------------------------------------------------------ definitions

    internal static string DefinitionIdOf(string name) => DefinitionPrefix + name;

    internal static bool IsPlanar(CardInstance card) => card.DefinitionId.StartsWith(DefinitionPrefix, StringComparison.Ordinal);

    internal static string NameOf(CardInstance card) => card.DefinitionId[DefinitionPrefix.Length..];

    internal static bool IsPhenomenon(string name) => PlanechaseCatalogue.Find(name)?.IsPhenomenon == true;

    /// <summary>
    /// The definitions of every implemented card and the tokens their abilities create, registered like runtime
    /// tokens: present in a match's card registry, never offered by deck lookup or a catalogue search.
    /// </summary>
    internal static void RegisterCards(MagicCardPool pool)
    {
        foreach (var name in PlanechaseImplementation.Names)
            pool.RegisterRuntimeToken(DefinitionOf(PlanechaseCatalogue.Find(name)
                ?? throw new InvalidOperationException($"Implemented plane {name} is not in the Planechase catalogue.")));
        pool.RegisterRuntimeToken(TokenRegistry.DefinitionOf(Butterfly));
        pool.RegisterRuntimeToken(TokenRegistry.DefinitionOf(HumanRogue));
        pool.RegisterRuntimeToken(TokenRegistry.DefinitionOf(Soldier));
        pool.RegisterRuntimeToken(TokenRegistry.DefinitionOf(Zombie));
        pool.RegisterRuntimeToken(TokenRegistry.DefinitionOf(TreasureSpellRecipe.Treasure));
        pool.RegisterRuntimeToken(TokenRegistry.DefinitionOf(FoodTokenRecipe.Token));
        pool.RegisterRuntimeToken(TokenRegistry.DefinitionOf(Sliver));
    }

    internal static CardDefinition DefinitionOf(PlanechaseCard card) => new()
    {
        Id = DefinitionIdOf(card.Name),
        Name = card.Name,
        OracleText = card.OracleText,
        // CR 205.3n: the planar type is one subtype, whatever its number of words.
        Types = card.IsPhenomenon ? [PhenomenonType] : [PlaneType, card.PlanarType],
        SetCode = card.Set,
        CollectorNumber = card.CollectorNumber,
        PrintedManaCost = string.Empty,
        Extra = new Dictionary<string, System.Text.Json.JsonElement>(StringComparer.Ordinal)
        {
            ["planechase"] = System.Text.Json.JsonSerializer.SerializeToElement(card.Kind),
            ["typeLine"] = System.Text.Json.JsonSerializer.SerializeToElement(card.TypeLine),
        },
    };

    // ------------------------------------------------------------------ face-up cards

    /// <summary>Every face-up plane and phenomenon: the planar cards in a command zone (CR 901.4).</summary>
    internal static IEnumerable<CardInstance> FaceUp(MatchState state)
    {
        foreach (var player in state.Players)
        {
            if (!state.TryGetZone(ZoneId.Of(ZoneKind.CommandZone, player.Id), out var zone)) continue;
            foreach (var id in zone.Order)
                if (state.Cards.TryGet(id) is { } card && IsPlanar(card))
                    yield return card;
        }
    }

    private static bool IsFaceUp(MatchState state, string name)
    {
        foreach (var card in FaceUp(state))
            if (NameOf(card) == name) return true;
        return false;
    }

    // ------------------------------------------------------------------ planar controller

    /// <summary>The planar controller (CR 311.5, 901.6), or <see cref="PlayerId.None"/> before the starting plane.</summary>
    internal static PlayerId PlanarController(MatchState state)
    {
        foreach (var player in state.Players)
            if (player.Resources[ControllerKey] == 1 && !player.HasLost) return player.Id;
        return PlayerId.None;
    }

    internal static bool HasStarted(MatchState state) => state.Players.Any(player => player.Resources[ControllerKey] == 1);

    internal static void SetPlanarController(MatchState state, PlayerId holder, IEffectRuntime runtime)
    {
        foreach (var player in state.Players)
        {
            var value = player.Id == holder ? 1 : 0;
            var old = player.Resources[ControllerKey];
            if (old == value) continue;
            player.Resources.Set(ControllerKey, value);
            runtime.Emit(new ResourceChangedEvent(player.Id, ControllerKey, old, value));
        }
    }

    // ------------------------------------------------------------------ static abilities (CR 311.4)

    /// <summary>Layer 7c power/toughness changes of the face-up planes.</summary>
    internal static int StatBonus(MatchState state, CardInstanceId creature, bool toughness)
    {
        var bonus = 0;
        CardInstance? card = null;
        foreach (var plane in FaceUp(state))
        {
            if (card is null)
            {
                card = state.Cards.TryGet(creature);
                if (card is not { Zone.Kind: ZoneKind.Battlefield } || !MagicRules.HasCurrentType(state, creature, MagicCardTypes.Creature))
                    return 0;
            }
            switch (NameOf(plane))
            {
                case Krosa: // "All creatures get +2/+2."
                    bonus += 2;
                    break;
                case MegafloraJungle: // "Each creature with mana value 2 or less gets +2/+2."
                    if (MagicPermanentManaValue.Of(state, card) <= 2) bonus += 2;
                    break;
                case TheHippodrome: // "All creatures get -5/-0."
                    if (!toughness) bonus -= 5;
                    break;
                case TheZephyrMaze: // "Creatures with flying get +2/+0. Creatures without flying get -2/-0."
                    if (!toughness) bonus += MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Flying) ? 2 : -2;
                    break;
            }
        }
        return bonus;
    }

    /// <summary>Gavony: "All creatures have vigilance."</summary>
    internal static bool GrantsKeyword(MatchState state, CardInstance recipient, string keyword) =>
        string.Equals(keyword, MagicKeywords.Vigilance, StringComparison.OrdinalIgnoreCase)
        && recipient.Zone.Kind == ZoneKind.Battlefield && IsFaceUp(state, Gavony)
        && MagicRules.HasCurrentType(state, recipient.Id, MagicCardTypes.Creature);

    /// <summary>Tazeem: "Creatures can't block."</summary>
    internal static bool CreaturesCantBlock(MatchState state) => IsFaceUp(state, Tazeem);

    // ------------------------------------------------------------------ conditions

    private static bool HandIsEmpty(MatchState state, PlayerId player) =>
        state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.Count == 0;

    // ------------------------------------------------------------------ effects

    /// <summary>CR 701.31: the planeswalking ability's instruction; only the planar controller planeswalks (701.31a).</summary>
    internal sealed class PlaneswalkEffect : EffectComponent
    {
        public override string Id => AbilityPrefix + "planeswalk";
        public override string Describe() => "planeswalk";

        public override void Resolve(EffectContext ctx) => MagicRules.ResolvePlaneswalking(ctx);
    }

    /// <summary>Academy at Tolaria West: the intervening "if" is checked again on resolution (CR 603.4).</summary>
    private sealed class EmptyHandDrawEffect(int count) : EffectComponent
    {
        public override string Id => AbilityPrefix + "empty-hand-draw:" + count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        public override string Describe() => "if you have no cards in hand, draw seven cards";

        public override void Resolve(EffectContext ctx)
        {
            if (!HandIsEmpty(ctx.State, ctx.Controller))
            {
                ctx.Runtime.Log($"{ctx.State.Player(ctx.Controller).DisplayName} has cards in hand, so Academy at Tolaria West does nothing.");
                return;
            }
            ctx.Runtime.DrawCard(ctx.Controller, count);
        }
    }

    /// <summary>"discard your hand": every card in it at once (CR 701.9).</summary>
    internal sealed class DiscardHandEffect : EffectComponent
    {
        public override string Id => AbilityPrefix + "discard-hand";
        public override string Describe() => "discard your hand";

        public override void Resolve(EffectContext ctx)
        {
            var hand = ctx.State.Zone(ZoneId.Of(ZoneKind.Hand, ctx.Controller)).Order.ToArray();
            if (hand.Length > 0) ctx.Runtime.DiscardCardsTogether(hand);
        }
    }

    /// <summary>Spectrox Mines: "you lose 3 life" (CR 119.3, not damage).</summary>
    private sealed class LoseLifeYouEffect(int amount) : EffectComponent
    {
        public override string Id => AbilityPrefix + "lose-life:" + amount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        public override string Describe() => "you lose life";
        public override void Resolve(EffectContext ctx) => ctx.Runtime.LoseLife(ctx.Controller, amount);
    }

    /// <summary>Tazeem: the number of lands is counted as the ability resolves (CR 608.2h).</summary>
    private sealed class DrawPerLandEffect : EffectComponent
    {
        public override string Id => AbilityPrefix + "draw-per-land";
        public override string Describe() => "draw a card for each land you control";

        public override void Resolve(EffectContext ctx)
        {
            var lands = ctx.State.Battlefields.Count(card => card.Controller == ctx.Controller
                && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Land));
            if (lands > 0) ctx.Runtime.DrawCard(ctx.Controller, lands);
        }
    }

    /// <summary>UNIT Headquarters: the creatures are those its controller controls as it resolves.</summary>
    private sealed class CountersOnYourCreaturesEffect : EffectComponent
    {
        public override string Id => AbilityPrefix + "counters-on-your-creatures";
        public override string Describe() => "put a +1/+1 counter on each creature you control";

        public override void Resolve(EffectContext ctx)
        {
            var creatures = ctx.State.Battlefields.Where(card => card.Controller == ctx.Controller
                && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature)).Select(card => card.Id).ToArray();
            foreach (var creature in creatures) ctx.Runtime.AddCounter(creature, MagicCounters.PlusOnePlusOne, 1);
        }
    }

    /// <summary>
    /// Naar Isle's upkeep ability: the counter goes on the face-up Naar Isle that is this ability's source; the
    /// damage reads its counters then, or the count it last had when it stopped being that object (CR 113.7a).
    /// </summary>
    internal sealed class FlameCounterEffect : EffectComponent
    {
        internal const string LastKnownPrefix = "flame:";
        public override string Id => AbilityPrefix + "flame";
        public override string Describe() => "put a flame counter on Naar Isle, then it deals damage to you equal to its flame counters";

        public override void Resolve(EffectContext ctx)
        {
            var source = ctx.State.Cards.TryGet(ctx.Resolution.Source);
            int flames;
            if (source is { Zone.Kind: ZoneKind.CommandZone } && IsPlanar(source))
            {
                ctx.Runtime.AddCounter(source.Id, FlameCounter, 1);
                flames = source.Counters.Where(counter => counter.Type == FlameCounter).Sum(counter => counter.Amount);
            }
            else
            {
                flames = ctx.Resolution.ChosenModes.Where(mode => mode.StartsWith(LastKnownPrefix, StringComparison.Ordinal))
                    .Select(mode => int.Parse(mode[LastKnownPrefix.Length..], System.Globalization.CultureInfo.InvariantCulture)).FirstOrDefault();
            }
            if (flames <= 0 || ctx.State.Player(ctx.Controller).HasLost) return;
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, ctx.Controller, flames));
        }
    }

    /// <summary>
    /// Krosa: "you may add {W}{U}{B}{R}{G}". A triggered ability that adds mana is not a mana ability (CR 605.1b),
    /// so it uses the stack, and "may" is the controller's choice on resolution - with a team, each member's choice
    /// about their own mana pool (CR 901.12c, 810.5).
    /// </summary>
    internal sealed class MayAddFiveColorsEffect : EffectComponent, ITeamChoice
    {
        public override string Id => AbilityPrefix + "may-add-wubrg";
        public override string Describe() => "you may add {W}{U}{B}{R}{G}";

        public override void Resolve(EffectContext ctx) => Ask(ctx, Question(ctx.Runtime.NewDecisionId(), ctx.Controller, ctx.Resolution));

        internal static DecisionRequest Question(DecisionId id, PlayerId player, AbilityResolution resolution) =>
            new DecisionRequest(id, player, DecisionKind.ChooseOne, "Do you want to add {W}{U}{B}{R}{G}?",
                [new DecisionOption("yes", "Add {W}{U}{B}{R}{G}."), new DecisionOption("no", "Do not add mana.")],
                abilityId: ChoiceQuestion + resolution.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));

        internal static void Apply(EffectContext ctx, bool yes)
        {
            if (!yes) return;
            foreach (var color in new[] { MagicColors.White, MagicColors.Blue, MagicColors.Black, MagicColors.Red, MagicColors.Green })
                MagicMana.Add(ctx.State, ctx.Controller, color, 1, ctx.Runtime);
        }

        public DecisionRequest? TeamQuestion(MatchState state, DecisionId id, PlayerId member, AbilityResolution resolution) =>
            Question(id, member, resolution);

        public void ApplyForTeam(MatchState state, StackEntry entry, IReadOnlyDictionary<PlayerId, string> chosen, IEffectRuntime runtime)
        {
            foreach (var member in TeamOf(state, entry.Controller))
                if (chosen.GetValueOrDefault(member) == "yes")
                    Apply(new EffectContext(state, member, entry.Resolution, runtime), yes: true);
        }
    }

    /// <summary>
    /// The Hippodrome: "you may destroy target creature if its power is 0 or less". The power is read on
    /// resolution; with a power above 0 there is nothing to choose.
    /// </summary>
    internal sealed class MayDestroyPowerlessEffect : EffectComponent
    {
        public override string Id => AbilityPrefix + "may-destroy-powerless";
        public override string Describe() => "you may destroy target creature if its power is 0 or less";

        public override void Resolve(EffectContext ctx)
        {
            if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target || MagicRules.PowerOf(ctx.State, target) > 0) return;
            Ask(ctx, Question(ctx.Runtime.NewDecisionId(), ctx.Controller, ctx.Resolution));
        }

        // The prompt names no card: the target is part of the ability on the stack, and a question whose words
        // depend on it could not be re-derived for validation after the target left the game.
        internal static DecisionRequest Question(DecisionId id, PlayerId player, AbilityResolution resolution) =>
            new DecisionRequest(id, player, DecisionKind.ChooseOne, "Do you want to destroy the target creature?",
                [new DecisionOption("yes", "Destroy it."), new DecisionOption("no", "Do not destroy it.")],
                abilityId: ChoiceQuestion + resolution.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));

        internal static void Apply(EffectContext ctx, bool yes)
        {
            if (!yes || ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target || MagicRules.PowerOf(ctx.State, target) > 0) return;
            ctx.Runtime.DestroyPermanent(target.Id, "The Hippodrome");
        }
    }

    /// <summary>
    /// The Fourth Sphere: "sacrifice a nonblack creature" (CR 701.17a: one the controller controls, current colour).
    /// With no such creature nothing happens; with exactly one there is nothing to choose; otherwise the controller
    /// chooses as the ability resolves. With a team each member sacrifices one of their own: every member chooses,
    /// then the creatures are sacrificed together (CR 805.6).
    /// </summary>
    internal sealed class SacrificeNonblackEffect : EffectComponent, ITeamChoice
    {
        public override string Id => AbilityPrefix + "sacrifice-nonblack-creature";
        public override string Describe() => "sacrifice a nonblack creature";

        internal static IReadOnlyList<CardInstanceId> Candidates(MatchState state, PlayerId player) =>
            state.Battlefields.Where(card => card.Controller == player && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                && !MagicRules.HasCurrentColor(state, card.Id, "black")).Select(card => card.Id).OrderBy(id => id.Value).ToArray();

        public override void Resolve(EffectContext ctx)
        {
            var candidates = Candidates(ctx.State, ctx.Controller);
            if (candidates.Count == 0) return;
            if (candidates.Count == 1)
            {
                ctx.Runtime.SacrificePermanentsTogether([candidates[0]]);
                return;
            }
            Ask(ctx, Question(ctx.Runtime.NewDecisionId(), ctx.Controller, ctx.Resolution, ctx.State));
        }

        internal static DecisionRequest Question(DecisionId id, PlayerId player, AbilityResolution resolution, MatchState state) =>
            new DecisionRequest(id, player, DecisionKind.ChooseCard, "Choose a nonblack creature to sacrifice.",
                Candidates(state, player).Select(card => new DecisionOption("card:" + card.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    state.Cards.GetDefinition(card).Name, card)).ToArray(),
                abilityId: ChoiceQuestion + resolution.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));

        internal static void Apply(EffectContext ctx, CardInstanceId chosen)
        {
            if (Candidates(ctx.State, ctx.Controller).Contains(chosen)) ctx.Runtime.SacrificePermanentsTogether([chosen]);
        }

        public DecisionRequest? TeamQuestion(MatchState state, DecisionId id, PlayerId member, AbilityResolution resolution) =>
            Candidates(state, member).Count > 1 ? Question(id, member, resolution, state) : null;

        public void ApplyForTeam(MatchState state, StackEntry entry, IReadOnlyDictionary<PlayerId, string> chosen, IEffectRuntime runtime)
        {
            var victims = new List<CardInstanceId>();
            foreach (var member in TeamOf(state, entry.Controller))
            {
                var candidates = Candidates(state, member);
                if (candidates.Count == 1) victims.Add(candidates[0]);
                else if (chosen.TryGetValue(member, out var option) && option.StartsWith("card:", StringComparison.Ordinal)
                    && long.TryParse(option["card:".Length..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id)
                    && candidates.Contains(new CardInstanceId(id)))
                    victims.Add(new CardInstanceId(id));
            }
            if (victims.Count > 0) runtime.SacrificePermanentsTogether(victims);
        }
    }

    /// <summary>
    /// A planar instruction with a choice that each member of a team makes for themselves (CR 901.12c): with shared
    /// team turns <see cref="MagicRules"/> asks every member in seat order, then carries out all the choices together
    /// (CR 805.6).
    /// </summary>
    internal interface ITeamChoice
    {
        /// <summary>The question for one member, or null when that member has nothing to choose.</summary>
        DecisionRequest? TeamQuestion(MatchState state, DecisionId id, PlayerId member, AbilityResolution resolution);

        /// <summary>Carries out every member's choice (answers by player; a member without an answer had nothing to choose).</summary>
        void ApplyForTeam(MatchState state, StackEntry entry, IReadOnlyDictionary<PlayerId, string> chosen, IEffectRuntime runtime);
    }

    private static void Ask(EffectContext ctx, DecisionRequest request)
    {
        ctx.Resolution.SuspendForDecision(request.Id);
        ctx.Runtime.CreateDecision(request);
    }
}
