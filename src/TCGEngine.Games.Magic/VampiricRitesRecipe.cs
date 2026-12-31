// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The whole Vampiric Rites program: pay mana and sacrifice, then gain life before drawing.</summary>
internal static class VampiricRitesRecipe
{
    internal const string Name = "Vampiric Rites";
    private const string Text = "{1}{B}, Sacrifice a creature: You gain 1 life and draw a card.";
    private const string Suffix = ":sacrifice_draw_life";

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Name != Name || card.Types is not [MagicCardTypes.Enchantment] || card.ManaCost != "{B}"
            || card.OracleText != Text || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null)
            return new([], [card.OracleText], []);
        return new([new ActivatedAbility(card.Id + Suffix, "Gain 1 life and draw a card",
            [new MagicManaCost(new(1, [MagicColors.Black])), new SacrificeCreatureActivationCost()], [],
            [new ChangeLifeEffect(1), new DrawCardsEffect(1)], Text)], [], []);
    }

    internal static bool IsActivation(ICardAbility? ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Targets.Count: 0, Activation.Count: 0, Text: Text,
        Costs: [MagicManaCost { Cost: { Value: 1, Colors: [MagicColors.Black] } }, SacrificeCreatureActivationCost],
        Effects: [ChangeLifeEffect { Value: StaticValue { Value: 1 }, Who: null }, DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }],
    } && ability.Id.EndsWith(Suffix, StringComparison.Ordinal);

    internal static bool SupportsSelected(CardDefinition card, ICardAbility ability) => card.Name == Name
        && card.Types is [MagicCardTypes.Enchantment] && card.PrintedManaCost == "{B}"
        && card.OracleText == Text && card.RulesText == Text && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && ability.Id == card.Id + Suffix && IsActivation(ability);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => card.ManaValue == 0
        && pool.GetManaCost(card) is { Value: 0, Colors: [MagicColors.Black] }
        && ExactCastCost(card.Costs) && ExactCastCost(pool.CostsEntryOf(card.Id))
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility activation] && SupportsSelected(card, activation);

    private static bool ExactCastCost(IReadOnlyList<ICost> costs) =>
        costs is [MagicManaCost { Cost: { Value: 0, Colors: [MagicColors.Black] } }];
}
