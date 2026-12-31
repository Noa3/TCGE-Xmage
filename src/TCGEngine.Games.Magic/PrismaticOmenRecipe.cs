// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PrismaticOmenRecipe
{
    internal const string Name = "Prismatic Omen";
    internal const string Text = "Lands you control are every basic land type in addition to their other types.";

    // This descriptor is consumed by current-land queries, never by the spell resolver.
    internal sealed class ControlledBasicLandTypes : IEffect
    {
        public string Id => "land_type:controlled_basic_types";
        public string Describe() => Text;
    }

    // The imported ManaValue field tracks the generic portion; the live cost also has a green pip.
    private static bool Matches(CardDefinition card) => card.Name == Name && card.Types is [MagicCardTypes.Enchantment]
        && card.PrintedManaCost == "{1}{G}" && card.ManaValue == 1 && card.OracleText == Text && card.RulesText == Text
        && card.Keywords.Count == 0 && card.Stats.Power == 0 && card.Stats.Toughness == 0 && card.Stats.Extra.Count == 0;

    private static bool MatchesCost(MagicMana.ManaCost cost) => cost.Value == 1 && cost.Colors is [MagicColors.Green];

    internal static IReadOnlyList<IEffect> ReadStatic(CardDefinition card) => Matches(card) ? [new ControlledBasicLandTypes()] : [];

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card) && cost is { } price && MatchesCost(price)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(price)], [], [], Text)
            : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && MatchesCost(pool.GetManaCost(card)) && pool.GetAbilities(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
            { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Id == card.Id + ":spell" && spell.Text == Text
        && spell.Costs is [MagicManaCost cost] && MatchesCost(cost.Cost)
        && MagicCardPool.StaticEffectsOf(card) is [ControlledBasicLandTypes];
}
