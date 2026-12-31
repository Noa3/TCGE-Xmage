// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class CreatureEntryCountDrawRecipe
{
    private const string Suffix = ":entry-count-draw";
    private const string TokenSuffix = ":entry-count-create-token";

    private sealed record TokenActivation(MagicMana.ManaCost Price, string Instruction)
    {
        internal string Text => Price.Describe() + ": " + Instruction;
        internal TokenDefinitionSpec Token { get; } = TokenDefinitionReader.Read(Instruction)
            ?? throw new InvalidOperationException("The fixed entry-draw creature token could not be read.");
    }

    private sealed record Program(string Subtype, int Power, int Generic, int Colored, CreatureEntryCountDraw.Basis Basis,
        HashSet<(string Set, string Number)> Printings, string? PrintedKeyword = null, int? Toughness = null,
        MagicColors Color = MagicColors.Green, string? EntryText = null, TokenActivation? Activation = null)
    {
        internal int PrintedToughness => Toughness ?? Power;
        internal MagicMana.ManaCost Price { get; } = new(Generic, Array.AsReadOnly(Enumerable.Repeat(Color, Colored).ToArray()));
        internal string? Keyword => PrintedKeyword?.ToLowerInvariant();
        internal string TriggerText(string name, string set) => EntryText ?? ($"When {name} enters"
            + (set == "Foundations Jumpstart" ? "," : " the battlefield,")
            + " draw a card for each " + CreatureEntryCountDraw.Subject(Basis) + ".");
        internal string Oracle(string name, string set) => (PrintedKeyword is null ? "" : PrintedKeyword + "$")
            + TriggerText(name, set) + (Activation is null ? "" : "$" + Activation.Text);
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Regal Force"] = new("Elemental", 5, 4, 3, CreatureEntryCountDraw.Basis.GreenCreatures,
            [("Eventide", "74"), ("Eternal Masters", "181")]),
        ["Earthshaker Dreadmaw"] = new("Dinosaur", 6, 4, 2, CreatureEntryCountDraw.Basis.OtherDinosaurs,
            [("The Lost Caverns of Ixalan", "183")], PrintedKeyword: "Trample"),
        ["Armorcraft Judge"] = new("Elf Artificer", 3, 3, 1, CreatureEntryCountDraw.Basis.CreaturesWithCounters,
            [("Kaladesh", "144"), ("Jumpstart", "377"), ("Zendikar Rising Commander", "60"), ("Commander Legends", "218"),
             ("March of the Machine Commander", "291"), ("Commander Masters", "273"), ("Foundations Jumpstart", "629")]),
        ["Pygmy Kavu"] = new("Kavu", 1, 3, 1, CreatureEntryCountDraw.Basis.OpponentsBlackCreatures,
            [("Planeshift", "88")], Toughness: 2),
        ["Voice of Many"] = new("Elf Druid", 3, 2, 2, CreatureEntryCountDraw.Basis.OpponentsWithFewerCreatures,
            [("Commander 2019", "36"), ("Kaldheim Commander", "77")]),
        ["Prophet of the Scarab"] = new("Zombie Wizard", 3, 4, 1, CreatureEntryCountDraw.Basis.MoreZombiesInOneZone,
            [("Aetherdrift Commander", "9")], PrintedKeyword: "Vigilance", Toughness: 4, Color: MagicColors.Blue,
            EntryText: "When this creature enters, draw cards equal to the number of Zombies you control or the number of Zombie cards in your graveyard, whichever is greater."),
        ["Shinestriker"] = new("Elemental", 3, 4, 2, CreatureEntryCountDraw.Basis.ColorsAmongControlledPermanents,
            [("Lorwyn Eclipsed", "68")], PrintedKeyword: "Flying", Color: MagicColors.Blue,
            EntryText: "Vivid -- When this creature enters, draw cards equal to the number of colors among permanents you control."),
        ["Inspired Sphinx"] = new("Sphinx", 5, 5, 2, CreatureEntryCountDraw.Basis.OpponentCount,
            [("Kaldheim Commander", "40")], PrintedKeyword: "Flying", Color: MagicColors.Blue,
            EntryText: "When Inspired Sphinx enters the battlefield, draw cards equal to the number of opponents you have.",
            Activation: new(new(3, Array.AsReadOnly(new[] { MagicColors.Blue })), "Create a 1/1 colorless Thopter artifact creature token with flying.")),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);
    internal static bool HasTokenActivation(string name) => Programs.TryGetValue(name, out var program) && program.Activation is not null;
    internal static bool IsTokenActivation(ICardAbility ability) => ability is ActivatedAbility
        && ability.Id.EndsWith(TokenSuffix, StringComparison.Ordinal);

    private static bool Matches(Program program, string name, string id, string set, string number,
        IReadOnlyList<string> types, string? cost, string text) => program.Printings.Contains((set, number))
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
        && types is [MagicCardTypes.Creature, var subtype] && subtype == program.Subtype
        && cost == program.Price.Describe() && text == program.Oracle(name, set);

    internal static OracleInterpreter.Result ReadOracle(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Loyalty is not null
            || card.Power != program.Power.ToString(CultureInfo.InvariantCulture)
            || card.Toughness != program.PrintedToughness.ToString(CultureInfo.InvariantCulture)
            || !Matches(program, card.Name, card.Id, card.SetName, card.CollectorNumber, card.Types, card.ManaCost, card.OracleText))
            return new([], [card.OracleText], []);

        var trigger = new TriggeredAbility(card.Id + Suffix, card.Name, TriggerType.OnEnterBattlefield, [], [],
            [new DrawCardsEffect(new CreatureEntryCountDraw(program.Basis))], program.TriggerText(card.Name, card.SetName));
        return new(program.Activation is { } activation
                ? [trigger, new ActivatedAbility(card.Id + TokenSuffix, "Create a " + activation.Token.Name + " token",
                    [new MagicManaCost(activation.Price)], [], [new CreateTokenEffect(activation.Token.DefinitionId)], activation.Text)]
                : [trigger], [], program.Keyword is { } keyword ? [keyword] : []);
    }

    private static Program? Match(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.OracleText == card.RulesText && card.Stats.Power == program.Power && card.Stats.Toughness == program.PrintedToughness
        && card.Stats.Extra.Count == 0 && card.ManaValue == program.Generic && card.ManaColors.Count == program.Colored
        && card.ManaColors.All(color => color == program.Color.ToString() || color == program.Color.Letter().ToString())
        && (program.Keyword is { } keyword ? card.Keywords is [var actual] && actual == keyword : card.Keywords.Count == 0)
        && Matches(program, card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Types, card.PrintedManaCost, card.OracleText)
        ? program : null;

    internal static string? TriggerSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Conditions.Count: 0,
        Costs.Count: 0, Targets.Count: 0, Effects: [DrawCardsEffect { Who: null, Value: CreatureEntryCountDraw { IncludeSource: false } }],
    } trigger && trigger.Id.EndsWith(Suffix, StringComparison.Ordinal) ? trigger.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, ICardAbility? trigger) => Match(card) is { } program
        && TriggerSource(trigger) == card.Id && trigger!.Text == program.TriggerText(card.Name, card.SetCode)
        && trigger.Effects is [DrawCardsEffect { Value: CreatureEntryCountDraw draw }] && draw.CountBasis == program.Basis;

    internal static bool UsesSourceIncarnation(ICardAbility? ability) => TriggerSource(ability) is not null
        && ability!.Effects is [DrawCardsEffect { Value: CreatureEntryCountDraw { CountBasis: CreatureEntryCountDraw.Basis.OtherDinosaurs } }];

    internal static ICardAbility? ReadSpell(CardDefinition card) => Match(card) is { } program
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
            [new MagicManaCost(program.Price)], [], [], card.OracleText) : null;

    private static bool PriceMatches(MagicMana.ManaCost cost, Program program) => cost.Value == program.Generic
        && cost.Colors.Count == program.Colored && cost.Colors.All(color => color == program.Color);

    internal static TokenDefinitionSpec? TokenOf(CardDefinition card) => Match(card)?.Activation?.Token;

    private static bool SupportsActivation(CardDefinition card, TokenActivation activation, ICardAbility ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
        Costs: [MagicManaCost cost], Effects: [CreateTokenEffect { Amount: StaticValue { Value: 1 }, Tapped: false,
            CounterType: null, CounterAmount: null } token],
    } && ability.Id == card.Id + TokenSuffix && ability.Text == activation.Text
        && cost.Cost.Value == activation.Price.Value && cost.Cost.Colors.SequenceEqual(activation.Price.Colors)
        && token.TokenDefinitionId == activation.Token.DefinitionId;

    private static bool SupportsAbilities(CardDefinition card, Program program, IReadOnlyList<ICardAbility> abilities) =>
        program.Activation is { } activation
            ? abilities is [var entry, var create] && Supports(card, entry) && SupportsActivation(card, activation, create)
            : abilities is [var trigger] && Supports(card, trigger);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && SupportsAbilities(card, program, pool.GetAbilities(card))
        && (card.Abilities.Count == 0 || SupportsAbilities(card, program, card.Abilities))
        && (program.Activation is not { } activation || pool.RuntimeTokenDefinitionOf(activation.Token.DefinitionId) is not null)
        && PriceMatches(pool.GetManaCost(card), program) && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cost],
        } spell && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && PriceMatches(cost.Cost, program);
}

internal sealed record CreatureEntryCountDraw(CreatureEntryCountDraw.Basis CountBasis, bool IncludeSource = false) : IDynamicValue
{
    internal enum Basis
    {
        GreenCreatures, OtherDinosaurs, CreaturesWithCounters, OpponentsBlackCreatures, OpponentsWithFewerCreatures,
        MoreZombiesInOneZone, ColorsAmongControlledPermanents, OpponentCount,
    }

    internal bool CountsOpponents => CountBasis is Basis.OpponentsBlackCreatures or Basis.OpponentsWithFewerCreatures or Basis.OpponentCount;

    internal static string Subject(Basis basis) => basis switch
    {
        Basis.GreenCreatures => "green creature you control",
        Basis.OtherDinosaurs => "other Dinosaur you control",
        Basis.CreaturesWithCounters => "creature you control with a +1/+1 counter on it",
        Basis.OpponentsBlackCreatures => "black creature your opponents control",
        Basis.OpponentsWithFewerCreatures => "opponent who controls fewer creatures than you",
        _ => throw new ArgumentOutOfRangeException(nameof(basis)),
    };

    public string Describe() => CountBasis switch
    {
        Basis.MoreZombiesInOneZone => "the greater of your controlled Zombies and Zombie cards in your graveyard",
        Basis.ColorsAmongControlledPermanents => "the number of colors among permanents you control",
        Basis.OpponentCount => "the number of opponents you have",
        Basis.OpponentsWithFewerCreatures => "the number of eligible players: " + Subject(CountBasis),
        _ => "the number of eligible permanents: " + Subject(CountBasis),
    };

    // The rules, not the generic dynamic value, know which seats are teammates or have left.
    internal int Amount(MatchState state, PlayerId controller, IReadOnlyList<PlayerId> opponents)
    {
        if (CountBasis == Basis.OpponentCount) return opponents.Count;
        var creatures = state.Battlefields.Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature));
        if (CountBasis == Basis.OpponentsBlackCreatures)
            return creatures.Count(card => opponents.Contains(card.Controller) && MagicRules.HasCurrentColor(state, card.Id, "black"));
        if (CountBasis != Basis.OpponentsWithFewerCreatures)
            throw new InvalidOperationException("This entry draw does not count opponents.");

        var byController = creatures.GroupBy(card => card.Controller).ToDictionary(group => group.Key, group => group.Count());
        var ownCount = byController.GetValueOrDefault(controller);
        return opponents.Count(opponent => byController.GetValueOrDefault(opponent) < ownCount);
    }

    public int Amount(MatchState state, AbilityResolution resolution) => CountBasis switch
    {
        Basis.MoreZombiesInOneZone => Math.Max(new CountSubtypePermanents("Zombie").Amount(state, resolution),
            state.Zone(ZoneId.Of(ZoneKind.Graveyard, resolution.Controller)).Order.Count(id =>
                CountSubtypePermanents.HasSubtype(state.Cards.GetDefinition(id), "Zombie"))),
        Basis.ColorsAmongControlledPermanents => CountPermanentColors(state, resolution.Controller),
        _ => state.Battlefields.Count(card => card.Controller == resolution.Controller && MatchesControlledCard(state, card, resolution)),
    };

    private static int CountPermanentColors(MatchState state, PlayerId controller)
    {
        var colors = state.Battlefields.Where(card => card.Controller == controller)
            .SelectMany(card => MagicRules.CurrentColorSymbols(state, card.Id))
            .Select(MagicKeywords.ProtectionColors.SymbolToName).ToHashSet(StringComparer.Ordinal);
        // Colorless isn't a sixth color; spellings like R and Red denote the same color.
        return AddAnyManaEffect.AllColours.Count(color => colors.Contains(
            MagicKeywords.ProtectionColors.SymbolToName(color.Letter().ToString())));
    }

    private bool MatchesControlledCard(MatchState state, CardInstance card, AbilityResolution resolution) => CountBasis switch
    {
        Basis.GreenCreatures => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            && MagicRules.HasCurrentColor(state, card.Id, "green"),
        Basis.OtherDinosaurs => (IncludeSource || card.Id != resolution.Source)
            && CountSubtypePermanents.MatchesSubtype(card, state.Cards.GetDefinition(card.Id), "Dinosaur", state),
        Basis.CreaturesWithCounters => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            && card.CounterTotal(MagicCounters.PlusOnePlusOne) > 0,
        _ => throw new InvalidOperationException("Unknown creature entry draw count."),
    };
}
