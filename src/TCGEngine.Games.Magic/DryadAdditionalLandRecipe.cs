// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class DryadAdditionalLandRecipe
{
    internal const string Name = "Dryad of the Ilysian Grove";
    private const string Price = "{2}{G}";
    private const string Text = AdditionalLandPlayEffect.One + "$" + PrismaticOmenRecipe.Text;

    internal static IReadOnlyList<string> ReadTypes(XmageCard row, IReadOnlyList<string> types) =>
        row is { Name: Name, SetName: "Theros Beyond Death", CollectorNumber: "169", ManaCost: Price,
            Power: "2", Toughness: "4", OracleText: Text }
        && types is [MagicCardTypes.Enchantment, MagicCardTypes.Creature, "Nymph"]
            ? [MagicCardTypes.Enchantment, MagicCardTypes.Creature, "Nymph Dryad"] : types;

    private static bool Matches(CardDefinition card) => card.Name == Name
        && card.Types is [MagicCardTypes.Enchantment, MagicCardTypes.Creature, "Nymph Dryad"]
        && card.PrintedManaCost == Price && card.ManaValue == 2 && card.OracleText == Text && card.RulesText == Text
        && card.Keywords.Count == 0 && card.Stats.Power == 2 && card.Stats.Toughness == 4 && card.Stats.Extra.Count == 0;

    private static bool MatchesCost(MagicMana.ManaCost cost) => cost.Value == 2 && cost.Colors is [MagicColors.Green];

    internal static IReadOnlyList<IEffect> ReadStatic(CardDefinition card) => Matches(card)
        ? [new AdditionalLandPlayEffect(1), new PrismaticOmenRecipe.ControlledBasicLandTypes()] : [];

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
        && MagicCardPool.StaticEffectsOf(card) is [AdditionalLandPlayEffect { Amount: 1 }, PrismaticOmenRecipe.ControlledBasicLandTypes];
}
