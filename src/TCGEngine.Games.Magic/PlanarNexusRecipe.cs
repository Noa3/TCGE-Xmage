// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The characteristic-defining subtype ability and both printed mana abilities.</summary>
internal static class PlanarNexusRecipe
{
    internal const string Name = "Planar Nexus";
    private const string Free = "{T}: Add {C}.", Filter = "{1}, {T}: Add one mana of any color.";
    private const string ManaSuffix = ":tap_mana", FilterSuffix = ":tap_mana_filter";
    private const string Current = "This land is every nonbasic land type.";
    private const string Reminder = " (Nonbasic land types include Cave, Desert, Gate, Lair, Locus, Mine, Power-Plant, Sphere, Tower, and Urza's.)";

    // CR 205.3i and 604.3. Use the current rulebook, not the historical reminder list.
    internal static readonly IReadOnlyList<string> Types = Array.AsReadOnly(new[] { MagicCardTypes.Land,
        "Cave", "Desert", "Gate", "Lair", "Locus", "Mine", "Planet", "Power-Plant", "Sphere", "Tower", "Town", "Urza’s" });

    private static bool Matches(IReadOnlyList<string> types, string oracle) => types is [MagicCardTypes.Land]
        && oracle.Split('$', StringSplitOptions.TrimEntries) is [var cda, Free, Filter]
        && (cda is "Planar Nexus is every nonbasic land type." or Current || cda == Current + Reminder);

    internal static bool HasCharacteristic(CardDefinition card) => card.Name == Name
        && card.PrintedManaCost == string.Empty && card.ManaValue == 0 && card.ManaColors.Count == 0 && card.Costs.Count == 0
        && card.Keywords.Count == 0 && card.Stats.Power == 0 && card.Stats.Toughness == 0 && card.Stats.Extra.Count == 0
        && card.RulesText == card.OracleText && Matches(card.Types, card.OracleText);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !Matches(card.Types, card.OracleText)) return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + ManaSuffix, "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], Free, isManaAbility: true),
            new ActivatedAbility(card.Id + FilterSuffix, "Tap for mana of any colour",
                [new ResourceCost(MagicResources.Mana, 1), new TapCost()], [], [new AddAnyManaEffect()], Filter, isManaAbility: true),
        ], [], []);
    }

    internal static bool IsFilter(CardDefinition card, ICardAbility ability) => ability.Id == card.Id + FilterSuffix;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => HasCharacteristic(card)
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.GetAbilities(card) is [ActivatedAbility free, ActivatedAbility filter]
        && free.Id == card.Id + ManaSuffix && free.Text == Free && IsPlainMana(free)
        && free.Costs is [TapCost] && free.Effects is [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }]
        && IsFilter(card, filter) && filter.Text == Filter && IsPlainMana(filter)
        && filter.Costs is [ResourceCost { ResourceType: MagicResources.Mana, Amount: 1 }, TapCost]
        && filter.Effects is [AddAnyManaEffect { Amount: 1 } any] && any.Choices.SequenceEqual(AddAnyManaEffect.AllColours);

    private static bool IsPlainMana(ActivatedAbility mana) => mana.IsManaAbility && mana.CanActivateOnSelf
        && mana.Activation.Count == 0 && mana.Targets.Count == 0;
}
