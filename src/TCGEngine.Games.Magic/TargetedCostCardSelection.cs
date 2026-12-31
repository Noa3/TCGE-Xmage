// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class TargetedCostCardSelection
{
    /// <summary>
    /// A targeted activation whose cost names the cards that pay it ("Tap five untapped Vampires you control: Gain control of
    /// target creature."): the offer list expands every target combination by the cost's card choices, as it does for an
    /// untargeted one; without them each offer is refused for its missing cost cards and the ability is never offered.
    /// </summary>
    internal static bool SelectsCostCards(ActivatedAbility ability) =>
        ability.Costs.Any(cost => cost is SelectedCardsCost);

    /// <summary>
    /// The offers of one target combination: the one set of cost cards when there is only one, otherwise ONE offer that asks for
    /// the cost cards after it is announced (AskCostCards), so the list grows with the targets, not with targets times cards.
    /// </summary>
    internal static IEnumerable<ActivateAbilityAction> Offers(MatchState state, ActivatedAbility ability, ActivateAbilityAction targeted)
    {
        if (AskCostCards.CostOf(ability) is not { } cost) return MagicActivationCardCosts.Choices(state, ability, targeted);
        var sets = cost.Choices(state, targeted.Player, targeted.Card).Take(2).ToArray();
        return sets.Length switch
        {
            0 => [],
            1 => [targeted with { ChosenCostCards = sets[0] }],
            _ => [targeted with { ChosenModes = [.. targeted.ChosenModes, AskCostCards.Mode] }],
        };
    }
}
