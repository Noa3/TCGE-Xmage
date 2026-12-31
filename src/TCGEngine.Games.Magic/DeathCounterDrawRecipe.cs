// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete creature programs whose death trigger draws from the old object's counters.</summary>
internal static class DeathCounterDrawRecipe
{
    private const string Death = ":death-counter-draw";
    private const string Attack = ":attack-self-counter";
    private const string Block = ":block-self-counter";
    private sealed record Program(string Name, string Set, string Number, string Subtype, int Power, int Toughness,
        MagicMana.ManaCost Price, string Counter, string DeathText, string? CombatText = null, string? EntryText = null)
    {
        internal IReadOnlyList<string> Fields => CombatText is { } combat ? [combat, DeathText] : ["Flying", EntryText!, DeathText];
    }

    private static readonly MagicMana.ManaCost Blue = new(4, Array.AsReadOnly(new[] { MagicColors.Blue, MagicColors.Blue }));
    private static readonly MagicMana.ManaCost Black = new(2, Array.AsReadOnly(new[] { MagicColors.Black }));
    private static readonly Program[] Programs =
    [
        new("Watchful Blisterzoa", "Phyrexia: All Will Be One", "78", "Phyrexian Jellyfish", 4, 4, Blue, MagicCounters.Oil,
            "When Watchful Blisterzoa dies, draw cards equal to the number of oil counters on it.",
            EntryText: "Watchful Blisterzoa enters the battlefield with an oil counter on it."),
        Urchins("Shadowmoor", "65", "Dusk Urchins"),
        Urchins("Lorwyn Eclipsed Commander", "73", "this creature"),
    ];

    private static Program Urchins(string set, string number, string subject) => new("Dusk Urchins", set, number, "Ouphe", 4, 3,
        Black, MagicCounters.MinusOneMinusOne, $"When {subject} dies, draw a card for each -1/-1 counter on it.",
        $"Whenever {subject} attacks or blocks, put a -1/-1 counter on it.");

    internal static bool Knows(string name) => Programs.Any(program => program.Name == name);

    private static Program? Match(string name, string id, string set, string number, IReadOnlyList<string> types, string? price, string text) =>
        Programs.FirstOrDefault(program => program.Name == name && program.Set == set && program.Number == number
            && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
            && types is [MagicCardTypes.Creature, var subtype] && program.Subtype == subtype && price == program.Price.Describe()
            && text.Split('$', StringSplitOptions.TrimEntries).SequenceEqual(program.Fields));

    private static Program? Match(CardDefinition card) =>
        Match(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Types, card.PrintedManaCost, card.OracleText) is { } program
        && card.OracleText == card.RulesText && card.Stats.Power == program.Power && card.Stats.Toughness == program.Toughness
        && card.Stats.Extra.Count == 0 && card.ManaValue == program.Price.Value && card.ManaColors.Count == program.Price.Colors.Count
        && card.ManaColors.All(color => color == program.Price.Colors[0].ToString() || color == program.Price.Colors[0].Letter().ToString())
        && (program.EntryText is null ? card.Keywords.Count == 0 : card.Keywords is [MagicKeywords.Flying]) ? program : null;

    internal static OracleInterpreter.Result ReadOracle(XmageCard card)
    {
        if (Match(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Types, card.ManaCost, card.OracleText) is not { } program
            || card.Loyalty is not null || card.Power != program.Power.ToString(CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(CultureInfo.InvariantCulture))
            return new([], [card.OracleText], []);

        var death = new TriggeredAbility(card.Id + Death, card.Name + " dies", TriggerType.OnDestroyed, [], [],
            [new DrawCardsEffect(new DeathSourceCounterCount(program.Counter))], program.DeathText, [new DiesAsItselfCondition()]);
        if (program.CombatText is not { } combat) return new([death], [], [MagicKeywords.Flying]);
        TriggeredAbility OnCombat(TriggerType when, string suffix, string action) => new(card.Id + suffix, card.Name + action, when, [], [],
            [new AddCounterToSelfEffect(program.Counter)], combat, [new SelfCombatSubjectCondition()]);
        return new([OnCombat(TriggerType.OnAttacks, Attack, " attacks"), OnCombat(TriggerType.OnBlocks, Block, " blocks"), death], [], []);
    }

    internal static string? DrawSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnDestroyed, Effects: [DrawCardsEffect { Value: DeathSourceCounterCount, Who: null }],
    } trigger && trigger.Id.EndsWith(Death, StringComparison.Ordinal) ? trigger.Id[..^Death.Length] : null;

    internal static TriggeredAbility ReadMarketbackDeath(XmageCard card) => new(card.Id + Death, card.Name + " dies",
        TriggerType.OnDestroyed, [], [], [new DrawCardsEffect(new DeathSourceCounterCount(MagicCounters.PlusOnePlusOne))],
        VariableEntryCreatureFollowups.MarketbackDeath, [new DiesAsItselfCondition()]);

    internal static string? CombatSource(ICardAbility? ability) => ability is TriggeredAbility trigger && trigger.Trigger switch
    {
        TriggerType.OnAttacks => trigger.Id.EndsWith(Attack, StringComparison.Ordinal),
        TriggerType.OnBlocks => trigger.Id.EndsWith(Block, StringComparison.Ordinal),
        _ => false,
    } ? trigger.Id[..^(trigger.Trigger == TriggerType.OnAttacks ? Attack.Length : Block.Length)] : null;

    internal static bool SupportsDraw(CardDefinition card, TriggeredAbility ability) => DrawSource(ability) == card.Id
        && ValidEnvelope(ability)
        && ability.Conditions is [DiesAsItselfCondition]
        && ability.Effects is [DrawCardsEffect { Value: DeathSourceCounterCount value }]
        && (card.Name == VariableEntryCreatureFollowups.Marketback
            ? value.Counter == MagicCounters.PlusOnePlusOne && ability.Text == VariableEntryCreatureFollowups.MarketbackDeath
                && VariableEntryCreatureRecipe.Matches(card)
            : Match(card) is { } program && ability.Text == program.DeathText && value.Counter == program.Counter);

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => SupportsDraw(card, ability)
        || CombatSource(ability) == card.Id && Match(card) is { CombatText: { } combat } program && ValidEnvelope(ability)
        && ability.Text == combat && ability.Conditions is [SelfCombatSubjectCondition]
        && ability.Effects is [AddCounterToSelfEffect { Count: 1 } add] && add.CounterType == program.Counter;

    private static bool ValidEnvelope(TriggeredAbility trigger) => trigger is { NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Targets.Count: 0 };

    internal static ICardAbility? ReadSpell(CardDefinition card) => Match(card) is { } program
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(program.Price)], [], [], card.OracleText) : null;

    private static bool HasAbilities(CardDefinition card, Program program, IReadOnlyList<ICardAbility> abilities) =>
        program.CombatText is null ? abilities is [TriggeredAbility death] && SupportsDraw(card, death)
        : abilities is [TriggeredAbility { Trigger: TriggerType.OnAttacks } a, TriggeredAbility { Trigger: TriggerType.OnBlocks } b, TriggeredAbility d]
            && Supports(card, a) && Supports(card, b) && SupportsDraw(card, d);

    private static bool PriceMatches(MagicMana.ManaCost actual, MagicMana.ManaCost expected) =>
        actual.Value == expected.Value && actual.Colors.SequenceEqual(expected.Colors);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && HasAbilities(card, program, pool.GetAbilities(card)) && (card.Abilities.Count == 0 || HasAbilities(card, program, card.Abilities))
        && PriceMatches(pool.GetManaCost(card), program.Price) && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cost] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && PriceMatches(cost.Cost, program.Price);

    internal static bool EntersWithOil(MagicCardPool pool, CardDefinition card) => Match(card)?.EntryText is not null && Accept(pool, card);
}

internal sealed record DeathSourceCounterCount(string Counter) : IDynamicValue
{
    public string Describe() => "the number of " + Counter + " counters on the creature before it died";
    public int Amount(MatchState state, AbilityResolution resolution) =>
        throw new InvalidOperationException("This draw needs the bound counter total from the source's death.");
}

internal sealed class SelfCombatSubjectCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext ctx) => false;
    public bool IsMetFor(EffectContext ctx, IReadOnlyList<CardInstanceId> subjects) => subjects.Contains(ctx.Resolution.Source);
    public string Describe() => "this creature attacks or blocks";
}
