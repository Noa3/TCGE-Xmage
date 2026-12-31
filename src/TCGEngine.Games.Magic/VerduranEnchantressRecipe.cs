// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class VerduranEnchantressRecipe
{
    private const string Name = "Verduran Enchantress", Cost = "{1}{G}{G}";
    private const string Rule = "Whenever you cast an enchantment spell, you may draw a card.";
    private const string TriggerSuffix = ":enchantment-cast-draw";
    private static readonly MagicMana.ManaCost Price = new(1, [MagicColors.Green, MagicColors.Green]);

    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "131", ["Limited Edition Beta"] = "131", ["Unlimited Edition"] = "131",
        ["Revised Edition"] = "130", ["Fourth Edition"] = "165", ["Fifth Edition"] = "199", ["Classic Sixth Edition"] = "264",
        ["Seventh Edition"] = "280", ["Eighth Edition"] = "285", ["Ninth Edition"] = "279", ["Commander Masters"] = "915",
    };
    private static readonly IReadOnlyDictionary<string, string> TriggerSources = Slots.Keys.Select(IdForEdition)
        .ToDictionary(id => id + TriggerSuffix, StringComparer.Ordinal);

    private static string IdForEdition(string edition) => "verduran-enchantress|" + XmageCard.Slug(edition);
    internal static bool IsCandidate(string name, string? edition) => name == Name && edition is not null && Slots.ContainsKey(edition);

    private static bool Matches(string id, string name, string? set, string? slot, string? rarity,
        string? cost, IReadOnlyList<string> types, string text) => name == Name && set is not null && Slots.TryGetValue(set, out var expected)
        && (id, slot, rarity, cost, text) == (IdForEdition(set), expected, "R", Cost, Rule)
        && types is [MagicCardTypes.Creature, "Human Druid"];

    internal static bool Matches(XmageCard card) => Matches(card.Id, card.Name, card.SetName, card.CollectorNumber,
        card.Rarity, card.ManaCost, card.Types, card.OracleText) && card.Rules is [Rule]
        && card.Power == "0" && card.Toughness == "2" && card.Loyalty is null
        && card.ManaValue == 1 && card.ManaColors is ["G", "G"];

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber,
        card.Rarity, card.PrintedManaCost, card.Types, card.OracleText) && card.RulesText == Rule
        && card.ManaValue == 1 && card.ManaColors is ["Green", "Green"] && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 2, Extra.Count: 0 };

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card)
        ? new([new TriggeredAbility(card.Id + TriggerSuffix, Name, TriggerType.OnSpellCast, [], [], [new DrawCardsEffect(1)],
            Rule, [new SpellCasterCondition(SpellCastWatcher.You), new CastEnchantment()])], [], [])
        : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", Name, [new MagicManaCost(Price)], [], [], Rule) : null;

    internal static string? TriggerSource(ICardAbility ability) => ability is TriggeredAbility
    {
        Text: Rule, Trigger: TriggerType.OnSpellCast, Step: "", NeedsOnBattlefield: true,
        Targets.Count: 0, Costs.Count: 0, Conditions: [SpellCasterCondition { Watcher: SpellCastWatcher.You }, CastEnchantment],
        Effects: [DrawCardsEffect { Count: 1, Who: null }],
    } && TriggerSources.TryGetValue(ability.Id, out var source) ? source : null;

    internal static bool IsTrigger(ICardAbility ability) => TriggerSource(ability) is not null;

    internal static bool Supports(CardDefinition card, TriggeredAbility trigger) => Matches(card) && TriggerSource(trigger) == card.Id;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && card.Costs is [MagicManaCost printed] && IsPrice(printed.Cost)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost registered] && IsPrice(registered.Cost)
        && pool.GetAbilities(card) is [TriggeredAbility trigger] && Supports(card, trigger)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost { Cost: var cost }] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == Rule && IsPrice(cost) && IsPrice(pool.GetManaCost(card));

    private static bool IsPrice(MagicMana.ManaCost cost) => cost.Value == Price.Value && cost.Colors.SequenceEqual(Price.Colors);

    // Read the selected spell face at cast time. Neither the triggering spell nor the source is a target.
    private sealed record CastEnchantment : IEventAwareCondition
    {
        public bool IsMet(EffectContext context) => false;
        public string Describe() => "an enchantment spell";
        public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects is [var spell]
            && context.State.Cards.TryGet(spell) is { Zone.Kind: ZoneKind.Stack }
            && MagicRules.HasCurrentType(context.State, spell, MagicCardTypes.Enchantment);
    }
}
