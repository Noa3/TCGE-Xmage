// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The predefined Food artifact and its paid, non-mana ability (CR 111.10b).</summary>
internal static class FoodTokenRecipe
{
    private const string Suffix = ":food-life";
    internal const string Text = "{2}, {T}, Sacrifice this token: You gain 3 life.";
    internal static readonly TokenDefinitionSpec Token = new(null, null, ["colorless"], [MagicCardTypes.Artifact, "Food"], "Food")
    {
        IsPredefinedFood = true,
    };
    private static readonly ChangeLifeEffect GainLife = new(3);

    internal static ActivatedAbility Ability() => new(Token.DefinitionId + Suffix, "Sacrifice Food",
        [new ResourceCost("mana", 2), new TapCost(), new SacrificeCost(1)], [], [GainLife], Text);

    internal static bool IsActivation(ICardAbility ability) => ability is ActivatedAbility
        { IsManaAbility: false, Activation.Count: 0, Targets.Count: 0,
            Costs: [ResourceCost { ResourceType: "mana", Amount: 2 }, TapCost, SacrificeCost { Count: 1 }],
            Effects: [var effect] }
        && ability.Id == Token.DefinitionId + Suffix && ability.Text == Text && ReferenceEquals(effect, GainLife);
}
