// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static ActionPresentationHint? AbilityPresentationHint(ActivatedAbility ability) =>
        MagicActivationCardCosts.SelectsSacrifice(ability) ? ActionPresentationHint.SacrificeActivationCost
        : ability is { IsManaAbility: false, Targets.Count: 0, Costs: [TapCost], Effects: [OptionalLandFromHandEffect] }
            ? ActionPresentationHint.PutLandFromHand : null;

    private static string? ManaDisplaySymbol(MatchState state, ActivatedAbility ability, ActivateAbilityAction action)
    {
        if (ability is { IsManaAbility: true, Costs: [TapCost, SacrificeCreatureActivationCost],
            Effects: [AddManaEffect { Color: MagicColors.Black, Amount: 2 }] }) return "{B}{B}";
        if (ability is { IsManaAbility: true, Costs: [SacrificeCreatureActivationCost],
            Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 2 }] }) return "{C}{C}";
        if (ability is { IsManaAbility: true, Costs: [SacrificeSubtypeActivationCost { Subtype: "Goblin" }],
            Effects: [AddManaEffect { Color: MagicColors.Red, Amount: 1 }] }) return "{R}";
        if (!ability.IsManaAbility || ability.Targets.Count != 0 || ability.Costs is not [TapCost]) return null;
        if (ability.Effects is [AddUrzaTronManaEffect tron])
            return string.Concat(Enumerable.Repeat("{C}", tron.Amount(state, action.Player)));
        if (ability.Effects is [AddManaPerLocusEffect])
        {
            var amount = CountBattlefieldLoci.Count(state);
            return amount is > 0 and <= 6 ? string.Concat(Enumerable.Repeat("{C}", amount)) : null;
        }
        if (ability.Effects is [PainManaEffect pain] && pain.First == pain.Second && pain.Amount is > 0 and <= 6)
            return string.Concat(Enumerable.Repeat("{" + pain.First.Letter() + "}", pain.Amount));
        var effects = ability.Effects is [CompositeEffect composite] ? composite.Effects : ability.Effects;
        if (effects.Count == 0) return null;
        var symbols = new List<string>();
        foreach (var effect in effects)
        {
            if (effect is not AddManaEffect { Amount: > 0 } mana || mana.Amount > 6 - symbols.Count) return null;
            var symbol = mana.Color switch {
                MagicColors.White => "{W}", MagicColors.Blue => "{U}", MagicColors.Black => "{B}",
                MagicColors.Red => "{R}", MagicColors.Green => "{G}", MagicColors.Colorless => "{C}", _ => null };
            if (symbol is null) return null;
            symbols.AddRange(Enumerable.Repeat(symbol, mana.Amount));
        }
        return string.Concat(symbols);
    }
}
